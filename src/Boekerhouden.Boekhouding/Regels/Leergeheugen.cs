using Boekerhouden.Boekhouding.Relaties;

namespace Boekerhouden.Boekhouding.Regels;

/// <summary>Een keuze van de gebruiker: grootboekrekening en btw-code.</summary>
public sealed record Keuze(string Rekeningnummer, string? BtwCode);

/// <summary>
/// Een bevestigde verwerking: de keuze, met wat er op de factuur of mutatie stond. Daaraan herkent het pakket later
/// een afwijking.
/// </summary>
/// <param name="Bedrag">Het totaal inclusief btw, of leeg als dat onbekend is.</param>
/// <param name="Postcodes">De (Nederlandse) postcodes op de factuur, of leeg als dat onbekend is.</param>
/// <param name="Omschrijving">Het sjabloon voor de omschrijving van de boeking (met variabelen), als de gebruiker dat gebruikte.</param>
/// <param name="Woorden">Bij de bank: de woorden van de omschrijving, om soorten betalingen te onderscheiden; leeg als dat onbekend is.</param>
public sealed record Bevestiging(
    Keuze Keuze,
    decimal? Bedrag = null,
    string? Iban = null,
    IReadOnlyList<string>? Postcodes = null,
    string? Omschrijving = null,
    IReadOnlyList<string>? Woorden = null);

public enum Afwijkingssoort
{
    Bedrag,
    Iban,
    Adres,

    /// <summary>Bij de bank: geld terug van een partij waar eerder alleen aan betaald is, of omgekeerd.</summary>
    Richting,

    /// <summary>Bij de bank: een andere soort betaling dan eerder bij deze partij, bijv. een declaratie in plaats van salaris.</summary>
    Omschrijving,
}

/// <summary>Waarom een factuur die het pakket kent, toch ter controle naar boven komt.</summary>
public sealed record Afwijking(Afwijkingssoort Soort, string Melding);

/// <summary>Wat het geheugen voorstelt, en hoe vaak die keuze al achter elkaar is bevestigd.</summary>
/// <param name="Bovengrens">Tot welk bedrag het pakket zelf verwerkt (zodra de keuze vaak genoeg bevestigd is).</param>
/// <param name="VastBedrag">Is het steeds (vrijwel) hetzelfde bedrag: het laatste daarvan; alleen in de buurt daarvan gaat het vanzelf.</param>
public sealed record Geleerd(
    Keuze Keuze,
    int OpRij,
    bool Automatisch,
    IReadOnlyList<Afwijking> Afwijkingen,
    decimal? Bovengrens = null,
    string? Omschrijving = null,
    decimal? VastBedrag = null);

/// <summary>
/// Onthoudt per relatie (of tegenrekening of naam) de bevestigde keuzes, en leert daarvan:
/// <list type="number">
/// <item>de eerste keer kiest de gebruiker zelf (geen voorstel);</item>
/// <item>daarna volgt een voorstel: de laatste keuze;</item>
/// <item>is dezelfde keuze <see cref="Drempel"/> keer op rij bevestigd, dan wordt de volgende automatisch verwerkt,
/// zolang die in het patroon past: een bedrag tot <see cref="Bandbreedte"/> keer het hoogste bevestigde bedrag, hetzelfde
/// IBAN en geen nieuw adres; bij de bank ook niet ineens de andere kant op (geld terug) of een andere soort betaling
/// (<see cref="Betalingssoort"/>).</item>
/// </list>
/// Past een factuur niet, dan komt die ter controle naar boven. Een bevestigd hoger bedrag verruimt daarna de grens:
/// wisselende bedragen (10, 12, 500) leren zo hoe ver ze uiteenlopen. Is het bedrag juist steeds (vrijwel) hetzelfde (huur,
/// lease), dan komt ook een verschil van meer dan <see cref="VasteMarge"/> naar boven, omhoog of omlaag. Een ander IBAN,
/// een nieuw adres of een andere keuze begint de telling opnieuw. Facturen en bankmutaties worden apart onthouden.
/// </summary>
public sealed class Leergeheugen
{
    /// <summary>Standaard gaat automatisch tot 1,25 keer het hoogste bevestigde bedrag.</summary>
    public const decimal StandaardBandbreedte = 1.25m;

