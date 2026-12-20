using System.Globalization;

namespace Boekerhouden.Administratie.Components.Gedeeld;

/// <summary>
/// De bank als afschrift (zoals bij internetbankieren): een kop per dag, een rondje met de initialen van de
/// tegenpartij en het bedrag met + of −. De compacte tabel gebruikt dit niet (instelling Compacte weergave).
/// </summary>
public static class Afschriftweergave
{
    private static readonly CultureInfo Nl = CultureInfo.GetCultureInfo("nl-NL");

    /// <summary>Woorden die niet meetellen voor de initialen: tussenvoegsels en rechtsvormen.</summary>
    private static readonly HashSet<string> Tussenwoorden =
        new(["de", "der", "den", "van", "het", "ten", "ter", "bv", "b.v.", "vof", "v.o.f.", "nv", "n.v.", "en", "&"], StringComparer.OrdinalIgnoreCase);

    /// <summary>De tinten van de rondjes (graden op de kleurcirkel): rustig en goed van elkaar te onderscheiden.</summary>
    private static readonly int[] Tinten = [212, 160, 28, 268, 190, 340];

    /// <summary>De kop van een dag: "Vandaag", "Gisteren", "vrijdag 30 oktober", of met het jaar als dat niet dit jaar is.</summary>
    public static string Dagnaam(DateOnly datum, DateOnly vandaag)
    {
        if (datum == vandaag)
        {
            return "Vandaag";
        }

        if (datum == vandaag.AddDays(-1))
        {
            return "Gisteren";
        }

        return datum.ToString(datum.Year == vandaag.Year ? "dddd d MMMM" : "dddd d MMMM yyyy", Nl);
    }

    /// <summary>
    /// De initialen in het rondje: de eerste letter van het eerste en het laatste woord ("KJ" voor Kantoorhandel
    /// Jansen, "JV" voor J. de Vries), één letter bij één woord, of leeg zonder naam (dan een bankicoon).
    /// </summary>
    public static string? Initialen(string? naam)
    {
        var woorden = (naam ?? "").Split([' ', '-'], StringSplitOptions.RemoveEmptyEntries)
            .Where(w => !Tussenwoorden.Contains(w) && char.IsLetterOrDigit(w[0])).ToList();
        return woorden.Count switch
        {
            0 => null,
            1 => woorden[0][..1].ToUpperInvariant(),
            _ => $"{char.ToUpperInvariant(woorden[0][0])}{char.ToUpperInvariant(woorden[^1][0])}",
        };
    }

    /// <summary>De tint van het rondje: dezelfde naam altijd dezelfde kleur, ook na opnieuw starten.</summary>
    public static int Tint(string naam)
    {
        ArgumentNullException.ThrowIfNull(naam);
        var hash = 17u;
        foreach (var c in naam.ToUpperInvariant())
        {
            hash = unchecked((hash * 31) + c);
        }

        return Tinten[hash % (uint)Tinten.Length];
    }

    /// <summary>Het bedrag met + (bij) of − (af) en een smalle spatie, bijv. "+ 1.250,00"; nul zonder teken.</summary>
    public static string Bedrag(decimal bedrag) => bedrag switch
    {
        > 0 => $"+\u202F{Weergave.Bedrag(bedrag)}",
        < 0 => $"\u2212\u202F{Weergave.Bedrag(-bedrag)}",
        _ => Weergave.Bedrag(0m),
    };
}
