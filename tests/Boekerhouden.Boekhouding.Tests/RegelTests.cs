using Boekerhouden.Boekhouding.Regels;
using Boekerhouden.Boekhouding.Relaties;

namespace Boekerhouden.Boekhouding.Tests;

public sealed class VerwerkingsregelTests
{
    private static readonly Verwerkingsregel Telefoon = new("KPN is telefoon", "4100", "I21", Automatisch: true,
        Soort: Verwerkingssoort.Inkoopfactuur, NaamBevat: "KPN", BedragVan: 10m, BedragTot: 30m);

    [Theory]
    [InlineData("KPN B.V.", 24.99, true)]
    [InlineData("K.P.N. B.V.", 10.00, true)]
    [InlineData("kpn zakelijk", 30.00, true)]
    [InlineData("KPN B.V.", 30.01, false)]
    [InlineData("KPN B.V.", 9.99, false)]
    [InlineData("Belnet B.V.", 24.99, false)]
    public void Naam_en_bedrag_tussen_grenzen(string naam, decimal bedrag, bool past) =>
        Assert.Equal(past, Telefoon.Past(new(Verwerkingssoort.Inkoopfactuur, null, naam, bedrag)));

    [Fact]
    public void Regel_voor_facturen_past_niet_op_de_bank()
    {
        Assert.False(Telefoon.Past(new(Verwerkingssoort.Bankmutatie, null, "KPN B.V.", -24.99m)));
    }

    [Fact]
    public void Bankregel_op_omschrijving_tegenrekening_en_richting()
    {
        var kosten = new Verwerkingsregel("Bankkosten", "4300", Automatisch: true, Soort: Verwerkingssoort.Bankmutatie, OmschrijvingBevat: "kosten betaalrekening", Richting: Regelrichting.Betaling);
        var belasting = new Verwerkingsregel("Belastingdienst", "1520", TegenIban: "NL86 INGB 0002 4455 88");

        Assert.True(kosten.Past(new(Verwerkingssoort.Bankmutatie, null, null, -1.25m, "ABN AMRO Bank N.V. KOSTEN BETAALREKENING")));
        Assert.False(kosten.Past(new(Verwerkingssoort.Bankmutatie, null, null, 1.25m, "Kosten betaalrekening, terugbetaling")));
        Assert.True(belasting.Past(new(Verwerkingssoort.Bankmutatie, null, null, -840m, "btw", "NL86INGB0002445588")));
    }

    [Fact]
    public void Hoofdletters_maken_niet_uit_en_een_bedrag_buiten_de_grenzen_past_bijna()
    {
        var accountant = new Verwerkingsregel("Accountant", "4400", Soort: Verwerkingssoort.Bankmutatie, NaamBevat: "otviacc", BedragTot: 2000m);

        Assert.True(accountant.Past(new(Verwerkingssoort.Bankmutatie, null, "OTVIACC B.V.", -1500m)));
        Assert.True(accountant.Past(new(Verwerkingssoort.Bankmutatie, null, "OtViAcc", -2000m)));
        var tweeEnHalf = new Verwerkingsgegevens(Verwerkingssoort.Bankmutatie, null, "OtviAcc B.V.", -2500m);
        Assert.False(accountant.Past(tweeEnHalf));
        Assert.True(accountant.PastBijna(tweeEnHalf));
        Assert.False(accountant.PastBijna(new(Verwerkingssoort.Bankmutatie, null, "OtviAcc B.V.", -1500m)));
        Assert.False(accountant.PastBijna(new(Verwerkingssoort.Bankmutatie, null, "Belnet", -2500m)));
        Assert.False(new Verwerkingsregel("Zonder bedrag", "4400", NaamBevat: "otviacc").PastBijna(tweeEnHalf));
    }

    [Fact]
    public void Regel_zonder_voorwaarden_past_nooit() =>
        Assert.False(new Verwerkingsregel("Leeg", "4100").Past(new(Verwerkingssoort.Inkoopfactuur, "KPN", "KPN", 10m)));
}

public sealed class LeergeheugenTests
{
    private static readonly Verwerkingsgegevens Factuur = new(Verwerkingssoort.Inkoopfactuur, "JANSEN", "Kantoorhandel Jansen", 121m, Btwpercentage: 21m);
    private static readonly Keuze Kantoor = new("4200", "I21");

