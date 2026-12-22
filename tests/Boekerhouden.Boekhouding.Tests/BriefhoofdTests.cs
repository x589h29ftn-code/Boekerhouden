using Boekerhouden.Boekhouding.Herkenning;

namespace Boekerhouden.Boekhouding.Tests;

/// <summary>
/// De leverancier staat alleen in een afbeelding: het logo of het hele briefpapier. Daaruit komen de naam en de nummers;
/// de rest van de factuur komt uit de getypte tekst. Alle namen en nummers zijn verzonnen.
/// </summary>
public sealed class BriefhoofdTests
{
    private const string Klantblok = "Bakkerij Voorbeeld B.V.\nDorpsstraat 12\n1234 AB  Voorbeelddorp\n";

    private const string Factuur = Klantblok + """
        Factuurnummer    2026-0415
        Factuurdatum    15-04-2026
        Omschrijving    Bedrag
        Gevelwerk volgens offerte    200,00
        Subtotaal    200,00
        BTW 21%    42,00
        Totaal    242,00
        """;

    private static readonly string[] Contact =
    [
        "Havenkade 3, 9203 AB Drachten    info@noordzichtbouw.nl    IBAN nr.    NL20INGB0001234567",
        "Postbus 7    www.noordzichtbouw.nl    KvK nr.    87654321",
        "BTW nr.    8000.00.006.B.01",
    ];

    private static Briefdeel Deel(string tekst, double y, double hoogte, double x = 0.1) => new(tekst, x, y, x + 0.3, y + hoogte);

    [Fact]
    public void Alles_van_de_leverancier_komt_van_het_briefpapier_en_de_rest_uit_de_tekst()
    {
        var tekst = Factuur + "\nHet factuurbedrag wordt afgeschreven van rekeningnummer NL91ABNA0417164300.";

        var zonder = Factuurtekst.Analyseer(tekst);
        var factuur = Factuurtekst.Analyseer(tekst, briefhoofd: new(["NOORDZICHT", "B O U W", .. Contact]));

        // Zonder het briefpapier is de geadresseerde de enige naam; dan is die een gok.
        Assert.Equal("Bakkerij Voorbeeld B.V.", zonder.Naam);
        Assert.False(Factuurtekst.NaamZeker(tekst));
        Assert.Null(zonder.Iban);

        Assert.Equal("NOORDZICHT BOUW", factuur.Naam);
        Assert.Equal("NL800000006B01", factuur.BtwNummer);
        Assert.Equal("87654321", factuur.KvkNummer);
        Assert.Equal("NL20INGB0001234567", factuur.Iban);
        Assert.Equal(("2026-0415", new DateOnly(2026, 4, 15), 242m), (factuur.Factuurnummer, factuur.Factuurdatum, factuur.TotaalInclusief));
        Assert.Equal("Gevelwerk volgens offerte", factuur.Omschrijving);
        Assert.Equal(Herkenningsbron.Tekst, factuur.Bron);
    }

    [Theory]
    [InlineData("Het factuurbedrag zal worden afgeschreven van rekeningnummer NL91 ABNA 0417 1643 00", null)]
    [InlineData("Het bedrag wordt omstreeks 29-04-2026 automatisch geïncasseerd van uw rekening\nNL91ABNA0417164300", null)]
    [InlineData("Wij incasseren het bedrag van NL91ABNA0417164300 op of rond 1 mei.", null)]
    [InlineData("Uw IBAN: NL91ABNA0417164300", null)]
    [InlineData("Wij incasseren van uw rek.nr. NL91ABNA0417164300", null)]
    [InlineData("Het bedrag wordt automatisch van uw rekening afgeschreven. IBAN NL91ABNA0417164300", "NL91ABNA0417164300")]
    [InlineData("Het bedrag wordt geïncasseerd van uw rekening\nIBAN NL91ABNA0417164300 KvK 87654321", "NL91ABNA0417164300")]
    [InlineData("Wij schrijven het bedrag niet af; maak het over naar rekening NL91ABNA0417164300", "NL91ABNA0417164300")]
    [InlineData("Gelieve te betalen op rekeningnummer NL91ABNA0417164300", "NL91ABNA0417164300")]
    [InlineData("Afgeschreven van uw rekening NL91ABNA0417164300 naar onze rekening NL20INGB0001234567", "NL20INGB0001234567")]
    public void Een_rekening_waar_van_wordt_afgeschreven_is_nooit_die_van_de_leverancier(string regel, string? iban) =>
        Assert.Equal(iban, Factuurtekst.Analyseer(Factuur + "\n" + regel).Iban);

