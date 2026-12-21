using System.Globalization;
using System.Text.RegularExpressions;

namespace Boekerhouden.Administratie.Tests;

/// <summary>
/// Beweging: wat binnenkomt, gaat ook zacht weer weg; het actieve menu-item en de streep onder een tabblad schuiven; een
/// open menu sluit bij een klik ernaast en met Escape. De pagina zelf staat er meteen (<see cref="OvergangenTests"/>).
/// Hoe het in de browser loopt, ook met "minder beweging": <c>scripts/ui/beweging.js</c>.
/// </summary>
public sealed class BewegingTests
{
    [Fact]
    public void De_webapp_en_de_Windows_app_laden_dezelfde_stijlen_en_scripts()
    {
        var web = Bron("Boekerhouden.Administratie", "Components", "App.razor");
        var windows = Bron("Boekerhouden.Administratie.Windows", "wwwroot", "index.html");

        string[] Eigen(string tekst, string soort) => [.. Regex.Matches(tekst, $"\"(?<naam>[a-z]+\\.{soort})\"").Select(m => m.Groups["naam"].Value)];
        Assert.Contains("beweging.css", Eigen(web, "css"));
        Assert.Contains("beweging.js", Eigen(web, "js"));
        Assert.Equal(Eigen(web, "css"), Eigen(windows, "css"));
        Assert.Equal(Eigen(web, "js"), Eigen(windows, "js"));
    }

    [Fact]
    public void Met_minder_beweging_beweegt_er_niets()
    {
        Assert.Contains("@media (prefers-reduced-motion: reduce)", Wwwroot("beweging.css"), StringComparison.Ordinal);
        var script = Wwwroot("beweging.js");
        Assert.Contains("if (rustig.matches) { vertrek = null; return; }", script, StringComparison.Ordinal);
        // Het thema en de zijbalk vloeien alleen over als beweging mag.
        Assert.Contains("if (document.startViewTransition && !rustig)", Wwwroot("thema.js"), StringComparison.Ordinal);
        Assert.Contains("window.vloeiend(", Wwwroot("toetsen.js"), StringComparison.Ordinal);
    }

    [Fact]
    public void Geen_beweging_duurt_langer_dan_nodig()
    {
        // Menu's en vensters zijn in hoogstens een kwart seconde weg: beweging houdt niemand op.
        var weg = Regex.Match(Wwwroot("beweging.js"), @"function laatVerdwijnen.*?\n  \}", RegexOptions.Singleline).Value;
        Assert.All(Regex.Matches(weg, @"duration: (?:menu \? )?(?<ms>\d+)"), m => Assert.InRange(int.Parse(m.Groups["ms"].Value, CultureInfo.InvariantCulture), 1, 250));
        Assert.All(Regex.Matches(Wwwroot("beweging.css"), @"(?<ms>\d+)ms"), m => Assert.InRange(int.Parse(m.Groups["ms"].Value, CultureInfo.InvariantCulture), 1, 250));
    }

    [Fact]
    public void Elk_knopmenu_zegt_of_het_open_is()
    {
        // toetsen.js sluit een open menu via zijn eigen knop: die moet aria-expanded hebben.
        Assert.Contains(@".knopmenu > button[aria-expanded=""true""]", Wwwroot("toetsen.js"), StringComparison.Ordinal);
        var map = Path.Combine(ViewerwisselTests.Repository(), "src", "Boekerhouden.Administratie", "Components");
        var aantal = 0;
        foreach (var bestand in Directory.EnumerateFiles(map, "*.razor", SearchOption.AllDirectories))
        {
            var bron = File.ReadAllText(bestand);
            foreach (Match m in Regex.Matches(bron, @"<span class=""knopmenu[^""]*"".*?<span class=""menu""", RegexOptions.Singleline))
            {
                aantal++;
                Assert.True(m.Value.Contains("aria-expanded=", StringComparison.Ordinal), $"{Path.GetFileName(bestand)}: een knopmenu zonder aria-expanded.");
            }
        }

        Assert.InRange(aantal, 7, 100);
    }

    private static string Wwwroot(string bestand) => Bron("Boekerhouden.Administratie", "wwwroot", bestand);

    private static string Bron(params string[] delen) => File.ReadAllText(Path.Combine([ViewerwisselTests.Repository(), "src", .. delen]));
}