    [Fact]
    public void Eerste_keer_kiezen_dan_voorstellen_en_na_drie_keer_automatisch()
    {
        var geheugen = new Leergeheugen();
        Assert.Null(geheugen.Voorstel(Factuur));

        geheugen.Onthoud(Factuur, Kantoor);
        var tweede = geheugen.Voorstel(Factuur);
        Assert.Equal(Kantoor, tweede?.Keuze);
        Assert.False(tweede!.Automatisch);

        geheugen.Onthoud(Factuur, Kantoor);
        Assert.False(geheugen.Voorstel(Factuur)!.Automatisch);

        geheugen.Onthoud(Factuur, Kantoor);
        var vierde = geheugen.Voorstel(Factuur);
        Assert.True(vierde!.Automatisch);
        Assert.Equal(3, vierde.OpRij);
    }

    [Fact]
    public void Een_afwijkende_keuze_begint_opnieuw()
    {
        var geheugen = new Leergeheugen(drempel: 2);
        geheugen.Onthoud(Factuur, Kantoor);
        geheugen.Onthoud(Factuur, Kantoor);
        geheugen.Onthoud(Factuur, new Keuze("0400", "I21"));

        var voorstel = geheugen.Voorstel(Factuur)!;

        Assert.Equal("0400", voorstel.Keuze.Rekeningnummer);
        Assert.False(voorstel.Automatisch);
    }

    [Fact]
    public void Facturen_en_bank_worden_apart_onthouden_en_zonder_relatie_op_iban_of_naam()
    {
        var geheugen = new Leergeheugen();
        var bank = new Verwerkingsgegevens(Verwerkingssoort.Bankmutatie, null, "Gemeente Ergens", -312m, "aanslag", "NL39RABO0300065264");
        geheugen.Onthoud(Factuur, Kantoor);
        geheugen.Onthoud(bank, new Keuze("4500", null));

        Assert.Equal("4200", geheugen.Voorstel(Factuur)!.Keuze.Rekeningnummer);
        Assert.Equal("4500", geheugen.Voorstel(bank with { Naam = "GEMEENTE ERGENS" })!.Keuze.Rekeningnummer);
        Assert.Null(geheugen.Voorstel(new(Verwerkingssoort.Bankmutatie, null, null, -1m)));
        Assert.Equal("B|naam|gemeente ergens", Leergeheugen.Sleutel(bank with { TegenIban = null }));
    }

    [Fact]
    public void Bankkosten_zonder_tegenpartij_worden_onthouden_op_de_woorden_van_de_omschrijving()
    {
        var geheugen = new Leergeheugen();
        Verwerkingsgegevens Kosten(string omschrijving) => new(Verwerkingssoort.Bankmutatie, null, null, -12.50m, omschrijving);
        geheugen.Onthoud(Kosten("Kosten betaling buitenland CT-884200"), new Keuze("9000", null));

        Assert.Equal("B|tekst|kosten betaling buitenland", Leergeheugen.Sleutel(Kosten("Kosten betaling buitenland DS-5510")));
        Assert.Equal("9000", geheugen.Voorstel(Kosten("Kosten betaling buitenland DS-5510"))!.Keuze.Rekeningnummer);
        Assert.Equal(Leergeheugen.Sleutel(Kosten("Kosten Rabo Zakelijk Betaalpakket september 2026")), Leergeheugen.Sleutel(Kosten("Kosten Rabo Zakelijk Betaalpakket oktober 2026")));
        Assert.Null(Leergeheugen.Sleutel(Kosten("12345 / 2026")));
        Assert.Null(Leergeheugen.Sleutel(new Verwerkingsgegevens(Verwerkingssoort.Inkoopfactuur, null, null, -12.50m, "Kosten betaling buitenland")));
    }

    [Fact]
    public void Zolang_het_pakket_leert_telt_elk_bedrag_mee_daarna_alleen_binnen_de_bandbreedte()
    {
        var geheugen = new Leergeheugen(drempel: 2);
        geheugen.Onthoud(Factuur with { Bedrag = 30m }, Kantoor);
        geheugen.Onthoud(Factuur with { Bedrag = 45m }, Kantoor);

        var binnen = geheugen.Voorstel(Factuur with { Bedrag = 56.25m })!;
        var boven = geheugen.Voorstel(Factuur with { Bedrag = 56.26m })!;

        Assert.True(binnen.Automatisch);
        Assert.Equal(56.25m, binnen.Bovengrens);
        Assert.False(boven.Automatisch);
        Assert.Equal(Afwijkingssoort.Bedrag, Assert.Single(boven.Afwijkingen).Soort);
    }

