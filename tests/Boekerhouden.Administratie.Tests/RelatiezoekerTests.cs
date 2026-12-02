using Boekerhouden.Administratie.Components.Gedeeld;

namespace Boekerhouden.Administratie.Tests;

/// <summary>Zoeken in een lange lijst leveranciers of klanten (Relatiekeuze).</summary>
public sealed class RelatiezoekerTests
{
    private static readonly Relatieoptie[] Lijst =
    [
        new("ABN01", "Aannemersbedrijf Noord B.V."),
        new("MUL01", "Radhaus Müller GmbH"),
        new("JVR01", "J. de Vries Installatie"),
        new("VRI02", "Vriesland Transport V.O.F."),
        new("GRO01", "Groothandel Van der Veen en Zonen"),
    ];

    [Fact]
    public void Zonder_zoektekst_alles_in_dezelfde_volgorde()
    {
        Assert.Equal(Lijst, Relatiezoeker.Zoek(Lijst, null));
        Assert.Equal(Lijst, Relatiezoeker.Zoek(Lijst, "   "));
    }

    [Theory]
    [InlineData("muller", "MUL01")]
    [InlineData("MÜLLER", "MUL01")]
    [InlineData("van der veen", "GRO01")]
    [InlineData("veen groot", "GRO01")]
    [InlineData("jvr", "JVR01")]
    [InlineData("de vries", "JVR01")]
    public void Op_naam_of_code_zonder_hoofdletters_en_accenten(string zoek, string code) =>
        Assert.Equal(code, Assert.Single(Relatiezoeker.Zoek(Lijst, zoek)).Code);

    [Fact]
    public void Wat_met_de_zoektekst_begint_staat_bovenaan()
    {
        // "vries" staat in beide; Vriesland begint ermee en komt eerst.
        Assert.Equal(["VRI02", "JVR01"], Relatiezoeker.Zoek(Lijst, "vries").Select(o => o.Code));
    }

    [Fact]
    public void Niets_gevonden_is_een_lege_lijst() => Assert.Empty(Relatiezoeker.Zoek(Lijst, "bakkerij"));

    [Fact]
    public void Driehonderd_relaties_zoeken_is_snel()
    {
        var veel = Enumerable.Range(1, 300).Select(i => new Relatieoptie($"R{i:000}", $"Relatie nummer {i} B.V.")).ToList();
        var klok = System.Diagnostics.Stopwatch.StartNew();
        for (var i = 0; i < 100; i++)
        {
            Relatiezoeker.Zoek(veel, "nummer 12");
        }

        // Elk woord ergens in de naam: "12" staat ook in 112 en 212, maar die beginnen er niet mee en komen achteraan.
        Assert.Equal(["R012", "R120", "R121", "R122", "R123", "R124", "R125", "R126", "R127", "R128", "R129", "R112", "R212"], Relatiezoeker.Zoek(veel, "nummer 12").Select(o => o.Code));
        Assert.True(klok.ElapsedMilliseconds < 2_000, $"{klok.ElapsedMilliseconds} ms voor 100 keer zoeken");
    }

    [Fact]
    public void Een_treffer_in_de_naam_gaat_voor_een_treffer_in_de_code()
    {
        Relatieoptie[] lijst = [new("K251", "Bakkerij Müller 52"), new("K250", "Groothandel Müller 51")];
        Assert.Equal(["K250", "K251"], Relatiezoeker.Zoek(lijst, "muller 51").Select(o => o.Code));
    }

    [Fact]
    public void Het_begin_van_een_woord_gaat_voor_ergens_in_het_woord()
    {
        Relatieoptie[] lijst = [new("A", "Autobedrijf Transportweg"), new("B", "Transport Snel B.V.")];
        Assert.Equal(["B"], Relatiezoeker.Zoek(lijst, "snel trans").Select(o => o.Code));
        Assert.Equal(["B", "A"], Relatiezoeker.Zoek(lijst, "transport").Select(o => o.Code));
    }
}