    /// <summary>Standaard boekt het pakket zelf na drie gelijke keuzes op rij: de vierde gaat vanzelf.</summary>
    public const int StandaardDrempel = 3;

    /// <summary>Hoeveel een vast bedrag mag verschuiven (10%); een verschil van een paar euro is nooit een afwijking.</summary>
    public const decimal VasteMarge = 0.10m;

    private const decimal KleinVerschil = 5m;

    /// <summary>Naar zoveel van de laatste bedragen kijkt het pakket om te zien of het een vast bedrag is.</summary>
    private const int LaatsteBedragen = 6;

    private readonly Dictionary<string, List<Bevestiging>> bevestigingen = new(StringComparer.Ordinal);

    public Leergeheugen(int drempel = StandaardDrempel, decimal bandbreedte = StandaardBandbreedte, bool adrescontrole = true)
    {
        ArgumentOutOfRangeException.ThrowIfLessThan(drempel, 1);
        ArgumentOutOfRangeException.ThrowIfLessThan(bandbreedte, 1m);
        Drempel = drempel;
        Bandbreedte = bandbreedte;
        Adrescontrole = adrescontrole;
    }

    /// <summary>Het geheugen met de instellingen van het kantoor of de administratie.</summary>
    public Leergeheugen(Verwerkingsinstellingen instellingen)
        : this(instellingen?.Drempel ?? StandaardDrempel, instellingen?.Bandbreedte ?? StandaardBandbreedte, instellingen?.Adrescontrole ?? true)
    {
    }

    /// <summary>Na hoeveel gelijke bevestigingen op rij het pakket zelf verwerkt.</summary>
    public int Drempel { get; }

    /// <summary>Hoeveel ruimte boven het hoogste bevestigde bedrag nog automatisch gaat (1,25 = een kwart erboven).</summary>
    public decimal Bandbreedte { get; }

    /// <summary>Komt een nieuwe postcode op de factuur ter controle naar boven?</summary>
    public bool Adrescontrole { get; }

    /// <summary>
    /// De sleutel waaronder een keuze wordt onthouden: bij motorrijtuigenbelasting het voertuig, anders de relatie, anders
    /// de tegenrekening, anders de naam, en bij een bankmutatie zonder tegenpartij de woorden van de omschrijving. Leeg
    /// als er niets is om op te herkennen.
    /// </summary>
    public static string? Sleutel(Verwerkingsgegevens gegevens)
    {
        ArgumentNullException.ThrowIfNull(gegevens);
        var soort = gegevens.Soort == Verwerkingssoort.Inkoopfactuur ? "F" : "B";

        // Motorrijtuigenbelasting: per voertuig (het kenmerk zonder controlecijfer en volgnummer blijft gelijk), zodat
        // de zakelijke auto en een privéauto die via de zaak wordt betaald elk hun eigen keuze leren.
        if (Bank.Belastingherkenning.Voertuig(gegevens.Kenmerk) is { } voertuig)
        {
            return $"{soort}|mrb|{voertuig}";
        }

        if (!string.IsNullOrWhiteSpace(gegevens.Relatie))
        {
            return $"{soort}|relatie|{gegevens.Relatie}";
        }

        if (!string.IsNullOrWhiteSpace(gegevens.TegenIban))
        {
            return $"{soort}|iban|{Iban.Normaliseer(gegevens.TegenIban)}";
        }

        var naam = Namen.Normaliseer(gegevens.Naam);
        if (naam.Length > 0)
        {
            return $"{soort}|naam|{naam}";
        }

        // Een bankmutatie zonder tegenpartij (bankkosten, pinbetaling): de woorden van de omschrijving, zonder
        // getallen en maanden, zodat "Kosten betaling buitenland CT-884201" en "… DS-5510" dezelfde sleutel hebben.
        return soort == "B" && Tekst(gegevens.Omschrijving) is { Length: > 0 } tekst ? $"B|tekst|{tekst}" : null;
    }

    private static readonly HashSet<string> Maanden = new(StringComparer.Ordinal)
    {
        "januari", "februari", "maart", "april", "mei", "juni", "juli", "augustus", "september", "oktober", "november", "december",
        "jan", "feb", "mrt", "apr", "jun", "jul", "aug", "sep", "sept", "okt", "nov", "dec", "january", "february", "march", "june", "july", "august", "october",
    };

