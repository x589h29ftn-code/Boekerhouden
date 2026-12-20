namespace Boekerhouden.App.Schermen.Gegevens;

/// <summary>
/// Verzonnen gegevens om de schermen te bekijken en te testen (alle namen en bedragen zijn verzonnen, zoals in
/// <c>tests/Fictief</c>). Eén klant met vier administraties, elk een andere combinatie van rol en werkwijze:
/// <list type="bullet">
/// <item>Bakkerij Voorbeeld B.V.: ondernemer, bank en bonnen (afschriften, bonnen toevoegen, privé meteen boeken);</item>
/// <item>Schildersbedrijf Voorbeeld: ondernemer, alleen uploaden;</item>
/// <item>Voorbeeld Vastgoed B.V.: alleen inzien (de bank alleen bekijken);</item>
/// <item>Lunchroom Het Plein: alleen aanleveren.</item>
/// </list>
/// De cijfers kloppen onderling: te ontvangen is de som van de open verkoopfacturen, de volledigheid volgt uit de
/// afschriften. Versturen, antwoorden, privé en berichten werken in het geheugen, per sessie; een verstuurde zending loopt
/// in een paar seconden door de standen zoals straks op de server. Weigert net als de API een administratie waarvan de
/// klant geen lid is, of waarvoor zijn rol of de werkwijze het niet toelaat.
/// </summary>
public sealed class Voorbeeldgegevens : IAppGegevens
{
    public static readonly Guid Bakkerij = Vast(1, 1);
    public static readonly Guid Schilder = Vast(1, 4);
    public static readonly Guid Vastgoed = Vast(1, 2);
    public static readonly Guid Lunchroom = Vast(1, 3);

    /// <summary>De zakelijke rekening van de bakkerij.</summary>
    public static readonly Guid BakkerijZakelijk = Vast(6, 1);

    private static readonly TimeSpan Wintertijd = TimeSpan.FromHours(1);

    private static readonly (string Relatie, decimal Bedrag, decimal Tarief)[] Herkenbaar =
    [
        ("Kantoorboekhandel Het Boek", 14.95m, 21m),
        ("Parkeergarage Centrum", 6.80m, 21m),
        ("Lunchroom De Zon", 18.40m, 9m),
    ];

    private readonly TimeProvider tijd;
    private readonly Dictionary<Guid, Set> sets;
    private readonly List<Toestel> toestellen;
    private int herkend;

    public Voorbeeldgegevens(TimeProvider tijd)
    {
        ArgumentNullException.ThrowIfNull(tijd);
        this.tijd = tijd;
        sets = new() { [Bakkerij] = MaakBakkerij(), [Schilder] = MaakSchilder(), [Vastgoed] = MaakVastgoed(), [Lunchroom] = MaakLunchroom() };
        toestellen =
        [
            new(Vast(9, 1), "iPhone van Jan", false, Moment(19, 12, 10, 2), Moment(19, 12, 10, 24), true),
            new(Vast(9, 2), "iPad van Jan", true, Moment(3, 9, 19, 30), Moment(14, 12, 20, 15), false),
        ];
    }

    public Task<Profiel> Profiel() => Task.FromResult(new Profiel("Jan de Vries", "JV", "jan@bakkerij.example", "Kantoor Voorbeeld"));

    public Task<IReadOnlyList<AppAdministratie>> Administraties() =>
        Task.FromResult<IReadOnlyList<AppAdministratie>>([.. sets.Values.Select(s => s.Administratie)]);

    public Task<Overzicht> Overzicht(Guid administratie)
    {
        var set = Open(administratie, a => Rechten.MagCijfers(a.Rol));
        var vandaag = Vandaag;
        var open = set.Facturen.Where(f => f.Open != 0).ToList();
        return Task.FromResult(set.Overzicht with
        {
            TeOntvangen = open.Sum(f => f.Open),
            TeOntvangenVervallen = open.Count(f => f.Stand(vandaag) == Factuurstand.Vervallen),
            TeBetalen = set.TeBetalen.Sum(p => p.Open),
            TeBetalenVervallen = set.TeBetalen.Count(p => p.Vervaldatum < vandaag),
        });
    }

    public Task<IReadOnlyList<Bankrekening>> Bankrekeningen(Guid administratie) =>
        Task.FromResult<IReadOnlyList<Bankrekening>>([.. Open(administratie, Rechten.ZietBank).Rekeningen]);

    public Task<IReadOnlyList<Bankmutatie>> Bankmutaties(Guid administratie, Guid rekening)
    {
        var set = Open(administratie, Rechten.ZietBank);
        return Task.FromResult<IReadOnlyList<Bankmutatie>>([.. set.Mutaties.Where(m => m.Rekening == rekening).OrderByDescending(m => m.Datum)]);
    }

    public Task<Bankmutatie> ZetPrive(Guid administratie, Guid mutatie, bool prive)
    {
        var set = Open(administratie, Rechten.MagBankAanvullen);
        var (index, m) = Mutatie(set, mutatie);
        if (m.Bedrag >= 0 || m.Stand is Mutatiestand.Gekoppeld or Mutatiestand.GeenBonNodig)
        {
            throw new InvalidOperationException("Alleen een afschrijving zonder bon kan privé zijn.");
        }

        set.Oorspronkelijk.TryAdd(m.Id, m.Stand == Mutatiestand.Prive ? Mutatiestand.BonOntbreekt : m.Stand);
        var nieuw = prive
            ? m with { Stand = Mutatiestand.Prive, Gekoppeld = set.Administratie.PriveMeteenBoeken ? "Privé, geboekt" : "Privé", Categorie = set.Administratie.PriveMeteenBoeken ? "Privéopnamen" : null }
            : m with { Stand = set.Oorspronkelijk[m.Id], Gekoppeld = null, Categorie = null };
        set.Mutaties[index] = nieuw;
        return Task.FromResult(nieuw);
    }

