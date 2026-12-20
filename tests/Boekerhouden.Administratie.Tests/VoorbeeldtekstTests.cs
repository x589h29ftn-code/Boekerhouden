using System.Globalization;
using System.Text.RegularExpressions;

namespace Boekerhouden.Administratie.Tests;

/// <summary>
/// Voorbeeldtekst (placeholder) die niet in zijn veld past, wordt niet zomaar afgekapt: de kolom Eenheid van een
/// verkoopregel is breed genoeg voor <em>uur, stuk</em>, en de standaardomschrijving in een inkoopregel (vaak langer dan
/// de kolom) eindigt op puntjes met de hele tekst in de tooltip. In de browser: <c>scripts/ui/consistentie.js</c>
/// (voorbeeldtekst afgekapt, ook op Factuur verwerken).
/// </summary>
public sealed class VoorbeeldtekstTests
{
    private static string Bron(params string[] pad) =>
        File.ReadAllText(Path.Combine([ViewerwisselTests.Repository(), "src", "Boekerhouden.Administratie", .. pad])).ReplaceLineEndings("\n");

    [Fact]
    public void De_omschrijving_van_een_inkoopregel_toont_de_standaard_ook_in_de_tooltip()
    {
        var pagina = Bron("Components", "Pages", "FactuurVerwerken.razor");
        var veld = Regex.Match(pagina, @"<input [^\n]*aria-label=""Omschrijving regel"" />").Value;
        Assert.Contains(@"placeholder=""@Regelomschrijving""", veld, StringComparison.Ordinal);
        Assert.Contains(@"title=""@(string.IsNullOrEmpty(regel.Omschrijving) ? Regelomschrijving : regel.Omschrijving)""", veld, StringComparison.Ordinal);
        Assert.Contains("private string Regelomschrijving => Omschrijvingssjabloon.IsSjabloon(omschrijving) ? Omschrijvingssjabloon.Vul(omschrijving, Variabelen) : omschrijving;", pagina, StringComparison.Ordinal);
    }

    [Fact]
    public void Een_regelveld_dat_niet_past_eindigt_op_puntjes()
    {
        var css = Bron("wwwroot", "administratie.css");
        Assert.Contains(":is(.regeltabel, .bankregels) input.form-control {\n    text-overflow: ellipsis;\n}", css, StringComparison.Ordinal);
    }

    [Fact]
    public void De_kolom_eenheid_heeft_ruimte_voor_de_voorbeeldtekst()
    {
        var regels = Bron("Components", "Gedeeld", "Verkoopregels.razor");
        Assert.Contains(@"placeholder=""@(regel.Vast ? null : ""uur, stuk"")""", regels, StringComparison.Ordinal);
        // 5,5rem liet na de celruimte en de padding van het veld 48 px over; "uur, stuk" is 53 px breed.
        var breedte = decimal.Parse(Regex.Match(regels, @"<th style=""width:([\d.]+)rem"">Eenheid</th>").Groups[1].Value, CultureInfo.InvariantCulture);
        Assert.True(breedte >= 6.25m, $"Eenheid is {breedte}rem breed");
    }
}
