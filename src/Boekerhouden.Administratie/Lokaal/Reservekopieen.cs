using System.Globalization;
using System.Security.Cryptography;
using System.Text.Json;
using Microsoft.Data.Sqlite;

namespace Boekerhouden.Administratie.Lokaal;

/// <summary>Waarom een reservekopie is gemaakt; bepaalt ook hoe lang hij bewaard blijft.</summary>
public enum Reservekopiesoort
{
    /// <summary>Vlak voor een update van de database (de laatste 5 blijven).</summary>
    VoorUpdate,

    /// <summary>Eén per dag bij het starten (14 dagen, daarna één per maand, een jaar lang).</summary>
    Dagelijks,

    /// <summary>Door de gebruiker gemaakt (blijft tot de gebruiker hem weggooit).</summary>
    Handmatig,

    /// <summary>De gegevens zoals ze waren vlak voordat een reservekopie werd teruggezet (de laatste 3 blijven).</summary>
    VoorTerugzetten,
}

/// <summary>
/// Er is te weinig vrije schijfruimte voor een reservekopie (ook na het opruimen van oude kopieën), of de schijf liep
/// vol tijdens het maken. Er is niets veranderd en er staat geen halve kopie.
/// </summary>
public sealed class OnvoldoendeSchijfruimteException(string melding, Exception? oorzaak = null) : IOException(melding, oorzaak);

/// <summary>Een reservekopie: het bestand en wat er bij het maken over is vastgelegd.</summary>
/// <param name="Bestand">De bestandsnaam in de map met reservekopieën.</param>
/// <param name="Migratie">De laatste databaseversie (migratie) in de kopie.</param>
/// <param name="Sha256">Controlegetal van het bestand; bij terugzetten moet het kloppen.</param>
public sealed record Reservekopie(
    string Bestand, Reservekopiesoort Soort, DateTimeOffset Gemaakt, long Grootte, string? Migratie, long Boekingen, long Administraties, string Sha256,
    string? Opmerking = null);

/// <summary>
/// Reservekopieën van de Windows-app (één SQLite-bestand met alles, ook de documenten): maken met de backup van
/// SQLite zelf (ook terwijl de app het bestand open heeft), controleren (integriteit en controlegetal), bewaren volgens
/// een vast schema, een kopie in een tweede map (bijv. een netwerkschijf of een map die naar de cloud gaat), en
/// terugzetten bij de volgende start. Bij elke kopie hoort een <c>.json</c> met de gegevens van <see cref="Reservekopie"/>.
/// </summary>
public sealed class Reservekopieen(string gegevensmap, TimeProvider tijd)
{
    private const string Instellingenbestand = "reservekopieen.json";
    private const string Terugzetbestand = "terugzetten.json";

    /// <summary>Een kopie in wording; pas als hij gecontroleerd is, krijgt hij zijn naam (zo blijft er nooit een halve staan).</summary>
    private const string Bezig = ".bezig";

    private static readonly JsonSerializerOptions Json = new() { WriteIndented = true };

    /// <summary>
    /// Eén tegelijk: de dagelijkse kopie loopt op de achtergrond, terwijl de gebruiker er een maakt of er een weggooit.
    /// </summary>
    private static readonly Lock Slot = new();

    public string Gegevensmap { get; } = gegevensmap;

    public string Map => Path.Combine(Gegevensmap, "reservekopieen");

    public string Database => Path.Combine(Gegevensmap, LokaleApp.Bestandsnaam);

    /// <summary>Een tweede map waar elke reservekopie ook naartoe gaat; leeg = geen.</summary>
    public string? TweedeMap
    {
        get => LeesInstellingen().TweedeMap;
        set => File.WriteAllText(Path.Combine(Gegevensmap, Instellingenbestand), JsonSerializer.Serialize(new Instellingen(string.IsNullOrWhiteSpace(value) ? null : value.Trim()), Json));
    }