    public Task<Bankmutatie> ZetOpmerking(Guid administratie, Guid mutatie, string? opmerking)
    {
        var set = Open(administratie, Rechten.MagBankAanvullen);
        var (index, m) = Mutatie(set, mutatie);
        var nieuw = m with { Opmerking = string.IsNullOrWhiteSpace(opmerking) ? null : opmerking.Trim() };
        set.Mutaties[index] = nieuw;
        return Task.FromResult(nieuw);
    }

    /// <summary>
    /// Volgt uit de afschriften van de lopende maand: afschrijvingen die een bon nodig hebben (niet bankkosten,
    /// belastingen, lonen, eigen rekening, en niet wat nog binnen de wachttijd valt), en daarvan wat een bon heeft of
    /// privé is. Plus de betalingen van de maand die hier niet als regel staan.
    /// </summary>
    public Task<Volledigheid> Volledigheid(Guid administratie)
    {
        var set = Open(administratie, Rechten.ZietBank);
        var vandaag = Vandaag;
        var maand = set.Mutaties.Where(m => m.Bedrag < 0 && m.Datum.Year == vandaag.Year && m.Datum.Month == vandaag.Month
                                            && m.Stand is not (Mutatiestand.GeenBonNodig or Mutatiestand.Bezig)).ToList();
        var compleet = maand.Count(m => m.Stand is Mutatiestand.Gekoppeld or Mutatiestand.Prive);
        return Task.FromResult(new Volledigheid(Opmaak.Maandnaam(vandaag.Month), set.ExtraBetalingen + maand.Count, set.ExtraBetalingen + compleet));
    }

    public Task<IReadOnlyList<Vraag>> Vragen(Guid administratie)
    {
        var set = Open(administratie, _ => true);
        return Task.FromResult<IReadOnlyList<Vraag>>([.. set.Vragen]);
    }

    public Task Beantwoord(Guid administratie, Guid vraag, Antwoord antwoord)
    {
        ArgumentNullException.ThrowIfNull(antwoord);
        var set = Open(administratie, _ => true);
        var gevonden = set.Vragen.FirstOrDefault(v => v.Id == vraag) ?? throw new GeenToegangException("Deze vraag bestaat niet (meer).");
        set.Vragen.Remove(gevonden);
        var i = gevonden.Zending is { } zending ? set.Zendingen.FindIndex(z => z.Zending.Id == zending) : -1;
        if (i >= 0 && set.Zendingen[i].Zending.Stand == Zendingstand.Vraag)
        {
            // Beantwoord of opnieuw gefotografeerd: de zending ligt weer bij het kantoor.
            set.Zendingen[i] = set.Zendingen[i] with { Zending = set.Zendingen[i].Zending with { Stand = Zendingstand.Herkend, Melding = null } };
        }

        if (antwoord.Soort == Antwoordsoort.Bon)
        {
            set.Zendingen.Insert(0, new Zendingdata(Nieuw(Math.Max(1, antwoord.Paginas), Zendingsoort.Inkoop, antwoord.Tekst, null), tijd.GetTimestamp(), Herkenbaar[0]));
        }

        return Task.CompletedTask;
    }

    public Task<IReadOnlyList<Zending>> Zendingen(Guid administratie)
    {
        var set = Open(administratie, _ => true);
        return Task.FromResult<IReadOnlyList<Zending>>([.. set.Zendingen.Select(Stand)]);
    }

    public Task<Zending> Verstuur(Guid administratie, NieuweZending zending)
    {
        ArgumentNullException.ThrowIfNull(zending);
        var set = Open(administratie, a => Rechten.MagScannen(a.Rol));
        if (zending.Paginas is < 1 or > 20)
        {
            throw new ArgumentOutOfRangeException(nameof(zending), "Een zending heeft 1 tot 20 pagina's.");
        }

        var straks = Herkenbaar[herkend++ % Herkenbaar.Length];
        string? bij = null;
        if (zending.Mutatie is { } mutatie)
        {
            if (!Rechten.MagBankAanvullen(set.Administratie))
            {
                throw new GeenToegangException();
            }

            var (index, m) = Mutatie(set, mutatie);
            set.Oorspronkelijk.TryAdd(m.Id, m.Stand);
            set.Mutaties[index] = m with { Stand = Mutatiestand.Gekoppeld, Gekoppeld = "Bon toegevoegd", Categorie = Categorieen.GetValueOrDefault(m.Tegenpartij) };
            straks = (m.Tegenpartij, -m.Bedrag, 21m);
            bij = $"{m.Tegenpartij}, {Opmaak.Kort(m.Datum, Vandaag)}";
        }

        var data = new Zendingdata(Nieuw(zending.Paginas, zending.Soort, zending.Opmerking, bij), tijd.GetTimestamp(), straks);
        set.Zendingen.Insert(0, data);
        return Task.FromResult(Stand(data));
    }

    public Task<IReadOnlyList<Gesprek>> Gesprekken(Guid administratie)
    {
        var set = Open(administratie, _ => true);
        return Task.FromResult<IReadOnlyList<Gesprek>>([.. set.Gesprekken.OrderByDescending(g => g.Laatste?.Moment)]);
    }

