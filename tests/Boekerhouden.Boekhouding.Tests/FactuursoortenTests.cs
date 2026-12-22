using Boekerhouden.Boekhouding.Herkenning;

namespace Boekerhouden.Boekhouding.Tests;

/// <summary>Uiteenlopende (verzonnen) facturen: waar de gegevens staan en hoe ze heten, verschilt per leverancier.</summary>
public sealed class FactuursoortenTests
{
    private static HerkendeFactuur Lees(string tekst, Herkenningsbron bron = Herkenningsbron.Tekst) =>
        Factuurtekst.Analyseer(tekst, bron, eigenNamen: ["Bakkerij Voorbeeld B.V."]);

    [Fact]
    public void Een_creditfactuur_zonder_mintekens_is_toch_negatief()
    {
        const string Credit = """
            Schoonmaakbedrijf Glans
            Emmerstraat 5, 9700 AA Groningen
            Bakkerij Voorbeeld B.V.
            Creditfactuur
            Creditfactuurnummer: 2026-C012
            Datum: 30 november 2026
            Omschrijving    Bedrag
            Correctie schoonmaak week 46    € 80,00
            Subtotaal    € 80,00
            BTW 21%    € 16,80
            Te ontvangen    € 96,80
            """;

        var f = Lees(Credit);
        Assert.Equal(("2026-C012", -80m, -16.80m, -96.80m, 21m), (f.Factuurnummer, f.TotaalExclusief, f.TotaalBtw, f.TotaalInclusief, f.EnigTarief));

        // Met mintekens (ervoor of erachter) hetzelfde, en een gewone factuur die een creditnota noemt blijft positief.
        Assert.Equal(-96.80m, Lees(Credit.Replace("€ 80,00", "80,00-", StringComparison.Ordinal).Replace("€ 16,80", "16,80-", StringComparison.Ordinal).Replace("€ 96,80", "96,80-", StringComparison.Ordinal)).TotaalInclusief);
        Assert.Equal(-96.80m, Lees(Credit.Replace("€ ", "€ -", StringComparison.Ordinal)).TotaalInclusief);
        var gewoon = Credit.Replace("Creditfactuurnummer", "Factuurnummer", StringComparison.Ordinal).Replace("Creditfactuur\n", "Factuur\n", StringComparison.Ordinal)
            .Replace("Te ontvangen", "Totaal", StringComparison.Ordinal) + "\nReclames binnen 8 dagen; u ontvangt dan een creditnota.";
        Assert.Equal((80m, 96.80m), (Lees(gewoon).TotaalExclusief, Lees(gewoon).TotaalInclusief));
    }

    [Theory]
    [InlineData("Wij verzoeken u € 3.888,00 over te maken op NL91 ABNA 0417 1643 00 en € 972,00 op onze G-rekening NL44 RABO 0123 4567 89.", "NL91ABNA0417164300")]
    [InlineData("G-rekening NL44 RABO 0123 4567 89    Rekening NL91 ABNA 0417 1643 00", "NL91ABNA0417164300")]
    [InlineData("IBAN NL44 RABO 0123 4567 89 (G-rekening)    IBAN NL91 ABNA 0417 1643 00", "NL91ABNA0417164300")]
    [InlineData("Storten op G-rekeningnummer: NL44 RABO 0123 4567 89", null)]
    [InlineData("Rekening: BE68 5390 0754 7034 BIC: KREDBEBB", "BE68539007547034")]
    [InlineData("IBAN NL44 RABO 0123 4567 89 BIC RABONL2U", "NL44RABO0123456789")]
    public void De_rekening_van_de_leverancier_en_nooit_de_g_rekening(string regel, string? iban) =>
        Assert.Equal(iban, Lees($"Tegelzetter Voorbeeld\nFactuurnummer 2026-188\nTotaal € 4.860,00\n{regel}").Iban);