    [Theory]
    [InlineData("BTW nr. 8000.00.006.B.01", "NL800000006B01")]
    [InlineData("Btw-nummer: 800000006B01", "NL800000006B01")]
    [InlineData("BTW NL 8000.00.006.B.01", "NL800000006B01")]
    [InlineData("BTW nr. 8000.00.007.B.01", null)]
    [InlineData("Ordernummer 800000006B01", null)]
    public void Een_btw_nummer_zonder_landcode_en_met_puntjes(string regel, string? nummer) =>
        Assert.Equal(nummer, Factuurtekst.Analyseer(Factuur + "\n" + regel).BtwNummer);

    [Theory]
    [InlineData("NL800000006B01")]
    [InlineData("800000006B01")]
    [InlineData("8000.00.006.B.01")]
    [InlineData("NL 8000.00.006.B01")]
    public void Dat_btw_nummer_is_ook_terug_te_vinden_om_het_op_te_laten_lichten(string opFactuur)
    {
        Assert.Contains(Tekstvormen.Compact(opFactuur), Tekstvormen.Btwnummer("NL800000006B01").Select(Tekstvormen.Compact));
        Assert.Equal(["IE1234567T"], Tekstvormen.Btwnummer("IE1234567T"));
        Assert.Empty(Tekstvormen.Btwnummer(null));
    }

    [Fact]
    public void De_naam_in_de_titel_van_het_bestand_telt_alleen_als_die_bij_het_webadres_past()
    {
        string? Naam(params string[] titels) => Factuurtekst.Analyseer(Factuur, briefhoofd: new(["NOORDZICHT", "BOUW", .. Contact], null, titels)).Naam;

        Assert.Equal("Noordzicht Bouw B.V.", Naam("Factuur 2026-0415/Noordzicht Bouw B.V."));
        Assert.Equal("NOORDZICHT BOUW", Naam("Microsoft Word - factuur sjabloon", "Administratie Jansen B.V."));
    }

    [Theory]
    [InlineData("VAN DER MEULE|TECHNIEK", "info@vandermeulentechniek.nl", "VAN DER MEULEN TECHNIEK")]
    [InlineData("Dijkgraaf|AUTOBEDRIJF", "info@autobedrijfdijkgraaf.nl", "Autobedrijf Dijkgraaf")]
    [InlineData("POOLSTER", "www.zeilmakerijpoolster.nl", "ZEILMAKERIJ POOLSTER")]
    [InlineData("Bloem & Blad", "www.bloemenblad.nl", "Bloem & Blad")]
    [InlineData("ZEEPAARD|NOORDZICHT|BOU", "www.noordzichtbouw.nl", "NOORDZICHT BOUW")]
    [InlineData("Noordzicht Bouw B.V.|ZEEPAARD", "www.zeepaard.nl", "Noordzicht Bouw B.V.")]
    public void De_woorden_van_het_logo_en_het_webadres_geven_samen_de_naam(string logo, string adres, string naam) =>
        Assert.Equal(naam, Factuurtekst.Analyseer(Factuur, briefhoofd: new([.. logo.Split('|'), adres])).Naam);

    [Fact]
    public void Zonder_webadres_zijn_de_grootste_letters_bovenaan_de_naam()
    {
        var delen = new[]
        {
            Deel("Al sinds 1950", 0.02, 0.02), Deel("POOLSTER", 0.05, 0.04), Deel("ZEILMAKERIJ", 0.095, 0.02),
            Deel("KEURMERK", 0.05, 0.06, x: 0.7), Deel("ACTIE", 0.6, 0.1),
        };

        var factuur = Factuurtekst.Analyseer(Factuur, briefhoofd: new([.. delen.Select(d => d.Tekst)], delen));

        Assert.Equal("POOLSTER ZEILMAKERIJ", factuur.Naam);
    }

