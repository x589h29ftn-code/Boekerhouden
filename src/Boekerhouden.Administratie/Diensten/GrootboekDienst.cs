using System.Text.RegularExpressions;
using Boekerhouden.Administratie.Data;
using Boekerhouden.Boekhouding.Facturen;
using Boekerhouden.Boekhouding.Grootboek;
using Microsoft.EntityFrameworkCore;

namespace Boekerhouden.Administratie.Diensten;

/// <param name="BtwCode">De btw-code die bij de rekening hoort; leeg = variabel.</param>
public sealed record RekeningInvoer(string Nummer, string Naam, Rekeningsoort Soort, string? RgsCode, string? BtwCode = null);

/// <summary>Een geboekte journaalpost met zijn plek in de keten.</summary>
public sealed record GeboektePost(long Volgnummer, Journaalpost Post, DateTimeOffset GeboektOp, string GeboektDoor);

/// <summary>Een eerdere versie van een aangepaste boeking.</summary>
public sealed record Boekingsversie(int Versie, GeboektePost Boeking);

/// <summary>Voor een jaarkeuze: de jaren (nieuwste eerst) en het jaar waarop de pagina opent.</summary>
public sealed record Boekjaarkeuze(IReadOnlyList<int> Jaren, int Werkjaar);

/// <summary>Een regel om te herboeken: de boeking (dagboek en boekstuk, de geldende versie) en de plek van de regel daarin.</summary>
public sealed record Herboekregel(string Dagboek, string Boekstuk, int Regel);

/// <summary>Eén boeking om in te zien (de geldende versie), met het document (de factuur) waar hij bij hoort, als dat er is.</summary>
/// <param name="Versie">De versie: 1 = nooit aangepast.</param>
/// <param name="Eerder">De eerdere versies, de nieuwste eerst.</param>
/// <param name="Herstelt">Is dit een tegenboeking (terugdraaien): de boeking die hij ongedaan maakt.</param>
/// <param name="Vast">Waarom de boeking hier niet aan te passen is (bijv. via de factuur); leeg = wel.</param>
/// <param name="Mutatie">De bankmutatie die met deze boeking is geboekt: die is hier alsnog af te letteren (<see cref="BankDienst.AlsnogAfletteren"/>).</param>
public sealed record Boekingsdetail(
    GeboektePost Boeking,
    Guid? Document,
    string? Documentnaam,
    int Versie = 1,
    IReadOnlyList<Boekingsversie>? Eerder = null,
    string? Herstelt = null,
    string? Vast = null,
    Guid? Mutatie = null);

/// <summary>
/// Rekeningschema, boeken en de overzichten (grootboekkaart, proefbalans, balans en W&amp;V) van één administratie.
/// Alles gaat via <see cref="Toegang"/>; boeken voegt toe aan de hash-keten en wijzigt of verwijdert nooit.
/// </summary>
public sealed partial class GrootboekDienst(Toegang toegang, AuditDienst audit, TimeProvider tijd)
{
    public async Task<Rekeningschema> Schema(Uitvoerder wie, Guid administratie)
    {
        await using var db = await toegang.Open(wie, administratie, Recht.Lezen);
        return await LaadSchema(db);
    }

    public async Task<IReadOnlyList<Dagboek>> Dagboeken(Uitvoerder wie, Guid administratie)
    {
        await using var db = await toegang.Open(wie, administratie, Recht.Lezen);
        return await LaadDagboeken(db);
    }

    public async Task<Uitkomst> VoegRekeningToe(Uitvoerder wie, Guid administratie, RekeningInvoer invoer)
    {
        ArgumentNullException.ThrowIfNull(invoer);
        await using var db = await toegang.Open(wie, administratie, Recht.Boekhouden);
        var rgs = string.IsNullOrWhiteSpace(invoer.RgsCode) ? null : invoer.RgsCode.Trim();
        if (rgs is not null && !RgsVorm().IsMatch(rgs))
        {
            return Uitkomst.Mislukt("Een RGS-code begint met B of W, gevolgd door letters, bijv. WBedKanTef.");
        }

        var btw = string.IsNullOrWhiteSpace(invoer.BtwCode) ? null : invoer.BtwCode.Trim();
        if (btw is not null && Boekhouding.Btw.BtwCodes.Zoek((await BtwDienst.Lees(db)).Codes, btw) is null)
        {
            return Uitkomst.Mislukt($"Btw-code {btw} bestaat niet.");
        }

        var rekening = new Rekening(invoer.Nummer.Trim(), invoer.Naam.Trim(), invoer.Soort, rgs, BtwCode: btw);
        if (rekening.Nummer.Length == 0 || rekening.Naam.Length == 0)
        {
            return Uitkomst.Mislukt("Vul nummer en naam in.");
        }

        try
        {
            (await LaadSchema(db)).Voegtoe(rekening);
        }
        catch (ArgumentException fout)
        {
            return Uitkomst.Mislukt(fout.Message.Split(" (Parameter", 2)[0]);
        }

        db.Rekeningen.Add(new Grootboekrekening
        {
            Id = Guid.NewGuid(),
            AdministratieId = administratie,
            Nummer = rekening.Nummer,
            Naam = rekening.Naam,
            Soort = rekening.Soort,
            RgsCode = rekening.RgsCode,
            BtwCode = rekening.BtwCode,
        });
        var details = string.Join("; ", new[] { rekening.RgsCode, rekening.BtwCode is { } b ? $"btw {b}" : null }.Where(x => x is not null));
        audit.Voeg(db, wie, AuditActies.RekeningToegevoegd, $"{rekening.Nummer} {rekening.Naam}", details.Length > 0 ? details : null, administratie);
        await db.SaveChangesAsync();
        return Uitkomst.Gelukt;
    }

    /// <summary>
    /// Naam, RGS-code (de koppeling voor de uitgebreide presentatie en de saldibalans) en btw-code van een rekening
    /// wijzigen. Nummer en soort blijven: een balansrekening houdt een B-code, een resultaatrekening een W-code.
    /// </summary>
    public async Task<Uitkomst> WijzigRekening(Uitvoerder wie, Guid administratie, string nummer, string naam, string? rgsCode, string? btwCode)
    {
        ArgumentNullException.ThrowIfNull(naam);
        await using var db = await toegang.Open(wie, administratie, Recht.Boekhouden);
        if (await db.Rekeningen.FirstOrDefaultAsync(r => r.Nummer == nummer) is not { } rekening)
        {
            return Uitkomst.Mislukt($"Rekening {nummer} bestaat niet.");
        }

        var rgs = Leeg(rgsCode);
        var btw = Leeg(btwCode);
        var fouten = new List<string>();
        if (naam.Trim().Length == 0)
        {
            fouten.Add("Vul de naam in.");
        }

        if (rgs is not null && !RgsVorm().IsMatch(rgs))
        {
            fouten.Add("Een RGS-code begint met B of W, gevolgd door letters, bijv. WBedKanTef.");
        }
        else if (rgs is not null && (rgs[0] == 'B') != (rekening.Soort == Rekeningsoort.Balans))
        {
            fouten.Add($"Rekening {nummer} is een {(rekening.Soort == Rekeningsoort.Balans ? "balans" : "resultaat")}rekening, maar RGS-code {rgs} niet.");
        }

        if (btw is not null && Boekhouding.Btw.BtwCodes.Zoek((await BtwDienst.Lees(db)).Codes, btw) is null)
        {
            fouten.Add($"Btw-code {btw} bestaat niet.");
        }

        if (fouten.Count > 0)
        {
            return Uitkomst.Mislukt([.. fouten]);
        }

        var oud = $"{rekening.Naam}; {rekening.RgsCode ?? "-"}; btw {rekening.BtwCode ?? "variabel"}";
        (rekening.Naam, rekening.RgsCode, rekening.BtwCode) = (naam.Trim(), rgs, btw);
        audit.Voeg(db, wie, AuditActies.RekeningGewijzigd, nummer, $"{oud} → {rekening.Naam}; {rgs ?? "-"}; btw {btw ?? "variabel"}", administratie);
        await db.SaveChangesAsync();
        return Uitkomst.Gelukt;
    }