    public Task<Gesprek> NieuwGesprek(Guid administratie, string onderwerp, string tekst, Koppeling? over, IReadOnlyList<string> bijlagen)
    {
        ArgumentNullException.ThrowIfNull(bijlagen);
        var set = Open(administratie, _ => true);
        if (string.IsNullOrWhiteSpace(onderwerp) || string.IsNullOrWhiteSpace(tekst))
        {
            throw new ArgumentException("Een vraag heeft een onderwerp en tekst.");
        }

        var gesprek = new Gesprek(Guid.NewGuid(), onderwerp.Trim(), Gespreksstand.WachtOpKantoor, "Anouk Bakker", "AB", over,
            [new Bericht(Guid.NewGuid(), true, "Jan de Vries", tijd.GetUtcNow(), tekst.Trim(), [.. bijlagen])], false);
        set.Gesprekken.Add(gesprek);
        return Task.FromResult(gesprek);
    }

    public Task<Bericht> Stuur(Guid administratie, Guid gesprek, string tekst)
    {
        var set = Open(administratie, _ => true);
        var index = set.Gesprekken.FindIndex(g => g.Id == gesprek);
        if (index < 0)
        {
            throw new GeenToegangException("Dit gesprek bestaat niet (meer).");
        }

        if (string.IsNullOrWhiteSpace(tekst))
        {
            throw new ArgumentException("Een bericht heeft tekst.", nameof(tekst));
        }

        var bericht = new Bericht(Guid.NewGuid(), true, "Jan de Vries", tijd.GetUtcNow(), tekst.Trim(), []);
        var oud = set.Gesprekken[index];
        set.Gesprekken[index] = oud with { Berichten = [.. oud.Berichten, bericht], Stand = Gespreksstand.WachtOpKantoor };
        return Task.FromResult(bericht);
    }

    public Task MarkeerGelezen(Guid administratie, Guid gesprek)
    {
        var set = Open(administratie, _ => true);
        var index = set.Gesprekken.FindIndex(g => g.Id == gesprek);
        if (index >= 0)
        {
            set.Gesprekken[index] = set.Gesprekken[index] with { Ongelezen = false };
        }

        return Task.CompletedTask;
    }

    public Task<IReadOnlyList<Verkoopfactuur>> Verkoopfacturen(Guid administratie)
    {
        var set = Open(administratie, a => Rechten.MagCijfers(a.Rol));
        return Task.FromResult<IReadOnlyList<Verkoopfactuur>>([.. set.Facturen.OrderByDescending(f => f.Nummer, StringComparer.Ordinal)]);
    }

    public Task<Openstaand> Openstaand(Guid administratie)
    {
        var set = Open(administratie, a => Rechten.MagCijfers(a.Rol));
        var teOntvangen = set.Facturen.Where(f => f.Open != 0).Select(f => new Openpost(f.Klant, f.Nummer, f.Datum, f.Vervaldatum, f.Open));
        return Task.FromResult(new Openstaand([.. teOntvangen.OrderBy(p => p.Vervaldatum)], [.. set.TeBetalen.OrderBy(p => p.Vervaldatum)]));
    }

    private Voorkeuren huidigeVoorkeuren = new();

    public Task<Voorkeuren> Voorkeuren() => Task.FromResult(huidigeVoorkeuren);

    public Task BewaarVoorkeuren(Voorkeuren voorkeuren)
    {
        ArgumentNullException.ThrowIfNull(voorkeuren);
        huidigeVoorkeuren = voorkeuren;
        return Task.CompletedTask;
    }

    public Task<IReadOnlyList<Toestel>> Toestellen() => Task.FromResult<IReadOnlyList<Toestel>>([.. toestellen]);

    public Task Ontkoppel(Guid toestel)
    {
        var gevonden = toestellen.FirstOrDefault(t => t.Id == toestel) ?? throw new GeenToegangException("Dit toestel bestaat niet (meer).");
        toestellen.Remove(gevonden);
        return Task.CompletedTask;
    }

    private DateOnly Vandaag => DateOnly.FromDateTime(Opmaak.Lokaal(tijd.GetUtcNow()).DateTime);

    /// <summary>De gegevens van een administratie waarvan de klant lid is en waarvoor rol en werkwijze het toelaten; anders geweigerd.</summary>
    private Set Open(Guid administratie, Func<AppAdministratie, bool> mag) =>
        sets.TryGetValue(administratie, out var set) && mag(set.Administratie) ? set : throw new GeenToegangException();

    private static (int Index, Bankmutatie Mutatie) Mutatie(Set set, Guid mutatie)
    {
        var index = set.Mutaties.FindIndex(m => m.Id == mutatie);
        return index < 0 ? throw new GeenToegangException("Deze betaling bestaat niet.") : (index, set.Mutaties[index]);
    }

    private Zending Nieuw(int paginas, Zendingsoort soort, string? opmerking, string? bij)
    {
        var nu = tijd.GetUtcNow();
        return new Zending(Guid.NewGuid(), nu, paginas, soort, string.IsNullOrWhiteSpace(opmerking) ? null : opmerking.Trim(),
            Zendingstand.Versturen, 0, null, null, null, null, [], null, [new Standmoment(Zendingstand.Versturen, nu)], bij);
    }