    /// <summary>Boekt de bedragen achter elkaar op dezelfde rekening en geeft terug welke daarvan vanzelf gingen.</summary>
    private static string Reeks(Leergeheugen geheugen, Verwerkingsgegevens gegevens, params decimal[] bedragen)
    {
        var uitkomst = string.Empty;
        foreach (var bedrag in bedragen)
        {
            uitkomst += geheugen.Voorstel(gegevens with { Bedrag = bedrag })?.Automatisch == true ? 'v' : 'k';
            geheugen.Onthoud(gegevens with { Bedrag = bedrag }, Kantoor);
        }

        return uitkomst;
    }

    [Theory]
    [InlineData("kkkvv", 10, 12, 500, 40, 480)]
    [InlineData("kkkvv", 1, 500, 120, 300, 450)]
    [InlineData("kkkkkv", 20, 25, 90, 300, 500, 150)] // elke keer hoger: kijken, maar niet opnieuw beginnen
    public void Wisselende_bedragen_verruimen_de_grens_in_plaats_van_opnieuw_te_tellen(string verwacht, params int[] bedragen) =>
        Assert.Equal(verwacht, Reeks(new Leergeheugen(), Factuur, [.. bedragen.Select(b => (decimal)b)]));

    [Fact]
    public void Een_goedgekeurd_hoger_bedrag_verruimt_de_grens()
    {
        var geheugen = new Leergeheugen();
        Reeks(geheugen, Factuur, 40m, 85m, 60m);
        Assert.Equal((106.25m, null), (geheugen.Voorstel(Factuur)!.Bovengrens, geheugen.Voorstel(Factuur)!.VastBedrag));

        var hoger = geheugen.Voorstel(Factuur with { Bedrag = 200m })!;
        Assert.Equal("Het bedrag is hoger dan bij de eerdere facturen (automatisch tot € 106,25).", Assert.Single(hoger.Afwijkingen).Melding);

        geheugen.Onthoud(Factuur with { Bedrag = 200m }, Kantoor);
        var daarna = geheugen.Voorstel(Factuur with { Bedrag = 250m })!;
        Assert.Equal((4, true, 250m), (daarna.OpRij, daarna.Automatisch, daarna.Bovengrens));
    }

    [Fact]
    public void Een_vast_bedrag_dat_verschuift_komt_naar_boven_omhoog_en_omlaag()
    {
        var geheugen = new Leergeheugen();
        Reeks(geheugen, Factuur, 1210m, 1210m, 1210m);
        bool Vanzelf(decimal bedrag) => geheugen.Voorstel(Factuur with { Bedrag = bedrag })!.Automatisch;

        Assert.Equal(1210m, geheugen.Voorstel(Factuur)!.VastBedrag);
        Assert.Equal((true, true), (Vanzelf(1331m), Vanzelf(1089m)));
        Assert.Equal((false, false), (Vanzelf(1331.01m), Vanzelf(1088.99m)));
        Assert.Equal("Het bedrag wijkt meer dan 10% af van de eerdere facturen (de vorige was € 1.210,00).",
            Assert.Single(geheugen.Voorstel(Factuur with { Bedrag = 1450m })!.Afwijkingen).Melding);

        // Een goedgekeurde verhoging is het nieuwe vaste bedrag: de volgende gaat vanzelf, maar niet nog een verhoging.
        geheugen.Onthoud(Factuur with { Bedrag = 1450m }, Kantoor);
        Assert.Equal(1450m, geheugen.Voorstel(Factuur)!.VastBedrag);
        Assert.Equal((true, true, false), (Vanzelf(1450m), Vanzelf(1210m), Vanzelf(1700m)));

        // Een onbekend totaal is geen afwijkend bedrag; de factuur houdt daar zelf al op.
        Assert.Empty(geheugen.Voorstel(Factuur with { Bedrag = 0m })!.Afwijkingen);
    }