    /// <summary>
    /// De margegroep van een resultaatrekening (bijv. "Product X"): omzet- en inkooprekeningen met dezelfde groep vormen
    /// samen de brutomarge op het dashboard. Leeg haalt de rekening uit de groep. Alleen met het recht Boekhouden.
    /// </summary>
    public async Task<Uitkomst> ZetMargegroep(Uitvoerder wie, Guid administratie, string nummer, string? groep)
    {
        await using var db = await toegang.Open(wie, administratie, Recht.Boekhouden);
        if (await db.Rekeningen.FirstOrDefaultAsync(r => r.Nummer == nummer) is not { } rekening)
        {
            return Uitkomst.Mislukt($"Rekening {nummer} bestaat niet.");
        }

        var nieuw = Leeg(groep);
        if (nieuw is not null && rekening.Soort == Rekeningsoort.Balans)
        {
            return Uitkomst.Mislukt($"Rekening {nummer} is een balansrekening; alleen omzet- en inkooprekeningen horen bij een margegroep.");
        }

        if (nieuw is { Length: > 100 })
        {
            return Uitkomst.Mislukt("De naam van de margegroep is te lang (hoogstens 100 tekens).");
        }

        if (nieuw == rekening.Margegroep)
        {
            return Uitkomst.Gelukt;
        }

        var oud = rekening.Margegroep;
        rekening.Margegroep = nieuw;
        audit.Voeg(db, wie, AuditActies.RekeningGewijzigd, nummer, $"margegroep {oud ?? "-"} → {nieuw ?? "-"}", administratie);
        await db.SaveChangesAsync();
        return Uitkomst.Gelukt;
    }

    /// <summary>
    /// Een extra memoriaal, bijv. <c>MLON</c> "Memoriaal lonen" of <c>MACC</c> "Memoriaal accountant": om de boekingen
    /// van het kantoor te ordenen. Een code van 2 tot 10 letters of cijfers; alleen met het recht Boekhouden.
    /// </summary>
    public async Task<Uitkomst> VoegMemoriaalToe(Uitvoerder wie, Guid administratie, string code, string naam)
    {
        ArgumentNullException.ThrowIfNull(code);
        ArgumentNullException.ThrowIfNull(naam);
        await using var db = await toegang.Open(wie, administratie, Recht.Boekhouden);
        var dagboek = new Dagboek(code.Trim().ToUpperInvariant(), naam.Trim(), Dagboeksoort.Memoriaal);
        if (!DagboekcodeVorm().IsMatch(dagboek.Code))
        {
            return Uitkomst.Mislukt("Een dagboekcode bestaat uit 2 tot 10 letters of cijfers, bijv. MLON.");
        }

        if (dagboek.Naam.Length == 0)
        {
            return Uitkomst.Mislukt("Geef het dagboek een naam, bijv. Memoriaal lonen.");
        }

        if (await db.Dagboeken.AnyAsync(d => d.Code == dagboek.Code))
        {
            return Uitkomst.Mislukt($"Dagboek {dagboek.Code} bestaat al.");
        }

        db.Dagboeken.Add(new Dagboekdefinitie { Id = Guid.NewGuid(), AdministratieId = administratie, Code = dagboek.Code, Naam = dagboek.Naam, Soort = dagboek.Soort });
        audit.Voeg(db, wie, AuditActies.DagboekToegevoegd, $"{dagboek.Code} {dagboek.Naam}", "memoriaal", administratie);
        await db.SaveChangesAsync();
        return Uitkomst.Gelukt;
    }

    /// <summary>De IBAN's van de bankdagboeken, met de naam van het dagboek (voor Instellingen: die hoeven er niet nog eens in).</summary>
    public async Task<IReadOnlyList<(string Iban, string Dagboek)>> BankIbans(Uitvoerder wie, Guid administratie)
    {
        await using var db = await toegang.Open(wie, administratie, Recht.Lezen);
        var lijst = await db.Dagboeken.AsNoTracking().Where(d => d.Iban != null).OrderBy(d => d.Code).Select(d => new { d.Iban, d.Naam }).ToListAsync();
        return [.. lijst.Select(d => (Boekhouding.Relaties.Iban.Normaliseer(d.Iban!), d.Naam))];
    }

    /// <summary>
    /// Een bank-, kas- of memoriaaldagboek verwijderen dat (nog) leeg is: geen boekingen, geen afschriften en geen
    /// bankmutaties. Inkoop en verkoop blijven, en het laatste bank- en memoriaaldagboek ook (daar boekt Sifer zelf in).
    /// De grootboekrekening van een bankdagboek blijft in het rekeningschema staan. Alleen met het recht Boekhouden.
    /// </summary>
    public async Task<Uitkomst> VerwijderDagboek(Uitvoerder wie, Guid administratie, string code)
    {
        ArgumentNullException.ThrowIfNull(code);
        await using var db = await toegang.Open(wie, administratie, Recht.Boekhouden);
        if (await db.Dagboeken.SingleOrDefaultAsync(d => d.Code == code) is not { } dagboek)
        {
            return Uitkomst.Mislukt($"Dagboek {code} bestaat niet.");
        }

        if (dagboek.Soort is Dagboeksoort.Inkoop or Dagboeksoort.Verkoop)
        {
            return Uitkomst.Mislukt($"Het {(dagboek.Soort == Dagboeksoort.Inkoop ? "inkoopboek" : "verkoopboek")} kan niet weg.");
        }

        if (dagboek.Soort is Dagboeksoort.Bank or Dagboeksoort.Memoriaal && await db.Dagboeken.CountAsync(d => d.Soort == dagboek.Soort) == 1)
        {
            return Uitkomst.Mislukt($"{dagboek.Naam} is het laatste {(dagboek.Soort == Dagboeksoort.Bank ? "bankdagboek" : "memoriaal")} en kan niet weg.");
        }

        if (await db.Boekingen.AnyAsync(b => b.Dagboek == code))
        {
            return Uitkomst.Mislukt($"In {dagboek.Naam} is al geboekt; een dagboek met boekingen blijft bewaard.");
        }

        if (await db.Afschriften.AnyAsync(a => a.Dagboek == code) || await db.Banktransacties.AnyAsync(t => t.Dagboek == code))
        {
            return Uitkomst.Mislukt($"Bij {dagboek.Naam} zijn al afschriften ingelezen; verwijder eerst de mutaties.");
        }

        db.Dagboeken.Remove(dagboek);
        audit.Voeg(db, wie, AuditActies.DagboekVerwijderd, $"{dagboek.Code} {dagboek.Naam}", dagboek.Soort.ToString().ToLowerInvariant(), administratie);
        await db.SaveChangesAsync();
        return Uitkomst.Gelukt;
    }

