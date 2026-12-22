using Boekerhouden.Administratie.Data;
using Boekerhouden.Administratie.Diensten;
using Boekerhouden.Boekhouding.Facturen;
using Boekerhouden.Boekhouding.Herkenning;
using Boekerhouden.Boekhouding.Regels;
using Microsoft.EntityFrameworkCore;

namespace Boekerhouden.Administratie.Tests;

/// <summary>
/// De omschrijving met variabelen (#maand) die de gebruiker op een inkoopfactuur invult, komt terug bij de volgende
/// factuur van die leverancier: ook na een andere rekening, na aanpassen of terugdraaien, naast een regel en als de
/// leverancier met de hand gekozen is.
/// </summary>
public sealed class InkoopOmschrijvingTests(AdministratieFixture app) : IClassFixture<AdministratieFixture>
{
    private const string Telefoon = "Telefoon #maand #jaar";

    private InkoopDienst Inkoop => app.Dienst<InkoopDienst>();

    private async Task<Inleesuitkomst> Lees(Uitvoerder wie, Guid id, int maand, bool hoog = false) =>
        await Inkoop.Lees(wie, id, new MemoryStream(InkoopTests.Belnet($"BN-{maand}", $"2026-{maand:00}-01", hoog)), $"bn-{maand}.xml", null);

    /// <summary>Wat er in het veld Omschrijving staat als de gebruiker de factuur opent.</summary>
    private async Task<string?> Veld(Uitvoerder wie, Guid id, Inleesuitkomst gelezen)
    {
        var v = (await Inkoop.Verwerking(wie, id, gelezen.DocumentId!.Value))!;
        return Inkoopverwerker.Sjabloon(v.Voorstel?.Advies, v.Voorstel?.Leverancier?.Relatie, v.Standaardomschrijving) ?? v.Herkend?.Omschrijving;
    }

    private async Task Boek(Uitvoerder wie, Guid id, Inleesuitkomst gelezen, string omschrijving, string rekening = "4310", bool hoog = false, string? opRegel = null)
    {
        var v = (await Inkoop.Verwerking(wie, id, gelezen.DocumentId!.Value))!;
        var h = v.Herkend!;
        var code = v.Relaties.FirstOrDefault(r => r.Naam == "Belnet B.V.")?.Code;
        var uitkomst = await Inkoop.Boek(wie, id, gelezen.DocumentId.Value, new Factuurinvoer(code, code is null ? new NieuweRelatie("Belnet B.V.", h.Iban, h.BtwNummer, h.KvkNummer) : null,
            h.Factuurnummer!, h.Factuurdatum!.Value, h.Factuurdatum.Value.AddDays(14), omschrijving,
            [new Factuurregel(opRegel ?? omschrijving, rekening, "I21", hoog ? 82.60m : 20.65m, hoog ? 17.35m : 4.34m)]));
        Assert.True(uitkomst.IsGelukt, string.Join("; ", uitkomst.Fouten));
    }

    private async Task<string> Geboekt(Uitvoerder wie, Guid id, int maand) =>
        (await app.Dienst<GrootboekDienst>().Posten(wie, id, "INK")).Single(p => p.Post.Datum == new DateOnly(2026, maand, 1)).Post.Omschrijving;

    [Fact]
    public async Task De_volgende_factuur_krijgt_dezelfde_omschrijving_met_de_eigen_maand()
    {
        var wie = await app.Beheerder();
        var id = await app.Administratie();
        await app.ZetDrempel(wie, id, 2);
        await Boek(wie, id, await Lees(wie, id, 4), Telefoon);

        var mei = await Lees(wie, id, 5);
        Assert.Equal(Telefoon, await Veld(wie, id, mei));
        await Boek(wie, id, mei, (await Veld(wie, id, mei))!);

        // De derde gaat vanzelf, met de maand van die factuur.
        Assert.True((await Lees(wie, id, 6)).IsGeboekt);
        Assert.Equal(["Telefoon april 2026", "Telefoon mei 2026", "Telefoon juni 2026"], [await Geboekt(wie, id, 4), await Geboekt(wie, id, 5), await Geboekt(wie, id, 6)]);
    }

