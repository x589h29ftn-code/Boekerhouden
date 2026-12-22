using System.Text;
using Boekerhouden.Administratie.Data;
using Boekerhouden.Administratie.Diensten;
using Boekerhouden.Administratie.Tests.Praktijk;
using Boekerhouden.Boekhouding.Bank;
using Boekerhouden.Boekhouding.Facturen;
using Boekerhouden.Boekhouding.Grootboek;
using Microsoft.EntityFrameworkCore;

namespace Boekerhouden.Administratie.Tests;

/// <summary>
/// Een bankmutatie die al geboekt is alsnog afletteren vanaf de boeking (<see cref="BankDienst.AlsnogAfletteren"/>): een
/// betaling die per ongeluk op de kosten staat, of op de verkeerde factuur.
/// </summary>
public sealed class BankAlsnogAfletterenTests(AdministratieFixture app) : IClassFixture<AdministratieFixture>
{
    private const string Eigen = "NL20INGB0001234567", Leverancier = "NL44RABO0123456789";

    private BankDienst Bank => app.Dienst<BankDienst>();

    private GrootboekDienst Grootboek => app.Dienst<GrootboekDienst>();

    /// <summary>Een administratie met een leverancier, twee facturen (605 en 242) en een betaling van 605 die op de kosten is geboekt.</summary>
    private async Task<(Uitvoerder Wie, Guid Id, BankmutatieRegel Betaling, string Relatie)> OpDeKosten(string? btw = null, decimal betaald = -605m)
    {
        var wie = await app.Beheerder();
        var id = await app.Administratie();
        var inrichting = app.Dienst<InrichtingDienst>();
        var nieuw = await inrichting.VoegRelatieToe(wie, id, new RelatieInvoer("Drukkerij De Letter", null, null, null), null);
        Assert.True(nieuw.IsGelukt, string.Join("; ", nieuw.Fouten));
        var relatie = (await inrichting.Relaties(wie, id)).Single(r => r.Id == nieuw.Waarde).Code;
        var crediteuren = (await Grootboek.Schema(wie, id)).Enige(Rekeningfunctie.Crediteuren).Nummer;
        await Memoriaal(wie, id, "2026-0001", new("4300", 605m), new(crediteuren, -605m, Relatie: relatie, Factuurnummer: "F-101"));
        await Memoriaal(wie, id, "2026-0002", new("4300", 242m), new(crediteuren, -242m, Relatie: relatie, Factuurnummer: "F-102"));

        var begin = new DateOnly(2026, 3, 1);
        var mutatie = new Bankmutatie(new(2026, 3, 12), betaald, "Betaling drukwerk", Leverancier, "Drukkerij De Letter");
        var afschrift = new Bankafschrift(Eigen, "3", "EUR", begin, 0m, begin.AddMonths(1).AddDays(-1), betaald, [mutatie]);
        Assert.True((await Bank.Lees(wie, id, new MemoryStream(Encoding.UTF8.GetBytes(Mt940Schrijver.Schrijf(afschrift))), "maart.mt940")).IsGelukt);
        var regel = (await Bank.Lijst(wie, id, ookGeboekt: true)).Single();
        Assert.Equal(Banktransactiestatus.TeVerwerken, regel.Status);
        var geboekt = await Bank.Verdeel(wie, id, regel.Id, [], [new Bankregelinvoer("4310", btw, Math.Abs(betaald), "Drukwerk")]);
        Assert.True(geboekt.IsGelukt, string.Join("; ", geboekt.Fouten));
        return (wie, id, regel, relatie);
    }

    private async Task Memoriaal(Uitvoerder wie, Guid id, string boekstuk, params Journaalregel[] regels)
    {
        var uitkomst = await Grootboek.Boek(wie, id, new Journaalpost("MEM", boekstuk, new(2026, 3, 1), "Factuur", regels));
        Assert.True(uitkomst.IsGelukt, string.Join("; ", uitkomst.Fouten));
    }

    private async Task<Dictionary<string, OpenstaandePost>> Posten(Uitvoerder wie, Guid id)
    {
        await using var db = await app.Dienst<Toegang>().Open(wie, id, Recht.Lezen);
        return await db.OpenstaandePosten.AsNoTracking().ToDictionaryAsync(p => p.Factuurnummer);
    }

    private async Task<decimal> Saldo(Uitvoerder wie, Guid id, string rekening) =>
        (await Grootboek.Proefbalans(wie, id, 2026)).Regels.FirstOrDefault(r => r.Rekening.Nummer == rekening)?.Saldo ?? 0m;