    private sealed record Instellingen(string? TweedeMap);

    /// <summary>De vrije ruimte (in bytes) op de schijf van een map; te vervangen in tests.</summary>
    internal Func<string, long> VrijeRuimte { get; set; } = map =>
    {
        try
        {
            return new DriveInfo(Path.GetFullPath(map)).AvailableFreeSpace;
        }
        catch (Exception fout) when (fout is IOException or UnauthorizedAccessException or ArgumentException)
        {
            // Niet te bepalen (bijv. een netwerkpad): dan geen controle vooraf; een volle schijf blijkt bij het schrijven.
            return long.MaxValue;
        }
    };

    /// <summary>Hoe groot de database nu is (met wat nog in het logbestand ernaast staat).</summary>
    public long Databasegrootte =>
        new[] { Database, Database + "-wal" }.Where(File.Exists).Sum(p => new FileInfo(p).Length);

    /// <summary>De ruimte die een nieuwe reservekopie nodig heeft: de database plus een marge.</summary>
    public long NodigVoorKopie => Databasegrootte + (Databasegrootte / 10) + (16L * 1024 * 1024);

    /// <summary>De vrije ruimte op de schijf met de reservekopieën (en de gegevens).</summary>
    public long Vrij => VrijeRuimte(Gegevensmap);

    /// <summary>
    /// Zorgt dat er <paramref name="nodig"/> bytes vrij zijn door zo nodig oude, vanzelf gemaakte kopieën weg te gooien,
    /// de oudste eerst. Wat altijd blijft: elke handmatige kopie, de nieuwste kopie van vóór een update, de nieuwste
    /// van vóór een terugzetting en de twee nieuwste dagelijkse. Geeft hoeveel er zijn opgeruimd.
    /// </summary>
    /// <param name="beschermd">Een kopie die hoe dan ook blijft (de kopie die wordt teruggezet).</param>
    /// <exception cref="OnvoldoendeSchijfruimteException">Ook daarna is er te weinig ruimte.</exception>
    public int MaakRuimte(long nodig, string waarvoor, string? beschermd = null)
    {
        lock (Slot)
        {
            return MaakRuimteZonderSlot(nodig, waarvoor, beschermd);
        }
    }

    private int MaakRuimteZonderSlot(long nodig, string waarvoor, string? beschermd)
    {
        var opgeruimd = 0;
        if (Vrij >= nodig)
        {
            return 0;
        }

        var lijst = Lijst();
        var misbaar = lijst.Where(k => k.Soort == Reservekopiesoort.Dagelijks).Skip(2)
            .Concat(lijst.Where(k => k.Soort == Reservekopiesoort.VoorUpdate).Skip(1))
            .Concat(lijst.Where(k => k.Soort == Reservekopiesoort.VoorTerugzetten).Skip(1))
            .Where(k => !Beschermd(k, beschermd))
            .OrderBy(k => k.Gemaakt)
            .ToList();
        foreach (var kopie in misbaar)
        {
            if (Vrij >= nodig)
            {
                break;
            }

            // Alleen hier: de kopie in de tweede map blijft staan (die staat buiten deze schijf, en is er juist voor).
            VerwijderZonderSlot(kopie, ookTweedeMap: false);
            opgeruimd++;
        }

        if (Vrij < nodig)
        {
            throw new OnvoldoendeSchijfruimteException(
                $"Er is te weinig vrije schijfruimte voor {waarvoor}: nodig {Grootte(nodig)}, vrij {Grootte(Vrij)}. Maak ruimte vrij op de schijf (of gooi oude handmatige reservekopieën weg) en probeer het opnieuw.");
        }

        return opgeruimd;
    }