    private static string Tekst(string? omschrijving) => string.Join(' ', Losse(omschrijving).Take(5));

    /// <summary>De losse woorden van een omschrijving, zonder getallen en maanden.</summary>
    internal static IEnumerable<string> Losse(string? omschrijving) =>
        (omschrijving ?? string.Empty).ToLowerInvariant().Split(Scheiding, StringSplitOptions.RemoveEmptyEntries)
            .Where(w => w.Length >= 3 && w.All(char.IsLetter) && !Maanden.Contains(w));

    private static readonly char[] Scheiding = [' ', ',', '.', ':', ';', '/', '-', '(', ')', '\t'];

    /// <summary>De bevestiging zoals die bij deze gegevens hoort.</summary>
    public static Bevestiging Bij(Verwerkingsgegevens gegevens, Keuze keuze, string? omschrijving = null)
    {
        ArgumentNullException.ThrowIfNull(gegevens);
        return new Bevestiging(keuze, gegevens.Bedrag, gegevens.TegenIban is { } iban ? Iban.Normaliseer(iban) : null, gegevens.Postcodes, omschrijving,
            gegevens.Soort == Verwerkingssoort.Bankmutatie ? Betalingssoort.Woorden(gegevens.Omschrijving) : null);
    }

    public void Onthoud(Verwerkingsgegevens gegevens, Keuze keuze, string? omschrijving = null)
    {
        if (Sleutel(gegevens) is { } sleutel)
        {
            Onthoud(sleutel, Bij(gegevens, keuze, omschrijving));
        }
    }

    /// <summary>Een bevestiging onder een bekende sleutel, bijv. bij het inlezen van eerdere keuzes uit de database.</summary>
    public void Onthoud(string sleutel, Bevestiging bevestiging)
    {
        ArgumentNullException.ThrowIfNull(sleutel);
        ArgumentNullException.ThrowIfNull(bevestiging);
        if (!bevestigingen.TryGetValue(sleutel, out var lijst))
        {
            bevestigingen[sleutel] = lijst = [];
        }

        lijst.Add(bevestiging);
    }

    public Geleerd? Voorstel(Verwerkingsgegevens gegevens)
    {
        if (Sleutel(gegevens) is not { } sleutel || !bevestigingen.TryGetValue(sleutel, out var lijst) || lijst.Count == 0)
        {
            return null;
        }

        // Bij een bekende partij telt de bank per soort betaling; zonder partij is de tekst zelf al de sleutel, en bij
        // motorrijtuigenbelasting het voertuig.
        var bank = gegevens.Soort == Verwerkingssoort.Bankmutatie;
        var woorden = bank && !sleutel.StartsWith("B|tekst|", StringComparison.Ordinal) && !sleutel.StartsWith("B|mrb|", StringComparison.Ordinal)
            ? Betalingssoort.Woorden(gegevens.Omschrijving) : null;
        var reeks = Reeks(woorden is null ? lijst : Betalingssoort.Zelfde(lijst, woorden));
        var laatste = reeks[^1];
        var geleerd = reeks.Count >= Drempel;
        var bedragen = reeks.Select(b => Math.Abs(b.Bedrag ?? 0m)).Where(b => b > 0).ToList();
        var bovengrens = geleerd && bedragen.Count > 0 ? decimal.Round(bedragen.Max() * Bandbreedte, 2) : (decimal?)null;
        var vast = geleerd ? Vast(bedragen) : null;
        var eerdere = bank ? "boekingen" : "facturen";
        var afwijkingen = Afwijkingen(reeks, Bij(gegevens, laatste.Keuze), eerdere);
        if (Bedragafwijking(Math.Abs(gegevens.Bedrag), bovengrens, vast, eerdere) is { } bedrag)
        {
            afwijkingen.Insert(0, new(Afwijkingssoort.Bedrag, bedrag));
        }

        if (bank && gegevens.Bedrag != 0 && reeks.All(b => b.Bedrag is { } eerder && Math.Sign(eerder) == -Math.Sign(gegevens.Bedrag)))
        {
            // Geld terug kan een restitutie zijn, maar ook een waarborgsom: één keer laten zien.
            afwijkingen.Add(new(Afwijkingssoort.Richting, gegevens.Bedrag > 0 ? "Nu een ontvangst; eerder alleen betalingen." : "Nu een betaling; eerder alleen ontvangsten."));
        }

        if (geleerd && woorden is not null && Betalingssoort.Afwijkend(reeks, woorden) is { } anders)
        {
            afwijkingen.Add(new(Afwijkingssoort.Omschrijving, anders));
        }

        // De vorm van de omschrijving staat los van de telling: een andere rekening, een hoger bedrag of een keer een
        // vaste tekst laat die niet vergeten. Pas een ander sjabloon komt ervoor in de plaats.
        var omschrijving = lijst.LastOrDefault(b => b.Omschrijving is not null)?.Omschrijving;
        return new Geleerd(laatste.Keuze, reeks.Count, geleerd && afwijkingen.Count == 0, afwijkingen, bovengrens, omschrijving, vast?[^1]);
    }

