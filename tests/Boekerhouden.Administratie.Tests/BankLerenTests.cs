using System.Text;
using Boekerhouden.Administratie.Data;
using Boekerhouden.Administratie.Diensten;
using Boekerhouden.Boekhouding.Bank;
using Boekerhouden.Boekhouding.Regels;
using Microsoft.EntityFrameworkCore;

namespace Boekerhouden.Administratie.Tests;

/// <summary>
/// Wat de bank leert van wat de gebruiker in het paneel boekt (dat gaat via <see cref="BankDienst.Verdeel"/>), en de
/// autoherkenning: een regel die bij een mutatie wordt gemaakt, geldt ook echt voor die mutatie.
/// </summary>
public sealed class BankLerenTests(AdministratieFixture app) : IClassFixture<AdministratieFixture>
{
    private const string Eigen = "NL20INGB0001234567", Verhuurder = "NL44RABO0123456789";

    private static MemoryStream Afschrift(int maand, params Bankmutatie[] mutaties)
    {
        var begin = new DateOnly(2026, maand, 1);
        var saldo = 5000m;
        return new MemoryStream(Encoding.UTF8.GetBytes(Mt940Schrijver.Schrijf(
            new Bankafschrift(Eigen, $"{maand}", "EUR", begin, saldo, begin.AddMonths(1).AddDays(-1), saldo + mutaties.Sum(m => m.Bedrag), mutaties))));
    }

    private static Bankmutatie Huur(int maand, decimal bedrag = -1500m, string omschrijving = "Huur bedrijfspand") =>
        new(new(2026, maand, 2), bedrag, omschrijving, Verhuurder, "Vastgoed Noorderhaven B.V.");

    private async Task<BankmutatieRegel> Lees(Uitvoerder wie, Guid id, int maand, Bankmutatie mutatie)
    {
        var bank = app.Dienst<BankDienst>();
        var gelezen = await bank.Lees(wie, id, Afschrift(maand, mutatie), $"maand-{maand}.mt940");
        Assert.True(gelezen.IsGelukt, string.Join("; ", gelezen.Fouten));
        return (await bank.Lijst(wie, id, ookGeboekt: true)).Single(m => m.Datum.Month == maand);
    }

    /// <summary>Boeken zoals het paneel dat doet: één regel op een rekening.</summary>
    private async Task Boek(Uitvoerder wie, Guid id, BankmutatieRegel m, string rekening, string? btw = null, string? omschrijving = null, string? kostenplaats = null, decimal? hand = null)
    {
        var uitkomst = await app.Dienst<BankDienst>().Verdeel(wie, id, m.Id, [], [new Bankregelinvoer(rekening, btw, Math.Abs(m.Bedrag), omschrijving, Btw: hand, Kostenplaats: kostenplaats)]);
        Assert.True(uitkomst.IsGelukt, string.Join("; ", uitkomst.Fouten));
    }

    [Fact]
    public async Task Wat_in_het_paneel_wordt_geboekt_wordt_geleerd()
    {
        var wie = await app.Beheerder();
        var id = await app.Administratie();
        await Boek(wie, id, await Lees(wie, id, 1, Huur(1)), "4100");

        // De tweede en derde keer een voorstel, de vierde keer vanzelf.
        var februari = await Lees(wie, id, 2, Huur(2));
        Assert.Equal(Banktransactiestatus.TeVerwerken, februari.Status);
        Assert.Equal(("4100", Adviesbron.Geleerd), await Advies(wie, id, februari));
        await Boek(wie, id, februari, "4100");
        var maart = await Lees(wie, id, 3, Huur(3));
        Assert.Equal((Banktransactiestatus.TeVerwerken, "Geleerd: vorige keuze (2 van 3 voor automatisch)"), (maart.Status, maart.Melding));
        await Boek(wie, id, maart, "4100");
        var april = await Lees(wie, id, 4, Huur(4));
        Assert.Equal((Banktransactiestatus.Geboekt, Verwerkingswijze.Autocodering), (april.Status, april.Verwerking));

        // Geld terug van een partij waar altijd alleen aan betaald is (een waarborgsom): eerst laten zien.
        var mei = await Lees(wie, id, 5, Huur(5, 1500m, "Terugbetaling waarborgsom"));
        Assert.Equal(Banktransactiestatus.TeVerwerken, mei.Status);
        Assert.Contains("ontvangst", mei.Melding, StringComparison.Ordinal);

        // Een huurverhoging van 20% ook.
        var juni = await Lees(wie, id, 6, Huur(6, -1800m));
        Assert.Equal(Banktransactiestatus.TeVerwerken, juni.Status);
        Assert.Contains("wijkt meer dan 10% af van de eerdere boekingen (de vorige was € 1.500,00)", juni.Melding, StringComparison.Ordinal);
    }