    /// <summary>Een aantal bytes leesbaar, bijv. 1,2 GB.</summary>
    public static string Grootte(long bytes) => bytes >= 1024L * 1024 * 1024
        ? $"{(bytes / 1024.0 / 1024 / 1024).ToString("0.0", CultureInfo.GetCultureInfo("nl-NL"))} GB"
        : $"{Math.Max(1, bytes / 1024 / 1024).ToString(CultureInfo.GetCultureInfo("nl-NL"))} MB";

    private Instellingen LeesInstellingen()
    {
        var pad = Path.Combine(Gegevensmap, Instellingenbestand);
        try
        {
            return File.Exists(pad) ? JsonSerializer.Deserialize<Instellingen>(File.ReadAllText(pad)) ?? new(null) : new(null);
        }
        catch (JsonException)
        {
            return new(null);
        }
    }

    /// <summary>
    /// Maakt een reservekopie van de database met de backup van SQLite (een consistent beeld, ook als er een verbinding
    /// open is), controleert hem (integriteit, aantallen) en legt het controlegetal vast. Daarna ook naar de tweede map
    /// (lukt dat niet, dan staat het in de opmerking) en ruimt oude kopieën op. De kopie krijgt pas zijn naam als hij in
    /// orde is: gaat er iets mis (of wordt de app halverwege afgesloten), dan staat er geen halve kopie.
    /// </summary>
    /// <param name="beschermd">Een kopie die niet mag worden opgeruimd (de kopie die wordt teruggezet).</param>
    public Reservekopie Maak(Reservekopiesoort soort, string? opmerking = null, string? beschermd = null)
    {
        lock (Slot)
        {
            return MaakZonderSlot(soort, opmerking, beschermd);
        }
    }

    private Reservekopie MaakZonderSlot(Reservekopiesoort soort, string? opmerking, string? beschermd)
    {
        if (!File.Exists(Database))
        {
            throw new InvalidOperationException("Er is nog geen database om een reservekopie van te maken.");
        }

        Directory.CreateDirectory(Map);
        RuimRestenOp();

        // Eerst ruimte: past de kopie niet, dan gaan oude vanzelf gemaakte kopieën weg; past hij dan nog niet, dan niets doen.
        var opgeruimd = MaakRuimteZonderSlot(NodigVoorKopie, "een reservekopie", beschermd);
        if (opgeruimd > 0)
        {
            opmerking = $"{opmerking} {opgeruimd} oude {(opgeruimd == 1 ? "kopie" : "kopieën")} opgeruimd om ruimte te maken.".Trim();
        }

        var naam = Nieuwenaam(Soortnaam(soort));
        var doel = Path.Combine(Map, naam);
        var wording = doel + Bezig;
        try
        {
            try
            {
                using var bron = new SqliteConnection($"Data Source={Database};Mode=ReadOnly;Pooling=False");
                using var kopie = new SqliteConnection($"Data Source={wording};Pooling=False");
                bron.Open();
                kopie.Open();
                Kopieer(bron, kopie);

                // De database draait in WAL-modus en de kopie erft dat: dan kan een deel nog in een los -wal-bestand staan.
                // Terug naar een gewoon journaal schrijft alles in het ene bestand, zodat de kopie op zichzelf staat.
                using var opdracht = kopie.CreateCommand();
                opdracht.CommandText = "PRAGMA journal_mode = DELETE";
                opdracht.ExecuteNonQuery();
            }
            catch (Exception fout) when (fout is IOException || fout is SqliteException { SqliteErrorCode: 13 or 10 })
            {
                // De schijf liep vol (of gaf een schrijffout) tijdens het kopiëren.
                throw new OnvoldoendeSchijfruimteException(
                    $"De reservekopie is niet gelukt: de schijf is vol of niet te beschrijven ({fout.Message}). Er is geen kopie gemaakt; maak ruimte vrij en probeer het opnieuw.", fout);
            }

            VerwijderBijbestanden(wording);
            var (integer, migratie, boekingen, administraties) = Onderzoek(wording);
            if (!integer)
            {
                throw new InvalidOperationException("De reservekopie is niet in orde (integriteitscontrole); er is niets bewaard.");
            }

            var reservekopie = new Reservekopie(naam, soort, tijd.GetUtcNow(), new FileInfo(wording).Length, migratie, boekingen, administraties, Controlegetal(wording), opmerking);
            File.WriteAllText(Path.ChangeExtension(doel, ".json"), JsonSerializer.Serialize(reservekopie, Json));
            File.Move(wording, doel);
            reservekopie = NaarTweedeMap(reservekopie);
            RuimOpZonderSlot(beschermd);
            return reservekopie;
        }
        catch
        {
            // Geen halve kopie laten staan, wat er ook misging.
            SqliteConnection.ClearAllPools();
            if (!File.Exists(doel))
            {
                File.Delete(Path.ChangeExtension(doel, ".json"));
            }

            File.Delete(wording);
            VerwijderBijbestanden(wording);
            throw;
        }
    }