    [Fact]
    public async Task Een_keer_een_andere_rekening_of_een_vaste_tekst_laat_de_omschrijving_niet_vergeten()
    {
        var wie = await app.Beheerder();
        var id = await app.Administratie();
        await Boek(wie, id, await Lees(wie, id, 4), Telefoon);
        await Boek(wie, id, await Lees(wie, id, 5), "Eenmalig: nieuw toestel", rekening: "4300");

        Assert.Equal(Telefoon, await Veld(wie, id, await Lees(wie, id, 6)));
    }

    [Fact]
    public async Task Een_geboekte_factuur_aanpassen_laat_de_omschrijving_niet_vergeten()
    {
        var wie = await app.Beheerder();
        var id = await app.Administratie();
        var april = await Lees(wie, id, 4);
        await Boek(wie, id, april, Telefoon);

        // Bij aanpassen staat de ingevulde tekst in het formulier: alleen de rekening verandert.
        var geboekt = (await Inkoop.Geboekt(wie, id, april.DocumentId!.Value))!;
        Assert.Equal("Telefoon april 2026", geboekt.Omschrijving);
        await Boek(wie, id, april, geboekt.Omschrijving, rekening: "4300");
        var mei = await Lees(wie, id, 5);
        Assert.Equal(Telefoon, await Veld(wie, id, mei));

        // Een andere tekst bij het aanpassen is een keuze: er is dan geen vaste vorm meer om te onthouden.
        await Boek(wie, id, april, "Telefoon en internet", rekening: "4300");
        Assert.NotEqual(Telefoon, await Veld(wie, id, mei));
    }

    [Fact]
    public async Task Terugdraaien_en_opnieuw_boeken_laat_de_omschrijving_niet_vergeten()
    {
        var wie = await app.Beheerder();
        var id = await app.Administratie();
        var april = await Lees(wie, id, 4);
        await Boek(wie, id, april, Telefoon);
        Assert.True((await Inkoop.Terugdraaien(wie, id, april.DocumentId!.Value)).IsGelukt);
        await Boek(wie, id, april, "Telefoon april 2026", rekening: "4300");

        Assert.Equal(Telefoon, await Veld(wie, id, await Lees(wie, id, 5)));
    }

    [Fact]
    public async Task Naast_een_regel_zonder_omschrijving_geldt_wat_onthouden_is()
    {
        var wie = await app.Beheerder();
        var id = await app.Administratie();
        var inrichting = app.Dienst<InrichtingDienst>();
        await Boek(wie, id, await Lees(wie, id, 4), Telefoon);
        var regel = new Verwerkingsregel("Belnet", "4310", "I21", Automatisch: true, NaamBevat: "Belnet", Soort: Verwerkingssoort.Inkoopfactuur);
        Assert.True((await inrichting.VoegRegelToe(wie, id, regel)).IsGelukt);

        Assert.True((await Lees(wie, id, 5)).IsGeboekt);
        Assert.Equal("Telefoon mei 2026", await Geboekt(wie, id, 5));

        // De omschrijving bij de leverancier zelf gaat voor op wat onthouden is.
        var belnet = (await inrichting.Relaties(wie, id)).Single(r => r.Naam == "Belnet B.V.");
        Assert.True((await inrichting.WijzigRelatie(wie, id, belnet.Id, new RelatieInvoer(belnet.Naam, belnet.BtwNummer, belnet.KvkNummer, null, Omschrijving: "Bellen #maandnr"))).IsGelukt);
        Assert.True((await Lees(wie, id, 6)).IsGeboekt);
        Assert.Equal("Bellen 6", await Geboekt(wie, id, 6));

        // En leeg gemaakt geldt weer wat de gebruiker op de factuur invulde.
        Assert.True((await inrichting.WijzigRelatie(wie, id, belnet.Id, new RelatieInvoer(belnet.Naam, belnet.BtwNummer, belnet.KvkNummer, null))).IsGelukt);
        Assert.True((await Lees(wie, id, 7)).IsGeboekt);
        Assert.Equal("Telefoon juli 2026", await Geboekt(wie, id, 7));
    }