    /// <summary>
    /// Een verstuurde zending loopt na het versturen door de standen, zoals op de server: versturen (in stukken),
    /// ontvangen, herkend en geboekt.
    /// </summary>
    private Zending Stand(Zendingdata data)
    {
        if (data.Gestart is not { } start || data.Straks is not { } straks)
        {
            return data.Zending;
        }

        var verstreken = tijd.GetElapsedTime(start).TotalSeconds;
        var z = data.Zending;
        var nu = tijd.GetUtcNow();
        if (verstreken < 1.8)
        {
            return z with { Voortgang = (int)Math.Clamp(verstreken / 1.8 * 100, 4, 99) };
        }

        var verloop = new List<Standmoment> { z.Verloop[0], new(Zendingstand.Ontvangen, nu) };
        if (verstreken < 3)
        {
            return z with { Stand = Zendingstand.Ontvangen, Voortgang = 100, Verloop = verloop };
        }

        var btw = Math.Round(straks.Bedrag * straks.Tarief / (100 + straks.Tarief), 2, MidpointRounding.AwayFromZero);
        verloop.Add(new(Zendingstand.Herkend, nu));
        var herkend = z with
        {
            Stand = Zendingstand.Herkend,
            Voortgang = 100,
            Relatie = straks.Relatie,
            Datum = DateOnly.FromDateTime(Opmaak.Lokaal(z.Verstuurd).DateTime),
            Bedrag = straks.Bedrag,
            Geboekt = z.Gekozen,
            Btw = [new Btwregel(straks.Tarief, btw)],
            Verloop = verloop,
        };
        return verstreken < 4.5 ? herkend : herkend with { Stand = Zendingstand.Geboekt, Verloop = [.. verloop, new(Zendingstand.Geboekt, nu)] };
    }

    private static Guid Vast(int soort, int nummer) => new(nummer, (short)soort, 0, 0, 0, 0, 0, 0, 0, 0, 0);

    private static DateTimeOffset Moment(int dag, int maand, int uur, int minuut) => new(2026, maand, dag, uur, minuut, 0, Wintertijd);

    private static DateOnly D(int dag, int maand, int jaar = 2026) => new(jaar, maand, dag);

    private static List<Standmoment> Verloop(DateTimeOffset verstuurd, Zendingstand tot)
    {
        var standen = new List<Standmoment> { new(Zendingstand.Versturen, verstuurd), new(Zendingstand.Ontvangen, verstuurd.AddSeconds(2)) };
        if (tot is Zendingstand.Herkend or Zendingstand.Geboekt or Zendingstand.Vraag)
        {
            standen.Add(new(Zendingstand.Herkend, verstuurd.AddSeconds(9)));
        }

        if (tot == Zendingstand.Geboekt)
        {
            standen.Add(new(Zendingstand.Geboekt, verstuurd.AddSeconds(12)));
        }

        if (tot == Zendingstand.Vraag)
        {
            standen.Add(new(Zendingstand.Vraag, verstuurd.AddSeconds(10)));
        }

        return standen;
    }

    private static Zendingdata Klaar(int nummer, DateTimeOffset verstuurd, int paginas, Zendingsoort gekozen, string? opmerking,
        Zendingstand stand, string? relatie, decimal? bedrag, decimal tarief, string? melding = null, string? bij = null)
    {
        IReadOnlyList<Btwregel> btw = bedrag is { } b ? [new(tarief, Math.Round(b * tarief / (100 + tarief), 2, MidpointRounding.AwayFromZero))] : [];
        return new(new Zending(Vast(3, nummer), verstuurd, paginas, gekozen, opmerking, stand, 100, relatie,
            relatie is null ? null : DateOnly.FromDateTime(verstuurd.DateTime), bedrag, relatie is null ? null : gekozen, btw, melding, Verloop(verstuurd, stand), bij), null, null);
    }

    /// <summary>
    /// Een verzonnen bankmutatie. De soort (pin, iDEAL, ontvangst, ...) en de tijd volgen uit de omschrijving zoals op
    /// een afschrift; de categorie is de rekening waarop hij geboekt is (leeg zolang hij dat niet is).
    /// </summary>
    private static Bankmutatie M(int nummer, Guid rekening, DateOnly datum, string tegenpartij, string omschrijving, decimal bedrag, Mutatiestand stand, string? gekoppeld = null, string? opmerking = null)
    {
        var soort = omschrijving.StartsWith("Pinbetaling", StringComparison.Ordinal) ? Transactiesoort.Pin
            : omschrijving.StartsWith("Geldopname", StringComparison.Ordinal) ? Transactiesoort.Opname
            : omschrijving.StartsWith("iDEAL", StringComparison.Ordinal) ? Transactiesoort.Ideal
            : gekoppeld == "Eigen rekening" ? Transactiesoort.EigenRekening
            : gekoppeld == "Rente" ? Transactiesoort.Rente
            : gekoppeld == "Bankkosten" ? Transactiesoort.Kosten
            : gekoppeld == "Loonheffing" ? Transactiesoort.Belasting
            : gekoppeld == "Lonen" ? Transactiesoort.Lonen
            : bedrag > 0 ? Transactiesoort.Ontvangst
            : Transactiesoort.Overboeking;
        var tijd = System.Text.RegularExpressions.Regex.Match(omschrijving, @"\b(\d{2}):(\d{2})\b") is { Success: true } t
            ? new TimeOnly(int.Parse(t.Groups[1].Value, System.Globalization.CultureInfo.InvariantCulture), int.Parse(t.Groups[2].Value, System.Globalization.CultureInfo.InvariantCulture))
            : (TimeOnly?)null;
        var categorie = stand switch
        {
            Mutatiestand.BonOntbreekt or Mutatiestand.Bezig => null,
            Mutatiestand.Prive => "Privéopnamen",
            _ when bedrag > 0 && soort == Transactiesoort.Ontvangst => "Debiteuren",
            _ => Categorieen.GetValueOrDefault(tegenpartij) ?? gekoppeld,
        };
        var iban = soort is Transactiesoort.Pin or Transactiesoort.Opname ? null : "NL00 VOOR 0000 0000 00";
        return new(Vast(7, nummer), rekening, datum, tegenpartij, iban, omschrijving, bedrag, stand, gekoppeld, opmerking, soort, tijd, categorie);
    }

