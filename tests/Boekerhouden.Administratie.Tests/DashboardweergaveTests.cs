using System.Text.RegularExpressions;

namespace Boekerhouden.Administratie.Tests;

/// <summary>
/// Het dashboard rustig: de tegels in een rij even hoog (de grafieken twee rijen, de kerngetallen ernaast vullen die),
/// de titel van een widget als link in plaats van een losse pijl, bij elke grafiek dezelfde schakelaar Grafiek/Tabel en
/// de liquiditeit als lijn met een duidelijke nullijn. Het lezen en schrijven van de grootte staat in
/// <see cref="DashboardDienstTests"/>; in de browser: <c>scripts/ui/schermafbeeldingen.js</c> (dashboard).
/// </summary>
public sealed class DashboardweergaveTests
{
    [Fact]
    public void De_titel_van_een_widget_is_de_link_zonder_losse_pijl()
    {
        var pagina = Bron("Components", "Pages", "DashboardPagina.razor");
        Assert.DoesNotContain("widgetlink", pagina, StringComparison.Ordinal);
        Assert.DoesNotContain("chevron-right", pagina, StringComparison.Ordinal);
        Assert.Contains("@if (!aanpassen && Link(keuze.Soort) is { } pad)", pagina, StringComparison.Ordinal);
        Assert.Contains(@"<h2><a class=""widgettitel"" href=""@pad"">@Titel(keuze)<Icoon Naam=""caret-right"" /></a></h2>", pagina, StringComparison.Ordinal);
        // Eén h2 per tak: met link en zonder (bij aanpassen of een widget zonder pagina).
        Assert.Equal(2, Regex.Count(pagina, @"<h2>(<a class=""widgettitel""|@Titel\(keuze\)</h2>)"));

        var css = Bron("wwwroot", "administratie.css");
        Assert.DoesNotContain(".widgetlink", css, StringComparison.Ordinal);
        Assert.Contains(".widget:hover .widgettitel .icoon, .widgettitel:focus-visible .icoon { opacity: 1; }", css, StringComparison.Ordinal);
    }

    [Fact]
    public void Tegels_in_een_rij_zijn_even_hoog()
    {
        var css = Bron("wwwroot", "vormgeving.css");
        var blok = Regex.Match(css, @"\n\.dashboard \{(?<regels>[^}]*)\}").Groups["regels"].Value;
        Assert.Contains("align-items: stretch;", blok, StringComparison.Ordinal);
        Assert.Contains("grid-auto-rows: minmax(8.5rem, auto);", blok, StringComparison.Ordinal);
        Assert.Contains("grid-auto-flow: row dense;", blok, StringComparison.Ordinal);
        Assert.DoesNotContain("align-items: start", css[css.IndexOf("Dashboard: de tegels", StringComparison.Ordinal)..][..600], StringComparison.Ordinal);
        Assert.Contains(".dashboard .widget.h2 { grid-row: span 2;", Bron("wwwroot", "administratie.css"), StringComparison.Ordinal);
    }

    [Theory]
    [InlineData("Maandgrafiek.razor")]
    [InlineData("Liquiditeitsgrafiek.razor")]
    public void Elke_grafiek_heeft_dezelfde_schakelaar_grafiek_of_tabel(string grafiek)
    {
        var bron = Bron("Components", "Gedeeld", grafiek);
        Assert.Equal(1, Regex.Count(bron, @"<Weergavewissel @bind-Tabel=""tabel"" />"));
        Assert.DoesNotContain("btn-link", bron, StringComparison.Ordinal);
        Assert.DoesNotContain(@"""Grafiek"" : ""Tabel""", bron, StringComparison.Ordinal);
    }

    [Fact]
    public void De_schakelaar_toont_welke_weergave_gekozen_is()
    {
        var wissel = Bron("Components", "Gedeeld", "Weergavewissel.razor");
        Assert.Contains(@"aria-label=""Grafiek""", wissel, StringComparison.Ordinal);
        Assert.Contains(@"aria-label=""Tabel""", wissel, StringComparison.Ordinal);
        // aria-pressed als tekst: een bool laat Blazor bij onwaar helemaal weg.
        Assert.Equal(2, Regex.Count(wissel, @"aria-pressed=""@\(Tabel \? ""(true|false)"" : ""(true|false)""\)"""));
        Assert.Contains(@"<Icoon Naam=""chart-column"" />", wissel, StringComparison.Ordinal);
        Assert.Contains(@"<Icoon Naam=""table"" />", wissel, StringComparison.Ordinal);
        Assert.Contains(".weergavewissel button.gekozen {", Bron("wwwroot", "administratie.css"), StringComparison.Ordinal);
    }

    [Fact]
    public void Bij_de_tabel_geen_legenda()
    {
        var bron = Bron("Components", "Gedeeld", "Maandgrafiek.razor");
        var kop = bron[bron.IndexOf(@"<div class=""grafiekkop"">", StringComparison.Ordinal)..bron.IndexOf("<Weergavewissel", StringComparison.Ordinal)];
        Assert.Matches(@"@if \(!tabel\)\s*\{\s*<span class=""legenda"">", kop);
        Assert.Equal(3, Regex.Count(kop, @"<span class=""legenda"">"));
    }

    [Fact]
    public void De_liquiditeit_is_een_lijn_met_een_duidelijke_nullijn()
    {
        var bron = Bron("Components", "Gedeeld", "Liquiditeitsgrafiek.razor");
        Assert.DoesNotContain(@"class=""vlak""", bron, StringComparison.Ordinal);
        Assert.DoesNotContain("Vlakpad", bron, StringComparison.Ordinal);
        Assert.Contains(@"<polyline class=""lijn""", bron, StringComparison.Ordinal);
        Assert.Contains(@"class=""raster @(t == 0 ? ""nul"" : null)""", bron, StringComparison.Ordinal);

        var css = Bron("wwwroot", "administratie.css");
        Assert.DoesNotContain(".liquiditeitsgrafiek .vlak", css, StringComparison.Ordinal);
        // Het raster in de kleur van de lijnen (ook donker), de nullijn duidelijker.
        Assert.Contains(".maandgrafiek .raster { stroke: var(--bh-lijn);", css, StringComparison.Ordinal);
        Assert.Contains(".maandgrafiek .raster.nul { stroke: var(--bh-zacht);", css, StringComparison.Ordinal);
        // De rand om de punten in de kleur van het vlak (wit of donker), niet altijd wit.
        Assert.Contains(".maandgrafiek .punt { fill: var(--grafiek-3); stroke: var(--bh-oppervlak, #fff);", css, StringComparison.Ordinal);
    }

    private static string Bron(params string[] delen) =>
        File.ReadAllText(Path.Combine([ViewerwisselTests.Repository(), "src", "Boekerhouden.Administratie", .. delen]));
}
