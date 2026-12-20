using System.Text.RegularExpressions;
using System.Xml.Linq;

namespace Boekerhouden.App.Tests;

/// <summary>De bestanden van de schermen: elk icoon staat in iconen.svg, en geen inline scripts of stijlen (CSP).</summary>
public sealed partial class BronTests
{
    private static readonly string Schermen = Path.Combine(Repository(), "src", "Boekerhouden.App.Schermen");

    [Fact]
    public void Elk_gebruikt_icoon_staat_in_iconen_svg()
    {
        var iconen = XDocument.Load(Path.Combine(Repository(), "src", "Boekerhouden.Huisstijl", "wwwroot", "iconen.svg"))
            .Descendants(XName.Get("symbol", "http://www.w3.org/2000/svg")).Select(s => (string)s.Attribute("id")!).ToHashSet(StringComparer.Ordinal);
        var gebruikt = Bestanden("*.razor").Concat(Bestanden("*.cs"))
            .SelectMany(f => IcoonNaam().Matches(File.ReadAllText(f)).Select(m => (Bestand: Path.GetFileName(f), Naam: m.Groups[1].Value)))
            .ToList();

        Assert.True(gebruikt.Count > 30);
        Assert.Empty(gebruikt.Where(g => !iconen.Contains(g.Naam)).Select(g => $"{g.Bestand}: {g.Naam}"));
    }

    [Fact]
    public void Elke_soort_betaling_en_veegactie_heeft_een_icoon_uit_iconen_svg()
    {
        var iconen = XDocument.Load(Path.Combine(Repository(), "src", "Boekerhouden.Huisstijl", "wwwroot", "iconen.svg"))
            .Descendants(XName.Get("symbol", "http://www.w3.org/2000/svg")).Select(s => (string)s.Attribute("id")!).ToHashSet(StringComparer.Ordinal);
        Assert.All(Enum.GetValues<Boekerhouden.App.Schermen.Gegevens.Transactiesoort>(),
            soort => Assert.Contains(Boekerhouden.App.Schermen.Onderdelen.Bankweergave.Icoon(soort), iconen));
        Assert.All(Enum.GetValues<Boekerhouden.App.Schermen.Gegevens.Veegactie>(),
            actie => Assert.Contains(Boekerhouden.App.Schermen.Onderdelen.Veegweergave.Icoon(actie), iconen));
    }

    [Fact]
    public void Geen_inline_scripts_of_stijlen_in_de_schermen()
    {
        var fout = Bestanden("*.razor")
            .Where(f => InlineScriptOfStijl().IsMatch(File.ReadAllText(f)))
            .Select(Path.GetFileName)
            .ToList();
        Assert.Empty(fout);
    }

    [Fact]
    public void De_pagina_zelf_beweegt_niet_alleen_de_inhoud()
    {
        // Een animatie met transform op .pagina maakt hem een containing block voor de vaste lagen erin (valkuil in
        // docs/overdracht.md): de camera, het blad en de onderbalk zouden tijdens het binnenkomen verschuiven.
        var css = File.ReadAllText(Path.Combine(Schermen, "wwwroot", "app.css"));
        var pagina = PaginaRegel().Match(css);
        Assert.True(pagina.Success);
        Assert.DoesNotContain("animation", pagina.Value, StringComparison.Ordinal);
        Assert.Contains("prefers-reduced-motion", css, StringComparison.Ordinal);
    }

    private static IEnumerable<string> Bestanden(string patroon) =>
        Directory.EnumerateFiles(Schermen, patroon, SearchOption.AllDirectories)
            .Where(f => !f.Contains($"{Path.DirectorySeparatorChar}obj{Path.DirectorySeparatorChar}", StringComparison.Ordinal)
                        && !f.Contains($"{Path.DirectorySeparatorChar}bin{Path.DirectorySeparatorChar}", StringComparison.Ordinal));

    private static string Repository()
    {
        var map = new DirectoryInfo(AppContext.BaseDirectory);
        while (map is not null && !File.Exists(Path.Combine(map.FullName, "Boekerhouden.slnx")))
        {
            map = map.Parent;
        }

        return map?.FullName ?? throw new InvalidOperationException("De map van de repository is niet gevonden.");
    }

    // <Icoon Naam="x" />, Icoon="x" bij Regel en LegeStaat, en de tabbladen (new("Naam", "icoon", ...)).
    [GeneratedRegex("""(?:<Icoon Naam="|\bIcoon="|new\("[^"]+", ")([a-z][a-z0-9-]+)"(?! \+)""")]
    private static partial Regex IcoonNaam();

    // Hoofdlettergevoelig: OnClick= is een parameter van een component, onclick= een handler in de HTML.
    [GeneratedRegex("""<script\b|\sstyle="|\son(click|load|error|input)=""")]
    private static partial Regex InlineScriptOfStijl();

    [GeneratedRegex(@"\n\.pagina \{[^}]*\}")]
    private static partial Regex PaginaRegel();
}