    [Fact]
    public void Labels_naast_elkaar_met_de_waarden_eronder()
    {
        var f = Lees("""
            Drukkerij Inktvis B.V.
            Persstraat 12, 1300 AA Almere
            Bakkerij Voorbeeld B.V.
            Factuurnummer    Factuurdatum    Vervaldatum    Klantnummer
            DI-26.4471    03-12-2026    02-01-2027    10233
            Omschrijving    Aantal    Prijs per 1000    Totaal
            Flyers A5 full colour    5.000    € 53,60    € 268,00
            Totaal excl.    Btw %    Btw    Totaal incl.
            € 268,00    21    € 56,28    € 324,28
            """);

        Assert.Equal(("DI-26.4471", new DateOnly(2026, 12, 3), new DateOnly(2027, 1, 2)), (f.Factuurnummer, f.Factuurdatum, f.Vervaldatum));
        Assert.Equal((268m, 56.28m, 324.28m, "Flyers A5 full colour"), (f.TotaalExclusief, f.TotaalBtw, f.TotaalInclusief, f.Omschrijving));
    }

    [Theory]
    [InlineData("Versgroothandel Oost B.V.    Factuur 26120417", "26120417")]
    [InlineData("Verkoopfactuur V26/00712", "V26/00712")]
    [InlineData("Factuur: T 26-0933 d.d. 6/11/26", "T 26-0933")]
    [InlineData("Factuurnummer 9014 2281 7755", "9014 2281 7755")]
    [InlineData("Factuurnummer\n9014 2281 7755", "9014 2281 7755")]
    [InlineData("Creditnummer CN260044", "CN260044")]
    [InlineData("Declaratienummer: 20261433", "20261433")]
    [InlineData("Meelhandel BV    FACTUUR\nNr.: 2026/11/0457", "2026/11/0457")]
    [InlineData("Rechnungsnummer    RE-26-11873", "RE-26-11873")]
    [InlineData("Facture n° F2026-1180", "F2026-1180")]
    [InlineData("Factuur DEC 2026\nFactuurnr. 8812", "8812")]
    [InlineData("Aanslagnummer    88120077341", "88120077341")]
    public void Vormen_van_een_factuurnummer(string regels, string nummer) => Assert.Equal(nummer, Lees($"{regels}\nTotaal € 10,00").Factuurnummer);

    [Theory]
    [InlineData("Uiterste betaaldatum: 17 november 2026", 17, 11)]
    [InlineData("Vervaldag: 24/11/2026", 24, 11)]
    [InlineData("Verv.datum 17-11-2026", 17, 11)]
    [InlineData("Date due    November 17, 2026", 17, 11)]
    [InlineData("Payment Terms 14 days", 17, 11)]
    [InlineData("Zahlbar innerhalb von 14\nTagen ohne Abzug.", 17, 11)]
    [InlineData("Het bedrag van € 410,00 schrijven wij omstreeks 17 november 2026 af van uw rekening.", 17, 11)]
    [InlineData("Het bedrag wordt rond 17 november 2026 van je rekening afgeschreven.", 17, 11)]
    public void Vormen_van_een_vervaldatum(string regel, int dag, int maand)
    {
        var f = Lees($"Stroomkade Energie B.V.\nFactuurdatum 3 november 2026\nTe betalen € 410,00\n{regel}");
        Assert.Equal((new DateOnly(2026, 11, 3), new DateOnly(2026, maand, dag)), (f.Factuurdatum, f.Vervaldatum));
    }

    [Theory]
    [InlineData("Totaal    € 350,-", 350)]
    [InlineData("Totaal    € 1.250", 1250)]
    [InlineData("Totaal    € 125", 125)]
    [InlineData("Totaal    € 1.250,--", 1250)]
    public void Bedragen_in_hele_euros(string regel, int bedrag) => Assert.Equal(bedrag, Lees($"Fotografie Voorbeeld\nFactuurnummer 7\n{regel}\nVrijgesteld van OB (KOR)").TotaalInclusief);

