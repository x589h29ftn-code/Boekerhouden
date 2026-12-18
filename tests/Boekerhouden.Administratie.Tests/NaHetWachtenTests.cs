using System.Text.RegularExpressions;
using Boekerhouden.Administratie.Components.Pages;
using Boekerhouden.Administratie.Diensten;

namespace Boekerhouden.Administratie.Tests;

/// <summary>
/// Na een lange stap buiten de draad van het venster (een auditfile, een afschrift, een loonjournaal, alles opnieuw
/// herkennen) kan de gebruiker al verder zijn. Blazor houdt het component van een pagina vast als alleen de
/// administratie verandert (zelfde pagina, ander Id): de uitkomst van de ene administratie kwam dan op het scherm van de
/// andere, en het omgezette afschrift of het loonjournaal van de ene werd bij de andere ingelezen of geboekt. Elke pagina
/// kijkt daarom na het wachten of hij nog bij dezelfde administratie is; anders volgt een melding met een link.
/// </summary>
public sealed partial class NaHetWachtenTests
{
    [Theory]
    [InlineData("AdministratieNieuw.razor")]
    [InlineData("BankPagina.razor")]
    [InlineData("InkoopPagina.razor")]
    [InlineData("MemoriaalPagina.razor")]
    public void Na_het_wachten_kijkt_de_pagina_of_hij_er_nog_is(string pagina)
    {
        var regels = File.ReadAllLines(Path.Combine(Repository(), "src", "Boekerhouden.Administratie", "Components", "Pages", pagina));
        var plekken = Enumerable.Range(0, regels.Length).Where(i => regels[i].Contains("await Task.Run(", StringComparison.Ordinal)).ToList();
        Assert.NotEmpty(plekken);
        foreach (var i in plekken)
        {
            // Binnen een paar regels na het wachten: Hier(administratie), of bij een nieuwe administratie "weg".
            var daarna = string.Join('\n', regels.Skip(i + 1).Take(8));
            Assert.True(Controle().IsMatch(daarna), $"{pagina}:{i + 1} gebruikt de uitkomst zonder te kijken of de pagina er nog is");
        }
    }

    [Fact]
    public void Een_omgezet_afschrift_wordt_alleen_bij_zijn_eigen_administratie_ingelezen()
    {
        var bank = File.ReadAllText(Path.Combine(Repository(), "src", "Boekerhouden.Administratie", "Components", "Pages", "BankPagina.razor"));
        Assert.Contains("if (omzetting is not { } o || omzettingVan != Id)", bank, StringComparison.Ordinal);
        Assert.Matches(@"Hier\(administratie\)\s*\?\s*uitkomst|if \(Hier\(administratie\)\)\s*\{\s*opnieuw = uitkomst;", bank);
    }

    [Fact]
    public void Een_loonjournaal_van_een_andere_administratie_gaat_terug_in_zijn_eigen_rij()
    {
        var memoriaal = File.ReadAllText(Path.Combine(Repository(), "src", "Boekerhouden.Administratie", "Components", "Pages", "MemoriaalPagina.razor"));
        Assert.Contains("Overdracht.Geef(Overalinlezen.Memoriaaldoel(administratie), bestandsnaam, inhoud)", memoriaal, StringComparison.Ordinal);
        Assert.DoesNotContain("Memoriaaldoel(Id), naam, inhoud", memoriaal, StringComparison.Ordinal);
    }

    [Fact]
    public void Een_melding_met_een_link_heeft_geen_ongedaan_maken()
    {
        var meldingen = new Meldingen();
        meldingen.Toon("Geboekt", () => Task.FromResult<string?>(null));
        meldingen.Toon("Afschrift juni.sta ingelezen.", new Meldinglink("/a/1/bank", "Bekijken"));

        Assert.False(meldingen.Huidig!.KanOngedaan);
        Assert.Equal(new Meldinglink("/a/1/bank", "Bekijken"), meldingen.Huidig.Link);
    }