    /// <summary>Een nieuwe bestandsnaam in de map, met het moment en de soort.</summary>
    private string Nieuwenaam(string soortnaam)
    {
        var moment = tijd.GetLocalNow();
        var naam = $"administratie-{moment:yyyyMMdd-HHmmss}-{soortnaam}.db";
        for (var i = 2; File.Exists(Path.Combine(Map, naam)) || File.Exists(Path.Combine(Map, Path.ChangeExtension(naam, ".json"))); i++)
        {
            naam = $"administratie-{moment:yyyyMMdd-HHmmss}-{soortnaam}-{i}.db";
        }

        return naam;
    }

    /// <summary>
    /// Wat een afgebroken kopie achterliet (de app halverwege afgesloten): een kopie in wording, of een kopie zonder
    /// gegevens (.json). Die tellen nergens mee, maar nemen wel ruimte in.
    /// </summary>
    private void RuimRestenOp()
    {
        if (!Directory.Exists(Map))
        {
            return;
        }

        foreach (var pad in Directory.EnumerateFiles(Map, "administratie-*"))
        {
            var rest = pad.Contains(Bezig, StringComparison.Ordinal)
                || (pad.EndsWith(".db", StringComparison.Ordinal) && !File.Exists(Path.ChangeExtension(pad, ".json")));
            if (rest)
            {
                try
                {
                    File.Delete(pad);
                    VerwijderBijbestanden(pad);
                }
                catch (Exception fout) when (fout is IOException or UnauthorizedAccessException)
                {
                    // Nog open (bijv. door een virusscanner): de volgende keer.
                }
            }
        }
    }

    private Reservekopie NaarTweedeMap(Reservekopie kopie)
    {
        if (TweedeMap is not { } tweede)
        {
            return kopie;
        }

        try
        {
            Directory.CreateDirectory(tweede);
            File.Copy(Path.Combine(Map, kopie.Bestand), Path.Combine(tweede, kopie.Bestand), overwrite: true);
            File.Copy(Path.Combine(Map, Path.ChangeExtension(kopie.Bestand, ".json")), Path.Combine(tweede, Path.ChangeExtension(kopie.Bestand, ".json")), overwrite: true);
            return kopie;
        }
        catch (Exception fout) when (fout is IOException or UnauthorizedAccessException or NotSupportedException or ArgumentException)
        {
            var bijgewerkt = kopie with { Opmerking = $"{kopie.Opmerking} Niet naar de tweede map gekopieerd: {fout.Message}".Trim() };
            File.WriteAllText(Path.Combine(Map, Path.ChangeExtension(kopie.Bestand, ".json")), JsonSerializer.Serialize(bijgewerkt, Json));
            return bijgewerkt;
        }
    }

