using System.Globalization;
using System.Text.RegularExpressions;
using Boekerhouden.Administratie.Components.Gedeeld;

namespace Boekerhouden.Administratie.Tests;

/// <summary>De maatvoering van de grafieken op het dashboard: passend bij de breedte van de tegel, met de maanden goed geschreven.</summary>
public sealed class GrafiekTests
{
    [Fact]
    public void Maanden_kort_onder_de_as()
    {
        Assert.Equal("jan feb mrt apr mei jun jul aug sep okt nov dec",
            string.Join(' ', Enumerable.Range(1, 12).Select(m => Grafiek.Maandkort(new DateOnly(2026, m, 1), false))));
        Assert.Equal("jan 27", Grafiek.Maandkort(new DateOnly(2027, 1, 1), true));
        Assert.Equal("feb", Grafiek.Maandkort(new DateOnly(2027, 2, 1), true));
    }

    [Theory]
    [InlineData(1, "0 3 6 9")]
    [InlineData(2, "0 1 2 3 4 5 6 7 8 9 10 11")]
    [InlineData(4, "0 1 2 3 4 5 6 7 8 9 10 11")]
    public void In_een_smalle_tegel_om_de_drie_maanden_een_naam(int breed, string maanden)
    {
        var vlak = new Grafiek([1000m, -500m], 12, breed);
        Assert.Equal(maanden, string.Join(' ', Enumerable.Range(0, 12).Where(vlak.MetNaam)));
        // Twee staafjes naast elkaar passen in een maand.
        Assert.InRange((2 * vlak.Staafbreedte) + 2, 4, vlak.Band);
        Assert.True(vlak.Midden(11) + (vlak.Band / 2) <= vlak.Breedte);
    }

    [Fact]
    public void De_aanwijsvlakken_sluiten_aan_en_de_uitleg_staat_binnen_de_grafiek()
    {
        var vlak = new Grafiek([1000m], 12, 2);
        var plekken = Enumerable.Range(0, 12).Select(i => Regex.Match(vlak.Raakplek(i), @"^left:(?<l>[\d.]+)%;width:(?<b>[\d.]+)%;bottom:[\d.]+%$"))
            .Select(m => (Links: Getal(m, "l"), Breed: Getal(m, "b"))).ToList();
        for (var i = 1; i < 12; i++)
        {
            Assert.Equal(plekken[i - 1].Links + plekken[i - 1].Breed, plekken[i].Links, 1);
        }

        Assert.InRange(plekken[11].Links + plekken[11].Breed, 95, 100);
        Assert.Null(vlak.Tipkant(0));
        Assert.Null(vlak.Tipkant(5));
        Assert.Equal("links", vlak.Tipkant(6));
        Assert.Equal("links", vlak.Tipkant(11));
    }

    private static double Getal(Match m, string groep) => double.Parse(m.Groups[groep].Value, CultureInfo.InvariantCulture);
}
