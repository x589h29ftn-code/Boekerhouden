namespace Boekerhouden.Documenten;

/// <summary>
/// Waar de tekst in een foto staat en onder welke hoek, gemeten vóór het lezen. Een bon ligt plat op tafel en de telefoon
/// weet dan niet wat boven is: hij staat op zijn kant, ondersteboven, flink scheef of klein in een grote foto. Met deze
/// ligging wordt de foto eerst rechtgezet en op de bon bijgesneden (<see cref="Fotoverbetering"/>). Alle maten zijn een
/// deel van de foto (0 tot 1), zodat ze op een verkleind beeld gemeten kunnen worden.
/// </summary>
/// <param name="Hoek">De hoek waaronder de regels lopen, in graden, met de klok mee positief; tussen -90 en 90.</param>
/// <param name="Hoekpunten">De hoekpunten van alle gevonden stukken tekst, als deel van de breedte en de hoogte.</param>
/// <param name="Regelhoogte">De hoogte van een regel tekst (met wat wit eromheen), als deel van de lange zijde.</param>
public sealed record Tekstligging(double Hoek, IReadOnlyList<(double X, double Y)> Hoekpunten, double Regelhoogte)
{
    /// <summary>Vanaf deze lengte (in regelhoogtes) zegt een stuk tekst iets over de richting; "19,99" kan nog alle kanten op.</summary>
    private const double Langwerpig = 2.5;

    /// <summary>
    /// De ligging uit de vakken die de tekstzoeker vond (vier hoekpunten in pixels, linksom of rechtsom). Leeg als er te
    /// weinig langwerpige stukken zijn of als ze het niet eens zijn over de richting: dan blijft de foto zoals hij is.
    /// </summary>
    public static Tekstligging? Uit(IReadOnlyList<IReadOnlyList<(double X, double Y)>> vakken, int breedte, int hoogte)
    {
        ArgumentNullException.ThrowIfNull(vakken);
        if (breedte <= 0 || hoogte <= 0)
        {
            return null;
        }

        var lang = new List<(double Hoek, double Lengte, double Hoogte)>();
        foreach (var vak in vakken.Where(v => v.Count == 4))
        {
            var (a, b) = (Zijde(vak[0], vak[1]), Zijde(vak[1], vak[2]));
            var (langste, kortste) = a.Lengte >= b.Lengte ? (a, b) : (b, a);
            if (langste.Lengte >= Langwerpig * Math.Max(1, kortste.Lengte))
            {
                lang.Add((langste.Hoek, langste.Lengte, kortste.Lengte));
            }
        }

        if (lang.Count < 3)
        {
            return null;
        }

        // De richting van een regel (zonder voor- of achterkant) middelen: op de dubbele hoek, lange regels tellen zwaarder.
        // Daarna nog eens met alleen de regels die daarbij in de buurt liggen.
        var (hoek, eens) = Gemiddeld(lang);
        if (eens < 0.8)
        {
            return null;
        }

        hoek = Gemiddeld([.. lang.Where(l => Math.Abs(Verschil(l.Hoek, hoek)) <= 10)]).Hoek;
        var hoogtes = lang.Select(l => l.Hoogte).Order().ToList();
        return new Tekstligging(hoek, [.. vakken.SelectMany(v => v).Select(p => (p.X / breedte, p.Y / hoogte))], hoogtes[hoogtes.Count / 2] / Math.Max(breedte, hoogte));
    }

    /// <summary>Dezelfde tekst, maar ondersteboven gelezen.</summary>
    public Tekstligging Omgekeerd => this with { Hoek = Hoek > 0 ? Hoek - 180 : Hoek + 180 };

    private static (double Hoek, double Lengte) Zijde((double X, double Y) van, (double X, double Y) naar) =>
        (Math.Atan2(naar.Y - van.Y, naar.X - van.X) * 180 / Math.PI, Math.Sqrt(Math.Pow(naar.X - van.X, 2) + Math.Pow(naar.Y - van.Y, 2)));

    private static (double Hoek, double Eensgezind) Gemiddeld(IReadOnlyList<(double Hoek, double Lengte, double Hoogte)> lijnen)
    {
        var (x, y) = (lijnen.Sum(l => l.Lengte * Math.Cos(l.Hoek * Math.PI / 90)), lijnen.Sum(l => l.Lengte * Math.Sin(l.Hoek * Math.PI / 90)));
        return (Math.Atan2(y, x) * 90 / Math.PI, Math.Sqrt((x * x) + (y * y)) / Math.Max(1, lijnen.Sum(l => l.Lengte)));
    }

    /// <summary>Het verschil tussen twee richtingen, tussen -90 en 90 graden.</summary>
    private static double Verschil(double a, double b) => ((((a - b) % 180) + 270) % 180) - 90;
}
