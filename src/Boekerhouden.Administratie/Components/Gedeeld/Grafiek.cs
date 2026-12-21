using System.Globalization;
using Microsoft.AspNetCore.Components;

namespace Boekerhouden.Administratie.Components.Gedeeld;

/// <summary>
/// Gedeelde maatvoering van de grafieken op het dashboard (SVG zonder script): het vlak, een nette as in euro's,
/// staafjes met een afgeronde kop en asbijschriften.
/// </summary>
public sealed class Grafiek
{
    public const double Links = 56;
    public const double Rechts = 6;
    public const double Boven = 10;
    public const double Onder = 24;

    private static readonly CultureInfo Nederlands = CultureInfo.GetCultureInfo("nl-NL");

    private static readonly string[] Maandenkort = ["jan", "feb", "mrt", "apr", "mei", "jun", "jul", "aug", "sep", "okt", "nov", "dec"];

    /// <summary>
    /// Een as over alle waarden, met 0 erin: 4 tot 6 stappen van 1, 2, 2,5 of 5 maal een macht van tien. Het vlak is
    /// ongeveer zo breed als de tegel (<paramref name="breed"/> kolommen in het raster van het dashboard), zodat lijnen
    /// en staafjes in een smalle tegel niet klein worden en in een brede niet grof.
    /// </summary>
    public Grafiek(IEnumerable<decimal> waarden, int kolommen, int breed = 2)
    {
        (Breedte, Hoogte) = breed switch { <= 1 => (300d, 200d), 2 => (600d, 212d), 3 => (900d, 224d), _ => (1200d, 240d) };
        var lijst = waarden.Select(w => (double)w).Append(0).ToList();
        (Min, Max, Stap) = Schaal(lijst.Min(), lijst.Max());
        Kolommen = Math.Max(kolommen, 1);
    }

    public double Breedte { get; }

    public double Hoogte { get; }

    public double Min { get; }

    public double Max { get; }

    public double Stap { get; }

    public int Kolommen { get; }

    /// <summary>De breedte van één maand.</summary>
    public double Band => (Breedte - Links - Rechts) / Kolommen;

    /// <summary>De breedte van één staafje als er twee naast elkaar staan, met lucht tussen de maanden.</summary>
    public double Staafbreedte => Math.Min(16, Band * .3);

    /// <summary>Of deze maand een naam onder de as krijgt: in een smalle tegel om de drie maanden.</summary>
    public bool MetNaam(int kolom) => Band >= 26 || kolom % 3 == 0;

    public double Midden(int kolom) => Links + ((kolom + .5) * Band);

    public double Y(double waarde) => Boven + ((Max - waarde) / (Max - Min) * (Hoogte - Boven - Onder));

    public double Y(decimal waarde) => Y((double)waarde);

    public IEnumerable<double> Ticks
    {
        get
        {
            for (var t = Min; t <= Max + (Stap / 2); t += Stap)
            {
                yield return Math.Round(t, 2);
            }
        }
    }

    internal static (double Min, double Max, double Stap) Schaal(double min, double max)
    {
        if (max - min < 1)
        {
            return (0, 1000, 250);
        }

        var ruw = (max - min) / 4;
        var macht = Math.Pow(10, Math.Floor(Math.Log10(ruw)));
        var stap = new[] { 1, 2, 2.5, 5, 10 }.Select(f => f * macht).First(s => s >= ruw);
        return (Math.Floor(min / stap) * stap, Math.Ceiling(max / stap) * stap, stap);
    }

    /// <summary>Een staaf vanaf 0 met afgeronde hoeken aan de kant van de waarde, recht op de nullijn.</summary>
    public string Staaf(double x, double breedte, decimal bedrag)
    {
        var nul = Y(0d);
        var eind = Y(bedrag);
        var hoogte = Math.Abs(nul - eind);
        if (hoogte < .5)
        {
            return "";
        }

        var r = Math.Min(4, Math.Min(hoogte, breedte / 2));
        var richting = eind < nul ? 1 : -1;
        return $"M{G(x)},{G(nul)} V{G(eind + (richting * r))} Q{G(x)},{G(eind)} {G(x + r)},{G(eind)} H{G(x + breedte - r)} " +
            $"Q{G(x + breedte)},{G(eind)} {G(x + breedte)},{G(eind + (richting * r))} V{G(nul)} Z";
    }

    /// <summary>Een asbijschrift; als markup omdat Razor een &lt;text&gt;-element met attributen niet toestaat.</summary>
    public static MarkupString Label(double x, double y, string anker, string tekst) =>
        new($"<text class=\"as\" x=\"{G(x)}\" y=\"{G(y)}\" text-anchor=\"{anker}\">{System.Net.WebUtility.HtmlEncode(tekst)}</text>");

    /// <summary>De plek van het aanwijsvlak van één maand over de grafiek, in procenten van het vlak.</summary>
    public string Raakplek(int kolom) => string.Create(CultureInfo.InvariantCulture,
        $"left:{(Links + (kolom * Band)) / Breedte * 100:0.###}%;width:{Band / Breedte * 100:0.###}%;bottom:{Onder / Hoogte * 100:0.###}%");

    /// <summary>De uitleg bij een maand komt aan de kant waar ruimte is: in de tweede helft links.</summary>
    public string? Tipkant(int kolom) => kolom >= (Kolommen + 1) / 2 ? "links" : null;

    /// <summary>Een getal in een SVG-attribuut.</summary>
    public static string G(double getal) => getal.ToString("0.#", CultureInfo.InvariantCulture);

    /// <summary>Een getal op de as: 1.500, 25.000, 1,2 mln.</summary>
    public static string Asgetal(double waarde) => Math.Abs(waarde) >= 1_000_000
        ? (waarde / 1_000_000).ToString("0.#", Nederlands) + " mln"
        : waarde.ToString("#,0", Nederlands);

    public static string Maandnaam(DateOnly maand) => maand.ToString("MMMM", Nederlands);

    /// <summary>Kort onder de as: "jan", of "jan 26" als de grafiek over twee jaren loopt.</summary>
    public static string Maandkort(DateOnly maand, bool metJaar) => metJaar && maand.Month == 1
        ? $"jan {maand.Year % 100:00}"
        : Maandenkort[maand.Month - 1];
}