    /// <summary>Het volgende boekstuknummer in een dagboek, bijv. <c>2026-0007</c>.</summary>
    public async Task<string> VolgendBoekstuk(Uitvoerder wie, Guid administratie, string dagboek, int jaar)
    {
        await using var db = await toegang.Open(wie, administratie, Recht.Lezen);
        return await VolgendBoekstuk(db, dagboek, jaar);
    }

    /// <summary>
    /// Boekt een journaalpost: dezelfde controles als in het domein, dan een volgnummer en hash in de keten. Het
    /// memoriaal is voor het kantoor; de andere dagboeken ook voor de ondernemer.
    /// </summary>
    public async Task<Uitkomst<long>> Boek(Uitvoerder wie, Guid administratie, Journaalpost post)
    {
        ArgumentNullException.ThrowIfNull(wie);
        ArgumentNullException.ThrowIfNull(post);
        await using var db = await toegang.Open(wie, administratie, Recht.Lezen);
        var dagboeken = await LaadDagboeken(db);
        var dagboek = dagboeken.FirstOrDefault(d => d.Code == post.Dagboek);
        var nodig = dagboek?.Soort == Dagboeksoort.Memoriaal ? Recht.Boekhouden : Recht.Invoeren;
        if (!await toegang.MagIn(wie, administratie, nodig))
        {
            return Uitkomst<long>.Mislukt("Je hebt in deze administratie niet het recht om hier te boeken.");
        }

        var schema = await LaadSchema(db);
        var fouten = Journaalcontrole.Controleer(post, schema, dagboeken).ToList();

        // Een btw-code die niet bestaat, telt stilletjes niet mee in de aangifte: weigeren.
        if (post.Regels.Where(r => r.BtwCode is not null).Select(r => r.BtwCode!).Distinct(StringComparer.OrdinalIgnoreCase).ToList() is { Count: > 0 } gebruikt)
        {
            var codes = (await BtwDienst.Lees(db)).Codes;
            foreach (var onbekend in gebruikt.Where(c => Boekhouding.Btw.BtwCodes.Zoek(codes, c) is null))
            {
                fouten.Add($"Btw-code {onbekend} bestaat niet. Kies een btw-code uit de btw-tabel.");
            }
        }

        fouten.AddRange(await KostenplaatsDienst.Fouten(db, post));
        if (await db.Boekingen.AnyAsync(b => b.Dagboek == post.Dagboek && b.Boekstuk == post.Boekstuk))
        {
            fouten.Add($"Boekstuk {post.Boekstuk} bestaat al in dagboek {post.Dagboek}.");
        }

        if (await Afgesloten(db, administratie, post.Datum) is { } afgesloten)
        {
            fouten.Add(afgesloten);
        }

        if (fouten.Count > 0)
        {
            return Uitkomst<long>.Mislukt([.. fouten]);
        }

        Boeking boeking;
        try
        {
            await using var transactie = await db.Database.BeginTransactionAsync();
            boeking = await VoegToeAanKeten(db, administratie, post, wie);
            await WerkOpenstaandePostenBij(db, post, schema, boeking, memoriaal: dagboek?.Soort == Dagboeksoort.Memoriaal);
            audit.Voeg(db, wie, AuditActies.Geboekt, $"{post.Dagboek} {boeking.Boekstuk}", $"{boeking.Omschrijving}; {post.TotaalDebet:0.00}", administratie);
            await db.SaveChangesAsync();
            await transactie.CommitAsync();
        }
        catch (DbUpdateException fout) when (Databasefout.IsDubbel(fout))
        {
            // Een collega boekte op hetzelfde moment met hetzelfde boekstuknummer: dezelfde melding als bij de controle vooraf.
            return Uitkomst<long>.Mislukt($"Boekstuk {post.Boekstuk} bestaat al in dagboek {post.Dagboek}.");
        }
        catch (PeriodeAfgeslotenException fout)
        {
            // Een collega sloot de periode op hetzelfde moment af.
            return Uitkomst<long>.Mislukt(fout.Message);
        }

        return Uitkomst<long>.Met(boeking.Volgnummer);
    }

    /// <summary>Hoe vaak een boeking hoogstens per maand te herhalen is (twee jaar).</summary>
    public const int MaximumHerhalingen = 24;

    /// <summary>
    /// Een terugkerende boeking (bijv. huur of afschrijving in het memoriaal): de eerste zoals ingevoerd, daarna elke
    /// maand een kopie op dezelfde dag (of de laatste dag van een kortere maand) met een eigen boekstuknummer, in totaal
    /// <paramref name="maanden"/> keer. Stopt bij de eerste fout; het aantal geboekte staat in de uitkomst.
    /// </summary>
    /// <summary>
    /// Een geboekte memoriaalpost kopiëren naar een andere maand (bijv. de loonjournaalpost): dezelfde regels, dezelfde
    /// dag in die maand, de maand in de omschrijving mee, en een nieuw boekstuk. Geeft het nieuwe boekstuk.
    /// </summary>
    public async Task<Uitkomst<string>> KopieerNaarMaand(Uitvoerder wie, Guid administratie, string dagboek, string boekstuk, int jaar, int maand)
    {
        Journaalpost bron;
        await using (var db = await toegang.Open(wie, administratie, Recht.Boekhouden))
        {
            if (await db.Geldend.AsNoTracking().Include(b => b.Regels).FirstOrDefaultAsync(b => b.Dagboek == dagboek && b.Boekstuk == boekstuk) is not { } boeking)
            {
                return Uitkomst<string>.Mislukt($"Boeking {dagboek} {boekstuk} bestaat niet.");
            }

            bron = boeking.NaarDomein();
        }

        if (maand is < 1 or > 12 || jaar is < 1900 or > 9999)
        {
            return Uitkomst<string>.Mislukt("Kies een geldige maand.");
        }

        var kopie = Journaalkopie.ZonderFactuurnummers(Journaalkopie.NaarMaand(bron, jaar, maand));
        kopie = kopie with { Boekstuk = await VolgendBoekstuk(wie, administratie, dagboek, kopie.Datum.Year) };
        var uitkomst = await Boek(wie, administratie, kopie);
        return uitkomst.IsGelukt ? Uitkomst<string>.Met(kopie.Boekstuk) : Uitkomst<string>.Mislukt([.. uitkomst.Fouten]);
    }

    public async Task<Uitkomst<int>> BoekPerMaand(Uitvoerder wie, Guid administratie, Journaalpost eerste, int maanden)
    {
        ArgumentNullException.ThrowIfNull(eerste);
        if (maanden is < 1 or > MaximumHerhalingen)
        {
            return Uitkomst<int>.Mislukt($"Herhalen kan 1 tot {MaximumHerhalingen} maanden.");
        }

        var geboekt = 0;
        for (var i = 0; i < maanden; i++)
        {
            var maand = new DateOnly(eerste.Datum.Year, eerste.Datum.Month, 1).AddMonths(i);
            var datum = new DateOnly(maand.Year, maand.Month, Math.Min(eerste.Datum.Day, DateTime.DaysInMonth(maand.Year, maand.Month)));
            // Zoals bij kopiëren naar een maand: "Huur januari" wordt "Huur februari", #maand e.d. per maand ingevuld.
            var post = Journaalkopie.NaarMaand(eerste, maand.Year, maand.Month) with
            {
                Boekstuk = i == 0 ? eerste.Boekstuk : await VolgendBoekstuk(wie, administratie, eerste.Dagboek, datum.Year),
            };
            post = i == 0 ? post : Journaalkopie.ZonderFactuurnummers(post);
            var uitkomst = await Boek(wie, administratie, post);
            if (!uitkomst.IsGelukt)
            {
                return geboekt == 0
                    ? Uitkomst<int>.Mislukt([.. uitkomst.Fouten])
                    : Uitkomst<int>.Mislukt([$"{geboekt} van de {maanden} boekingen zijn geboekt, {Weergave.Datum(datum)} niet:", .. uitkomst.Fouten]);
            }

            geboekt++;
        }

        return Uitkomst<int>.Met(geboekt);
    }