    /// <summary>Alle reservekopieën in de map, nieuwste eerst; een kopie zonder gegevens (.json) telt niet mee.</summary>
    public IReadOnlyList<Reservekopie> Lijst()
    {
        if (!Directory.Exists(Map))
        {
            return [];
        }

        var lijst = new List<Reservekopie>();
        foreach (var json in Directory.EnumerateFiles(Map, "*.json"))
        {
            try
            {
                if (JsonSerializer.Deserialize<Reservekopie>(File.ReadAllText(json)) is { } kopie && File.Exists(Path.Combine(Map, kopie.Bestand)))
                {
                    lijst.Add(kopie);
                }
            }
            catch (JsonException)
            {
                // Een beschadigd gegevensbestand: de kopie wordt niet aangeboden.
            }
        }

        return [.. lijst.OrderByDescending(k => k.Gemaakt)];
    }

    /// <summary>Klopt de kopie nog: hetzelfde controlegetal als bij het maken, en de integriteitscontrole van SQLite? Geeft de fout, of leeg.</summary>
    public string? Controleer(Reservekopie kopie)
    {
        ArgumentNullException.ThrowIfNull(kopie);
        var pad = Path.Combine(Map, Path.GetFileName(kopie.Bestand));
        if (!File.Exists(pad))
        {
            return $"Reservekopie {kopie.Bestand} bestaat niet meer.";
        }

        if (!string.Equals(Controlegetal(pad), kopie.Sha256, StringComparison.OrdinalIgnoreCase))
        {
            return $"Reservekopie {kopie.Bestand} is na het maken veranderd of beschadigd (het controlegetal klopt niet).";
        }

        try
        {
            return Onderzoek(pad).Integer ? null : $"Reservekopie {kopie.Bestand} is beschadigd (integriteitscontrole).";
        }
        catch (SqliteException fout)
        {
            return $"Reservekopie {kopie.Bestand} is beschadigd ({fout.Message}).";
        }
    }

    /// <summary>
    /// Gooit een reservekopie weg (alleen handmatige; de rest ruimt het pakket zelf op), ook die in de tweede map: die
    /// alleen als hij daar hetzelfde controlegetal heeft (een andere pc kan dezelfde map gebruiken).
    /// </summary>
    public void Verwijder(Reservekopie kopie)
    {
        lock (Slot)
        {
            VerwijderZonderSlot(kopie, ookTweedeMap: true);
        }
    }

    private void VerwijderZonderSlot(Reservekopie kopie, bool ookTweedeMap)
    {
        ArgumentNullException.ThrowIfNull(kopie);
        var pad = Path.Combine(Map, Path.GetFileName(kopie.Bestand));
        File.Delete(pad);
        File.Delete(Path.ChangeExtension(pad, ".json"));
        VerwijderBijbestanden(pad);
        if (ookTweedeMap && TweedeMap is { } tweede)
        {
            VerwijderUitTweedeMap(tweede, kopie);
        }
    }

    private static void VerwijderUitTweedeMap(string tweede, Reservekopie kopie)
    {
        try
        {
            var pad = Path.Combine(tweede, Path.GetFileName(kopie.Bestand));
            var json = Path.ChangeExtension(pad, ".json");
            if (!File.Exists(json)
                || JsonSerializer.Deserialize<Reservekopie>(File.ReadAllText(json)) is not { } daar
                || !string.Equals(daar.Sha256, kopie.Sha256, StringComparison.OrdinalIgnoreCase))
            {
                return;
            }

            File.Delete(pad);
            File.Delete(json);
        }
        catch (Exception fout) when (fout is IOException or UnauthorizedAccessException or NotSupportedException or ArgumentException or JsonException)
        {
            // Niet bereikbaar (bijv. een netwerkschijf die er nu niet is): dan blijft hij daar staan.
        }
    }

    /// <summary>Losse -wal-, -shm- en -journal-bestanden naast een kopie (van een kopie die nog in WAL-modus stond).</summary>
    private static void VerwijderBijbestanden(string pad)
    {
        foreach (var achtervoegsel in new[] { "-wal", "-shm", "-journal" })
        {
            File.Delete(pad + achtervoegsel);
        }
    }