    [Fact]
    public void Een_paar_euro_verschil_is_bij_een_klein_vast_bedrag_geen_afwijking()
    {
        var geheugen = new Leergeheugen();
        Reeks(geheugen, Factuur, 12.50m, 12.50m, 12.50m);

        Assert.True(geheugen.Voorstel(Factuur with { Bedrag = 15m })!.Automatisch);
        Assert.False(geheugen.Voorstel(Factuur with { Bedrag = 125m })!.Automatisch);
        // De ingestelde bandbreedte blijft de grens naar boven, ook bij een klein bedrag.
        Assert.False(geheugen.Voorstel(Factuur with { Bedrag = 16m })!.Automatisch);
    }

    [Fact]
    public void Na_een_ander_iban_opnieuw_leren_tot_de_drempel()
    {
        var geheugen = new Leergeheugen(drempel: 2);
        var oud = Factuur with { TegenIban = "NL91ABNA0417164300", Postcodes = ["1234AB"] };
        var nieuwIban = oud with { TegenIban = "NL20INGB0001234567" };
        geheugen.Onthoud(oud, Kantoor);
        geheugen.Onthoud(oud, Kantoor);
        Assert.True(geheugen.Voorstel(oud)!.Automatisch);

        var gewijzigd = geheugen.Voorstel(nieuwIban)!;
        Assert.False(gewijzigd.Automatisch);
        Assert.Equal("Ander IBAN dan bij de eerdere facturen (NL20 INGB 0001 2345 67 in plaats van NL91 ABNA 0417 1643 00).", Assert.Single(gewijzigd.Afwijkingen).Melding);

        geheugen.Onthoud(nieuwIban, Kantoor);
        Assert.Equal((1, false), (geheugen.Voorstel(nieuwIban)!.OpRij, geheugen.Voorstel(nieuwIban)!.Automatisch));
        geheugen.Onthoud(nieuwIban, Kantoor);
        Assert.True(geheugen.Voorstel(nieuwIban)!.Automatisch);

        var verhuisd = geheugen.Voorstel(nieuwIban with { Postcodes = ["1234AB", "9999ZZ"] })!;
        Assert.Equal("Ander adres dan bij de eerdere facturen (postcode 9999 ZZ).", Assert.Single(verhuisd.Afwijkingen).Melding);
        Assert.True(geheugen.Voorstel(nieuwIban with { Postcodes = [] })!.Automatisch);
    }

    [Fact]
    public void Het_laatste_sjabloon_voor_de_omschrijving_wordt_onthouden()
    {
        var geheugen = new Leergeheugen();
        geheugen.Onthoud(Factuur, Kantoor, "Kantoorartikelen #maand");
        geheugen.Onthoud(Factuur, Kantoor);

        Assert.Equal("Kantoorartikelen #maand", geheugen.Voorstel(Factuur)!.Omschrijving);

        // Een andere rekening begint de telling opnieuw, maar niet de omschrijving; een nieuw sjabloon komt ervoor in de plaats.
        geheugen.Onthoud(Factuur, Kantoor with { Rekeningnummer = "4600" });
        Assert.Equal((1, "Kantoorartikelen #maand"), (geheugen.Voorstel(Factuur)!.OpRij, geheugen.Voorstel(Factuur)!.Omschrijving));
        geheugen.Onthoud(Factuur, Kantoor, "Papier #jaar");
        Assert.Equal("Papier #jaar", geheugen.Voorstel(Factuur)!.Omschrijving);
    }

    [Fact]
    public void Drempel_is_instelbaar()
    {
        Assert.Equal("kvv", Reeks(new Leergeheugen(drempel: 1), Factuur, 121m, 121m, 121m));
        Assert.Equal("kkkkv", Reeks(new Leergeheugen(drempel: 4), Factuur, 121m, 121m, 121m, 121m, 121m));
    }

    private static readonly Keuze Loon = new("1500", null), Onkosten = new("4050", null), Klein = new("4600", null);

    private static Verwerkingsgegevens Bank(string? omschrijving, decimal bedrag = -100m) =>
        new(Verwerkingssoort.Bankmutatie, null, "A. de Wit", bedrag, omschrijving, "NL44RABO0123456789");

    private static Leergeheugen Geleerd(params (string? Omschrijving, Keuze Keuze)[] eerder)
    {
        var geheugen = new Leergeheugen();
        foreach (var (omschrijving, keuze) in eerder)
        {
            geheugen.Onthoud(Bank(omschrijving), keuze);
        }

        return geheugen;
    }

