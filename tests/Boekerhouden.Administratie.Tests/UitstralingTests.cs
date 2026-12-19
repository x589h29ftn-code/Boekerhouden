using System.Text.RegularExpressions;
using System.Xml.Linq;

namespace Boekerhouden.Administratie.Tests;

/// <summary>De iconen van de huisstijl: het SVG-bestand is geldig en elk icoon dat de schermen gebruiken, staat erin.</summary>
public sealed partial class UitstralingTests
{
    [Fact]
    public void Elk_gebruikt_icoon_staat_in_iconen_svg()
    {
        var src = Path.Combine(Repository(), "src");
        var iconen = XDocument.Load(Path.Combine(src, "Boekerhouden.Huisstijl", "wwwroot", "iconen.svg"))
            .Descendants(XName.Get("symbol", "http://www.w3.org/2000/svg")).Select(s => (string)s.Attribute("id")!).ToHashSet(StringComparer.Ordinal);
        var gebruikt = Directory.EnumerateFiles(Path.Combine(src, "Boekerhouden.Administratie", "Components"), "*.razor", SearchOption.AllDirectories)
            .SelectMany(f => IcoonNaam().Matches(File.ReadAllText(f)).Select(m => (Bestand: Path.GetFileName(f), Naam: m.Groups[1].Value)))
            .Concat(GroepsIcoon().Matches(File.ReadAllText(Path.Combine(src, "Boekerhouden.Administratie", "Components", "Gedeeld", "AdministratieKader.razor")))
                .Select(m => (Bestand: "AdministratieKader.razor", Naam: m.Groups[1].Value)))
            .Concat(Scripts().SelectMany(f => ScriptIcoon().Matches(File.ReadAllText(f)).Select(m => (Bestand: Path.GetFileName(f), Naam: m.Groups[1].Value))))
            .ToList();

        Assert.NotEmpty(gebruikt);
        Assert.Empty(gebruikt.Where(g => !iconen.Contains(g.Naam)).Select(g => $"{g.Bestand}: {g.Naam}"));
    }

    /// <summary>Een knop die een script maakt, heeft tekst of een icoon uit iconen.svg, geen los teken (zoals − + ↔ ⟳).</summary>
    [Fact]
    public void Een_knop_in_een_script_heeft_geen_los_teken()
    {
        var los = Scripts()
            .SelectMany(f => LosTekenInKnop().Matches(File.ReadAllText(f)).Select(m => $"{Path.GetFileName(f)}: {m.Value}"))
            .ToList();

        Assert.Empty(los);
        Assert.Contains("icoon('arrow-clockwise')", File.ReadAllText(Scripts().Single(f => Path.GetFileName(f) == "factuurviewer.js")), StringComparison.Ordinal);
    }

    /// <summary>De eigen scripts van het administratiepakket (niet pdf.js in lib/).</summary>
    private static IEnumerable<string> Scripts() =>
        Directory.EnumerateFiles(Path.Combine(Repository(), "src", "Boekerhouden.Administratie", "wwwroot"), "*.js", SearchOption.TopDirectoryOnly);

    private static string Repository()
    {
        var map = new DirectoryInfo(AppContext.BaseDirectory);
        while (map is not null && !File.Exists(Path.Combine(map.FullName, "Boekerhouden.slnx")))
        {
            map = map.Parent;
        }

        return map?.FullName ?? throw new InvalidOperationException("De map van de repository is niet gevonden.");
    }

    [GeneratedRegex("<Icoon Naam=\"([a-z0-9-]+)\"")]
    private static partial Regex IcoonNaam();

    [GeneratedRegex("""=> "([a-z0-9-]+)",""")]
    private static partial Regex GroepsIcoon();

    [GeneratedRegex(@"\bicoon\('([a-z0-9-]+)'\)")]
    private static partial Regex ScriptIcoon();

    // knop('-', ...) of maak('button', klasse, '+'): één teken dat geen letter of cijfer is.
    [GeneratedRegex(@"\bknop\('[^\p{L}\p{N}\s']'|maak\('button',[^)]*,\s*'[^\p{L}\p{N}\s']'\)")]
    private static partial Regex LosTekenInKnop();
}