    /// <summary>
    /// Bewaarschema: vóór een update de laatste 5, dagelijks de laatste 14 plus de eerste van elke maand een jaar lang,
    /// vóór terugzetten de laatste 3, handmatige altijd.
    /// </summary>
    public void RuimOp()
    {
        lock (Slot)
        {
            RuimOpZonderSlot(null);
        }
    }

    private void RuimOpZonderSlot(string? beschermd)
    {
        RuimRestenOp();
        var lijst = Lijst().Where(k => !Beschermd(k, beschermd)).ToList();
        var weg = new List<Reservekopie>();
        weg.AddRange(lijst.Where(k => k.Soort == Reservekopiesoort.VoorUpdate).Skip(5));
        weg.AddRange(lijst.Where(k => k.Soort == Reservekopiesoort.VoorTerugzetten).Skip(3));
        var dagelijks = lijst.Where(k => k.Soort == Reservekopiesoort.Dagelijks).ToList();
        var maandelijks = dagelijks.GroupBy(k => (k.Gemaakt.Year, k.Gemaakt.Month)).Select(g => g.MinBy(k => k.Gemaakt)!).Take(12).ToHashSet();
        weg.AddRange(dagelijks.Skip(14).Where(k => !maandelijks.Contains(k)));
        foreach (var kopie in weg)
        {
            VerwijderZonderSlot(kopie, ookTweedeMap: true);
        }
    }

    private static bool Beschermd(Reservekopie kopie, string? beschermd) =>
        beschermd is not null && string.Equals(Path.GetFileName(kopie.Bestand), Path.GetFileName(beschermd), StringComparison.OrdinalIgnoreCase);

    /// <summary>Is er de afgelopen 20 uur al een dagelijkse (of andere) kopie gemaakt?</summary>
    public bool DagelijkseNodig() =>
        !Lijst().Any(k => k.Soort != Reservekopiesoort.VoorTerugzetten && tijd.GetUtcNow() - k.Gemaakt < TimeSpan.FromHours(20));

    /// <summary>Zet een reservekopie klaar om bij de volgende start terug te zetten (dan is de database niet open).</summary>
    public string? PlanTerugzetten(Reservekopie kopie)
    {
        ArgumentNullException.ThrowIfNull(kopie);
        if (Controleer(kopie) is { } fout)
        {
            return fout;
        }

        File.WriteAllText(Path.Combine(Gegevensmap, Terugzetbestand), JsonSerializer.Serialize(kopie, Json));
        return null;
    }

    public Reservekopie? GeplandTerugzetten =>
        File.Exists(Path.Combine(Gegevensmap, Terugzetbestand)) ? JsonSerializer.Deserialize<Reservekopie>(File.ReadAllText(Path.Combine(Gegevensmap, Terugzetbestand))) : null;

    public void AnnuleerTerugzetten() => File.Delete(Path.Combine(Gegevensmap, Terugzetbestand));