    [Fact]
    public async Task Na_een_melding_met_een_link_maakt_ongedaan_maken_niets_meer_ongedaan()
    {
        var meldingen = new Meldingen();
        var keren = 0;
        meldingen.Toon("Geboekt", () => { keren++; return Task.FromResult<string?>(null); });
        meldingen.Toon("Klaar.", new Meldinglink("/", "Openen"));

        await meldingen.MaakOngedaan();

        Assert.Equal(0, keren);
        Assert.Equal("Klaar.", meldingen.Huidig!.Tekst);
    }

    [Fact]
    public void De_melding_van_een_ronde_telt_wat_er_is_ingelezen()
    {
        var gelukt = Uitkomst<Bankinlezing>.Met(new Bankinlezing(1, 3, 0, 0, []));
        var mislukt = Uitkomst<Bankinlezing>.Mislukt("niet te lezen");

        Assert.Equal("Afschrift juni.sta ingelezen.", BankPagina.Ingelezen([("juni.sta", gelukt)]));
        Assert.Equal("Afschrift juni.sta niet ingelezen.", BankPagina.Ingelezen([("juni.sta", mislukt)]));
        Assert.Equal("1 van 2 afschriften ingelezen.", BankPagina.Ingelezen([("juni.sta", gelukt), ("juli.sta", mislukt)]));
        Assert.Equal("2 afschriften ingelezen.", BankPagina.Ingelezen([("juni.sta", gelukt), ("juli.sta", gelukt)]));
    }

    [Fact]
    public void Hetzelfde_bestand_twee_keer_wacht_maar_een_keer()
    {
        // Twee keer "Openen met" op hetzelfde loonjournaal: anders werd het twee keer geboekt.
        var overdracht = new Bestandoverdracht();
        Assert.True(overdracht.Geef("memoriaal:1", "loon.pdf", [1, 2, 3]));
        Assert.True(overdracht.Geef("memoriaal:1", "loon.pdf", [1, 2, 3]));
        Assert.Equal(1, overdracht.Aantal("memoriaal:1"));

        // Een ander bestand met dezelfde naam, of hetzelfde voor een andere administratie, wacht wel.
        Assert.True(overdracht.Geef("memoriaal:1", "loon.pdf", [1, 2, 4]));
        Assert.True(overdracht.Geef("memoriaal:2", "loon.pdf", [1, 2, 3]));
        Assert.Equal(2, overdracht.Aantal("memoriaal:1"));
        Assert.Equal(1, overdracht.Aantal("memoriaal:2"));
    }

    [Fact]
    public void Het_sleepvlak_houdt_alleen_vast_wat_de_pagina_neemt_en_herkent_ook_de_grootte()
    {
        var script = File.ReadAllText(Path.Combine(Repository(), "src", "Boekerhouden.Administratie", "wwwroot", "sleepvlak.js"));
        Assert.Contains("!veld.hasAttribute('data-vasthouden')", script, StringComparison.Ordinal);
        Assert.Contains("bestand.size === gekozen[j].grootte", script, StringComparison.Ordinal);

        var vlak = File.ReadAllText(Path.Combine(Repository(), "src", "Boekerhouden.Administratie", "Components", "Gedeeld", "Sleepvlak.razor"));
        Assert.Contains("BijKeuze.HasDelegate ? \"\" : null", vlak, StringComparison.Ordinal);
        Assert.Contains("new Gekozenbestand(b.Name, b.Size)", vlak, StringComparison.Ordinal);
    }

    [GeneratedRegex(@"Hier\(administratie\)|if \(weg\)")]
    private static partial Regex Controle();

    private static string Repository()
    {
        var map = new DirectoryInfo(AppContext.BaseDirectory);
        while (map is not null && !File.Exists(Path.Combine(map.FullName, "Boekerhouden.slnx")))
        {
            map = map.Parent;
        }

        return map?.FullName ?? throw new InvalidOperationException("De map van de repository is niet gevonden.");
    }
}