    [Fact]
    public async Task Een_declaratie_van_een_medewerker_wordt_niet_als_salaris_geboekt_en_onderbreekt_het_salaris_niet()
    {
        var wie = await app.Beheerder();
        var id = await app.Administratie();
        static Bankmutatie Aan(int maand, decimal bedrag, string omschrijving) => new(new(2026, maand, 24), bedrag, omschrijving, Verhuurder, "A. de Wit");
        for (var maand = 1; maand <= 3; maand++)
        {
            await Boek(wie, id, await Lees(wie, id, maand, Aan(maand, -1900m - maand, $"Salaris 0{maand}-2026")), "1500");
        }

        var declaratie = await Lees(wie, id, 4, Aan(4, -1850m, "Declaratie onkosten"));
        Assert.Equal(Banktransactiestatus.TeVerwerken, declaratie.Status);
        Assert.Contains("Andere omschrijving dan bij de eerdere boekingen (daar stond steeds ‘salaris’ in).", declaratie.Melding, StringComparison.Ordinal);
        await Boek(wie, id, declaratie, "4300");

        // Het salaris loopt door; de volgende declaratie krijgt de rekening van de vorige declaratie.
        Assert.Equal(Banktransactiestatus.Geboekt, (await Lees(wie, id, 5, Aan(5, -1905m, "Salaris 05-2026"))).Status);
        var volgende = await Lees(wie, id, 6, Aan(6, -61.20m, "Declaratie reiskosten"));
        Assert.Equal(Banktransactiestatus.TeVerwerken, volgende.Status);
        Assert.Equal(("4300", Adviesbron.Geleerd), await Advies(wie, id, volgende));

        await using var db = await app.Dienst<Toegang>().Open(wie, id, Recht.Lezen);
        Assert.Equal(["salaris", "salaris", "salaris", "declaratie onkosten", "salaris"], (await db.Leerkeuzes.OrderBy(k => k.Id).ToListAsync()).Select(k => string.Join(' ', k.Woorden!)));
    }

    [Fact]
    public async Task Een_verdeling_of_een_eigen_btw_bedrag_of_kostenplaats_leert_niets()
    {
        var wie = await app.Beheerder();
        var id = await app.Administratie();
        var bank = app.Dienst<BankDienst>();
        var januari = await Lees(wie, id, 1, Huur(1));
        Assert.True((await bank.Verdeel(wie, id, januari.Id, [], [new("4100", null, 1400m), new("4310", null, 100m)])).IsGelukt);
        await Boek(wie, id, await Lees(wie, id, 2, Huur(2)), "4100", "I21", hand: 250m);

        Assert.Equal((null, Adviesbron.Geen), await Advies(wie, id, await Lees(wie, id, 3, Huur(3))));
    }