    /// <summary>De openstaande post die een regel raakt: op debiteuren of crediteuren, met een relatie en een factuurnummer. Anders leeg.</summary>
    internal static (Factuursoort Soort, string Relatie, string Factuurnummer)? Postsleutel(Journaalregel regel, Rekeningschema schema) =>
        Leeg(regel.Relatie) is not { } relatie || Leeg(regel.Factuurnummer) is not { } nummer ? null
            : schema.Zoek(regel.Rekeningnummer)?.Functie switch
            {
                Rekeningfunctie.Crediteuren => (Factuursoort.Inkoop, relatie, nummer),
                Rekeningfunctie.Debiteuren => (Factuursoort.Verkoop, relatie, nummer),
                _ => null,
            };

    /// <summary>
    /// Een regel op debiteuren of crediteuren met een relatie en een factuurnummer: werkt de openstaande post van die
    /// factuur bij. In het memoriaal maakt een regel in de richting van een factuur (debet op debiteuren, credit op
    /// crediteuren) de post aan als hij er nog niet is (bijv. een factuur van vorig jaar), zodat de bank erop kan
    /// afletteren; een betaling op een onbekend nummer blijft los staan. Bij een aanpassing blijven die regels gelijk
    /// (<see cref="Boekingscorrectie"/>), dus alleen bij een nieuwe boeking of een tegenboeking.
    /// </summary>
    internal static async Task WerkOpenstaandePostenBij(AdministratieDbContext db, Journaalpost post, Rekeningschema schema, Boeking boeking, bool memoriaal)
    {
        foreach (var regel in post.Regels)
        {
            if (Postsleutel(regel, schema) is not var (soort, relatie, nummer))
            {
                continue;
            }

            var open = db.OpenstaandePosten.Local.FirstOrDefault(p => p.Soort == soort && p.Relatie == relatie && p.Factuurnummer == nummer)
                ?? await db.OpenstaandePosten.Where(p => p.Soort == soort && p.Relatie == relatie && p.Factuurnummer == nummer).OrderBy(p => p.Datum).FirstOrDefaultAsync();
            if (open is not null)
            {
                open.Openstaand += regel.Bedrag;
                continue;
            }

            if (!memoriaal || (soort == Factuursoort.Verkoop ? regel.Bedrag <= 0 : regel.Bedrag >= 0))
            {
                continue;
            }

            db.OpenstaandePosten.Add(new OpenstaandePost
            {
                Id = Guid.NewGuid(),
                AdministratieId = boeking.AdministratieId,
                Soort = soort,
                Relatie = relatie,
                Factuurnummer = nummer,
                Datum = post.Datum,
                Vervaldatum = post.Datum,
                Bedrag = regel.Bedrag,
                Openstaand = regel.Bedrag,
                BoekingId = boeking.Id,
            });
        }
    }

    /// <summary>
    /// Zet een (gecontroleerde) journaalpost achteraan in de keten: volgnummer en hash na de laatste boeking. Alleen
    /// binnen een transactie aanroepen; de rij-lock op de administratie zorgt dat er één boeking tegelijk is. Slaat
    /// niet op: dat doet de aanroeper, samen met wat er verder bij hoort (bijv. de openstaande post).
    /// </summary>
    internal async Task<Boeking> VoegToeAanKeten(AdministratieDbContext db, Guid administratie, Journaalpost post, Uitvoerder wie)
    {
        await db.Vergrendel(administratie);
        if (await Afgesloten(db, administratie, post.Datum) is { } afgesloten)
        {
            throw new PeriodeAfgeslotenException(afgesloten);
        }

        var vorige = await db.Boekingen.OrderByDescending(b => b.Volgnummer).Select(b => new { b.Volgnummer, b.Hash }).FirstOrDefaultAsync();
        var volgnummer = (vorige?.Volgnummer ?? 0) + 1;
        var vorigeHash = vorige?.Hash ?? Journaalketen.Begin;
        var boeking = new Boeking
        {
            Id = Guid.NewGuid(),
            AdministratieId = administratie,
            Volgnummer = volgnummer,
            Dagboek = post.Dagboek,
            Boekstuk = post.Boekstuk.Trim(),
            Datum = post.Datum,
            Omschrijving = post.Omschrijving.Trim(),
            GeboektOp = tijd.GetUtcNow(),
            GeboektDoorId = wie.Id,
            GeboektDoor = wie.Naam,
            VorigeHash = vorigeHash,
            Regels =
            [
                .. post.Regels.Select((r, i) => new Boekingsregel
                {
                    AdministratieId = administratie,
                    Regelnummer = i + 1,
                    Rekeningnummer = r.Rekeningnummer,
                    Bedrag = r.Bedrag,
                    Omschrijving = Leeg(r.Omschrijving),
                    BtwCode = Leeg(r.BtwCode),
                    Relatie = Leeg(r.Relatie),
                    Factuurnummer = Leeg(r.Factuurnummer),
                    Kostenplaats = Leeg(r.Kostenplaats),
                }),
            ],
        };
        boeking.Hash = Journaalketen.Hash(boeking.NaarDomein(), volgnummer, vorigeHash);
        db.Boekingen.Add(boeking);
        return boeking;
    }

    /// <summary>
    /// Waarom er op een van deze datums niet geboekt kan worden (de periode is afgesloten), of leeg. De diensten vragen
    /// dit vóór ze iets wijzigen, zodat de gebruiker een gewone melding krijgt; <see cref="VoegToeAanKeten"/> en
    /// <see cref="NieuweVersie"/> controleren het nog eens als vangnet.
    /// </summary>
    internal static async Task<string?> Afgesloten(AdministratieDbContext db, Guid administratie, params DateOnly[] datums)
    {
        var tot = await db.Administraties.AsNoTracking().Where(a => a.Id == administratie).Select(a => a.AfgeslotenTot).SingleOrDefaultAsync();
        return Afsluiting.Controleer(tot, datums);
    }

    /// <summary>Het rekeningschema en de dagboeken van een geopende administratie (voor andere diensten).</summary>
    internal static async Task<(Rekeningschema Schema, IReadOnlyList<Dagboek> Dagboeken)> Inrichting(AdministratieDbContext db) =>
        (await LaadSchema(db), await LaadDagboeken(db));

    /// <summary>Het volgende boekstuknummer in een dagboek binnen een geopende administratie.</summary>
    internal static async Task<string> VolgendBoekstuk(AdministratieDbContext db, string dagboek, int jaar)
    {
        var voorvoegsel = $"{jaar}-";
        var boekstukken = await db.Boekingen.Where(b => b.Dagboek == dagboek && b.Boekstuk.StartsWith(voorvoegsel)).Select(b => b.Boekstuk).ToListAsync();
        var hoogste = boekstukken.Select(b => int.TryParse(b.AsSpan(voorvoegsel.Length), out var n) ? n : 0).DefaultIfEmpty(0).Max();
        return $"{voorvoegsel}{hoogste + 1:0000}";
    }