    [Fact]
    public async Task Een_betaling_op_de_kosten_gaat_vanaf_de_boeking_naar_de_factuur()
    {
        var (wie, id, betaling, relatie) = await OpDeKosten("I21");
        Assert.Equal(500m, await Saldo(wie, id, "4310"));
        var stuk = Assert.Single(await Grootboek.Posten(wie, id, "BNK")).Post.Boekstuk;
        var boeking = (await Grootboek.Boeking(wie, id, "BNK", stuk))!;
        Assert.Equal(betaling.Id, boeking.Mutatie);

        // De factuur met hetzelfde bedrag staat al aangevinkt.
        var keuze = (await Bank.Geboekt(wie, id, boeking.Mutatie!.Value))!;
        var posten = await Posten(wie, id);
        Assert.Equal([posten["F-101"].Id], keuze.Posten);
        Assert.Equal(["F-101", "F-102"], keuze.Verwerking.OpenPosten.Select(p => p.Factuurnummer).Order());

        var uitkomst = await Bank.AlsnogAfletteren(wie, id, betaling.Id, keuze.Posten);

        Assert.True(uitkomst.IsGelukt, string.Join("; ", uitkomst.Fouten));
        // Dezelfde boeking, een nieuwe versie: geen tegenboeking erbij, de kosten en de btw zijn weg, de bank blijft gelijk.
        var na = (await Grootboek.Boeking(wie, id, "BNK", stuk))!;
        Assert.Equal((2, betaling.Id), (na.Versie, na.Mutatie));
        Assert.Single(await Grootboek.Posten(wie, id, "BNK"));
        var schema = await Grootboek.Schema(wie, id);
        Assert.Contains(na.Boeking.Post.Regels, r => r.Rekeningnummer == schema.Enige(Rekeningfunctie.Crediteuren).Nummer && r is { Bedrag: 605m, Factuurnummer: "F-101" } && r.Relatie == relatie);
        Assert.Equal((0m, 0m, -605m), (await Saldo(wie, id, "4310"), await Saldo(wie, id, schema.Enige(Rekeningfunctie.Voorbelasting).Nummer), await Saldo(wie, id, "1100")));
        Assert.Equal((0m, -242m), ((await Posten(wie, id))["F-101"].Openstaand, (await Posten(wie, id))["F-102"].Openstaand));
        var mutatie = (await Bank.Lijst(wie, id, ookGeboekt: true)).Single();
        Assert.Equal((Banktransactiestatus.Geboekt, Verwerkingswijze.Handmatig), (mutatie.Status, mutatie.Verwerking));

        // De vergissing is niet geleerd, het IBAN van de leverancier wel.
        await using (var db = await app.Dienst<Toegang>().Open(wie, id, Recht.Lezen))
        {
            Assert.DoesNotContain(await db.Leerkeuzes.ToListAsync(), k => k.Rekeningnummer == "4310");
            Assert.Contains(Leverancier, (await db.Relaties.SingleAsync(r => r.Code == relatie)).Ibans);
        }

        Assert.Contains(await app.Dienst<AuditDienst>().Recent(), r => r.Actie == AuditActies.Afgeletterd && r.Details?.Contains("versie 2, was 4310", StringComparison.Ordinal) == true);
        Assert.Empty(await Invarianten.Controleer(app, wie, id, "na alsnog afletteren"));
    }

    [Fact]
    public async Task Van_de_verkeerde_factuur_naar_de_goede()
    {
        var (wie, id, betaling, _) = await OpDeKosten();
        var posten = await Posten(wie, id);
        Assert.True((await Bank.AlsnogAfletteren(wie, id, betaling.Id, [posten["F-101"].Id])).IsGelukt);

        // Wat de boeking nu aflettert, staat er weer als open bij en is aangevinkt; opnieuw hetzelfde kiezen doet niets.
        var keuze = (await Bank.Geboekt(wie, id, betaling.Id))!;
        Assert.Equal([posten["F-101"].Id], keuze.Posten);
        Assert.Equal(-605m, keuze.Verwerking.OpenPosten.Single(p => p.Factuurnummer == "F-101").Openstaand);
        Assert.NotEmpty(keuze.Verwerking.Omschrijving(posten["F-101"].Id));
        var zelfde = await Bank.AlsnogAfletteren(wie, id, betaling.Id, keuze.Posten);
        Assert.Contains("al zo afgeletterd", Assert.Single(zelfde.Fouten), StringComparison.Ordinal);

        // Naar de andere factuur, met wat te veel betaald is als verschil op een rekening.
        Assert.True((await Bank.AlsnogAfletteren(wie, id, betaling.Id, [posten["F-102"].Id], new Verschilafboeking("4310", null, "Te veel betaald"))).IsGelukt);

        var na = await Posten(wie, id);
        Assert.Equal((-605m, 0m), (na["F-101"].Openstaand, na["F-102"].Openstaand));
        Assert.Equal(363m, await Saldo(wie, id, "4310"));
        Assert.Empty(await Invarianten.Controleer(app, wie, id, "na de andere factuur"));

        // Terugdraaien in de bank werkt daarna gewoon.
        Assert.True((await Bank.Terugdraaien(wie, id, betaling.Id)).IsGelukt);
        Assert.Equal(-242m, (await Posten(wie, id))["F-102"].Openstaand);
        Assert.Empty(await Invarianten.Controleer(app, wie, id, "na terugdraaien"));
    }