    /// <summary>
    /// Bij het starten, vóór de database opengaat: staat er een reservekopie klaar, dan eerst een kopie van de huidige
    /// gegevens (<see cref="Reservekopiesoort.VoorTerugzetten"/>), daarna de reservekopie terug. De klaargezette kopie
    /// wordt daarbij nooit opgeruimd. Zijn de huidige gegevens beschadigd (dan lukt een gewone kopie niet), dan gaan ze
    /// als ruwe kopie opzij en wordt toch teruggezet: juist dan is terugzetten nodig. Klopt de reservekopie niet meer,
    /// of lukt het terugzetten niet, dan blijft alles zoals het was. Geeft wat er gebeurde, of leeg als er niets klaarstond.
    /// </summary>
    public string? VoerGeplandTerugzettenUit()
    {
        Reservekopie? kopie;
        try
        {
            kopie = GeplandTerugzetten;
        }
        catch (JsonException)
        {
            AnnuleerTerugzetten();
            return "Niet teruggezet: de klaargezette reservekopie is niet te lezen.";
        }

        if (kopie is null)
        {
            return null;
        }

        // Eerst weg: wat er ook gebeurt, bij de volgende start niet nog eens (geen lus van mislukte starts).
        AnnuleerTerugzetten();
        lock (Slot)
        {
            if (Controleer(kopie) is { } fout)
            {
                return $"Niet teruggezet: {fout}";
            }

            Ruwekopie? ruw = null;
            if (File.Exists(Database))
            {
                try
                {
                    MaakZonderSlot(Reservekopiesoort.VoorTerugzetten, $"vóór het terugzetten van {kopie.Bestand}", beschermd: kopie.Bestand);
                }
                catch (OnvoldoendeSchijfruimteException ruimte)
                {
                    // Zonder kopie van de huidige gegevens zetten we niets terug.
                    return $"Niet teruggezet: {ruimte.Message}";
                }
                catch (Exception beschadigd) when (beschadigd is SqliteException or InvalidOperationException)
                {
                    ruw = ZetOpzij(kopie.Bestand, beschadigd);
                }
            }

            var pad = Path.Combine(Map, kopie.Bestand);
            try
            {
                if (!File.Exists(pad))
                {
                    throw new FileNotFoundException($"Reservekopie {kopie.Bestand} bestaat niet meer.");
                }

                ZetBestandTerug(pad);
            }
            catch (Exception mislukt) when (mislukt is SqliteException or IOException or UnauthorizedAccessException)
            {
                ruw?.ZetTerug();
                return $"Niet teruggezet: {mislukt.Message}";
            }

            return $"Reservekopie van {kopie.Gemaakt.ToLocalTime():dd-MM-yyyy HH:mm} ({kopie.Bestand}) is teruggezet."
                + (ruw is null ? null : $" De beschadigde gegevens van daarvoor staan apart als {ruw.Bestand}.");
        }
    }

    /// <summary>De gegevens zoals ze op schijf stonden, opzij gezet (verplaatst, dus zonder extra ruimte).</summary>
    private sealed record Ruwekopie(string Database, string Bestand, string Pad)
    {
        /// <summary>Terug waar ze stonden (het terugzetten lukte niet).</summary>
        public void ZetTerug()
        {
            SqliteConnection.ClearAllPools();
            File.Delete(Database);
            foreach (var achtervoegsel in new[] { "", "-wal", "-shm" })
            {
                if (File.Exists(Pad + achtervoegsel))
                {
                    File.Move(Pad + achtervoegsel, Database + achtervoegsel, overwrite: true);
                }
            }

            File.Delete(Path.ChangeExtension(Pad, ".json"));
        }
    }

    /// <summary>
    /// De huidige gegevens zijn zo beschadigd dat er geen gewone kopie van te maken is: verplaats het bestand (met het
    /// logbestand ernaast) naar de reservekopieën, als <see cref="Reservekopiesoort.VoorTerugzetten"/> met een opmerking.
    /// </summary>
    private Ruwekopie ZetOpzij(string terugTeZetten, Exception oorzaak)
    {
        SqliteConnection.ClearAllPools();
        Directory.CreateDirectory(Map);
        var naam = Nieuwenaam("voor-terugzetten-beschadigd");
        var pad = Path.Combine(Map, naam);
        var grootte = new FileInfo(Database).Length;
        var controlegetal = Controlegetal(Database);
        foreach (var achtervoegsel in new[] { "", "-wal", "-shm" })
        {
            if (File.Exists(Database + achtervoegsel))
            {
                File.Move(Database + achtervoegsel, pad + achtervoegsel);
            }
        }

        var gegevens = new Reservekopie(naam, Reservekopiesoort.VoorTerugzetten, tijd.GetUtcNow(), grootte, null, 0, 0, controlegetal,
            $"Beschadigd, ruwe kopie vóór het terugzetten van {terugTeZetten} ({oorzaak.Message}).");
        File.WriteAllText(Path.ChangeExtension(pad, ".json"), JsonSerializer.Serialize(gegevens, Json));
        return new Ruwekopie(Database, naam, pad);
    }

