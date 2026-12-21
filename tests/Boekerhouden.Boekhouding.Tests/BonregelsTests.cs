using Boekerhouden.Boekhouding.Herkenning;

namespace Boekerhouden.Boekhouding.Tests;

/// <summary>
/// Wat er op een kassabon gekocht is, van welke winkel en voor welk bedrag: verzonnen bonnen, met de tekst zoals de
/// tekstherkenning hem geeft (ook met leesfouten).
/// </summary>
public sealed class BonregelsTests
{
    private const string Kleding = """
        Kinderhoek Joure
        Dorpsstraat 35
        8501 BX JOURE
        Tel.: 0513 555 717
        Datum    05-11-2026 10:42:17
        Kassa    2
        Bonnummer    40007718
        Verkoper    Anouk
        Aantal Artikel    Stuksprijs    Prijs
        1    5711051140698    17,49    17,49
        VILTEN SLOFFEN 3114-AL
        KB Grijs 28
        Totaal €    17,49
        Incl.    21,00% BTW    €    3,04
        Totaal afgerond €    17,50
        PAY 03 €    17,49
        Wat fijn dat je er was! Tot snel?
        """;

    private static HerkendeFactuur Lees(string tekst) => Factuurtekst.Analyseer(tekst, Herkenningsbron.Ocr);

    [Fact]
    public void De_naam_onder_het_artikelnummer_is_de_omschrijving_en_het_echte_totaal_telt()
    {
        var bon = Lees(Kleding);

        Assert.Equal(("Kinderhoek Joure", "40007718", new DateOnly(2026, 11, 5)), (bon.Naam, bon.Factuurnummer, bon.Factuurdatum!.Value));
        Assert.Equal("VILTEN SLOFFEN 3114-AL", bon.Omschrijving);
        Assert.Equal((17.49m, 14.45m, 3.04m), (bon.TotaalInclusief!.Value, bon.TotaalExclusief!.Value, Assert.Single(bon.Btwregels).Btw));
    }

    [Theory]
    [InlineData("Totaal agerond")]
    [InlineData("Totaal argerond")]
    [InlineData("Totaal afgerand")]
    [InlineData("Totaal afgeronc")]
    public void Het_afgeronde_totaal_telt_ook_niet_als_het_woord_verkeerd_is_gelezen(string gelezen) =>
        Assert.Equal(17.49m, Lees(Kleding.Replace("Totaal afgerond", gelezen, StringComparison.Ordinal)).TotaalInclusief);

    [Fact]
    public void Een_vaag_gelezen_bon_geeft_nog_steeds_nummer_datum_en_bedragen()
    {
        var bon = Lees(Kleding
            .Replace("Datum    05-11", "Datun    C5-11", StringComparison.Ordinal)
            .Replace("Bonnummer", "Bonnumtner", StringComparison.Ordinal)
            .Replace("Aantal Artikel", "Aantai Artikel", StringComparison.Ordinal)
            .Replace("Totaal €    17,49", "Totaal €    17 49", StringComparison.Ordinal));

        Assert.Equal(("40007718", new DateOnly(2026, 11, 5), 17.49m), (bon.Factuurnummer, bon.Factuurdatum!.Value, bon.TotaalInclusief!.Value));
        Assert.Equal("VILTEN SLOFFEN 3114-AL", bon.Omschrijving);
    }

    [Fact]
    public void Meer_artikelen_krijgen_e_a_en_het_aantal_ervoor_valt_weg()
    {
        var bon = Lees("""
            Bakkerij Zoet
            Marktplein 29
            9279 HK Sneek
            1 Mokka gebakje    € 3,25
            2 x Toffee peer    € 6,50
            Totaal    € 9,75
            BTW    Over
            9,0% € 8,94    € 0,81
            Datum    22-08-2026
            Bonnummer    63497959
            """);

        Assert.Equal(("Mokka gebakje e.a.", 9.75m), (bon.Omschrijving, bon.TotaalInclusief!.Value));
    }