    [Fact]
    public void Bank_houdt_salaris_en_declaratie_van_dezelfde_medewerker_uit_elkaar()
    {
        var geheugen = Geleerd(("Salaris januari 2026", Loon), ("Salaris februari 2026", Loon), ("Salaris maart 2026", Loon));

        Assert.True(geheugen.Voorstel(Bank("Salaris april 2026"))!.Automatisch);
        var declaratie = geheugen.Voorstel(Bank("Declaratie onkosten"))!;
        Assert.Equal((Loon, false), (declaratie.Keuze, declaratie.Automatisch));
        Assert.Equal(new Afwijking(Afwijkingssoort.Omschrijving, "Andere omschrijving dan bij de eerdere boekingen (daar stond steeds ‘salaris’ in)."),
            Assert.Single(declaratie.Afwijkingen));

        // De declaratie op een andere rekening onderbreekt het salaris niet, en leert zelf vanaf één.
        geheugen.Onthoud(Bank("Declaratie onkosten"), Onkosten);
        Assert.Equal((Loon, 3, true), Kort(geheugen.Voorstel(Bank("Salaris april 2026"))));
        Assert.Equal((Onkosten, 1, false), Kort(geheugen.Voorstel(Bank("Declaratie reiskosten"))));
    }

    [Theory]
    [InlineData("M177 {0} order 4411")]
    [InlineData("SEPA Overboeking Naam: Stichting Betaaldienst Derden Omschrijving: M177 {0} order 4411")] // met vaste tekst van de bank
    public void Bank_houdt_winkels_via_een_betaaldienst_uit_elkaar(string tekst)
    {
        string Winkel(string naam) => string.Format(System.Globalization.CultureInfo.InvariantCulture, tekst, naam);
        var geheugen = Geleerd((Winkel("Kantoorshop"), Kantoor), (Winkel("Bakvormenwinkel"), Klein), (Winkel("Kantoorshop"), Kantoor),
            (Winkel("Bakvormenwinkel"), Klein), (Winkel("Kantoorshop"), Kantoor), (Winkel("Bakvormenwinkel"), Klein));

        Assert.Equal((Kantoor, 3, true), Kort(geheugen.Voorstel(Bank(Winkel("Kantoorshop")))));
        Assert.Equal((Klein, 3, true), Kort(geheugen.Voorstel(Bank(Winkel("Bakvormenwinkel")))));
        Assert.False(geheugen.Voorstel(Bank(Winkel("Fietsenhandel")))!.Automatisch);
    }

    [Fact]
    public void Bank_een_onbekende_winkel_komt_naar_boven_ook_als_alles_tot_nu_toe_op_een_rekening_ging()
    {
        var geheugen = Geleerd(("Kantoorshop order 1", Kantoor), ("Papierhal order 2", Kantoor), ("Kantoorshop order 3", Kantoor));

        Assert.True(geheugen.Voorstel(Bank("Papierhal order 4"))!.Automatisch);
        Assert.Equal("Andere omschrijving dan bij de eerdere boekingen.", Assert.Single(geheugen.Voorstel(Bank("Fietsenhandel order 5"))!.Afwijkingen).Melding);
    }

    [Theory]
    [InlineData("Factuur 8001 periode januari", "Factuur 8002 periode februari", "Factuur 8003 periode maart", "Factuur 8004 periode april")] // altijd een nummer
    [InlineData("Aanslag onroerendezaakbelasting", "Precario terras", "Leges vergunning", "Rioolheffing 2026")] // elke keer iets anders
    [InlineData(null, "", "4411", "Nabetaling")] // geen tekst
    public void Bank_zegt_de_omschrijving_niets_dan_telt_alles_mee(string? een, string? twee, string? drie, string? vier) =>
        Assert.True(Geleerd((een, Onkosten), (twee, Onkosten), (drie, Onkosten)).Voorstel(Bank(vier))!.Automatisch);

    [Fact]
    public void Bank_een_andere_rekening_bij_dezelfde_tekst_begint_opnieuw()
    {
        var geheugen = Geleerd(("Huur pand januari", Onkosten), ("Huur pand februari", Onkosten), ("Huur pand maart", Klein));

        Assert.Equal((Klein, 1, false), Kort(geheugen.Voorstel(Bank("Huur pand april"))));
    }