    [Fact]
    public async Task Een_teruggedraaide_geleerde_boeking_wordt_niet_nog_eens_vanzelf_geboekt()
    {
        var wie = await app.Beheerder();
        var id = await app.Administratie();
        var bank = app.Dienst<BankDienst>();
        await app.ZetDrempel(wie, id, 2);
        await Boek(wie, id, await Lees(wie, id, 1, Huur(1)), "4100");
        await Boek(wie, id, await Lees(wie, id, 2, Huur(2)), "4100");
        var maart = await Lees(wie, id, 3, Huur(3, omschrijving: "Huur bedrijfspand, met aandeel schilderwerk"));
        Assert.Equal(Banktransactiestatus.Geboekt, maart.Status);

        Assert.True((await bank.Terugdraaien(wie, id, maart.Id)).IsGelukt);
        Assert.Equal(0, (await bank.VerwerkOpnieuw(wie, id)).Geboekt);
        maart = (await bank.Lijst(wie, id)).Single();
        Assert.Equal(("4100", Adviesbron.Geleerd), await Advies(wie, id, maart));

        // Een regel die de gebruiker daarna maakt, boekt hem wel.
        var regel = new Verwerkingsregel("Schilderwerk", "4310", null, true, Verwerkingssoort.Bankmutatie, OmschrijvingBevat: "schilderwerk");
        Assert.True((await app.Dienst<InrichtingDienst>().VoegRegelToe(wie, id, regel)).IsGelukt);
        Assert.Equal(1, (await bank.VerwerkOpnieuw(wie, id)).Geboekt);
    }

    [Fact]
    public async Task Een_nieuwe_regel_bij_een_mutatie_gaat_voor_de_regel_die_er_al_op_paste()
    {
        var wie = await app.Beheerder();
        var id = await app.Administratie();
        var inrichting = app.Dienst<InrichtingDienst>();
        var bank = app.Dienst<BankDienst>();
        Assert.True((await inrichting.VoegRegelToe(wie, id, new Verwerkingsregel("Kosten", "4300", null, false, Verwerkingssoort.Bankmutatie, OmschrijvingBevat: "kosten"))).IsGelukt);
        Assert.True((await inrichting.VoegRegelToe(wie, id, new Verwerkingsregel("Vastgoed", "4310", null, false, Verwerkingssoort.Bankmutatie, NaamBevat: "Vastgoed"))).IsGelukt);
        var huur = await Lees(wie, id, 1, Huur(1));
        var treffer = (await bank.Verwerking(wie, id, huur.Id))!.Regel!;
        Assert.Equal(("Vastgoed", true), (treffer.Regel.Naam, treffer.Past));

        var nieuw = new Verwerkingsregel("Huur pand", "4100", null, true, Verwerkingssoort.Bankmutatie, OmschrijvingBevat: "Huur");
        Assert.True((await inrichting.VoegRegelToe(wie, id, nieuw, voor: treffer.Id)).IsGelukt);

        Assert.Equal(["Kosten", "Huur pand", "Vastgoed"], (await inrichting.Regels(wie, id)).Select(r => r.Regel.Naam));
        Assert.Equal(1, (await bank.VerwerkOpnieuw(wie, id)).Geboekt);
        var post = Assert.Single(await app.Dienst<GrootboekDienst>().Posten(wie, id, "BNK"));
        Assert.Contains(post.Post.Regels, r => r.Rekeningnummer == "4100");
    }

    [Fact]
    public async Task Variabelen_in_de_omschrijving_van_een_regel_worden_gevuld()
    {
        var wie = await app.Beheerder();
        var id = await app.Administratie();
        await Boek(wie, id, await Lees(wie, id, 3, Huur(3)), "4100", omschrijving: "Huur #maand #jaar");

        var post = Assert.Single(await app.Dienst<GrootboekDienst>().Posten(wie, id, "BNK"));
        Assert.Contains(post.Post.Regels, r => r.Omschrijving == "Huur maart 2026" || post.Post.Omschrijving == "Huur maart 2026");
        Assert.DoesNotContain(post.Post.Regels, r => r.Omschrijving?.Contains('#', StringComparison.Ordinal) == true);
    }

    private async Task<(string?, Adviesbron)> Advies(Uitvoerder wie, Guid id, BankmutatieRegel m)
    {
        var advies = (await app.Dienst<BankDienst>().Verwerking(wie, id, m.Id))!.Voorstel.Advies;
        return (advies.Rekeningnummer, advies.Bron);
    }
}
