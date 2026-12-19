using System.Globalization;

namespace Boekerhouden.App.Schermen.Onderdelen;

/// <summary>Getallen in een SVG altijd met een punt, los van de taal (de Nederlandse komma breekt de tekening).</summary>
internal static class Svg
{
    public static string Getal(double waarde) => Math.Round(waarde, 2).ToString("0.##", CultureInfo.InvariantCulture);
}