    [Fact]
    public async Task Een_nieuwe_standaard_geldt_ook_voor_leveranciers_waar_de_oude_standaard_is_gebruikt()
    {
        var wie = await app.Beheerder();
        var id = await app.Administratie();
        var inrichting = app.Dienst<InrichtingDienst>();
        async Task Standaard(string sjabloon)
        {
            var huidig = await inrichting.Instellingen(wie, id);
            Assert.True((await inrichting.WijzigInstellingen(wie, id, huidig with { Afwijkend = huidig.Afwijkend with { Omschrijving = sjabloon } })).IsGelukt);
        }

        await Standaard("#leverancier #factuurnummer");
        var april = await Lees(wie, id, 4);
        Assert.Equal("#leverancier #factuurnummer", await Veld(wie, id, april));
        await Boek(wie, id, april, "#leverancier #factuurnummer");

        await Standaard("#leverancier #maand");
        var mei = await Lees(wie, id, 5);
        Assert.Equal("#leverancier #maand", await Veld(wie, id, mei));

        // Een eigen vorm op de factuur gaat voor op de standaard; de standaard er weer in zetten ook.
        await Boek(wie, id, mei, Telefoon);
        var juni = await Lees(wie, id, 6);
        Assert.Equal(Telefoon, await Veld(wie, id, juni));
        await Boek(wie, id, juni, "#leverancier #maand", rekening: "4300");
        Assert.Equal("#leverancier #maand", await Veld(wie, id, await Lees(wie, id, 7)));
    }

    [Fact]
    public async Task Een_leverancier_die_je_zelf_kiest_geeft_ook_zijn_eigen_omschrijving()
    {
        var wie = await app.Beheerder();
        var id = await app.Administratie();
        await Boek(wie, id, await Lees(wie, id, 4), Telefoon);
        Assert.True((await app.Dienst<InrichtingDienst>().VoegRelatieToe(wie, id, new("Drukkerij Voorbeeld", null, null, null, Omschrijving: "Drukwerk #factuurnummer"), null)).IsGelukt);
        var relaties = await app.Dienst<InrichtingDienst>().Relaties(wie, id);
        string Code(string naam) => relaties.Single(r => r.Naam == naam).Code;
        var mei = (await Lees(wie, id, 5)).DocumentId!.Value;

        Assert.Equal(Telefoon, await Inkoop.Omschrijving(wie, id, mei, Code("Belnet B.V.")));
        Assert.Equal("Drukwerk #factuurnummer", await Inkoop.Omschrijving(wie, id, mei, Code("Drukkerij Voorbeeld")));

        // Een nieuwe leverancier heeft nog niets: wat er op de factuur staat.
        Assert.Equal((await Inkoop.Verwerking(wie, id, mei))!.Herkend!.Omschrijving, await Inkoop.Omschrijving(wie, id, mei, null));
        Assert.Null(await Inkoop.Omschrijving(wie, id, Guid.NewGuid(), null));
    }

    [Fact]
    public async Task Zonder_toegang_geen_omschrijving()
    {
        var wie = await app.Beheerder();
        var id = await app.Administratie();
        var document = (await Lees(wie, id, 4)).DocumentId!.Value;
        var vreemde = await app.Gebruiker("Vera Vreemd");

        await Assert.ThrowsAsync<GeenToegangException>(() => Inkoop.Omschrijving(vreemde, id, document, null));

        // Een document van een andere administratie bestaat hier niet.
        Assert.Null(await Inkoop.Omschrijving(wie, await app.Administratie(), document, null));
    }

    [Fact]
    public async Task Variabelen_in_de_omschrijving_van_de_enige_regel_worden_ook_onthouden()
    {
        var wie = await app.Beheerder();
        var id = await app.Administratie();
        await Boek(wie, id, await Lees(wie, id, 4), "Abonnement", opRegel: Telefoon);

        Assert.Equal(Telefoon, await Veld(wie, id, await Lees(wie, id, 5)));
    }
}
