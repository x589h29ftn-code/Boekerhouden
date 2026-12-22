using Boekerhouden.Boekhouding.Bank;
using Boekerhouden.Boekhouding.Regels;

namespace Boekerhouden.Boekhouding.Tests;

/// <summary>De regel die het bankpaneel voorstelt bij een mutatie, en of die op de mutatie past.</summary>
public sealed class AutoherkenningTests
{
    private const string Iban = "NL91ABNA0417164300";

    private static Bankmutatie Mutatie(string? naam, string omschrijving = "", decimal bedrag = -62.40m) => new(new(2026, 3, 2), bedrag, omschrijving, naam is null ? null : Iban, naam);

    [Theory]
    [InlineData("Telecombedrijf Lijn B.V.", "Telecombedrijf")]
    [InlineData("KPN B.V.", "KPN")]
    [InlineData("Gemeente Middenveld", "Gemeente Middenveld")]
    [InlineData("Stichting De Brug", "Stichting De Brug")]
    [InlineData("A. de Wit", "A. de Wit")]
    [InlineData("J.P. van der Berg e/o", "J.P. van der Berg")]
    [InlineData("De", "De")]
    public void Zoeken_op_wat_er_in_de_naam_iets_zegt(string naam, string tekst) =>
        Assert.Equal(tekst, Autoherkenning.Voorstel(Mutatie(naam)).Tekst);

    [Theory]
    [InlineData("Kosten zakelijke rekening maart", "Kosten zakelijke rekening")]
    [InlineData("Huur maart 2026", "Huur")]
    [InlineData("BEA, Betaalpas Tankstation Peelo,PAS012 NR:4X1234, 02.03.26/08:12 ASSEN", "BEA, Betaalpas Tankstation")]
    [InlineData("BEA, Betaalpas De Molen,PAS012 NR:4X1234", "BEA, Betaalpas De Molen")]
    [InlineData("12345 Kosten overboeking", "12345 Kosten overboeking")]
    public void Zonder_naam_het_vaste_begin_van_de_omschrijving(string omschrijving, string tekst) =>
        Assert.Equal(tekst, Autoherkenning.Voorstel(Mutatie(null, omschrijving)).Tekst);

    [Fact]
    public void De_voorgestelde_regel_past_altijd_op_de_mutatie_zelf()
    {
        foreach (var m in new[]
                 {
                     Mutatie("Telecombedrijf Lijn B.V.", "Factuur 8001"), Mutatie(null, "Kosten zakelijke rekening maart", -0.35m), Mutatie("A. de Wit", "Declaratie", -1200m),
                     Mutatie(null, "BEA, Betaalpas De Molen,PAS012 NR:4X1234"), Mutatie("Betaalautomaten Verwerker", "Afrekening", 1845.20m), Mutatie("ING", "Rente", 1m),
                 })
        {
            var v = Autoherkenning.Voorstel(m);
            var inNaam = m.TegenNaam?.Contains(v.Tekst, StringComparison.OrdinalIgnoreCase) == true;
            Assert.Null(Autoherkenning.PastNiet(new Verwerkingsregel("x", "4000", NaamBevat: inNaam ? v.Tekst : null, OmschrijvingBevat: inNaam ? null : v.Tekst, BedragVan: v.Van, BedragTot: v.Tot), m));
        }

        Assert.Equal((0m, 10m), (Autoherkenning.Voorstel(Mutatie(null, "Kosten", -0.35m)).Van, Autoherkenning.Voorstel(Mutatie(null, "Kosten", -0.35m)).Tot));
    }

    [Fact]
    public void Een_regel_die_niet_past_zegt_waarom()
    {
        var m = Mutatie("Telecombedrijf Lijn B.V.", "Factuur 8001");
        Assert.Equal("De regel past niet op deze mutatie: “Telcom” staat niet in de naam of de omschrijving.", Autoherkenning.PastNiet(new("x", "4310", OmschrijvingBevat: "Telcom"), m));
        Assert.Equal("De regel past niet op deze mutatie: € 62,40 valt buiten het bedrag van en tot.", Autoherkenning.PastNiet(new("x", "4310", NaamBevat: "Telecom", BedragVan: 1, BedragTot: 50), m));
    }

    [Theory]
    [InlineData("ING", "Betaling factuur 12", false)]
    [InlineData("ING", "ING Bank N.V.", true)]
    [InlineData("NS", "Pensioenfonds Zuid", false)]
    [InlineData("NS", "NS Groep", true)]
    [InlineData("KPN", "K.P.N. B.V.", true)]
    [InlineData("KPN", "Incasso KPNMobiel", true)]
    [InlineData("Bol", "bol.com b.v.", true)]
    [InlineData("Bol", "Symbolon Advies", false)]
    [InlineData("K.P.N.", "KPN Zakelijk", true)]
    [InlineData("belasting", "Omzetbelasting 1e kwartaal", true)]
    [InlineData("a/b", "Rit a/b Assen", true)]
    [InlineData("De", "De Molen", true)]
    public void Een_afkorting_telt_alleen_aan_het_begin_van_een_woord(string zoek, string tekst, bool past) =>
        Assert.Equal(past, new Verwerkingsregel("x", "4000", OmschrijvingBevat: zoek).Past(new(Verwerkingssoort.Bankmutatie, null, null, -10m, tekst)));

    [Fact]
    public void Geld_terug_van_een_partij_waar_alleen_aan_betaald_is_komt_eerst_langs()
    {
        var geheugen = new Leergeheugen(drempel: 2);
        Verwerkingsgegevens Huur(decimal bedrag) => new(Verwerkingssoort.Bankmutatie, null, "Vastgoed", bedrag, TegenIban: Iban);
        geheugen.Onthoud(Huur(-1500m), new Keuze("4100", null));
        geheugen.Onthoud(Huur(-1500m), new Keuze("4100", null));
        Assert.True(geheugen.Voorstel(Huur(-1500m))!.Automatisch);

        var terug = geheugen.Voorstel(Huur(1500m))!;
        Assert.False(terug.Automatisch);
        Assert.Equal((Afwijkingssoort.Richting, "Nu een ontvangst; eerder alleen betalingen."), (terug.Afwijkingen.Single().Soort, terug.Afwijkingen.Single().Melding));
        Assert.Contains("eerdere boekingen (automatisch tot € 1.875,00)", geheugen.Voorstel(Huur(-3000m))!.Afwijkingen.Single().Melding, StringComparison.Ordinal);

        // Eén keer bevestigd, dan is ook die richting bekend.
        geheugen.Onthoud(Huur(1500m), new Keuze("4100", null));
        Assert.True(geheugen.Voorstel(Huur(1500m))!.Automatisch);
    }
}
