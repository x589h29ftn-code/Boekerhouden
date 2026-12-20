using Boekerhouden.Administratie.Data;
using Boekerhouden.Administratie.Diensten;

namespace Boekerhouden.Administratie.Tests;

/// <summary>
/// Inkoop › Te verwerken heeft dezelfde kop als Verkoop: de regel "n te verwerken · m facturen in de periode" en een
/// periodekeuze. Standaard alle jaren, zodat geen factuur uit de werkvoorraad buiten beeld valt.
/// </summary>
public sealed class InkoopkopTests
{
    [Theory]
    [InlineData("2025-12-15", true)]
    [InlineData("2025-01-01", true)]
    [InlineData("2025-12-31", true)]
    [InlineData("2024-12-31", false)]
    [InlineData("2026-01-01", false)]
    public void Een_document_valt_op_zijn_factuurdatum_in_de_periode(string factuurdatum, bool erin)
    {
        // Ingelezen in een ander jaar: de factuurdatum telt.
        var document = Document(DateOnly.Parse(factuurdatum, System.Globalization.CultureInfo.InvariantCulture), new DateTimeOffset(2026, 3, 2, 12, 0, 0, TimeSpan.Zero));
        Assert.Equal(erin, document.InPeriode(new(2025, 1, 1), new(2025, 12, 31)));
    }

    [Fact]
    public void Zonder_factuurdatum_telt_de_dag_van_inlezen()
    {
        // Bijv. een scan die (nog) niet gelezen is: die valt in de periode waarin hij is ingelezen.
        var document = Document(null, new DateTimeOffset(2025, 11, 20, 12, 0, 0, TimeSpan.Zero));
        Assert.True(document.InPeriode(new(2025, 1, 1), new(2025, 12, 31)));
        Assert.False(document.InPeriode(new(2026, 1, 1), new(2026, 12, 31)));
    }

    [Fact]
    public void De_kop_van_inkoop_is_die_van_verkoop_met_standaard_alle_jaren()
    {
        var pagina = File.ReadAllText(Path.Combine(ViewerwisselTests.Repository(), "src", "Boekerhouden.Administratie", "Components", "Pages", "InkoopPagina.razor"));

        // De regel onder de titel zoals bij Verkoop, ook als er niets te verwerken is.
        Assert.Contains("<span>@lijst.Count te verwerken</span>", pagina, StringComparison.Ordinal);
        Assert.Contains("@geboekt @(geboekt == 1 ? \"factuur\" : \"facturen\") @(alleJaren ? \"in alle jaren\" : $\"in {Periodetekst}\")", pagina, StringComparison.Ordinal);
        Assert.DoesNotContain("alles verwerkt", pagina, StringComparison.Ordinal);

        // Alle jaren staat standaard aan; uit geeft de periodekeuze, en de periode staat in de link.
        Assert.Contains("private bool alleJaren = true;", pagina, StringComparison.Ordinal);
        Assert.Contains("id=\"alle-jaren\"", pagina, StringComparison.Ordinal);
        Assert.Contains("<PeriodeKeuze Van=\"van\" Tot=\"tot\" Gewijzigd=\"KiesPeriode\" />", pagina, StringComparison.Ordinal);
        Assert.Contains("[SupplyParameterFromQuery(Name = \"van\")]", pagina, StringComparison.Ordinal);
        Assert.Contains("d.InPeriode(van, tot)", pagina, StringComparison.Ordinal);
        Assert.Contains("Geen documenten te verwerken in deze periode", pagina, StringComparison.Ordinal);

        // Opnieuw herkennen gaat over de hele werkvoorraad, niet alleen over de periode.
        Assert.Contains("@if (alles is { Count: > 0 })", pagina, StringComparison.Ordinal);
    }

    private static DocumentRegel Document(DateOnly? factuurdatum, DateTimeOffset ingelezen) =>
        new(Guid.NewGuid(), "factuur.pdf", Documentstatus.TeVerwerken, Documentsoort.Factuur, "Belnet B.V.", "BN-1", factuurdatum, 24.99m, null, ingelezen, "Bea Beheer");
}