    [Fact]
    public void Bank_keuzes_van_voor_de_vergelijking_op_tekst_tellen_mee()
    {
        var geheugen = new Leergeheugen();
        var oud = Leergeheugen.Bij(Bank("Salaris oktober"), Loon) with { Woorden = null };
        var sleutel = Leergeheugen.Sleutel(Bank(null))!;
        for (var i = 0; i < 3; i++)
        {
            geheugen.Onthoud(sleutel, oud);
        }

        Assert.Equal((Loon, 3, true), Kort(geheugen.Voorstel(Bank("Salaris januari"))));
        geheugen.Onthoud(Bank("Salaris januari"), Loon);
        Assert.Equal((Loon, 4, true), Kort(geheugen.Voorstel(Bank("Salaris februari"))));
        Assert.False(geheugen.Voorstel(Bank("Declaratie onkosten"))!.Automatisch);
    }

    [Fact]
    public void Bank_onthoudt_de_woorden_begrensd_en_inkoop_niet()
    {
        Assert.Equal(["salaris", "nabetaling"], Leergeheugen.Bij(Bank("Betaling salaris januari 2026, nabetaling SALARIS 12-345"), Loon).Woorden!);
        var lang = string.Join(' ', Enumerable.Range(0, 200).Select(i => $"woord{(char)('a' + (i / 26))}{(char)('a' + (i % 26))}"));
        Assert.InRange(string.Join(' ', Leergeheugen.Bij(Bank(lang), Loon).Woorden!).Length, 300, 400);
        Assert.Null(Leergeheugen.Bij(Factuur with { Omschrijving = "Kantoorartikelen" }, Kantoor).Woorden);
    }

    private static (Keuze, int, bool) Kort(Geleerd? g) => (g!.Keuze, g.OpRij, g.Automatisch);
}

public sealed class VerwerkingsadviseurTests
{
    private static readonly Verwerkingsgegevens Factuur = new(Verwerkingssoort.Inkoopfactuur, "KPN", "KPN B.V.", 24.99m, Btwpercentage: 21m);

    [Fact]
    public void Regel_gaat_voor_geleerd()
    {
        var geheugen = new Leergeheugen();
        geheugen.Onthoud(Factuur, new Keuze("4200", "I21"));
        var regel = new Verwerkingsregel("KPN is telefoon", "4100", "I21", Automatisch: true, NaamBevat: "KPN", BedragVan: 10m, BedragTot: 30m);

        var advies = Verwerkingsadviseur.Advies(Factuur, [regel], geheugen, null, Testadministratie.Btw);

        Assert.Equal(("4100", "I21", Adviesbron.Regel, true), (advies.Rekeningnummer, advies.BtwCode, advies.Bron, advies.Automatisch));
        Assert.Equal("Regel: KPN is telefoon", advies.Reden);
    }

    [Fact]
    public void Zonder_regel_geleerd_en_daarna_de_standaardrekening_van_de_relatie()
    {
        var relatie = new Relatie("KPN", "KPN B.V.", [], Tegenrekening: "4100");

        var eerste = Verwerkingsadviseur.Advies(Factuur, [], new Leergeheugen(), relatie, Testadministratie.Btw);
        var zonderRelatie = Verwerkingsadviseur.Advies(Factuur, [], new Leergeheugen(), null, Testadministratie.Btw);

        Assert.Equal((Adviesbron.Relatie, "4100", "I21", false), (eerste.Bron, eerste.Rekeningnummer, eerste.BtwCode, eerste.Automatisch));
        Assert.Same(Verwerkingsadvies.Geen, zonderRelatie);
    }

    [Fact]
    public void Ander_tarief_op_de_factuur_past_de_btw_code_aan_en_verwerkt_niet_automatisch()
    {
        var geheugen = new Leergeheugen();
        geheugen.Onthoud(Factuur, new Keuze("4200", "I21"));
        geheugen.Onthoud(Factuur, new Keuze("4200", "I21"));

        var advies = Verwerkingsadviseur.Advies(Factuur with { Btwpercentage = 9m }, [], geheugen, null, Testadministratie.Btw);

        Assert.Equal("I9", advies.BtwCode);
        Assert.False(advies.Automatisch);
        Assert.Contains("9% btw in plaats van 21%", advies.Reden, StringComparison.Ordinal);
    }
}
