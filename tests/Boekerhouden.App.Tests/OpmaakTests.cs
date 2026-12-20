using Boekerhouden.App.Schermen;

namespace Boekerhouden.App.Tests;

/// <summary>Bedragen, datums en tijdstippen zoals de app ze toont.</summary>
public sealed class OpmaakTests
{
    private static readonly DateTimeOffset Nu = new(2026, 12, 19, 10, 24, 0, TimeSpan.FromHours(1));

    [Theory]
    [InlineData("1234.5", "€ 1.234,50")]
    [InlineData("-86.45", "-€ 86,45")]
    [InlineData("0", "€ 0,00")]
    public void Euro(string bedrag, string verwacht) => Assert.Equal(verwacht, Opmaak.Euro(decimal.Parse(bedrag, System.Globalization.CultureInfo.InvariantCulture)));

    [Theory]
    [InlineData("-86.45", "-86,45")]
    [InlineData("2000", "+2.000,00")]
    [InlineData("0", "0,00")]
    public void Bankbedrag_zonder_euroteken_zoals_een_bank(string bedrag, string verwacht) =>
        Assert.Equal(verwacht, Opmaak.Bankbedrag(decimal.Parse(bedrag, System.Globalization.CultureInfo.InvariantCulture)));

    [Fact]
    public void Hele_euros_sluiten_op_het_totaal()
    {
        // 412.318,55 - 373.377,12 = 38.941,43: afgerond moeten omzet en kosten optellen tot het afgeronde resultaat
        // (38.941). Los afgerond werd het 412.319 - 373.377 = 38.942; de euro gaat af bij de grootste afrondingsrest.
        var afgerond = Opmaak.HeleEuros(412318.55m, -373377.12m);
        Assert.Equal(38941m, afgerond.Sum());
        Assert.Equal("€ 412.318", Opmaak.EuroHeel(afgerond[0]));
        Assert.Equal("-€ 373.377", Opmaak.EuroHeel(afgerond[1]));
    }

    [Theory]
    [InlineData("38941.43", "34712.80", "+12,2%")]
    [InlineData("900", "1000", "-10,0%")]
    [InlineData("100", "0", null)]
    [InlineData("-100", "100", null)]
    public void Verschil(string nu, string vorig, string? verwacht) =>
        Assert.Equal(verwacht, Opmaak.Verschil(decimal.Parse(nu, System.Globalization.CultureInfo.InvariantCulture), decimal.Parse(vorig, System.Globalization.CultureInfo.InvariantCulture)));

    [Fact]
    public void Momenten_zoals_je_ze_leest()
    {
        Assert.Equal("vandaag 09:12", Opmaak.Moment(Nu.AddHours(-1).AddMinutes(-12), Nu));
        Assert.Equal("gisteren 16:05", Opmaak.Moment(new DateTimeOffset(2026, 12, 18, 16, 5, 0, TimeSpan.FromHours(1)), Nu));
        Assert.Equal("ma 20:15", Opmaak.Moment(new DateTimeOffset(2026, 12, 14, 20, 15, 0, TimeSpan.FromHours(1)), Nu));
        Assert.Equal("3 sep", Opmaak.Moment(new DateTimeOffset(2026, 9, 3, 19, 30, 0, TimeSpan.FromHours(2)), Nu));
    }

    [Fact]
    public void Dagen_boven_een_lijst()
    {
        var vandaag = new DateOnly(2026, 12, 19);
        Assert.Equal("Vandaag", Opmaak.DagVan(vandaag, vandaag));
        Assert.Equal("Gisteren", Opmaak.DagVan(vandaag.AddDays(-1), vandaag));
        Assert.Equal("Zaterdag 12 december", Opmaak.DagVan(new DateOnly(2026, 12, 12), vandaag));
        Assert.Equal("Vrijdag 12 december 2025", Opmaak.DagVan(new DateOnly(2025, 12, 12), vandaag));
        Assert.Equal("12 dec", Opmaak.Kort(new DateOnly(2026, 12, 12), vandaag));
        Assert.Equal("december", Opmaak.Maandnaam(12));
    }
}