    /// <summary>Waar de verzonnen betalingen geboekt zijn (de rekening in het rekeningschema).</summary>
    private static readonly Dictionary<string, string> Categorieen = new(StringComparer.Ordinal)
    {
        ["Meelfabriek De Molen"] = "Inkoop grondstoffen",
        ["Zuivel Noord"] = "Inkoop grondstoffen",
        ["Supermarkt Buurtwinkel"] = "Kantinekosten",
        ["Elektronica Centrum"] = "Inventaris",
        ["Kantoorboekhandel Het Boek"] = "Kantoorbenodigdheden",
        ["Bouwmarkt De Hamer"] = "Klein onderhoud",
        ["Voorbeeld Vastgoed B.V."] = "Huur bedrijfspand",
        ["Dakwerken Hoog"] = "Onderhoud panden",
    };

    private static Set MaakBakkerij()
    {
        var omzet2026 = new[] { 29850m, 31200m, 34600m, 33900m, 36800m, 35200m, 33100m, 30900m, 35400m, 37800m, 39600m, 33968.55m };
        var omzet2025 = new[] { 28100m, 29400m, 31900m, 32800m, 34100m, 33400m, 31800m, 29900m, 33100m, 35200m, 37400m, 48900m };
        var overzicht = new Overzicht(
            D(18, 12),
            [new("Zakelijke rekening", "NL00 VOOR 0123 4567 89", 45102.37m), new("Spaarrekening", "NL00 VOOR 0987 6543 21", 3112.90m), new("Kas", "", 486.50m)],
            [31200m, 33850m, 29400m, 35100m, 38900m, 36200m, 41800m, 39500m, 43900m, 46200m, 44800m, 48701.77m],
            "4e kwartaal", 3214.40m, D(31, 1, 2027),
            omzet2026.Sum(), 373377.12m, 34712.80m,
            [.. omzet2026.Select((o, i) => new Maandomzet(i + 1, o, omzet2025[i]))],
            0, 0, 0, 0);

        var set = new Set(new AppAdministratie(Bakkerij, "Bakkerij Voorbeeld B.V.", "B.V.", Klantrol.Ondernemer, Werkwijze.BankEnBonnen, PriveMeteenBoeken: true), overzicht)
        {
            ExtraBetalingen = 32,
        };
        var spaar = Vast(6, 2);
        set.Rekeningen.AddRange(
        [
            new(BakkerijZakelijk, "Zakelijke rekening", "NL00 VOOR 0123 4567 89", 45102.37m, D(18, 12)),
            new(spaar, "Spaarrekening", "NL00 VOOR 0987 6543 21", 3112.90m, D(18, 12)),
        ]);
        var z = BakkerijZakelijk;
        set.Mutaties.AddRange(
        [
            M(1, z, D(18, 12), "Tankstation Rijksweg", "Pinbetaling 18-12-2026 07:41, pas 042", -61.20m, Mutatiestand.Bezig),
            M(2, z, D(18, 12), "Supermarkt Buurtwinkel", "Pinbetaling 18-12-2026 17:38, pas 042", -23.80m, Mutatiestand.Gekoppeld, "Bon"),
            M(3, z, D(18, 12), "Catering Van Dam", "Factuur 20260143 deelbetaling", 2000.00m, Mutatiestand.Gekoppeld, "Factuur 20260143"),
            M(4, z, D(17, 12), "Meelfabriek De Molen", "Factuur 2026-8710", -1986.40m, Mutatiestand.Gekoppeld, "Factuur 2026-8710"),
            M(5, z, D(16, 12), "Belastingdienst", "Loonheffing november, kenmerk 1234567890", -1204.00m, Mutatiestand.GeenBonNodig, "Loonheffing"),
            M(6, z, D(15, 12), "Bank", "Kosten zakelijk pakket november", -18.45m, Mutatiestand.GeenBonNodig, "Bankkosten"),
            M(7, z, D(12, 12), "Bouwmarkt De Hamer", "Pinbetaling 12-12-2026 14:32, pas 042", -86.45m, Mutatiestand.BonOntbreekt),
            M(8, z, D(12, 12), "Salarissen", "Nettolonen november", -8450.00m, Mutatiestand.GeenBonNodig, "Lonen"),
            M(9, z, D(11, 12), "Elektronica Centrum", "iDEAL bestelling 30417", -1149.00m, Mutatiestand.Gekoppeld, "Factuur 2026-30417"),
            M(10, z, D(10, 12), "Café Om de Hoek", "Factuur 20260141", 638.74m, Mutatiestand.Gekoppeld, "Factuur 20260141"),
            M(11, z, D(9, 12), "Tankstation Rijksweg", "Pinbetaling 09-12-2026 07:58, pas 042", -74.30m, Mutatiestand.BonOntbreekt),
            M(12, z, D(8, 12), "Zuivel Noord", "Factuur 55010", -1102.15m, Mutatiestand.Gekoppeld, "Factuur 55010"),
            M(13, z, D(6, 12), "Spaarrekening", "Naar eigen spaarrekening", -2500.00m, Mutatiestand.GeenBonNodig, "Eigen rekening"),
            M(14, z, D(5, 12), "Zorgcentrum Lindenhof", "Factuur 20260140", 2496.10m, Mutatiestand.Gekoppeld, "Factuur 20260140"),
            M(15, z, D(4, 12), "Hotel Voorbeeldhof", "Factuur 20260142", 1874.80m, Mutatiestand.Gekoppeld, "Factuur 20260142"),
            M(16, z, D(3, 12), "Webwinkel Kantoorartikelen", "iDEAL bestelling 4471-2209", -129.95m, Mutatiestand.BonOntbreekt),
            M(17, z, D(2, 12), "Restaurant Het Anker", "Factuur 20260139", 1304.19m, Mutatiestand.Gekoppeld, "Factuur 20260139"),
            M(18, z, D(2, 12), "Geldautomaat Centrum", "Geldopname 02-12-2026 18:05, pas 042", -250.00m, Mutatiestand.Prive, "Privé, geboekt"),
            M(19, z, D(1, 12), "Voorbeeld Vastgoed B.V.", "Huur december, factuur 20260034", -4950.00m, Mutatiestand.Gekoppeld, "Factuur 20260034"),
            M(20, z, D(29, 11), "Kantoorboekhandel Het Boek", "Pinbetaling 29-11-2026 11:20, pas 042", -14.95m, Mutatiestand.Gekoppeld, "Bon"),
            M(21, z, D(28, 11), "Bank", "Rente november", 0.84m, Mutatiestand.GeenBonNodig, "Rente"),
            M(22, z, D(27, 11), "Bouwmarkt De Hamer", "Pinbetaling 27-11-2026 16:02, pas 042", -45.10m, Mutatiestand.Gekoppeld, "Bon", "Kitpistool voor de bakkerij"),
            M(23, spaar, D(6, 12), "Zakelijke rekening", "Van eigen zakelijke rekening", 2500.00m, Mutatiestand.GeenBonNodig, "Eigen rekening"),
            M(24, spaar, D(30, 11), "Bank", "Rente november", 3.12m, Mutatiestand.GeenBonNodig, "Rente"),
        ]);
        set.Facturen.AddRange(
        [
            new("20260148", "Hotel Voorbeeldhof", D(16, 12), D(30, 12), 1840.00m, 165.60m, 0),
            new("20260147", "Café Om de Hoek", D(12, 12), D(26, 12), 612.50m, 55.13m, 0),
            new("20260146", "Zorgcentrum Lindenhof", D(5, 12), D(19, 12), 2350.00m, 211.50m, 0),
            new("20260145", "Kantine Sportpark Noord", D(28, 11), D(12, 12), 745.80m, 67.12m, 0),
            new("20260144", "Restaurant Het Anker", D(21, 11), D(5, 12), 1288.00m, 115.92m, 0),
            new("20260143", "Catering Van Dam", D(14, 11), D(28, 11), 3965.00m, 356.85m, 2000.00m),
            new("20260142", "Hotel Voorbeeldhof", D(14, 11), D(28, 11), 1720.00m, 154.80m, 1874.80m),
            new("20260141", "Café Om de Hoek", D(7, 11), D(21, 11), 586.00m, 52.74m, 638.74m),
            new("20260140", "Zorgcentrum Lindenhof", D(31, 10), D(14, 11), 2290.00m, 206.10m, 2496.10m),
            new("20260139", "Restaurant Het Anker", D(24, 10), D(7, 11), 1196.50m, 107.69m, 1304.19m),
        ]);
        set.TeBetalen.AddRange(
        [
            new("Meelfabriek De Molen", "2026-8812", D(10, 12), D(24, 12), 2486.30m),
            new("Zuivel Noord", "55120", D(8, 12), D(22, 12), 812.44m),
            new("Energie Voorbeeld", "2026-11-0042", D(1, 12), D(15, 12), 1131.75m),
            new("Verpakking & Co", "V-10988", D(11, 12), D(10, 1, 2027), 564.62m),
        ]);
        set.Vragen.AddRange(
        [
            new(Vast(2, 6), Vraagsoort.Zakelijk, "Zakelijk of privé?", "Is deze laptop voor de zaak? Dan zet ik hem bij de inventaris.",
                "Anouk Bakker", "AB", Moment(18, 12, 16, 5), Vast(3, 7), new("Inkoopfactuur", "Elektronica Centrum, 2026-30417", 1149.00m)),
            new(Vast(2, 4), Vraagsoort.Onleesbaar, "Bon niet te lezen", "De foto is te donker. Wil je de bon opnieuw fotograferen?",
                "Sifer", "S", Moment(16, 12, 8, 16), Vast(3, 4)),
        ]);
        set.Zendingen.AddRange(
        [
            Klaar(1, Moment(19, 12, 9, 12), 2, Zendingsoort.Inkoop, null, Zendingstand.Herkend, "Bakkersgroothandel Zuid", 642.18m, 21m),
            Klaar(2, Moment(18, 12, 17, 40), 1, Zendingsoort.Inkoop, null, Zendingstand.Geboekt, "Supermarkt Buurtwinkel", 23.80m, 9m, bij: "Supermarkt Buurtwinkel, 18 dec"),
            Klaar(3, Moment(17, 12, 11, 2), 1, Zendingsoort.Verkoop, null, Zendingstand.Geboekt, "Hotel Voorbeeldhof", 2005.60m, 9m),
            Klaar(4, Moment(16, 12, 8, 15), 1, Zendingsoort.Inkoop, null, Zendingstand.Vraag, null, null, 0, "Te donker om te lezen"),
            Klaar(5, Moment(15, 12, 13, 20), 1, Zendingsoort.Inkoop, "Lunch met leverancier, privé betaald", Zendingstand.Geboekt, "Restaurant Het Anker", 48.50m, 9m),
            Klaar(6, Moment(12, 12, 15, 48), 2, Zendingsoort.Inkoop, null, Zendingstand.Geboekt, "Drukkerij Voorbeeld", 365.42m, 21m),
            Klaar(7, Moment(11, 12, 18, 2), 1, Zendingsoort.Inkoop, null, Zendingstand.Vraag, "Elektronica Centrum", 1149.00m, 21m, "Zakelijk of privé?"),
        ]);
        set.Gesprekken.AddRange(
        [
            new(Vast(4, 1), "Investering nieuwe oven", Gespreksstand.WachtOpKlant, "Anouk Bakker", "AB",
                new("Inkoopfactuur", "Bakkerijtechniek Oost, 2026-1187", 18755.00m),
                [
                    new(Vast(5, 1), true, "Jan de Vries", Moment(16, 12, 9, 40), "Ik heb vorige week een nieuwe oven gekocht. Kan ik daar dit jaar nog iets mee voor de belasting?", ["Factuur oven.pdf"]),
                    new(Vast(5, 2), false, "Anouk Bakker", Moment(16, 12, 14, 22), "Ja: omdat je de oven in 2026 hebt gekocht, telt hij mee voor de investeringsaftrek over dit jaar. Ik zet hem bij de vaste activa.", []),
                    new(Vast(5, 3), false, "Anouk Bakker", Moment(18, 12, 9, 5), "Is de oude oven verkocht of ingeruild? Dan boek ik dat er meteen bij.", []),
                ],
                true),
            new(Vast(4, 2), "Deelbetaling Catering Van Dam", Gespreksstand.WachtOpKantoor, "Anouk Bakker", "AB",
                new("Verkoopfactuur", "Catering Van Dam, 20260143", 4321.85m),
                [
                    new(Vast(5, 4), true, "Jan de Vries", Moment(18, 12, 10, 5), "Van Dam heeft € 2.000 van deze factuur betaald. De rest volgt in januari, is dat goed zo?", []),
                ],
                false),
            new(Vast(4, 3), "Btw 3e kwartaal", Gespreksstand.Afgerond, "Anouk Bakker", "AB", null,
                [
                    new(Vast(5, 5), true, "Jan de Vries", Moment(28, 10, 8, 50), "Moet ik de btw over het 3e kwartaal zelf betalen?", []),
                    new(Vast(5, 6), false, "Anouk Bakker", Moment(28, 10, 11, 15), "De aangifte is ingediend. Maak € 2.870 over vóór 31 oktober, met het betalingskenmerk uit de brief.", []),
                    new(Vast(5, 7), true, "Jan de Vries", Moment(29, 10, 7, 45), "Is gedaan, dank je.", []),
                ],
                false),
        ]);
        return set;
    }