    [Fact]
    public async Task Een_deel_van_twee_facturen_blijft_openstaan()
    {
        var (wie, id, betaling, _) = await OpDeKosten(betaald: -700m);
        var posten = await Posten(wie, id);

        Assert.True((await Bank.AlsnogAfletteren(wie, id, betaling.Id, [posten["F-101"].Id, posten["F-102"].Id])).IsGelukt);

        Assert.Equal(-147m, (await Posten(wie, id)).Values.Sum(p => p.Openstaand));
        Assert.Empty(await Invarianten.Controleer(app, wie, id, "na een deelbetaling"));
    }

    [Fact]
    public async Task Een_boeking_die_vastligt_blijft_zoals_hij_is()
    {
        var (wie, id, betaling, _) = await OpDeKosten();
        var factuur = (await Posten(wie, id))["F-101"].Id;
        Assert.Contains("Kies een of meer", Assert.Single((await Bank.AlsnogAfletteren(wie, id, betaling.Id, [])).Fouten), StringComparison.Ordinal);
        Assert.False((await Bank.AlsnogAfletteren(wie, id, Guid.NewGuid(), [factuur])).IsGelukt);
        Assert.Null((await Grootboek.Boeking(wie, id, "MEM", "2026-0001"))!.Mutatie);

        // Een afgesloten periode: niets verandert, ook de factuur en wat geleerd is niet.
        Assert.True((await app.Dienst<PeriodeDienst>().SluitAf(wie, id, new(2026, 3, 31))).IsGelukt);
        Assert.False((await Bank.AlsnogAfletteren(wie, id, betaling.Id, [factuur])).IsGelukt);
        Assert.Equal((-605m, 605m), ((await Posten(wie, id))["F-101"].Openstaand, await Saldo(wie, id, "4310")));
        await using (var db = await app.Dienst<Toegang>().Open(wie, id, Recht.Lezen))
        {
            Assert.Contains(await db.Leerkeuzes.ToListAsync(), k => k.Rekeningnummer == "4310");
        }

        // Al teruggedraaid: dan hoort er geen boeking meer bij en gaat het via Te verwerken.
        Assert.True((await app.Dienst<PeriodeDienst>().Heropen(wie, id, null, "Correctie")).IsGelukt);
        Assert.True((await Bank.Terugdraaien(wie, id, betaling.Id)).IsGelukt);
        Assert.Null(await Bank.Geboekt(wie, id, betaling.Id));
        Assert.False((await Bank.AlsnogAfletteren(wie, id, betaling.Id, [factuur])).IsGelukt);
    }

    [Fact]
    public async Task Een_boeking_met_een_vast_actief_blijft_staan()
    {
        var (wie, id, betaling, _) = await OpDeKosten();
        var stuk = Assert.Single(await Grootboek.Posten(wie, id, "BNK")).Post;
        Assert.True((await Grootboek.PasAan(wie, id, "BNK", stuk.Boekstuk, stuk with { Regels = [stuk.Regels[0], stuk.Regels[1] with { Rekeningnummer = "0200" }] })).IsGelukt);
        Assert.True((await app.Dienst<ActivaDienst>().Activeer(wie, id, $"BNK {stuk.Boekstuk}")).IsGelukt);

        var uitkomst = await Bank.AlsnogAfletteren(wie, id, betaling.Id, [(await Posten(wie, id))["F-101"].Id]);

        Assert.Contains("vast actief 1", Assert.Single(uitkomst.Fouten), StringComparison.Ordinal);
    }

    [Fact]
    public async Task Met_alleen_inzien_of_zonder_lidmaatschap_niet_alsnog_afletteren()
    {
        var (wie, id, betaling, _) = await OpDeKosten();
        var factuur = (await Posten(wie, id))["F-101"].Id;
        var inzien = await app.Gebruiker("Inge Inzien");
        await app.Dienst<AdministratieDienst>().ZetLid(id, inzien.Id!.Value, Lidmaatschapsrol.Inzien, wie);
        var buiten = await app.Gebruiker("Bo Buiten");

        await Assert.ThrowsAsync<GeenToegangException>(() => Bank.AlsnogAfletteren(inzien, id, betaling.Id, [factuur]));
        await Assert.ThrowsAsync<GeenToegangException>(() => Bank.AlsnogAfletteren(buiten, id, betaling.Id, [factuur]));
        await Assert.ThrowsAsync<GeenToegangException>(() => Bank.Geboekt(buiten, id, betaling.Id));

        // Een mutatie van een andere administratie is er hier niet.
        var ander = await app.Administratie("Andere klant");
        Assert.Null(await Bank.Geboekt(wie, ander, betaling.Id));
        Assert.False((await Bank.AlsnogAfletteren(wie, ander, betaling.Id, [factuur])).IsGelukt);
        Assert.Equal(-605m, (await Posten(wie, id))["F-101"].Openstaand);
    }
}
