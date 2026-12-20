using Boekerhouden.Administratie.Diensten;

namespace Boekerhouden.Administratie.Tests;

/// <summary>
/// Relaties heeft een zoekveld: op naam, IBAN, btw- en KvK-nummer (en code, rekening, omschrijving, plaats, e-mail),
/// zonder op hoofdletters, spaties of punten te letten bij de nummers.
/// </summary>
public sealed class RelatiezoekTests
{
    private static readonly RelatieRegel Bakker = new(
        Guid.NewGuid(), "R0007", "Bakkerij De Korenschoof B.V.", ["NL91ABNA0417164300"], "NL001234567B01", "12345678", "4000",
        Klant: new Klantgegevens(true, Plaats: "Zwolle", Email: "info@korenschoof.test"), Omschrijving: "brood en banket");

    [Theory]
    [InlineData("")]
    [InlineData("   ")]
    [InlineData(null)]
    [InlineData("korenschoof")]
    [InlineData("BAKKERIJ DE")]
    [InlineData("R0007")]
    [InlineData("nl91 abna 0417")]
    [InlineData("0417164300")]
    [InlineData("nl001234567b01")]
    [InlineData("NL0012.34567")]
    [InlineData("1234 5678")]
    [InlineData("4000")]
    [InlineData("banket")]
    [InlineData("zwolle")]
    [InlineData("info@korenschoof")]
    public void De_relatie_past_bij(string? zoek) => Assert.True(Bakker.Past(zoek));

    [Theory]
    [InlineData("slagerij")]
    [InlineData("NL20INGB")]
    [InlineData("87654321")]
    [InlineData("Amsterdam")]
    [InlineData("-")]
    public void De_relatie_past_niet_bij(string zoek) => Assert.False(Bakker.Past(zoek));

    [Fact]
    public void Een_relatie_zonder_nummers_past_alleen_op_naam()
    {
        var kaal = new RelatieRegel(Guid.NewGuid(), "R0001", "Jansen", [], null, null, null);
        Assert.True(kaal.Past("jans"));
        Assert.False(kaal.Past("12"));
    }

    [Fact]
    public void Relaties_heeft_een_zoekveld_boven_de_lijst()
    {
        var pagina = File.ReadAllText(Path.Combine(ViewerwisselTests.Repository(), "src", "Boekerhouden.Administratie", "Components", "Pages", "RelatiesPagina.razor"));
        Assert.Contains("<div class=\"zoekbalk d-flex align-items-center gap-2 mb-3\">", pagina, StringComparison.Ordinal);
        Assert.Contains("placeholder=\"Zoeken op naam, IBAN, btw- of KvK-nummer\" aria-label=\"Zoeken\" @bind=\"zoek\" @bind:event=\"oninput\"", pagina, StringComparison.Ordinal);
        Assert.Contains("relaties.Where(r => r.Past(zoek))", pagina, StringComparison.Ordinal);
        Assert.Contains("@foreach (var r in zichtbaar)", pagina, StringComparison.Ordinal);
        Assert.Contains("<div class=\"leeg-regel\">Geen relaties gevonden.</div>", pagina, StringComparison.Ordinal);

        // Het zoekveld komt na de lege staat: zonder relaties is er niets te zoeken.
        Assert.True(pagina.IndexOf("Nog geen relaties", StringComparison.Ordinal) < pagina.IndexOf("class=\"zoekbalk", StringComparison.Ordinal));
    }
}