    /// <summary>Zet een kopie over de database (met de SQLite-backup, dus ook de -wal en -shm kloppen daarna).</summary>
    internal void ZetBestandTerug(string kopie)
    {
        SqliteConnection.ClearAllPools();
        using var bron = new SqliteConnection($"Data Source={kopie};Mode=ReadOnly;Pooling=False");
        using var doel = new SqliteConnection($"Data Source={Database};Pooling=False");
        bron.Open();
        doel.Open();
        bron.BackupDatabase(doel);
    }

    /// <summary>Integriteitscontrole, laatste migratie en aantallen van een databasebestand.</summary>
    internal static (bool Integer, string? Migratie, long Boekingen, long Administraties) Onderzoek(string pad)
    {
        using var verbinding = new SqliteConnection($"Data Source={pad};Mode=ReadOnly;Pooling=False");
        verbinding.Open();
        var integer = string.Equals(Scalar(verbinding, "PRAGMA integrity_check") as string, "ok", StringComparison.Ordinal);
        return (integer,
            Bestaat(verbinding, "__EFMigrationsHistory") ? Scalar(verbinding, "SELECT MAX(\"MigrationId\") FROM \"__EFMigrationsHistory\"") as string : null,
            Bestaat(verbinding, "Boekingen") ? Convert.ToInt64(Scalar(verbinding, "SELECT COUNT(*) FROM \"Boekingen\""), CultureInfo.InvariantCulture) : 0,
            Bestaat(verbinding, "Administraties") ? Convert.ToInt64(Scalar(verbinding, "SELECT COUNT(*) FROM \"Administraties\""), CultureInfo.InvariantCulture) : 0);
    }

    private static bool Bestaat(SqliteConnection verbinding, string tabel)
    {
        using var opdracht = verbinding.CreateCommand();
        opdracht.CommandText = "SELECT COUNT(*) FROM sqlite_master WHERE type = 'table' AND name = $naam";
        opdracht.Parameters.AddWithValue("$naam", tabel);
        return Convert.ToInt64(opdracht.ExecuteScalar(), CultureInfo.InvariantCulture) > 0;
    }

    private static object? Scalar(SqliteConnection verbinding, string sql)
    {
        using var opdracht = verbinding.CreateCommand();
        opdracht.CommandText = sql;
        return opdracht.ExecuteScalar();
    }

    internal static string Controlegetal(string pad)
    {
        using var stroom = File.OpenRead(pad);
        return Convert.ToHexString(SHA256.HashData(stroom));
    }

    /// <summary>
    /// Kopieert de database. Schrijft er net iemand in (of ruimt SQLite het WAL-bestand op), dan is hij heel even
    /// vergrendeld (fout 5 of 6): dan even wachten en opnieuw, in plaats van de kopie te laten mislukken.
    /// </summary>
    internal static void Kopieer(SqliteConnection bron, SqliteConnection kopie)
    {
        for (var poging = 1; ; poging++)
        {
            try
            {
                bron.BackupDatabase(kopie);
                return;
            }
            catch (SqliteException fout) when (fout.SqliteErrorCode is 5 or 6 && poging < 10)
            {
                Thread.Sleep(100 * poging);
            }
        }
    }

    private static string Soortnaam(Reservekopiesoort soort) => soort switch
    {
        Reservekopiesoort.VoorUpdate => "voor-update",
        Reservekopiesoort.Dagelijks => "dagelijks",
        Reservekopiesoort.VoorTerugzetten => "voor-terugzetten",
        _ => "handmatig",
    };
}
