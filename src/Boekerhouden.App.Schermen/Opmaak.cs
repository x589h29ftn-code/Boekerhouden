using System.Globalization;
using Boekerhouden.Domain;

namespace Boekerhouden.App.Schermen;

/// <summary>
/// Bedragen, datums en tijdstippen zoals de app ze toont: zoals in Sifer zelf (een gewoon minteken, punten voor
/// duizendtallen, dd-mm-jjjj), met een euroteken omdat een bedrag in de app vaak alleen staat.
/// </summary>
public static class Opmaak
{
    private static readonly CultureInfo Nederlands = CultureInfo.GetCultureInfo("nl-NL");
    private static readonly TimeZoneInfo Amsterdam = TimeZoneInfo.FindSystemTimeZoneById("Europe/Amsterdam");
    private static readonly string[] Maanden = ["jan", "feb", "mrt", "apr", "mei", "jun", "jul", "aug", "sep", "okt", "nov", "dec"];

    /// <summary>"€ 1.234,56"; negatief "-€ 1.234,56".</summary>
    public static string Euro(decimal bedrag) => (bedrag < 0 ? "-" : "") + "€ " + Bedragen.Getal(Math.Abs(bedrag));

    /// <summary>
    /// Een bedrag in een lijst met betalingen, zoals een bank-app: zonder euroteken, af met een minteken en bij met een
    /// plus ("-86,45", "+2.000,00").
    /// </summary>
    public static string Bankbedrag(decimal bedrag) => (bedrag > 0 ? "+" : "") + Bedragen.Getal(bedrag);

    /// <summary>"€ 1.235" (hele euro's, zoals het dashboard); negatief "-€ 1.235".</summary>
    public static string EuroHeel(decimal bedrag) => (Afronding.OpHeleEuro(bedrag) < 0 ? "-" : "") + "€ " + Bedragen.Heel(Math.Abs(bedrag));

    /// <summary>
    /// Bedragen die bij elkaar horen in hele euro's, zo afgerond dat ze optellen tot het afgeronde totaal
    /// (<see cref="Afronding.OpHeleEuros"/>): omzet min kosten is dan precies het resultaat dat erboven staat.
    /// </summary>
    public static IReadOnlyList<decimal> HeleEuros(params decimal[] bedragen)
    {
        ArgumentNullException.ThrowIfNull(bedragen);
        var afgerond = Afronding.OpHeleEuros(bedragen.Select((b, i) => KeyValuePair.Create(i, b)));
        return [.. bedragen.Select((_, i) => afgerond[i])];
    }

    /// <summary>"+12,2%" of "-3,0%" ten opzichte van <paramref name="vorig"/>; leeg als vorig 0 was of van teken wisselde.</summary>
    public static string? Verschil(decimal nu, decimal vorig)
    {
        if (vorig == 0 || Math.Sign(nu) * Math.Sign(vorig) < 0)
        {
            return null;
        }

        var procent = Math.Round((nu - vorig) / Math.Abs(vorig) * 100, 1, MidpointRounding.AwayFromZero);
        return (procent > 0 ? "+" : procent < 0 ? "-" : "") + Math.Abs(procent).ToString("0.0", Nederlands) + "%";
    }

    public static string Procent(decimal tarief) => tarief.ToString("0.##", Nederlands) + "%";

    /// <summary>"14:32".</summary>
    public static string Tijd(TimeOnly tijd) => tijd.ToString("HH:mm", CultureInfo.InvariantCulture);

    /// <summary>"12-12-2026", zoals overal in Sifer.</summary>
    public static string Datum(DateOnly datum) => datum.ToString("dd-MM-yyyy", CultureInfo.InvariantCulture);

    /// <summary>"12 dec", of "12 dec 2025" in een ander jaar dan <paramref name="vandaag"/>.</summary>
    public static string Kort(DateOnly datum, DateOnly vandaag) =>
        $"{datum.Day} {Maanden[datum.Month - 1]}" + (datum.Year == vandaag.Year ? "" : $" {datum.Year}");

    public static string Maand(int maand) => Maanden[maand - 1];

    /// <summary>"december".</summary>
    public static string Maandnaam(int maand) => Nederlands.DateTimeFormat.GetMonthName(maand);

    /// <summary>"vandaag 10:24", "gisteren 17:40", binnen een week "ma 09:12", anders "12 dec".</summary>
    public static string Moment(DateTimeOffset moment, DateTimeOffset nu)
    {
        var lokaal = Lokaal(moment);
        var dagen = Dagen(moment, nu);
        var tijd = lokaal.ToString("HH:mm", Nederlands);
        return dagen switch
        {
            0 => $"vandaag {tijd}",
            1 => $"gisteren {tijd}",
            > 1 and < 7 => $"{lokaal.ToString("ddd", Nederlands)} {tijd}",
            _ => Kort(DateOnly.FromDateTime(lokaal.DateTime), DateOnly.FromDateTime(Lokaal(nu).DateTime)),
        };
    }

    /// <summary>Kort voor een lijst: "10:24", "gisteren", "ma" of "12 dec".</summary>
    public static string MomentKort(DateTimeOffset moment, DateTimeOffset nu)
    {
        var lokaal = Lokaal(moment);
        return Dagen(moment, nu) switch
        {
            0 => lokaal.ToString("HH:mm", Nederlands),
            1 => "gisteren",
            > 1 and < 7 => lokaal.ToString("ddd", Nederlands),
            _ => Kort(DateOnly.FromDateTime(lokaal.DateTime), DateOnly.FromDateTime(Lokaal(nu).DateTime)),
        };
    }

    /// <summary>Voor een scheiding in een lijst of gesprek: "Vandaag", "Gisteren", "Maandag 14 december".</summary>
    public static string Dag(DateTimeOffset moment, DateTimeOffset nu) =>
        DagVan(DateOnly.FromDateTime(Lokaal(moment).DateTime), DateOnly.FromDateTime(Lokaal(nu).DateTime));

    /// <inheritdoc cref="Dag(DateTimeOffset, DateTimeOffset)"/>
    public static string DagVan(DateOnly datum, DateOnly vandaag)
    {
        var tekst = datum.ToString(datum.Year == vandaag.Year ? "dddd d MMMM" : "dddd d MMMM yyyy", Nederlands);
        return (vandaag.DayNumber - datum.DayNumber) switch
        {
            0 => "Vandaag",
            1 => "Gisteren",
            _ => char.ToUpper(tekst[0], Nederlands) + tekst[1..],
        };
    }

    /// <summary>"1 dag" of "12 dagen".</summary>
    public static string AantalDagen(int dagen) => dagen == 1 ? "1 dag" : $"{dagen} dagen";

    public static DateTimeOffset Lokaal(DateTimeOffset moment) => TimeZoneInfo.ConvertTime(moment, Amsterdam);

    private static int Dagen(DateTimeOffset moment, DateTimeOffset nu) =>
        DateOnly.FromDateTime(Lokaal(nu).DateTime).DayNumber - DateOnly.FromDateTime(Lokaal(moment).DateTime).DayNumber;
}
