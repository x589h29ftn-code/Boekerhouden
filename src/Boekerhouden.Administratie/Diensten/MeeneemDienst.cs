using System.Collections.Concurrent;
using System.Globalization;
using System.IO.Compression;
using System.Reflection;
using System.Text;
using Boekerhouden.Administratie.Data;
using Boekerhouden.Administratie.Export;
using Boekerhouden.Boekhouding.Facturen;
using Boekerhouden.Documenten;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata;

namespace Boekerhouden.Administratie.Diensten;

/// <summary>Wat er te downloaden is, voor het scherm.</summary>
/// <param name="Bytes">Ongeveer hoe groot de download wordt.</param>
/// <param name="Laatst">Wanneer iemand deze administratie voor het laatst helemaal downloadde, en wie.</param>
public sealed record Meeneemoverzicht(int Documenten, IReadOnlyList<int> Boekjaren, long Bytes, DateTimeOffset? Laatst, string? LaatstDoor);

/// <summary>Hoever het downloaden is: hoeveel van de documenten er in de zip staan.</summary>
public readonly record struct Meeneemvoortgang(int Klaar, int Totaal);

/// <summary>
/// Een klant die weggaat, neemt zijn gegevens mee (beveiliging §4.12): de hele administratie in één zip. Erin staat wat
/// een mens nodig heeft (alle facturen en documenten met leesbare namen, overzichten in Excel), wat een ander pakket kan
/// inlezen (per boekjaar een auditfile, van verkoopfacturen ook de e-factuur) en alle gegevens zoals Sifer ze bewaart
/// (JSON), zodat er niets achterblijft.
/// <para>
/// Het is ook precies wat een dief zou willen, dus: alleen de ondernemer en het kantoor (<see cref="Toegang.MagMeenemen"/>),
/// in de webapp pas kort na het inloggen (het adres in <c>Opstart</c>), één tegelijk per gebruiker, hoogstens
/// <see cref="MaximumPerUur"/> per uur, in het log bij het begin én het eind, en een signaal voor de beheerder.
/// </para>
/// <para>
/// De zip gaat rechtstreeks naar de ontvanger: er staat nooit een kopie op de server, en er is nooit meer dan een paar
/// documenten in het geheugen. Gaat het halverwege mis, dan breekt de verbinding af; een halve zip gaat niet open.
/// </para>
/// </summary>
public sealed class MeeneemDienst(Toegang toegang, GrootboekDienst grootboek, OpenpostenDienst openposten, ActivaDienst activa, AuditfileDienst auditfiles,
    FactuuropmaakDienst opmaak, PdfDienst pdf, Inzagelog inzage, AuditDienst audit, TimeProvider tijd, Werkomgeving omgeving)
{
    /// <summary>Zoveel administraties per gebruiker per uur; genoeg voor het werk, te weinig om een kantoor leeg te halen.</summary>
    public const int MaximumPerUur = 10;

    /// <summary>Naam van het bestand met de uitleg; komt als laatste in de zip, dus staat het erin, dan is de zip compleet.</summary>
    public const string Leesmij = "Lees mij.txt";

    private const string LooptAl = "Er loopt al een download. Wacht tot die klaar is.";

    /// <summary>
    /// Tabellen die niet als gegevens in de zip komen, met de reden. Een nieuwe tabel gaat vanzelf mee; wie hem hier
    /// neerzet, moet uitleggen waarom.
    /// </summary>
    internal static readonly IReadOnlyDictionary<Type, string> Overgeslagen = new Dictionary<Type, string>
    {
        [typeof(DocumentInhoud)] = "staat als bestand in de zip",
        [typeof(Verkoopbestand)] = "staat als bestand in de zip",
        [typeof(StapelInhoud)] = "staat als bestand in de zip",
        [typeof(Dashboardindeling)] = "de schermindeling van een gebruiker",
        [typeof(Leerkeuze)] = "wat Sifer leerde van eerdere keuzes; die keuzes staan in de boekingen",
        [typeof(Zoekplek)] = "wat Sifer leerde over de opmaak van facturen",
    };

    /// <summary>Extensies die een document in de zip mag houden; al het andere wordt <c>.bin</c>, zodat er niets in staat dat vanzelf start.</summary>
    private static readonly HashSet<string> Extensies = new(StringComparer.OrdinalIgnoreCase)
    {
        ".pdf", ".xml", ".jpg", ".jpeg", ".png", ".heic", ".tif", ".tiff", ".txt", ".csv",
    };

    /// <summary>Wie er nu bezig is.</summary>
    private readonly ConcurrentDictionary<Guid, byte> bezig = new();

    /// <summary>Wat er te downloaden is; alleen voor wie dat mag.</summary>
    public async Task<Meeneemoverzicht> Overzicht(Uitvoerder wie, Guid administratie)
    {
        await using var db = await Open(wie, administratie);
        var gemaakt = await db.Verkoopdocumenten.CountAsync(v => !v.Ingelezen && v.Status == Verkoopstatus.Definitief);
        var documenten = await db.DocumentInhouden.CountAsync() + await db.Verkoopbestanden.CountAsync() + await db.StapelInhouden.CountAsync() + gemaakt;
        var bytes = (await db.Documenten.SumAsync(d => (long?)d.Grootte) ?? 0) + (await db.Stapels.SumAsync(s => (long?)s.Grootte) ?? 0)
            + (await db.Verkoopbestanden.SumAsync(b => (long?)b.Inhoud.Length) ?? 0) + (gemaakt * 60_000L);
        var laatst = await db.AuditRegels.AsNoTracking().Where(a => a.AdministratieId == administratie && a.Actie == AuditActies.AdministratieGedownload)
            .OrderByDescending(a => a.Id).Select(a => new { a.Tijdstip, a.Gebruiker }).FirstOrDefaultAsync();
        return new(documenten, await Boekjaren(db), bytes, laatst?.Tijdstip, laatst?.Gebruiker);
    }

    /// <summary>De naam van de zip, bijv. <c>Bakkerij Voorbeeld B.V. 2026-12-22.zip</c>.</summary>
    public static string Naam(string administratie, DateOnly datum) =>
        $"{Documentpad.Veilig($"{administratie} {datum.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture)}")}.zip";

    /// <summary>Waarom deze gebruiker nu geen (nieuwe) download kan beginnen, of leeg als het kan.</summary>
    public async Task<string?> Belet(Uitvoerder wie)
    {
        ArgumentNullException.ThrowIfNull(wie);
        if (wie.Id is { } id && bezig.ContainsKey(id))
        {
            return LooptAl;
        }

        // Op één pc met één gebruiker, bij zijn eigen bestand, is er niets te begrenzen.
        return !omgeving.Lokaal && await inzage.DownloadsInHetLaatsteUur(wie) >= MaximumPerUur
            ? $"Je hebt dit uur al {MaximumPerUur} administraties gedownload. Probeer het later nog eens."
            : null;
    }

    /// <summary>
    /// Begint een download: controleert het recht en de grenzen en legt hem vast. Mislukt met een melding als er al een
    /// loopt of het er te veel zijn. <see cref="Meeneembestand.Schrijf"/> maakt daarna de zip; altijd opruimen.
    /// </summary>
    public async Task<Uitkomst<Meeneembestand>> Begin(Uitvoerder wie, Guid administratie)
    {
        ArgumentNullException.ThrowIfNull(wie);
        string naam;
        await using (var db = await Open(wie, administratie))
        {
            naam = await db.Administraties.Where(a => a.Id == administratie).Select(a => a.Naam).SingleAsync();
        }

        if (await Belet(wie) is { } waarom)
        {
            return Uitkomst<Meeneembestand>.Mislukt(waarom);
        }

        if (!bezig.TryAdd(wie.Id!.Value, 0))
        {
            return Uitkomst<Meeneembestand>.Mislukt(LooptAl);
        }

        try
        {
            await inzage.Download(wie, administratie, naam);
            return Uitkomst<Meeneembestand>.Met(new Meeneembestand(Naam(naam, DateOnly.FromDateTime(tijd.GetLocalNow().DateTime)),
                (naar, voortgang, stoppen) => Schrijf(wie, administratie, naam, naar, voortgang, stoppen),
                () => bezig.TryRemove(wie.Id.Value, out _)));
        }
        catch
        {
            bezig.TryRemove(wie.Id.Value, out _);
            throw;
        }
    }

    /// <summary>
    /// Alles naar een bestand op deze pc (de Windows-app, die geen webserver heeft). Zolang het loopt heet het
    /// <c>.deel</c>; gaat het mis, dan blijft er niets staan.
    /// </summary>
    public async Task<Uitkomst> NaarBestand(Uitvoerder wie, Guid administratie, string pad, IProgress<Meeneemvoortgang>? voortgang = null, CancellationToken stoppen = default)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(pad);
        var begin = await Begin(wie, administratie);
        if (!begin.IsGelukt)
        {
            return Uitkomst.Mislukt([.. begin.Fouten]);
        }

        using var bestand = begin.Waarde!;
        var deel = pad + ".deel";
        try
        {
            await using (var stroom = new FileStream(deel, FileMode.Create, FileAccess.Write, FileShare.None, 128 * 1024, useAsync: true))
            {
                await bestand.Schrijf(stroom, voortgang, stoppen);
            }

            File.Move(deel, pad, overwrite: true);
            return Uitkomst.Gelukt;
        }
        catch (Exception fout) when (fout is IOException or UnauthorizedAccessException)
        {
            Ruim(deel);
            return Uitkomst.Mislukt($"Het bestand kon niet worden opgeslagen: {fout.Message}");
        }
        catch
        {
            Ruim(deel);
            throw;
        }

        static void Ruim(string deel)
        {
            try
            {
                File.Delete(deel);
            }
            catch (Exception fout) when (fout is IOException or UnauthorizedAccessException)
            {
                // Bijv. een losgetrokken usb-stick: dan is er ook niets op te ruimen.
            }
        }
    }

    /// <summary>De geopende administratie, als de gebruiker alles mag meenemen.</summary>
    private async Task<AdministratieDbContext> Open(Uitvoerder wie, Guid administratie)
    {
        var db = await toegang.Open(wie, administratie, Recht.Lezen);
        if (await toegang.Rol(wie, administratie) is { } rol && Toegang.MagMeenemen(rol))
        {
            return db;
        }

        await db.DisposeAsync();
        throw new GeenToegangException("Je hebt in deze administratie niet het recht om dit te doen.");
    }

    private static async Task<IReadOnlyList<int>> Boekjaren(AdministratieDbContext db) =>
        [.. (await db.Geldend.Select(b => b.Datum.Year).Distinct().ToListAsync()).Order()];

    private async Task Schrijf(Uitvoerder wie, Guid administratie, string naam, Stream naar, IProgress<Meeneemvoortgang>? voortgang, CancellationToken stoppen)
    {
        var bon = new Meeneembon(naam, tijd.GetLocalNow());
        try
        {
            // Asynchroon van begin tot eind (ook het sluiten van de zip): een webserver laat niet anders toe.
            await using var uitvoer = new Zipuitvoer(naar);
            var zip = await ZipArchive.CreateAsync(uitvoer, ZipArchiveMode.Create, leaveOpen: true, Encoding.UTF8, stoppen);
            await using (zip.ConfigureAwait(false))
            {
                await Vul(new Zipschrijver(zip, tijd), bon, wie, administratie, voortgang, stoppen);
            }

            await uitvoer.FlushAsync(stoppen);
        }
        catch (Exception fout)
        {
            await audit.Log(wie, AuditActies.DownloadAfgebroken, naam, fout is OperationCanceledException ? "Door de gebruiker of de verbinding gestopt." : fout.GetType().Name, administratie);
            throw;
        }

        await audit.Log(wie, AuditActies.AdministratieGedownload, naam, $"{bon.Documenten} documenten{(bon.Meldingen.Count > 0 ? $", {bon.Meldingen.Count} meldingen" : null)}", administratie);
    }

    private async Task Vul(Zipschrijver zip, Meeneembon bon, Uitvoerder wie, Guid administratie, IProgress<Meeneemvoortgang>? voortgang, CancellationToken stoppen)
    {
        IReadOnlyList<int> jaren;
        await using (var db = await Open(wie, administratie))
        {
            jaren = await Boekjaren(db);
        }

        bon.Boekjaren = jaren;
        foreach (var jaar in jaren)
        {
            stoppen.ThrowIfCancellationRequested();
            var auditfile = await auditfiles.Bouw(wie, administratie, jaar);
            await zip.Voegtoe($"Auditfiles/{auditfile.Bestandsnaam}", auditfile.Inhoud, stoppen);
        }

        var facturen = await Factuurlijst(wie, administratie);
        await Documenten(zip, bon, wie, administratie, facturen, voortgang, stoppen);
        await Overzichten(zip, bon, wie, administratie, jaren, facturen, stoppen);
        await AlleGegevens(zip, wie, administratie, stoppen);
        await zip.Voegtoe(Leesmij, Encoding.UTF8.GetPreamble().Concat(Encoding.UTF8.GetBytes(bon.Tekst())).ToArray(), stoppen);
    }

    /// <summary>
    /// Alle facturen en documenten: wat is het, van wie, hoeveel, waar geboekt, en waar het bestand vandaan komt. Ook een
    /// openstaande post zonder bestand (bijv. uit een auditfile overgenomen) staat erin.
    /// </summary>
    private async Task<List<Meeneemfactuur>> Factuurlijst(Uitvoerder wie, Guid administratie)
    {
        await using var db = await Open(wie, administratie);
        var namen = await db.Relaties.AsNoTracking().ToDictionaryAsync(r => r.Code, r => r.Naam, StringComparer.Ordinal);
        var posten = await db.OpenstaandePosten.AsNoTracking().ToListAsync();
        var postBijDocument = posten.Where(p => p.DocumentId is not null).GroupBy(p => p.DocumentId!.Value).ToDictionary(g => g.Key, g => g.First());
        var postBijBoeking = posten.GroupBy(p => p.BoekingId).ToDictionary(g => g.Key, g => g.First());
        // Met IN en niet met EXISTS: zo loopt de database elke lijst één keer door, niet per boeking.
        var vanDocument = db.Documenten.Where(d => d.BoekingId != null).Select(d => d.BoekingId!.Value);
        var vanVerkoop = db.Verkoopdocumenten.Where(v => v.BoekingId != null).Select(v => v.BoekingId!.Value);
        var boekingen = await db.Boekingen.AsNoTracking()
            .Where(b => vanDocument.Contains(b.Id) || vanVerkoop.Contains(b.Id) || db.OpenstaandePosten.Select(p => p.BoekingId).Contains(b.Id))
            .Select(b => new { b.Id, b.Datum, b.Dagboek, b.Boekstuk, b.Omschrijving }).ToDictionaryAsync(b => b.Id);
        var relatieBijBoeking = (await db.Boekingsregels.AsNoTracking()
            .Where(r => r.Relatie != null && vanDocument.Contains(r.BoekingId))
            .Select(r => new { r.BoekingId, r.Relatie, r.Factuurnummer }).ToListAsync()).GroupBy(r => r.BoekingId).ToDictionary(g => g.Key, g => g.First());
        var metInhoud = (await db.DocumentInhouden.Select(i => i.DocumentId).ToListAsync()).ToHashSet();

        var lijst = new List<Meeneemfactuur>();
        var gehad = new HashSet<Guid>();
        OpenstaandePost? Gebruik(OpenstaandePost? post)
        {
            if (post is not null)
            {
                gehad.Add(post.Id);
            }

            return post;
        }

        foreach (var d in await db.Documenten.AsNoTracking().ToListAsync())
        {
            var post = Gebruik(postBijDocument.GetValueOrDefault(d.Id) ?? (d.BoekingId is { } bij ? postBijBoeking.GetValueOrDefault(bij) : null));
            var boeking = d.BoekingId is { } id ? boekingen.GetValueOrDefault(id) : null;
            var regel = d.BoekingId is { } geboekt ? relatieBijBoeking.GetValueOrDefault(geboekt) : null;
            var code = post?.Relatie ?? regel?.Relatie;
            lijst.Add(new Meeneemfactuur
            {
                Soort = "Inkoop",
                Status = d.Status switch
                {
                    Documentstatus.Geboekt => "geboekt",
                    Documentstatus.Quarantaine => "geweigerd door de virusscan, niet bewaard",
                    Documentstatus.Gearchiveerd => d.Soort == Documentsoort.Prive ? "privé" : "geen boeking nodig",
                    _ => "nog te verwerken",
                },
                Datum = post?.Datum ?? boeking?.Datum,
                Vervaldatum = post?.Vervaldatum,
                Relatie = code,
                Naam = code is null ? null : namen.GetValueOrDefault(code) ?? code,
                Factuurnummer = post?.Factuurnummer ?? regel?.Factuurnummer,
                // Een crediteur staat negatief in het grootboek; op de lijst is een factuur gewoon positief.
                Bedrag = -post?.Bedrag,
                Openstaand = -post?.Openstaand,
                Boekstuk = boeking is null ? null : $"{boeking.Dagboek} {boeking.Boekstuk}",
                Omschrijving = boeking?.Omschrijving,
                Origineel = d.Bestandsnaam,
                Bron = metInhoud.Contains(d.Id) ? Meeneembron.Document : Meeneembron.Geen,
                Id = d.Id,
                Map = d.Status switch { Documentstatus.Geboekt => null, Documentstatus.Gearchiveerd => "Privé en overig", _ => "Nog te verwerken" },
            });
        }

        var bestanden = await db.Verkoopbestanden.AsNoTracking().Select(b => new { b.VerkoopdocumentId, b.Bestandsnaam }).ToDictionaryAsync(b => b.VerkoopdocumentId, b => b.Bestandsnaam);
        foreach (var v in await db.Verkoopdocumenten.AsNoTracking().Include(v => v.Regels).ToListAsync())
        {
            var post = Gebruik(v.BoekingId is { } id ? postBijBoeking.GetValueOrDefault(id) : null);
            var boeking = v.BoekingId is { } geboekt ? boekingen.GetValueOrDefault(geboekt) : null;
            var definitief = v.Status == Verkoopstatus.Definitief;
            lijst.Add(new Meeneemfactuur
            {
                Soort = "Verkoop",
                Status = definitief ? "geboekt" : v.Ingelezen ? "nog te verwerken" : "concept",
                Datum = v.Datum,
                Vervaldatum = v.Vervaldatum,
                Relatie = v.Relatie,
                Naam = VerkoopDienst.Domein(v).Klant.Naam is { Length: > 0 } klant ? klant : namen.GetValueOrDefault(v.Relatie),
                Factuurnummer = v.Nummer ?? v.ExternNummer,
                Bedrag = post?.Bedrag,
                Openstaand = post?.Openstaand,
                Boekstuk = boeking is null ? null : $"{boeking.Dagboek} {boeking.Boekstuk}",
                Omschrijving = v.Omschrijving,
                Origineel = bestanden.GetValueOrDefault(v.Id),
                Bron = bestanden.ContainsKey(v.Id) ? Meeneembron.Verkoopbestand : definitief && !v.Ingelezen ? Meeneembron.Gemaakt : Meeneembron.Geen,
                Id = v.Id,
                Map = definitief ? null : "Nog te verwerken",
            });
        }

        foreach (var p in posten.Where(p => !gehad.Contains(p.Id)))
        {
            var boeking = boekingen.GetValueOrDefault(p.BoekingId);
            var teken = p.Soort == Factuursoort.Inkoop ? -1 : 1;
            lijst.Add(new Meeneemfactuur
            {
                Soort = p.Soort == Factuursoort.Inkoop ? "Inkoop" : "Verkoop",
                Status = "geboekt",
                Datum = p.Datum,
                Vervaldatum = p.Vervaldatum,
                Relatie = p.Relatie,
                Naam = namen.GetValueOrDefault(p.Relatie) ?? p.Relatie,
                Factuurnummer = p.Factuurnummer,
                Bedrag = teken * p.Bedrag,
                Openstaand = teken * p.Openstaand,
                Boekstuk = boeking is null ? null : $"{boeking.Dagboek} {boeking.Boekstuk}",
                Omschrijving = boeking?.Omschrijving,
            });
        }

        return [.. lijst.OrderBy(f => f.Soort, StringComparer.Ordinal).ThenBy(f => f.Datum ?? DateOnly.MaxValue).ThenBy(f => f.Factuurnummer, StringComparer.Ordinal).ThenBy(f => f.Id)];
    }

    /// <summary>De bestanden zelf: ingelezen originelen, en van in Sifer gemaakte verkoopfacturen de PDF en de e-factuur.</summary>
    private async Task Documenten(Zipschrijver zip, Meeneembon bon, Uitvoerder wie, Guid administratie, List<Meeneemfactuur> facturen, IProgress<Meeneemvoortgang>? voortgang, CancellationToken stoppen)
    {
        List<(Guid Id, string Naam)> stapels;
        await using (var db = await Open(wie, administratie))
        {
            stapels = [.. (await db.Stapels.AsNoTracking().Where(s => db.StapelInhouden.Any(i => i.StapelId == s.Id)).OrderBy(s => s.IngelezenOp).Select(s => new { s.Id, s.Bestandsnaam }).ToListAsync(stoppen))
                .Select(s => (s.Id, s.Bestandsnaam))];
        }

        var totaal = facturen.Count(f => f.Bron != Meeneembron.Geen) + stapels.Count;
        void Klaar()
        {
            bon.Documenten++;
            voortgang?.Report(new(bon.Documenten, totaal));
        }

        voortgang?.Report(new(0, totaal));
        foreach (var f in facturen.Where(f => f.Bron is Meeneembron.Document or Meeneembron.Verkoopbestand))
        {
            byte[]? inhoud;
            await using (var db = await Open(wie, administratie))
            {
                inhoud = f.Bron == Meeneembron.Document
                    ? await db.DocumentInhouden.AsNoTracking().Where(i => i.DocumentId == f.Id).Select(i => i.Inhoud).FirstOrDefaultAsync(stoppen)
                    : await db.Verkoopbestanden.AsNoTracking().Where(b => b.VerkoopdocumentId == f.Id).Select(b => b.Inhoud).FirstOrDefaultAsync(stoppen);
            }

            if (inhoud is null)
            {
                // Tussen het maken van de lijst en nu verwijderd.
                bon.Meldingen.Add($"{f.Origineel}: tijdens het downloaden verwijderd.");
                continue;
            }

            f.Bestand = await zip.Voegtoe($"{f.Hoofdmap}/{f.Bestandsnaam(Extensie(inhoud, f.Origineel))}", inhoud, stoppen);
            f.Sha256 = Convert.ToHexStringLower(System.Security.Cryptography.SHA256.HashData(inhoud));
            Klaar();
        }

        foreach (var (id, naam) in stapels)
        {
            await using var db = await Open(wie, administratie);
            if (await db.StapelInhouden.AsNoTracking().Where(i => i.StapelId == id).Select(i => i.Inhoud).FirstOrDefaultAsync(stoppen) is { } inhoud)
            {
                await zip.Voegtoe($"Stapels/{Path.GetFileNameWithoutExtension(Documentpad.Veilig(naam))}{Extensie(inhoud, naam)}", inhoud, stoppen);
                Klaar();
            }
        }

        await Gemaakt(zip, bon, wie, administratie, [.. facturen.Where(f => f.Bron == Meeneembron.Gemaakt)], Klaar, stoppen);
    }

    /// <summary>
    /// De verkoopfacturen die in Sifer gemaakt zijn. Hun PDF wordt nu gemaakt, een paar tegelijk (elke PDF kost een halve
    /// seconde); zonder browser op deze machine komt de factuur als webpagina in de zip.
    /// </summary>
    private async Task Gemaakt(Zipschrijver zip, Meeneembon bon, Uitvoerder wie, Guid administratie, IReadOnlyList<Meeneemfactuur> facturen, Action klaar, CancellationToken stoppen)
    {
        var metPdf = pdf.Browser is { } browser && File.Exists(browser);
        if (!metPdf && facturen.Count > 0)
        {
            bon.Meldingen.Add("De zelfgemaakte verkoopfacturen staan er als webpagina (.html) in: op deze computer kan Sifer geen PDF maken.");
        }

        using var eigen = CancellationTokenSource.CreateLinkedTokenSource(stoppen);
        var lopend = new Queue<(Meeneemfactuur Factuur, Task<(byte[] Inhoud, string Extensie, byte[]? Ubl, string? Melding)> Maken)>();
        var tegelijk = Math.Max(1, PdfDienst.Plaatsen / 2);
        try
        {
            foreach (var f in facturen)
            {
                lopend.Enqueue((f, Maak(wie, administratie, f, metPdf, eigen.Token)));
                if (lopend.Count >= tegelijk)
                {
                    await Zet();
                }
            }

            while (lopend.Count > 0)
            {
                await Zet();
            }
        }
        finally
        {
            // Gaat het mis, dan geen browsers laten doorlopen.
            await eigen.CancelAsync();
            await ((Task)Task.WhenAll(lopend.Select(l => l.Maken))).ConfigureAwait(ConfigureAwaitOptions.SuppressThrowing);
        }

        async Task Zet()
        {
            var (factuur, maken) = lopend.Peek();
            var (inhoud, extensie, ubl, melding) = await maken;
            lopend.Dequeue();
            factuur.Bestand = await zip.Voegtoe($"{factuur.Hoofdmap}/{factuur.Bestandsnaam(extensie)}", inhoud, stoppen);
            factuur.Sha256 = Convert.ToHexStringLower(System.Security.Cryptography.SHA256.HashData(inhoud));
            if (ubl is not null)
            {
                await zip.Voegtoe($"{factuur.Hoofdmap}/E-facturen/{factuur.Bestandsnaam(".xml")}", ubl, stoppen);
            }

            if (melding is not null)
            {
                bon.Meldingen.Add($"Verkoopfactuur {factuur.Factuurnummer}: {melding}");
            }

            klaar();
        }
    }

    private async Task<(byte[] Inhoud, string Extensie, byte[]? Ubl, string? Melding)> Maak(Uitvoerder wie, Guid administratie, Meeneemfactuur factuur, bool metPdf, CancellationToken stoppen)
    {
        byte[]? ubl = null;
        string? melding = null;
        try
        {
            ubl = (await opmaak.MaakUbl(wie, administratie, factuur.Id)).Waarde?.Inhoud;
        }
        catch (Exception fout) when (fout is InvalidOperationException or ArgumentException)
        {
            // Bijv. een btw-code die niet meer bestaat: de factuur zelf gaat gewoon mee.
            melding = $"geen e-factuur gemaakt ({fout.Message})";
        }

        if (metPdf)
        {
            var uitkomst = await opmaak.MaakPdf(wie, administratie, factuur.Id, stoppen);
            if (uitkomst.IsGelukt)
            {
                return (uitkomst.Waarde!.Inhoud, ".pdf", ubl, melding);
            }

            melding = $"als webpagina in plaats van PDF ({string.Join(" ", uitkomst.Fouten)})";
        }

        return (Encoding.UTF8.GetBytes(await opmaak.Html(wie, administratie, factuur.Id) ?? string.Empty), ".html", ubl, melding);
    }

    /// <summary>De overzichten die een mens wil openen, als Excel.</summary>
    private async Task Overzichten(Zipschrijver zip, Meeneembon bon, Uitvoerder wie, Guid administratie, IReadOnlyList<int> jaren, List<Meeneemfactuur> facturen, CancellationToken stoppen)
    {
        var naam = bon.Administratie;
        await zip.Voegtoe("Overzichten/Facturen en documenten.xlsx", Lijstexport.Excel("Facturen en documenten", naam,
            ["Soort", "Status", "Datum", "Vervaldatum", "Relatie", "Naam", "Factuurnummer", "Omschrijving", "Bedrag", "Openstaand", "Boekstuk", "Bestand", "SHA-256"],
            facturen.Select(f => new object?[] { f.Soort, f.Status, f.Datum, f.Vervaldatum, f.Relatie, f.Naam, f.Factuurnummer, f.Omschrijving, f.Bedrag, f.Openstaand, f.Boekstuk, f.Bestand, f.Sha256 })), stoppen);

        foreach (var jaar in jaren)
        {
            stoppen.ThrowIfCancellationRequested();
            var (van, tot) = (new DateOnly(jaar, 1, 1), new DateOnly(jaar, 12, 31));
            await zip.Voegtoe($"Overzichten/{jaar}/Kolommenbalans {jaar}.xlsx", OverzichtExport.KolommenbalansExcel(await grootboek.Kolommenbalans(wie, administratie, van, tot), naam), stoppen);
            await zip.Voegtoe($"Overzichten/{jaar}/Grootboekkaarten {jaar}.xlsx", OverzichtExport.KaartenExcel(await grootboek.Kaarten(wie, administratie, van, tot), naam, van, tot), stoppen);
            if (await activa.Activastaat(wie, administratie, jaar) is { Count: > 0 } staat)
            {
                await zip.Voegtoe($"Overzichten/{jaar}/Activastaat {jaar}.xlsx", OverzichtExport.ActivastaatExcel(staat, jaar, naam), stoppen);
            }
        }

        var vandaag = DateOnly.FromDateTime(bon.Gemaakt.DateTime);
        await zip.Voegtoe("Overzichten/Openstaande debiteuren.xlsx", OverzichtExport.OpenpostenExcel(await openposten.Debiteuren(wie, administratie, vandaag)), stoppen);
        await zip.Voegtoe("Overzichten/Openstaande crediteuren.xlsx", OverzichtExport.OpenpostenExcel(await openposten.Crediteuren(wie, administratie, vandaag)), stoppen);

        await using var db = await Open(wie, administratie);
        var relaties = await db.Relaties.AsNoTracking().OrderBy(r => r.Code).ToListAsync(stoppen);
        await zip.Voegtoe("Overzichten/Relaties.xlsx", Lijstexport.Excel("Relaties", naam,
            ["Code", "Naam", "Klant", "Straat", "Postcode", "Plaats", "Land", "E-mail", "Contactpersoon", "KvK-nummer", "Btw-nummer", "IBAN", "Betalingstermijn", "Tegenrekening"],
            relaties.Select(r => new object?[] { r.Code, r.Naam, r.Klant ? "ja" : null, r.Straat, r.Postcode, r.Plaats, r.Land, r.Email, r.Contactpersoon, r.KvkNummer, r.BtwNummer, string.Join(", ", r.Ibans), r.Betalingstermijn, r.Tegenrekening })), stoppen);

        var mutaties = await (from t in db.Banktransacties.AsNoTracking()
                              join b in db.Boekingen on t.BoekingId equals b.Id into geboekt
                              from b in geboekt.DefaultIfEmpty()
                              where t.Status != Banktransactiestatus.Verwijderd
                              orderby t.Datum, t.Dagboek, t.Volgorde
                              select new { t.Datum, t.Dagboek, t.Iban, t.TegenNaam, t.TegenIban, t.Omschrijving, t.Betalingskenmerk, t.Bedrag, t.Status, Boekstuk = b == null ? null : b.Dagboek + " " + b.Boekstuk })
            .ToListAsync(stoppen);
        if (mutaties.Count > 0)
        {
            await zip.Voegtoe("Overzichten/Bankmutaties.xlsx", Lijstexport.Excel("Bankmutaties", naam,
                ["Datum", "Dagboek", "Rekening", "Tegenpartij", "Tegenrekening", "Omschrijving", "Betalingskenmerk", "Bedrag", "Status", "Boekstuk"],
                mutaties.Select(m => new object?[] { m.Datum, m.Dagboek, m.Iban, m.TegenNaam, m.TegenIban, m.Omschrijving, m.Betalingskenmerk, m.Bedrag, m.Status == Banktransactiestatus.Geboekt ? "geboekt" : "nog te verwerken", m.Boekstuk })), stoppen);
        }

        var aangiften = await db.IngediendeAangiften.AsNoTracking().OrderBy(a => a.Van).ToListAsync(stoppen);
        if (aangiften.Count > 0)
        {
            await zip.Voegtoe("Overzichten/Btw-aangiften.xlsx", Lijstexport.Excel("Vastgelegde btw-aangiften", naam,
                ["Van", "Tot", "Rubriek", "Grondslag", "Btw", "Vastgelegd op", "Door"],
                aangiften.SelectMany(a => BtwaangifteDienst.NaarDomein(a).Rubrieken
                    .Select(r => new object?[] { a.Van, a.Tot, r.Rubriek, r.Grondslag, r.Btw, a.VastgelegdOp, a.VastgelegdDoor })
                    .Append([a.Van, a.Tot, "5b", null, a.Voorbelasting, a.VastgelegdOp, a.VastgelegdDoor]))), stoppen);
        }
    }

    /// <summary>
    /// Alle gegevens zoals Sifer ze bewaart: per tabel een JSON-bestand, rechtstreeks uit het model van de database. Een
    /// tabel die er later bijkomt, gaat dus vanzelf mee (tenzij <see cref="Overgeslagen"/>). Regel voor regel, zodat ook
    /// honderdduizenden boekingsregels niet in het geheugen hoeven.
    /// </summary>
    private async Task AlleGegevens(Zipschrijver zip, Uitvoerder wie, Guid administratie, CancellationToken stoppen)
    {
        await using var db = await Open(wie, administratie);
        foreach (var soort in db.Model.GetEntityTypes().Where(t => typeof(IVanAdministratie).IsAssignableFrom(t.ClrType) && !Overgeslagen.ContainsKey(t.ClrType)).OrderBy(t => t.ClrType.Name, StringComparer.Ordinal))
        {
            await (Task)typeof(MeeneemDienst).GetMethod(nameof(Tabel), BindingFlags.NonPublic | BindingFlags.Static)!.MakeGenericMethod(soort.ClrType)
                .Invoke(null, [zip, db, soort, stoppen])!;
        }

        // De administratie zelf hoort niet bij de tabellen per administratie; zonder de map op de computer van het kantoor.
        var eigen = db.Model.FindEntityType(typeof(Data.Administratie))!;
        await zip.Tabel(eigen, db.Administraties.AsNoTracking().Where(a => a.Id == administratie), [nameof(Data.Administratie.Documentmap)], stoppen);
        foreach (var l in await db.Factuurlayouts.AsNoTracking().Where(l => l.Logo != null).Select(l => new { l.Naam, l.Logo }).ToListAsync(stoppen))
        {
            await zip.Voegtoe($"Gegevens/Logo {Documentpad.Veilig(l.Naam)}{(Logo.Soort(l.Logo!) == "image/png" ? ".png" : ".jpg")}", l.Logo!, stoppen);
        }
    }

    private static Task Tabel<T>(Zipschrijver zip, AdministratieDbContext db, IEntityType soort, CancellationToken stoppen)
        where T : class, IVanAdministratie => zip.Tabel(soort, db.Set<T>().AsNoTracking(), [], stoppen);

    private static string Extensie(byte[] inhoud, string? naam) =>
        Bestandssoort.Extensie(inhoud) ?? (Path.GetExtension(naam ?? "") is { Length: > 0 } e && Extensies.Contains(e) ? e.ToLowerInvariant() : ".bin");
}