    [Fact]
    public void Een_komma_die_op_een_scan_gemist_is_wordt_geen_heel_bedrag()
    {
        Assert.Null(Lees("Fotografie Voorbeeld\nFactuurnummer 7\nVerf    € 12,50\nTotaal    € 4748", Herkenningsbron.Ocr).TotaalInclusief);
        Assert.Equal(125m, Lees("Vereniging Voorbeeld\nFactuur 7\nContributie    € 125\nTotaal    € 125", Herkenningsbron.Ocr).TotaalInclusief);
    }

    [Fact]
    public void Een_jaarnota_na_aftrek_van_de_voorschotten()
    {
        const string Nota = """
            Windstil Energie B.V.
            Jaarnota
            Notanummer 900011827
            Totaal exclusief btw    € 2.000,00
            Btw 21%    € 420,00
            Totaal inclusief btw    € 2.420,00
            Reeds in rekening gebrachte voorschotten    € -2.178,00
            Te betalen    € 242,00
            """;

        var f = Lees(Nota);
        Assert.Equal((200m, 42m, 242m), (f.TotaalExclusief, f.TotaalBtw, f.TotaalInclusief));

        // Meer voorschot betaald dan verbruikt: geld terug, dus een creditnota.
        var terug = Lees(Nota.Replace("-2.178,00", "2.662,00", StringComparison.Ordinal).Replace("Te betalen    €", "Te ontvangen    €", StringComparison.Ordinal));
        Assert.Equal((-200m, -42m, -242m), (terug.TotaalExclusief, terug.TotaalBtw, terug.TotaalInclusief));

        // Een voorschot als gewone regel (servicekosten bij de huur) verandert het totaal niet.
        Assert.Equal(2420m, Lees(Nota.Replace("Reeds in rekening gebrachte voorschotten    € -2.178,00", "Voorschot servicekosten    € 150,00", StringComparison.Ordinal)).TotaalInclusief);
    }

    [Theory]
    [InlineData("Art.nr    Omschrijving    Aantal    Prijs    Bedrag\n100210    Roomboter 10 kg    6    62,40    374,40\n100455    Slagroom    8    13,95    111,60", "Roomboter 10 kg e.a.")]
    [InlineData("Polisnummer    Omschrijving    Premie\nAVB 88200    Aansprakelijkheid 01-01-2027 t/m 31-12-2027    € 400,00", "Aansprakelijkheid 01-01-2027 t/m 31-12-2027")]
    [InlineData("Werkzaamheden    Uren    Tarief    Bedrag\nAdministratie november    4,50    € 95,00    € 427,50", "Administratie november")]
    [InlineData("Dienst    Totaal\nOntwerp menukaart    €450,00", "Ontwerp menukaart")]
    [InlineData("Medewerker    Uren    Tarief    Bedrag\nP. Jansen week 49    32,00    27,00    864,00", "P. Jansen week 49")]
    [InlineData("Datum/Tijd    Station    Product    Km-stand    Volume    Bedrag\n05-12-26 13:04 Pomp Noord    Diesel    000000    38,29    65,79\nTotaal volume    Diesel    38,29    Ltr.", "Diesel")]
    [InlineData("Voor u vervoerd:\nKoeltransport Zwolle    €    145,00", "Koeltransport Zwolle")]
    public void De_omschrijving_uit_verschillende_tabellen(string tabel, string omschrijving) =>
        Assert.Equal(omschrijving, Lees($"Voorbeeldbedrijf\nFactuurnummer 7\nFactuurdatum 01-12-2026\n{tabel}\nTotaal    € 864,00\nSpecificatie\nDatum    Omschrijving    Duur    Bedrag\n02-11-2026    Mobiel naar vast    00:01    € 0,05").Omschrijving);

