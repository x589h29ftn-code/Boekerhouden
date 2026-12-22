using System.Globalization;
using System.Text.RegularExpressions;

namespace Boekerhouden.Administratie.Tests;

/// <summary>
/// Het verwerkpaneel van de bank: wat je met een mutatie doet staat in één balk onder de regels, zoals bij een
/// inkoopfactuur (boeken, bewaren, de factuur erbij en rechts verwijderen), en niet meer verspreid over vier rijen;
/// onder de regels <em>Nog een regel</em> zoals overal. De btw-keuze en de kop Btw-bedrag passen ook op het smalste
/// paneel. In de browser: <c>scripts/ui/schermafbeeldingen.js</c> (bank-breed-paneel, ook met kostenplaatsen).
/// </summary>
public sealed class BankpaneelTests
{
    private static string Pagina() =>
        File.ReadAllText(Path.Combine(ViewerwisselTests.Repository(), "src", "Boekerhouden.Administratie", "Components", "Pages", "BankPagina.razor"));

    [Fact]
    public void Boeken_bewaren_factuur_en_verwijderen_staan_in_een_balk()
    {
        var pagina = Pagina();
        var begin = pagina.IndexOf("paneelknoppen\"", StringComparison.Ordinal);
        Assert.True(begin > 0, "geen knoppenbalk in het verwerkpaneel");
        var balk = pagina[begin..pagina.IndexOf("@if (factuurUitkomst", begin, StringComparison.Ordinal)];

        Assert.Contains("@onclick=\"Boeken\"", balk, StringComparison.Ordinal);
        Assert.Contains("@onclick=\"BewaarConcept\"", balk, StringComparison.Ordinal);
        Assert.Contains("Factuur toevoegen</label>", balk, StringComparison.Ordinal);
        Assert.Contains("Bevestigd=\"VerwijderGekozen\"", balk, StringComparison.Ordinal);

        // Nergens anders in het paneel nog een losse knop voor dezelfde handelingen.
        Assert.Single(Regex.Matches(pagina, "@onclick=\"Boeken\""));
        Assert.Single(Regex.Matches(pagina, "Bevestigd=\"VerwijderGekozen\""));
        Assert.Single(Regex.Matches(pagina, "Factuur toevoegen</label>"));
    }

    [Fact]
    public void Onder_de_regels_staat_nog_een_regel_en_de_kop_btw_bedrag()
    {
        var pagina = Pagina();
        Assert.DoesNotContain("Regel toevoegen", pagina, StringComparison.Ordinal);
        Assert.Contains("nog-een-regel p-0 me-auto\" @onclick=\"RegelErbij\"", pagina, StringComparison.Ordinal);
        Assert.Contains("k-btwbedrag\" title=\"De btw in het bedrag, volgens de btw-code of zelf ingevuld\">Btw-bedrag</th>", pagina, StringComparison.Ordinal);
    }

    [Fact]
    public void De_btw_kolommen_houden_hun_breedte_ook_met_kostenplaats()
    {
        var css = File.ReadAllText(Path.Combine(ViewerwisselTests.Repository(), "src", "Boekerhouden.Administratie", "wwwroot", "administratie.css"));
        decimal Breedte(string selector) =>
            decimal.Parse(Regex.Match(css, Regex.Escape(selector) + @" \{ width: (?<p>[\d.]+)%; \}").Groups["p"].Value, CultureInfo.InvariantCulture);

        // Het bedrag heeft een vaste maat (rem): 15.000,00 past er dan in; de regels zijn op het smalste paneel 37,5rem breed.
        decimal Bedrag(string selector) =>
            decimal.Parse(Regex.Match(css, Regex.Escape(selector) + @" \{ width: (?<r>[\d.]+)rem; \}").Groups["r"].Value, CultureInfo.InvariantCulture);
        decimal Deel(string selector) => 100m * Bedrag(selector) / 37.5m;
        Assert.True(Bedrag(".bankregels th.k-bedrag") >= 5.5m);
        Assert.True(Bedrag(".bankregels.met-kostenplaats th.k-bedrag") >= 5.5m);

        // Gemeten op het smalste paneel: "Geen btw" heeft 18% nodig, de kop Btw-bedrag 14%.
        Assert.True(Breedte(".bankregels th.k-btw") >= 18m);
        Assert.True(Breedte(".bankregels th.k-btwbedrag") >= 14m);
        Assert.DoesNotMatch(@"\.bankregels\.met-kostenplaats th\.k-btw(bedrag)? \{", css);

        // Wat de vaste kolommen samen nemen laat de omschrijving minstens een vijfde.
        var zonder = Breedte(".bankregels th.k-factuur") + Breedte(".bankregels th.k-rekening") + Breedte(".bankregels th.k-btw")
            + Deel(".bankregels th.k-bedrag") + Breedte(".bankregels th.k-btwbedrag");
        var met = Breedte(".bankregels.met-kostenplaats th.k-factuur") + Breedte(".bankregels.met-kostenplaats th.k-rekening") + Breedte(".bankregels th.k-btw")
            + Deel(".bankregels.met-kostenplaats th.k-bedrag") + Breedte(".bankregels th.k-btwbedrag") + Breedte(".bankregels th.k-kostenplaats");
        Assert.True(zonder <= 80m, $"zonder kostenplaats {zonder}%");
        Assert.True(met <= 80m, $"met kostenplaats {met}%");
    }
}