    /// <summary>De jaren met boekingen, plus het jaar van vandaag; nieuwste eerst.</summary>
    public async Task<IReadOnlyList<int>> Boekjaren(Uitvoerder wie, Guid administratie) => (await Jaren(wie, administratie)).Jaren;

    /// <summary>
    /// Voor een jaarkeuze: de jaren met boekingen plus het jaar van vandaag (nieuwste eerst), en het jaar waarop de pagina
    /// opent (<see cref="Periode.Werkjaar"/>: het jaar met de laatste boekingen, niet een leeg nieuw jaar).
    /// </summary>
    public async Task<Boekjaarkeuze> Jaren(Uitvoerder wie, Guid administratie)
    {
        await using var db = await toegang.Open(wie, administratie, Recht.Lezen);
        var geboekt = await db.Geldend.Select(b => b.Datum.Year).Distinct().ToListAsync();
        var ditJaar = tijd.GetLocalNow().Year;
        return new([.. geboekt.Append(ditJaar).Distinct().OrderDescending()], Periode.Werkjaar(geboekt, ditJaar));
    }

    /// <summary>De boekingen, de nieuwste eerst; eventueel van één dagboek en binnen een periode (op boekingsdatum).</summary>
    public async Task<IReadOnlyList<GeboektePost>> Posten(Uitvoerder wie, Guid administratie, string? dagboek = null, DateOnly? van = null, DateOnly? tot = null)
    {
        await using var db = await toegang.Open(wie, administratie, Recht.Lezen);
        var query = db.Geldend.AsNoTracking().Include(b => b.Regels).Where(b => b.Regels.Any());
        if (dagboek is not null)
        {
            query = query.Where(b => b.Dagboek == dagboek);
        }

        if (van is { } begin)
        {
            query = query.Where(b => b.Datum >= begin);
        }

        if (tot is { } eind)
        {
            query = query.Where(b => b.Datum <= eind);
        }

        var boekingen = await query.OrderByDescending(b => b.Volgnummer).ToListAsync();
        return [.. boekingen.Select(b => new GeboektePost(b.Volgnummer, b.NaarDomein(), b.GeboektOp, b.GeboektDoor))];
    }

    public async Task<Grootboekkaart> Kaart(Uitvoerder wie, Guid administratie, string rekening, DateOnly van, DateOnly tot) =>
        (await Journaal(wie, administratie, van, tot)).Kaart(rekening, van, tot);

    /// <summary>De grootboekkaarten van alle rekeningen met een saldo of mutaties in de periode, in de volgorde van het schema.</summary>
    public async Task<IReadOnlyList<Grootboekkaart>> Kaarten(Uitvoerder wie, Guid administratie, DateOnly van, DateOnly tot)
    {
        var journaal = await Journaal(wie, administratie, van, tot);
        return [.. journaal.Kolommenbalans(van, tot).Regels.Where(r => r.Debet != 0 || r.Credit != 0).Select(r => journaal.Kaart(r.Rekening.Nummer, van, tot))];
    }

    public async Task<Proefbalans> Proefbalans(Uitvoerder wie, Guid administratie, int boekjaar) =>
        (await Journaal(wie, administratie, new DateOnly(boekjaar, 1, 1), new DateOnly(boekjaar, 12, 31))).Proefbalans(boekjaar);

    public async Task<Kolommenbalans> Kolommenbalans(Uitvoerder wie, Guid administratie, int boekjaar) =>
        (await Journaal(wie, administratie, new DateOnly(boekjaar, 1, 1), new DateOnly(boekjaar, 12, 31))).Kolommenbalans(boekjaar);

    /// <summary>De kolommenbalans over een periode: alleen boekingen tussen de datums, balansrekeningen met hun beginstand.</summary>
    public async Task<Kolommenbalans> Kolommenbalans(Uitvoerder wie, Guid administratie, DateOnly van, DateOnly tot) =>
        (await Journaal(wie, administratie, van, tot)).Kolommenbalans(van, tot);

    /// <summary>De kolommenbalans per maand over een periode: begin, mutaties per maand en eind per rekening.</summary>
    public async Task<Maandoverzicht> Maandoverzicht(Uitvoerder wie, Guid administratie, DateOnly van, DateOnly tot)
    {
        // De database telt op (per rekening vóór de periode, per rekening en maand erin): geen losse boekingen laden.
        await using var db = await toegang.Open(wie, administratie, Recht.Lezen);
        var voor = await (from r in db.GeldendeRegels
                          join b in db.Boekingen on r.BoekingId equals b.Id
                          where b.Datum < van
                          group r.Bedrag by r.Rekeningnummer into g
                          select new { Rekening = g.Key, Bedrag = g.Sum() }).ToListAsync();
        var binnen = await (from r in db.GeldendeRegels
                            join b in db.Boekingen on r.BoekingId equals b.Id
                            where b.Datum >= van && b.Datum <= tot
                            group r.Bedrag by new { r.Rekeningnummer, b.Datum.Year, b.Datum.Month } into g
                            select new { g.Key.Rekeningnummer, g.Key.Year, g.Key.Month, Bedrag = g.Sum() }).ToListAsync();
        return Boekhouding.Grootboek.Maandoverzicht.Uit(await LaadSchema(db), van, tot,
            voor.Select(v => (v.Rekening, v.Bedrag)), binnen.Select(b => (b.Rekeningnummer, b.Year, b.Month, b.Bedrag)));
    }

    /// <summary>Eén boeking (dagboek en boekstuk, de geldende versie), met de factuur waar hij bij hoort; leeg als hij niet bestaat.</summary>
    public async Task<Boekingsdetail?> Boeking(Uitvoerder wie, Guid administratie, string dagboek, string boekstuk)
    {
        await using var db = await toegang.Open(wie, administratie, Recht.Lezen);
        if (await db.Geldend.AsNoTracking().Include(b => b.Regels).FirstOrDefaultAsync(b => b.Dagboek == dagboek && b.Boekstuk == boekstuk) is not { } boeking)
        {
            return null;
        }

        var document = await db.Documenten.AsNoTracking().Where(d => d.BoekingId == boeking.Id).Select(d => new { d.Id, d.Bestandsnaam }).FirstOrDefaultAsync()
            ?? await db.OpenstaandePosten.AsNoTracking().Where(p => p.BoekingId == boeking.Id && p.DocumentId != null)
                .Join(db.Documenten.AsNoTracking(), p => p.DocumentId, d => d.Id, (p, d) => new { d.Id, d.Bestandsnaam }).FirstOrDefaultAsync();
        var eerder = await db.Boekingen.AsNoTracking().Include(b => b.Regels).Where(b => b.Dagboek == dagboek && b.Boekstuk == boekstuk && b.Id != boeking.Id)
            .OrderByDescending(b => b.Versie).ToListAsync();
        var hersteld = boeking.Herstelt is { } id
            ? await db.Boekingen.AsNoTracking().Where(b => b.Id == id).Select(b => b.Dagboek + " " + b.Boekstuk).FirstOrDefaultAsync()
            : null;
        return new Boekingsdetail(Geboekt(boeking), document?.Id, document?.Bestandsnaam, boeking.Versie,
            [.. eerder.Select(b => new Boekingsversie(b.Versie, Geboekt(b)))], hersteld, await NietAanpasbaar(db, boeking),
            await db.Banktransacties.AsNoTracking().Where(t => t.BoekingId == boeking.Id && t.Status == Banktransactiestatus.Geboekt).Select(t => (Guid?)t.Id).FirstOrDefaultAsync());
    }