    [Fact]
    public void Bij_een_tankstation_staat_de_brandstof_boven_de_prijs()
    {
        var bon = Lees("""
            Tankstation De Brug
            Rijksweg33
            6710 EF Drachten
            Bonnr: 3800-758    24-09-202607:29
            Pomp 9 Diesel B7
            34,05L × € 1,955/L    66,57
            Totaal incl. BTW EUR    66,57
            BTW 21% over 55,02    11,55
            Betaald met PIN    66,57
            """);

        // Het huisnummer staat aan de straat vast: toch een adres, dus de naam is de regel erboven. De tijd staat aan de
        // datum vast.
        Assert.Equal(("Tankstation De Brug", "Diesel B7", new DateOnly(2026, 9, 24)), (bon.Naam, bon.Omschrijving, bon.Factuurdatum!.Value));
    }

    [Fact]
    public void Straat_en_plaats_op_een_regel_is_een_adres_en_korting_geen_artikel()
    {
        var bon = Lees("""
            Drogisterij Kruidhof
            Winkelcentrum 8 Dokkum
            Deodorant    2,79
            BONUS Deodorant    -0,70
            Totaal    2,09
            Pinbetaling    2,09
            BTW 21%    0,36
            Bonnummer: 21156773    18-11-26
            """);

        Assert.Equal(("Drogisterij Kruidhof", "Deodorant", 2.09m), (bon.Naam, bon.Omschrijving, bon.TotaalInclusief!.Value));
    }

    [Fact]
    public void Een_bon_zonder_artikel_heeft_geen_omschrijving()
    {
        var bon = Lees("""
            Parkeergarage Centrum
            Groningen
            Ticket 438916
            In    16.07.2026 11:06
            Uit    16.07.2026 20:32
            Bedrag    EUR 3,50
            Incl. 21% BTW    EUR 0,61
            Betaald: contactloos
            """);

        Assert.Null(bon.Omschrijving);
        Assert.Equal(3.50m, bon.TotaalInclusief);
    }

    [Theory]
    [InlineData("Ruilen of retourneren kan binnen 14 dagen.", null)]
    [InlineData("Ruilen of retourneren? Dit kan\nbinnen 14 dagen.", null)]
    [InlineData("Binnen 14 dagen ruilen met deze bon", null)]
    [InlineData("Garantie en retour: binnen 30 dagen", null)]
    [InlineData("Betaling binnen 14 dagen", 14)]
    [InlineData("Binnen 14 dagen op onze rekening", 14)]
    [InlineData("Betalingstermijn\n30 dagen", 30)]
    [InlineData("Retourneren kan niet. Gelieve te betalen binnen 14 dagen", 14)]
    [InlineData("Retour binnen 30 dagen, betaling binnen 14 dagen", 14)]
    [InlineData("Te betalen binnen 14 dagen, retour binnen 30 dagen", 14)]
    public void De_ruiltermijn_is_geen_betaaltermijn(string regel, int? dagen)
    {
        var bon = Lees(Kleding + "\n" + regel);

        Assert.Equal(dagen is { } d ? new DateOnly(2026, 11, 5).AddDays(d) : null, bon.Vervaldatum);
    }

    [Fact]
    public void Een_factuur_met_het_aantal_voorop_geeft_de_omschrijving_zonder_aantal()
    {
        var factuur = Factuurtekst.Analyseer("""
            Kantoorhuis Noord B.V.
            Factuurnummer: 2026-0417
            Factuurdatum: 12-03-2026
            Aantal    Omschrijving    Bedrag
            2    Bureaustoel zwart    400,00
            Totaal exclusief btw    400,00
            Btw 21%    84,00
            Totaal inclusief btw    484,00
            """);

        Assert.Equal(("Bureaustoel zwart", 484m), (factuur.Omschrijving, factuur.TotaalInclusief!.Value));
    }
}