    [Fact]
    public void Een_afbeelding_verdringt_geen_naam_die_al_in_de_tekst_staat()
    {
        var delen = new[] { Deel("PELIKAAN", 0.05, 0.05) };
        var briefhoofd = new Briefhoofd(["PELIKAAN"], delen);
        string? Naam(string boven, string onder = "") => Factuurtekst.Analyseer(boven + "\n" + Factuur + "\n" + onder, eigenNamen: ["Bakkerij Voorbeeld B.V."], briefhoofd: briefhoofd).Naam;

        // Een merk dat de leverancier verkoopt, of een keurmerk: de naam uit de tekst blijft staan.
        Assert.Equal("Loodgieter Wielstra", Naam("Loodgieter Wielstra\nKerkstraat 9\n8701 AB Bolsward\nTel. 0515 12 34 56"));
        Assert.Equal("Fietsenwinkel De Trapper", Naam("Fietsenwinkel De Trapper\nMarktplein 2\ninfo@fietsenwinkeldetrapper.nl"));
        Assert.Equal("Keukenhuis Oost B.V.", Naam("", "Keukenhuis Oost B.V. Industrieweg 3 7400 AA Deventer KvK 87654321"));
        Assert.Equal("PELIKAAN", Naam(""));
    }

    [Fact]
    public void Een_leesfout_in_het_iban_op_het_briefpapier_wordt_hersteld_als_het_dan_klopt()
    {
        string? Rekening(string iban) => Factuurtekst.Analyseer(Factuur, briefhoofd: new(["IBAN " + iban])).Iban;

        Assert.Equal("NL91ABNA0417164300", Rekening("NL91A8NA04I7164300"));
        Assert.Equal("NL91ABNA0417164300", Rekening("NL91 ABNA O417 1643 0O"));
        Assert.Null(Rekening("NL91ABNA0417164301"));
    }

    [Fact]
    public void Op_een_verzamelfactuur_van_een_tankpas_is_de_brandstof_de_omschrijving()
    {
        var tekst = Klantblok + """
            Factuurnummer    48120
            Factuurdatum    15-04-2026
            Datum    Station    Product    Volume    Bedrag
            Kaartnr 123456 Kenteken XX-00-XX    50,00
            Totaal volume    Diesel    40,00
            Totaal    60,50
            """;

        Assert.Equal("Diesel", Factuurtekst.Analyseer(tekst).Omschrijving);
        Assert.Equal("Kaart A5 dubbelzijdig", Factuurtekst.Analyseer(Factuur.Replace("Gevelwerk volgens offerte", "Kaart A5 dubbelzijdig", StringComparison.Ordinal)).Omschrijving);
    }

    [Fact]
    public void Staat_alleen_de_klant_met_adres_in_de_tekst_dan_liever_de_naam_met_een_nummer_erbij()
    {
        Assert.Equal("Noordzicht Bouw B.V.", Factuurtekst.Analyseer(Factuur + "\nNoordzicht Bouw B.V. | KvK 87654321").Naam);

        // Een naam zomaar in een regel is geen leverancier.
        var tekst = Factuur.Replace("Gevelwerk volgens offerte", "Levering aan Jansen B.V.", StringComparison.Ordinal);
        Assert.Equal("Bakkerij Voorbeeld B.V.", Factuurtekst.Analyseer(tekst).Naam);
        Assert.False(Factuurtekst.NaamZeker(tekst));
    }

    [Fact]
    public void Wanneer_de_naam_uit_de_tekst_zeker_is()
    {
        Assert.True(Factuurtekst.NaamZeker("Noordzicht Bouw B.V.\nHavenkade 3\n9203 AB Drachten\nKvK 87654321\n" + Factuur));
        Assert.True(Factuurtekst.NaamZeker("Zeilmakerij Poolster\ninfo@zeilmakerijpoolster.nl\n" + Factuur, ["Bakkerij Voorbeeld B.V."]));
        Assert.False(Factuurtekst.NaamZeker(Factuur));
        Assert.False(Factuurtekst.NaamZeker("info@poolster.nl\n" + Factuur, ["Bakkerij Voorbeeld B.V."]));
    }
}
