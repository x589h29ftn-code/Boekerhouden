namespace Boekerhouden.Boekhouding.Regels;

/// <summary>
/// Houdt bij de bank de soorten betalingen aan dezelfde partij uit elkaar op de woorden van de omschrijving: het salaris
/// en de declaraties van een medewerker, of aankopen bij verschillende winkels via één betaaldienst. Het leergeheugen
/// telt dan per soort. Zegt de tekst bij een partij niets (altijd een nummer, of elke keer iets anders), dan telt alles
/// mee. Bevestigingen zonder woorden (van vóór deze vergelijking) tellen altijd mee.
/// </summary>
internal static class Betalingssoort
{
    /// <summary>Zoveel tekens aan woorden wordt er per boeking onthouden; genoeg voor elke omschrijving van een bank.</summary>
    internal const int MaxLengte = 400;

    /// <summary>Woorden die bij elke betaling kunnen staan en dus niets over de soort zeggen.</summary>
    private static readonly HashSet<string> Algemeen = new(StringComparer.Ordinal)
    {
        "aan", "bestelling", "betaling", "betreft", "bij", "contract", "datum", "een", "factuur", "factuurnr", "factuurnummer", "het", "inzake",
        "kenmerk", "klant", "klantnr", "klantnummer", "maand", "met", "naar", "nummer", "omschrijving", "order", "ordernr", "ordernummer", "over",
        "periode", "termijn", "uit", "van", "via", "voor",
    };

    /// <summary>De woorden van een omschrijving die iets kunnen zeggen: zonder getallen, maanden en algemene woorden.</summary>
    internal static IReadOnlyList<string> Woorden(string? omschrijving)
    {
        var woorden = new List<string>();
        var lengte = 0;
        foreach (var woord in Leergeheugen.Losse(omschrijving).Where(w => !Algemeen.Contains(w)).Distinct(StringComparer.Ordinal))
        {
            lengte += woord.Length + 1;
            if (lengte > MaxLengte)
            {
                break;
            }

            woorden.Add(woord);
        }

        return woorden;
    }

    /// <summary>
    /// De eerdere bevestigingen van dezelfde soort betaling. Het best passende voorbeeld bepaalt de soort; staat er
    /// geen bekend woord in, dan zijn het ze allemaal.
    /// </summary>
    internal static List<Bevestiging> Zelfde(List<Bevestiging> eerdere, IReadOnlyList<string> nu)
    {
        var overal = InAlle(eerdere);
        int Gedeeld(Bevestiging b) => b.Woorden is null ? 0 : b.Woorden.Count(w => !overal.Contains(w) && nu.Contains(w));
        var meeste = eerdere.Max(Gedeeld);
        if (meeste == 0)
        {
            return eerdere;
        }

        // Dezelfde keuze telt mee, ook bij een andere tekst (twee winkels, beide kantoorkosten). Een andere keuze telt
        // alleen mee (en begint de telling opnieuw) als de tekst net zo goed past.
        var keuze = eerdere.Last(b => Gedeeld(b) == meeste).Keuze;
        return eerdere.Where(b => b.Woorden is null || b.Keuze == keuze || Gedeeld(b) == meeste).ToList();
    }

    /// <summary>Waarom deze omschrijving niet bij de reeks past, of <c>null</c> als die past (of de tekst niets zegt).</summary>
    internal static string? Afwijkend(List<Bevestiging> reeks, IReadOnlyList<string> nu)
    {
        // Een woord dat er steeds in stond ("salaris") en nu niet.
        var steeds = InAlle(reeks);
        var ontbreekt = reeks.Where(b => b.Woorden is not null).SelectMany(b => b.Woorden!).FirstOrDefault(w => steeds.Contains(w) && !nu.Contains(w));
        if (ontbreekt is not null)
        {
            return $"Andere omschrijving dan bij de eerdere boekingen (daar stond steeds ‘{ontbreekt}’ in).";
        }

        // Woorden die vaker terugkomen (twee vaste winkels), en nu niet één daarvan: een nieuwe soort.
        var bekend = reeks.Where(b => b.Woorden is not null).SelectMany(b => b.Woorden!).Where(w => !steeds.Contains(w)).ToList();
        return bekend.Count > bekend.Distinct(StringComparer.Ordinal).Count() && !bekend.Any(nu.Contains)
            ? "Andere omschrijving dan bij de eerdere boekingen."
            : null;
    }

    /// <summary>De woorden die in elke bevestiging staan.</summary>
    private static HashSet<string> InAlle(List<Bevestiging> bevestigingen)
    {
        HashSet<string>? overal = null;
        foreach (var woorden in bevestigingen.Select(b => b.Woorden).OfType<IReadOnlyList<string>>())
        {
            if (overal is null)
            {
                overal = woorden.ToHashSet(StringComparer.Ordinal);
            }
            else
            {
                overal.IntersectWith(woorden);
            }
        }

        return overal ?? [];
    }
}