    private static GeboektePost Geboekt(Boeking b) => new(b.Volgnummer, b.NaarDomein(), b.GeboektOp, b.GeboektDoor);

    /// <summary>
    /// Waarom regels van een boeking niet te herboeken zijn: een teruggedraaide boeking of een tegenboeking (die moeten
    /// elkaar blijven opheffen) en een periodeverdeling (die gaat via de factuur). Een gewone factuurboeking mag wel: de
    /// factuur toont daarna de nieuwe rekening.
    /// </summary>
    private static async Task<string?> NietTeHerboeken(AdministratieDbContext db, Boeking boeking)
    {
        if (boeking.Herstelt is not null || await db.Boekingen.AnyAsync(b => b.Herstelt == boeking.Id))
        {
            return "deze boeking is teruggedraaid met een tegenboeking.";
        }

        var stuk = $"\"{boeking.Dagboek} {boeking.Boekstuk}\"";
        if (await db.Documenten.AnyAsync(d => d.Verdeling != null && (d.BoekingId == boeking.Id || d.Verdeling.Contains(stuk))))
        {
            return "deze boeking hoort bij de periodeverdeling van een factuur; pas hem aan via de factuur.";
        }

        if (await HoortBijActiva(db, boeking))
        {
            return "deze boeking hoort bij de vaste activa.";
        }

        return null;
    }

    /// <summary>Een afschrijving of desinvestering van de vaste activa: die gaat via <see cref="ActivaDienst"/>.</summary>
    private static async Task<bool> HoortBijActiva(AdministratieDbContext db, Boeking boeking)
    {
        var stuk = $"{boeking.Dagboek} {boeking.Boekstuk}";
        return await db.Afschrijvingen.AnyAsync(a => a.Boekstuk == stuk) || await db.Desinvesteringen.AnyAsync(d => d.Boekstuk == stuk || d.Tegenboeking == stuk)
            || await db.ExtraAfschrijvingen.AnyAsync(d => d.Boekstuk == stuk || d.Tegenboeking == stuk);
    }

    /// <summary>Waarom een boeking niet via <see cref="PasAan"/> aan te passen is, of leeg als dat wel kan.</summary>
    internal static async Task<string?> NietAanpasbaar(AdministratieDbContext db, Boeking boeking)
    {
        if (boeking.Regels.Count == 0)
        {
            return "Deze boeking is vervallen.";
        }

        if (boeking.Herstelt is not null || await db.Boekingen.AnyAsync(b => b.Herstelt == boeking.Id))
        {
            return "Deze boeking is teruggedraaid met een tegenboeking.";
        }

        // Een memoriaalboeking die zelf een openstaande post maakte (bijv. een factuur van vorig jaar) hoort niet bij een
        // factuur: die regels blijven gelijk (Boekingscorrectie), de rest is aan te passen.
        var memoriaal = await db.Dagboeken.AnyAsync(d => d.Code == boeking.Dagboek && d.Soort == Dagboeksoort.Memoriaal);
        if (await db.Documenten.AnyAsync(d => d.BoekingId == boeking.Id) || await db.Verkoopdocumenten.AnyAsync(v => v.BoekingId == boeking.Id)
            || (!memoriaal && await db.OpenstaandePosten.AnyAsync(p => p.BoekingId == boeking.Id)))
        {
            return "Deze boeking hoort bij een factuur: pas hem aan via de factuur.";
        }

        var stuk = $"\"{boeking.Dagboek} {boeking.Boekstuk}\"";
        if (await db.Documenten.AnyAsync(d => d.Verdeling != null && d.Verdeling.Contains(stuk)))
        {
            return "Deze boeking hoort bij de periodeverdeling van een factuur: pas hem aan via de factuur.";
        }

        if (await HoortBijActiva(db, boeking))
        {
            return "Deze boeking hoort bij de vaste activa: boek daar (Boekhouden, Vaste activa).";
        }

        return null;
    }

    /// <summary>
    /// Past een boeking aan: een nieuwe versie met hetzelfde dagboek en boekstuk, achteraan in de keten
    /// (<see cref="NieuweVersie"/>). De vorige versie blijft bewaard maar telt niet meer mee. Regels op bank, debiteuren
    /// en crediteuren blijven gelijk (<see cref="Boekingscorrectie"/>); een boeking bij een factuur gaat via de factuur.
    /// </summary>
    public async Task<Uitkomst<int>> PasAan(Uitvoerder wie, Guid administratie, string dagboek, string boekstuk, Journaalpost nieuw)
    {
        ArgumentNullException.ThrowIfNull(wie);
        ArgumentNullException.ThrowIfNull(nieuw);
        await using var db = await toegang.Open(wie, administratie, Recht.Lezen);
        var dagboeken = await LaadDagboeken(db);
        var memoriaal = dagboeken.FirstOrDefault(d => d.Code == dagboek)?.Soort == Dagboeksoort.Memoriaal;
        var nodig = memoriaal ? Recht.Boekhouden : Recht.Invoeren;
        if (!await toegang.MagIn(wie, administratie, nodig))
        {
            return Uitkomst<int>.Mislukt("Je hebt in deze administratie niet het recht om hier te boeken.");
        }

        await using var transactie = await db.Database.BeginTransactionAsync();
        await db.Vergrendel(administratie);
        if (await db.Geldend.AsNoTracking().Include(b => b.Regels).FirstOrDefaultAsync(b => b.Dagboek == dagboek && b.Boekstuk == boekstuk) is not { } oud)
        {
            return Uitkomst<int>.Mislukt($"Boeking {dagboek} {boekstuk} bestaat niet.");
        }

        if (await NietAanpasbaar(db, oud) is { } reden)
        {
            return Uitkomst<int>.Mislukt(reden);
        }

        if (await Afgesloten(db, administratie, oud.Datum, nieuw.Datum) is { } afgesloten)
        {
            return Uitkomst<int>.Mislukt(afgesloten);
        }

        var schema = await LaadSchema(db);
        var post = nieuw with
        {
            Dagboek = dagboek,
            Boekstuk = boekstuk,
            Omschrijving = nieuw.Omschrijving.Trim(),
            Regels = [.. nieuw.Regels.Where(r => r.Bedrag != 0 || !string.IsNullOrWhiteSpace(r.Rekeningnummer))],
        };
        var fouten = Boekingscorrectie.Controleer(oud.NaarDomein(), post, schema, memoriaal).Concat(Journaalcontrole.Controleer(post, schema, dagboeken))
            .Concat(await KostenplaatsDienst.Fouten(db, post, oud.NaarDomein())).Distinct().ToList();
        if (fouten.Count > 0)
        {
            return Uitkomst<int>.Mislukt([.. fouten]);
        }

        var versie = await NieuweVersie(db, administratie, oud, post, wie);
        audit.Voeg(db, wie, AuditActies.BoekingAangepast, $"{dagboek} {boekstuk}", $"versie {versie.Versie}; {versie.Omschrijving}; {post.TotaalDebet:0.00}", administratie);
        await db.SaveChangesAsync();
        await transactie.CommitAsync();
        return Uitkomst<int>.Met(versie.Versie);
    }