    [Fact]
    public void Buitenlandse_facturen()
    {
        var duits = Lees("""
            Backofen Schröder GmbH    Tel. +49 5921 123456
            Industriestraße 8
            Bakkerij Voorbeeld B.V.
            Rechnungsnummer    RE-26-11873
            Rechnungsdatum    19. Dezember 2026
            Bezeichnung    Menge    Einzelpreis    Betrag
            Knethaken Typ K40    2    590,00 €    1.180,00 €
            Nettobetrag    1.180,00 €
            Umsatzsteuer 0 %    0,00 €
            Gesamtbetrag    1.180,00 €
            Steuerfreie innergemeinschaftliche Lieferung.
            """);
        Assert.Equal(("RE-26-11873", new DateOnly(2026, 12, 19), 1180m, 1180m, true, "Knethaken Typ K40"), (duits.Factuurnummer, duits.Factuurdatum, duits.TotaalExclusief, duits.TotaalInclusief, duits.Verlegd, duits.Omschrijving));

        var frans = Lees("""
            Boulangerie Outils SARL
            Facture n° F2026-1180
            Date de facturation : 30/10/2026
            Désignation    Qté    Prix unitaire HT    Montant HT
            Moules à pain 40 cm    20    20,00 €    400,00 €
            Total HT    400,00 €
            TVA 20 %    80,00 €
            Total TTC    480,00 €
            """);
        Assert.Equal(("Boulangerie Outils SARL", 400m, 80m, 480m), (frans.Naam, frans.TotaalExclusief, frans.TotaalBtw, frans.TotaalInclusief));

        var belgisch = Lees("Meelhandel De Molen BV\nOndernemingsnummer: BE 0403.019.261 - RPR Antwerpen\nTe betalen EUR    912,50\nIntracommunautaire levering, btw verlegd.");
        Assert.Equal(("BE0403019261", true, 912.50m), (belgisch.BtwNummer, belgisch.Verlegd, belgisch.TotaalInclusief));
        Assert.Null(Lees("Meelhandel De Molen BV\nOndernemingsnummer: BE 0403.019.262").BtwNummer);

        var iers = Lees("Invoice number    INV-0098812\nTotal    €240.00\nCloudharbour Ireland Ltd, 12 Custom Quay, Dublin 1, Ireland · VAT number IE3368047HH");
        Assert.Equal(("Cloudharbour Ireland Ltd", "IE3368047HH"), (iers.Naam, iers.BtwNummer));
    }

    [Fact]
    public void Een_bv_in_een_factuurregel_is_niet_de_leverancier()
    {
        var f = Lees("""
            Notariskantoor Van Aalst · Aktestraat 10 · 6800 AA Arnhem
            Bakkerij Voorbeeld B.V.
            Dorpsstraat 12
            Declaratienummer: 20261433
            Honorarium statutenwijziging BV    € 1.025,00
            Verschotten: leges    € 118,00
            21% omzetbelasting over € 1.025,00    € 215,25
            Te voldoen    € 1.358,25
            """);

        Assert.Equal(("Notariskantoor Van Aalst", 1143m, 1358.25m), (f.Naam, f.TotaalExclusief, f.TotaalInclusief));
    }

    [Fact]
    public void Een_herinnering_met_alleen_het_openstaande_bedrag()
    {
        var f = Lees("""
            Verpakkingshuis Noord B.V.
            Betalingsherinnering
            Assen, 10 december 2026
            Factuurnummer    Factuurdatum    Vervaldatum    Openstaand
            VN26-2210    02-10-2026    01-11-2026    € 272,25
            """);

        Assert.Equal((true, "VN26-2210", new DateOnly(2026, 10, 2), 272.25m), (f.Herinnering, f.Factuurnummer, f.Factuurdatum, f.TotaalInclusief));
    }

    [Fact]
    public void Een_betalingskenmerk_over_twee_regels() =>
        Assert.Equal("5000020260038812", Lees("Gemeente Voorbeelddorp\nTe betalen € 312,40\nBetaal met betalingskenmerk 5000 0202\n6003 8812.").Betalingskenmerk);
}