    /// <summary>De laatste reeks bevestigingen die bij elkaar horen: dezelfde keuze, hetzelfde IBAN en geen nieuw adres.</summary>
    private List<Bevestiging> Reeks(List<Bevestiging> lijst)
    {
        var reeks = new List<Bevestiging>();
        foreach (var bevestiging in lijst)
        {
            if (reeks.Count > 0 && (bevestiging.Keuze != reeks[^1].Keuze || Afwijkingen(reeks, bevestiging).Count > 0))
            {
                reeks.Clear();
            }

            reeks.Add(bevestiging);
        }

        return reeks;
    }

    /// <summary>
    /// De laatste bedragen als het een vast bedrag is, anders <c>null</c>. Een keer een sprong (een huurverhoging) mag,
    /// als het bedrag verder minstens twee keer gelijk bleef.
    /// </summary>
    private static List<decimal>? Vast(List<decimal> bedragen)
    {
        var laatste = bedragen.TakeLast(LaatsteBedragen).ToList();
        var gelijk = laatste.Zip(laatste.Skip(1)).Count(p => Math.Abs(p.Second - p.First) <= VasteMarge * Math.Min(p.First, p.Second));
        return gelijk >= 2 && laatste.Count - 1 - gelijk <= 1 ? laatste : null;
    }

    private static string? Bedragafwijking(decimal nu, decimal? bovengrens, List<decimal>? vast, string eerdere)
    {
        // Een onbekend totaal is geen afwijkend bedrag.
        if (nu == 0)
        {
            return null;
        }

        if (vast is not null && !vast.Any(b => Math.Abs(nu - b) <= Math.Max(KleinVerschil, VasteMarge * b)))
        {
            return $"Het bedrag wijkt meer dan {VasteMarge * 100:0}% af van de eerdere {eerdere} (de vorige was {Domain.Bedragen.Euro(vast[^1])}).";
        }

        return nu > bovengrens ? $"Het bedrag is hoger dan bij de eerdere {eerdere} (automatisch tot {Domain.Bedragen.Euro(bovengrens.Value)})." : null;
    }

    /// <summary>Een ander IBAN of een nieuw adres dan in de reeks.</summary>
    private List<Afwijking> Afwijkingen(List<Bevestiging> reeks, Bevestiging nu, string eerdere = "facturen")
    {
        var afwijkingen = new List<Afwijking>();
        if (nu.Iban is { } iban && reeks.LastOrDefault(b => b.Iban is not null)?.Iban is { } bekend && iban != bekend)
        {
            afwijkingen.Add(new(Afwijkingssoort.Iban, $"Ander IBAN dan bij de eerdere {eerdere} ({Iban.Toon(iban)} in plaats van {Iban.Toon(bekend)})."));
        }

        var bekendePostcodes = reeks.Where(b => b.Postcodes is not null).SelectMany(b => b.Postcodes!).ToHashSet(StringComparer.Ordinal);
        if (Adrescontrole && bekendePostcodes.Count > 0 && nu.Postcodes?.Where(p => !bekendePostcodes.Contains(p)).ToList() is { Count: > 0 } nieuw)
        {
            afwijkingen.Add(new(Afwijkingssoort.Adres, $"Ander adres dan bij de eerdere {eerdere} (postcode {string.Join(", ", nieuw.Select(Postcode.Toon))})."));
        }

        return afwijkingen;
    }
}