    private static Set MaakSchilder()
    {
        var omzet2026 = new[] { 9800m, 11200m, 14600m, 17900m, 19400m, 21800m, 16200m, 12900m, 18700m, 17300m, 13600m, 8420m };
        var omzet2025 = new[] { 9100m, 10400m, 13900m, 16200m, 18700m, 20100m, 15800m, 12100m, 17400m, 16900m, 12800m, 9900m };
        var overzicht = new Overzicht(
            D(17, 12),
            [new("Zakelijke rekening", "NL00 VOOR 0444 5555 66", 18930.41m)],
            [12100m, 13400m, 15200m, 17800m, 21300m, 24600m, 22100m, 19800m, 21900m, 23400m, 20700m, 18930.41m],
            "4e kwartaal", 2611.70m, D(31, 1, 2027),
            omzet2026.Sum(), 112460.35m, 59870.10m,
            [.. omzet2026.Select((o, i) => new Maandomzet(i + 1, o, omzet2025[i]))],
            0, 0, 0, 0);
        var set = new Set(new AppAdministratie(Schilder, "Schildersbedrijf Voorbeeld", "Eenmanszaak", Klantrol.Ondernemer, Werkwijze.AlleenUploaden, PriveMeteenBoeken: false), overzicht);
        set.Facturen.AddRange(
        [
            new("2026-061", "Woningstichting Voorbeeld", D(10, 12), D(24, 12), 4200.00m, 882.00m, 0),
            new("2026-060", "Familie Jansen", D(2, 12), D(16, 12), 1650.00m, 346.50m, 0),
            new("2026-059", "Tandartspraktijk De Kroon", D(20, 11), D(4, 12), 2380.00m, 499.80m, 2879.80m),
        ]);
        set.TeBetalen.Add(new("Verfgroothandel Kleur", "VK-88102", D(5, 12), D(4, 1, 2027), 1318.66m));
        set.Vragen.Add(new(Vast(2, 7), Vraagsoort.Vrij, "Steigerhuur november", "Ik zie een betaling aan Steigerverhuur Noord, maar nog geen factuur. Heb je die?",
            "Anouk Bakker", "AB", Moment(17, 12, 14, 40), null, new("Betaling", "Steigerverhuur Noord, 30 nov", 786.50m)));
        set.Zendingen.AddRange(
        [
            Klaar(21, Moment(18, 12, 16, 30), 1, Zendingsoort.Inkoop, "Verf voor project Jansen", Zendingstand.Geboekt, "Verfgroothandel Kleur", 312.70m, 21m),
            Klaar(22, Moment(15, 12, 8, 10), 1, Zendingsoort.Verkoop, null, Zendingstand.Geboekt, "Woningstichting Voorbeeld", 5082.00m, 21m),
        ]);
        return set;
    }