    /// <summary>
    /// Herboekt regels naar een andere rekening (bijv. vanaf de grootboekkaart): per boeking een nieuwe versie waarin
    /// alleen die regels een andere rekening hebben. Niet voor regels op of naar bank, debiteuren, crediteuren of btw:
    /// die horen bij het afschrift, de openstaande posten of de aangifte.
    /// </summary>
    public async Task<Uitkomst<int>> Herboek(Uitvoerder wie, Guid administratie, IReadOnlyList<Herboekregel> regels, string naarRekening)
    {
        ArgumentNullException.ThrowIfNull(wie);
        ArgumentNullException.ThrowIfNull(regels);
        await using var db = await toegang.Open(wie, administratie, Recht.Boekhouden);
        var schema = await LaadSchema(db);
        static bool Vast(Rekening? r) => r?.Functie is Rekeningfunctie.Bank or Rekeningfunctie.Debiteuren or Rekeningfunctie.Crediteuren
            or Rekeningfunctie.Voorbelasting or Rekeningfunctie.AfTeDragenBtw;
        if (schema.Zoek(naarRekening?.Trim()) is not { } naar)
        {
            return Uitkomst<int>.Mislukt("Kies de rekening waar de regels naartoe gaan.");
        }

        if (Vast(naar))
        {
            return Uitkomst<int>.Mislukt($"Naar {naar.Nummer} {naar.Naam} herboek je niet: die rekening hoort bij de bank, de openstaande posten of de btw.");
        }

        if (regels.Count == 0)
        {
            return Uitkomst<int>.Mislukt("Kies de regels die je wilt herboeken.");
        }

        var dagboeken = await LaadDagboeken(db);
        await using var transactie = await db.Database.BeginTransactionAsync();
        await db.Vergrendel(administratie);
        var herboekt = 0;
        foreach (var groep in regels.GroupBy(r => (r.Dagboek, r.Boekstuk)))
        {
            if (await db.Geldend.AsNoTracking().Include(b => b.Regels).FirstOrDefaultAsync(b => b.Dagboek == groep.Key.Dagboek && b.Boekstuk == groep.Key.Boekstuk) is not { } oud)
            {
                return Uitkomst<int>.Mislukt($"Boeking {groep.Key.Dagboek} {groep.Key.Boekstuk} bestaat niet (meer).");
            }

            if (await Afgesloten(db, administratie, oud.Datum) is { } afgesloten)
            {
                return Uitkomst<int>.Mislukt($"{oud.Dagboek} {oud.Boekstuk}: {afgesloten}");
            }

            if (await NietTeHerboeken(db, oud) is { } reden)
            {
                return Uitkomst<int>.Mislukt($"{oud.Dagboek} {oud.Boekstuk}: {reden}");
            }

            var post = oud.NaarDomein();
            var nieuweRegels = post.Regels.ToList();
            foreach (var plek in groep.Select(r => r.Regel).Distinct())
            {
                if (plek < 0 || plek >= nieuweRegels.Count)
                {
                    return Uitkomst<int>.Mislukt($"Boeking {groep.Key.Dagboek} {groep.Key.Boekstuk} is intussen gewijzigd; ververs de grootboekkaart.");
                }

                if (Vast(schema.Zoek(nieuweRegels[plek].Rekeningnummer)))
                {
                    return Uitkomst<int>.Mislukt($"De regel op {nieuweRegels[plek].Rekeningnummer} in {groep.Key.Dagboek} {groep.Key.Boekstuk} hoort bij de bank, de openstaande posten of de btw en blijft staan.");
                }

                nieuweRegels[plek] = nieuweRegels[plek] with { Rekeningnummer = naar.Nummer };
            }

            if (nieuweRegels.SequenceEqual(post.Regels))
            {
                continue;
            }

            var nieuw = post with { Regels = nieuweRegels };
            if (Journaalcontrole.Controleer(nieuw, schema, dagboeken) is { Count: > 0 } fouten)
            {
                return Uitkomst<int>.Mislukt([.. fouten]);
            }

            var versie = await NieuweVersie(db, administratie, oud, nieuw, wie);
            var aantal = groep.Count();
            audit.Voeg(db, wie, AuditActies.Herboekt, $"{oud.Dagboek} {oud.Boekstuk}", $"versie {versie.Versie}; {aantal} {(aantal == 1 ? "regel" : "regels")} naar {naar.Nummer}", administratie);
            await db.SaveChangesAsync();
            herboekt += aantal;
        }

        await transactie.CommitAsync();

        return Uitkomst<int>.Met(herboekt);
    }

    /// <summary>
    /// Een nieuwe versie van een boeking achteraan in de keten: hetzelfde dagboek en boekstuk, versie plus één, met een
    /// verwijzing naar de vorige. Wat naar de vorige versie wees (bankmutatie, document, openstaande post), wijst daarna
    /// naar de nieuwe. Zonder regels is de boeking vervallen. Alleen binnen een transactie; slaat niet op.
    /// </summary>
    internal async Task<Boeking> NieuweVersie(AdministratieDbContext db, Guid administratie, Boeking vorige, Journaalpost post, Uitvoerder wie)
    {
        if (await Afgesloten(db, administratie, vorige.Datum) is { } afgesloten)
        {
            throw new PeriodeAfgeslotenException(afgesloten);
        }

        var boeking = await VoegToeAanKeten(db, administratie, post with { Dagboek = vorige.Dagboek, Boekstuk = vorige.Boekstuk }, wie);
        (boeking.Versie, boeking.Vervangt) = (vorige.Versie + 1, vorige.Id);
        foreach (var mutatie in await db.Banktransacties.Where(t => t.BoekingId == vorige.Id).ToListAsync())
        {
            mutatie.BoekingId = boeking.Id;
        }

        foreach (var document in await db.Documenten.Where(d => d.BoekingId == vorige.Id).ToListAsync())
        {
            document.BoekingId = boeking.Id;
        }

        foreach (var open in await db.OpenstaandePosten.Where(p => p.BoekingId == vorige.Id).ToListAsync())
        {
            open.BoekingId = boeking.Id;
        }

        foreach (var verkoop in await db.Verkoopdocumenten.Where(v => v.BoekingId == vorige.Id).ToListAsync())
        {
            verkoop.BoekingId = boeking.Id;
        }

        return boeking;
    }

    /// <summary>
    /// De boekingen van een periodeverdeling in het memoriaal: per maand (op de eerste dag) een gelijk deel van elke
    /// regel naar zijn rekening (kosten debet bij inkoop, omzet credit bij verkoop), af van of bij de verdeelrekening.
    /// Binnen de transactie van de factuur; geeft de boekstukken.
    /// </summary>
    /// <param name="regels">De te verdelen bedragen met teken zoals ze op de resultatenrekening komen.</param>
    /// <param name="vorige">Bij een aangepaste factuur de maandboekingen van toen: die krijgen een nieuwe versie (en
    /// vervallen als er nu minder maanden zijn).</param>
    internal async Task<Uitkomst<IReadOnlyList<string>>> BoekVerdeling(
        AdministratieDbContext db, Guid administratie, Periodeverdeling verdeling, Dagboek memoriaal, Factuur factuur, IReadOnlyList<Verdeelregel> regels,
        Rekeningschema schema, IReadOnlyList<Dagboek> dagboeken, Uitvoerder wie, IReadOnlyList<string> vorige)
    {
        var maanden = verdeling.PerMaand(regels);
        var boekstukken = new List<string>();
        await db.SaveChangesAsync();
        for (var i = 0; i < maanden.Count; i++)
        {
            var (maand, maandregels) = maanden[i];
            var eerder = i < vorige.Count ? await GeldendeBoeking(db, vorige[i]) : null;
            var boekstuk = eerder?.Boekstuk ?? await VolgendBoekstuk(db, memoriaal.Code, maand.Year);
            var post = new Journaalpost(eerder?.Dagboek ?? memoriaal.Code, boekstuk, maand, Kort($"Verdeling {factuur.Factuurnummer} {maand:MM-yyyy} ({i + 1}/{maanden.Count}): {factuur.Omschrijving}"),
                [.. maandregels.Select(r => new Journaalregel(r.Rekeningnummer, r.Bedrag, Kort($"Verdeling {i + 1}/{maanden.Count}: {r.Omschrijving ?? factuur.Omschrijving}"), null, factuur.Relatie, factuur.Factuurnummer, r.Kostenplaats))]);
            if (Journaalcontrole.Controleer(post, schema, dagboeken) is { Count: > 0 } fouten)
            {
                return Uitkomst<IReadOnlyList<string>>.Mislukt([.. fouten]);
            }

            if (eerder is null)
            {
                await VoegToeAanKeten(db, administratie, post, wie);
            }
            else
            {
                await NieuweVersie(db, administratie, eerder, post, wie);
            }

            await db.SaveChangesAsync();
            boekstukken.Add($"{post.Dagboek} {boekstuk}");
        }

        await LaatVervallen(db, administratie, vorige.Skip(maanden.Count), wie);
        return Uitkomst<IReadOnlyList<string>>.Met(boekstukken);
    }

    /// <summary>Maandboekingen die niet meer nodig zijn, vervallen: een nieuwe versie zonder regels.</summary>
    internal async Task LaatVervallen(AdministratieDbContext db, Guid administratie, IEnumerable<string> stukken, Uitvoerder wie)
    {
        await db.SaveChangesAsync();
        foreach (var stuk in stukken)
        {
            if (await GeldendeBoeking(db, stuk) is { Regels.Count: > 0 } eerder)
            {
                await NieuweVersie(db, administratie, eerder, new Journaalpost(eerder.Dagboek, eerder.Boekstuk, eerder.Datum, Kort($"Vervallen: {eerder.Omschrijving}"), []), wie);
                await db.SaveChangesAsync();
            }
        }
    }

    /// <summary>De geldende versie van een boeking, op "dagboek boekstuk".</summary>
    internal static async Task<Boeking?> GeldendeBoeking(AdministratieDbContext db, string stuk) =>
        stuk.Split(' ', 2) is [var dagboek, var boekstuk]
            ? await db.Geldend.AsNoTracking().Include(b => b.Regels).SingleOrDefaultAsync(b => b.Dagboek == dagboek && b.Boekstuk == boekstuk)
            : null;

    private static string Kort(string tekst) => tekst.Length > 200 ? tekst[..200] : tekst;

    public async Task<Jaaroverzicht> Jaaroverzicht(Uitvoerder wie, Guid administratie, int boekjaar) =>
        Boekhouding.Grootboek.Jaaroverzicht.Maak(await Proefbalans(wie, administratie, boekjaar), RgsHoofdposten.Schema);

    /// <summary>
    /// Controleert de hash-keten: is er buiten de app iets in het journaal gewijzigd, verwijderd of tussengevoegd?
    /// Geeft de volgnummers waar de keten breekt; leeg = in orde.
    /// </summary>
    public async Task<IReadOnlyList<long>> ControleerKeten(Uitvoerder wie, Guid administratie)
    {
        await using var db = await toegang.Open(wie, administratie, Recht.Lezen);
        var boekingen = await db.Boekingen.AsNoTracking().Include(b => b.Regels).ToListAsync();
        var fout = Journaalketen.Controleer(boekingen.Select(b => new Ketenschakel(b.Volgnummer, b.NaarDomein(), b.Hash, b.VorigeHash)));
        await audit.Log(wie, AuditActies.KetenGecontroleerd, fout.Count == 0 ? "in orde" : $"afwijking bij {string.Join(", ", fout)}", null, administratie);
        return fout;
    }

    /// <summary>
    /// Het journaal voor een periode, zonder alle jaren in te lezen: de boekingen in de periode helemaal, en wat ervóór
    /// ligt per rekening opgeteld door de database, als twee beginposten: vóór het boekjaar van <paramref name="van"/>, en
    /// in dat boekjaar vóór <paramref name="van"/>. Proefbalans, kolommenbalans en grootboekkaart komen zo precies uit
    /// als met het hele journaal (balansrekeningen nemen hun stand mee, resultaat van eerder gaat naar het onverdeelde
    /// resultaat), maar de tijd hangt af van de periode en niet van het aantal jaren.
    /// </summary>
    /// <summary>De posten van een periode (met de beginstand) en het rekeningschema, voor berekeningen als de btw-aangifte.</summary>
    public async Task<(IReadOnlyList<Journaalpost> Posten, Rekeningschema Schema)> JournaalMetSchema(Uitvoerder wie, Guid administratie, DateOnly van, DateOnly tot)
    {
        var journaal = await Journaal(wie, administratie, van, tot);
        return (journaal.Posten, journaal.Schema);
    }

    private async Task<Journaal> Journaal(Uitvoerder wie, Guid administratie, DateOnly van, DateOnly tot)
    {
        await using var db = await toegang.Open(wie, administratie, Recht.Lezen);
        var boekjaar = new DateOnly(van.Year, 1, 1);
        var eerder = await (from r in db.GeldendeRegels
                            join b in db.Boekingen on r.BoekingId equals b.Id
                            where b.Datum < van
                            group r.Bedrag by new { VoorBoekjaar = b.Datum < boekjaar, r.Rekeningnummer } into g
                            select new { g.Key.VoorBoekjaar, g.Key.Rekeningnummer, Saldo = g.Sum() }).ToListAsync();
        var begin = new[] { (true, boekjaar.AddDays(-1)), (false, van.AddDays(-1)) }
            .Select(x => new Journaalpost(string.Empty, "begin", x.Item2, "Beginstand",
                [.. eerder.Where(e => e.VoorBoekjaar == x.Item1 && e.Saldo != 0).OrderBy(e => e.Rekeningnummer, StringComparer.Ordinal).Select(e => new Journaalregel(e.Rekeningnummer, e.Saldo))]))
            .Where(p => p.Regels.Count > 0);
        var boekingen = await db.Geldend.AsNoTracking().Include(b => b.Regels).Where(b => b.Datum >= van && b.Datum <= tot)
            .OrderBy(b => b.Volgnummer).ToListAsync();
        return Boekhouding.Grootboek.Journaal.Herstel(await LaadSchema(db), await LaadDagboeken(db), begin.Concat(boekingen.Select(b => b.NaarDomein())));
    }

    private static async Task<Rekeningschema> LaadSchema(AdministratieDbContext db) =>
        new((await db.Rekeningen.AsNoTracking().ToListAsync()).Select(r => r.NaarDomein()));

    private static async Task<IReadOnlyList<Dagboek>> LaadDagboeken(AdministratieDbContext db) =>
        [.. (await db.Dagboeken.AsNoTracking().OrderBy(d => d.Code).ToListAsync()).Select(d => d.NaarDomein())];

    private static string? Leeg(string? tekst) => string.IsNullOrWhiteSpace(tekst) ? null : tekst.Trim();

    [GeneratedRegex("^[BW][A-Z][a-z]{2}([A-Z][a-z]{2}){0,4}$")]
    private static partial Regex RgsVorm();

    [GeneratedRegex("^[A-Z0-9]{2,10}$")]
    private static partial Regex DagboekcodeVorm();
}