    private static Set MaakVastgoed()
    {
        var huur2026 = Enumerable.Repeat(15400m, 11).Append(16000m).ToArray();
        var huur2025 = Enumerable.Repeat(14900m, 12).ToArray();
        var overzicht = new Overzicht(
            D(18, 12),
            [new("Zakelijke rekening", "NL00 VOOR 0555 1234 00", 61240.88m)],
            [41200m, 43100m, 44950m, 39800m, 41700m, 43600m, 45500m, 47300m, 49200m, 51100m, 53000m, 61240.88m],
            "4e kwartaal", 0, D(31, 1, 2027),
            huur2026.Sum(), 97350.20m, 84220.65m,
            [.. huur2026.Select((o, i) => new Maandomzet(i + 1, o, huur2025[i]))],
            0, 0, 0, 0);
        var set = new Set(new AppAdministratie(Vastgoed, "Voorbeeld Vastgoed B.V.", "B.V.", Klantrol.AlleenInzien, Werkwijze.BankEnBonnen), overzicht)
        {
            ExtraBetalingen = 6,
        };
        var r = Vast(6, 3);
        set.Rekeningen.Add(new(r, "Zakelijke rekening", "NL00 VOOR 0555 1234 00", 61240.88m, D(18, 12)));
        set.Mutaties.AddRange(
        [
            M(31, r, D(15, 12), "Dakwerken Hoog", "Factuur 2026-412", -2420.00m, Mutatiestand.Gekoppeld, "Factuur 2026-412"),
            M(32, r, D(15, 12), "Bank", "Kosten zakelijk pakket november", -12.50m, Mutatiestand.GeenBonNodig, "Bankkosten"),
            M(33, r, D(2, 12), "Kapsalon Knip", "Huur december", 1850.00m, Mutatiestand.Gekoppeld, "Factuur 20260035"),
            M(34, r, D(1, 12), "Bakkerij Voorbeeld B.V.", "Huur december, factuur 20260034", 4950.00m, Mutatiestand.Gekoppeld, "Factuur 20260034"),
        ]);
        set.Facturen.AddRange(
        [
            new("20260036", "Winkelcentrum Voorbeeld", D(1, 12), D(15, 12), 9200.00m, 0, 0),
            new("20260035", "Kapsalon Knip", D(1, 12), D(15, 12), 1850.00m, 0, 1850.00m),
            new("20260034", "Bakkerij Voorbeeld B.V.", D(1, 12), D(15, 12), 4950.00m, 0, 4950.00m),
        ]);
        set.TeBetalen.Add(new("Gemeente Voorbeeld", "OZB-2026-2", D(30, 11), D(31, 12), 1240.00m));
        set.Gesprekken.Add(new(Vast(4, 4), "Jaarrekening 2025", Gespreksstand.Afgerond, "Anouk Bakker", "AB", null,
        [
            new(Vast(5, 8), false, "Anouk Bakker", Moment(2, 6, 10, 0), "De jaarrekening 2025 is klaar. Je vindt hem bij de documenten.", ["Jaarrekening 2025.pdf"]),
            new(Vast(5, 9), true, "Jan de Vries", Moment(2, 6, 12, 30), "Mooi, dank je.", []),
        ], false));
        return set;
    }

    private static Set MaakLunchroom()
    {
        var set = new Set(new AppAdministratie(Lunchroom, "Lunchroom Het Plein", "Vof", Klantrol.AlleenAanleveren, Werkwijze.AlleenUploaden), null);
        set.Zendingen.AddRange(
        [
            Klaar(11, Moment(18, 12, 7, 5), 1, Zendingsoort.Inkoop, null, Zendingstand.Geboekt, "Groothandel Vers", 186.20m, 9m),
            Klaar(12, Moment(16, 12, 6, 50), 1, Zendingsoort.Inkoop, "Contant betaald", Zendingstand.Geboekt, "Markthandel Fruit", 34.75m, 9m),
        ]);
        return set;
    }

    /// <summary>Een zending met, zolang hij nog door de standen loopt, het moment van versturen en wat er straks herkend wordt.</summary>
    private sealed record Zendingdata(Zending Zending, long? Gestart, (string Relatie, decimal Bedrag, decimal Tarief)? Straks);

    private sealed class Set(AppAdministratie administratie, Overzicht? overzicht)
    {
        public AppAdministratie Administratie { get; } = administratie;

        public Overzicht Overzicht => overzicht ?? throw new GeenToegangException();

        public List<Bankrekening> Rekeningen { get; } = [];

        public List<Bankmutatie> Mutaties { get; } = [];

        /// <summary>De stand van een mutatie vóór de klant er iets mee deed (voor ongedaan maken).</summary>
        public Dictionary<Guid, Mutatiestand> Oorspronkelijk { get; } = [];

        /// <summary>Afschrijvingen van de lopende maand met een bon, die hier niet als regel staan.</summary>
        public int ExtraBetalingen { get; init; }

        public List<Verkoopfactuur> Facturen { get; } = [];

        public List<Openpost> TeBetalen { get; } = [];

        public List<Vraag> Vragen { get; } = [];

        public List<Zendingdata> Zendingen { get; } = [];

        public List<Gesprek> Gesprekken { get; } = [];
    }
}
