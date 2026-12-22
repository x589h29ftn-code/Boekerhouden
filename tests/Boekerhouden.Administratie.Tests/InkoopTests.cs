using System.Text;
using Boekerhouden.Administratie.Data;
using Boekerhouden.Administratie.Diensten;
using Boekerhouden.Boekhouding.Facturen;
using Boekerhouden.Boekhouding.Grootboek;
using Boekerhouden.Boekhouding.Herkenning;
using Boekerhouden.Boekhouding.Regels;
using Boekerhouden.Documenten;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace Boekerhouden.Administratie.Tests;

/// <summary>Inkoopfacturen inlezen, herkennen, boeken en leren (plakje A7a), met de verzonnen e-factuur van Belnet.</summary>
public sealed class InkoopTests(AdministratieFixture app) : IClassFixture<AdministratieFixture>
{
    /// <summary>De e-factuur, met een ander factuurnummer en een andere datum per maand.</summary>
    /// <summary>De verzonnen e-factuur van Belnet; met <paramref name="hoog"/> vier keer zo duur, met <paramref name="postcode"/> een ander adres.</summary>
    internal static byte[] Belnet(string nummer = "BN-2026-0411", string datum = "2026-04-01", bool hoog = false, string? postcode = null)
    {
        var xml = File.ReadAllText(Path.Combine(AppContext.BaseDirectory, "Fictief", "administratie", "belnet-2026-0411.xml"))
            .Replace("<cbc:ID>BN-2026-0411</cbc:ID>", $"<cbc:ID>{nummer}</cbc:ID>", StringComparison.Ordinal)
            .Replace("<cbc:IssueDate>2026-04-01</cbc:IssueDate>", $"<cbc:IssueDate>{datum}</cbc:IssueDate>", StringComparison.Ordinal);
        if (hoog)
        {
            xml = xml.Replace(">20.65<", ">82.60<", StringComparison.Ordinal).Replace(">4.34<", ">17.35<", StringComparison.Ordinal).Replace(">24.99<", ">99.95<", StringComparison.Ordinal);
        }

        if (postcode is not null)
        {
            xml = xml.Replace("<cbc:PostalZone>1234 AB</cbc:PostalZone>", $"<cbc:PostalZone>{postcode}</cbc:PostalZone>", StringComparison.Ordinal);
        }

        return Encoding.UTF8.GetBytes(xml);
    }

    private static Factuurinvoer Invoer(string? relatie, NieuweRelatie? nieuw, string nummer, string rekening = "4310") =>
        new(relatie, nieuw, nummer, new DateOnly(2026, 4, 1), new DateOnly(2026, 4, 15), "Abonnement",
            [new Factuurregel("Abonnement", rekening, "I21", 20.65m, 4.34m)]);

    [Fact]
    public async Task Eerste_factuur_van_een_nieuwe_leverancier_boeken_maakt_relatie_journaalpost_en_openstaande_post()
    {
        var wie = await app.Beheerder();
        var id = await app.Administratie();
        var inkoop = app.Dienst<InkoopDienst>();

        var gelezen = await inkoop.Lees(wie, id, new MemoryStream(Belnet()), "belnet.xml", "application/xml");
        Assert.Equal(Documentstatus.TeVerwerken, gelezen.Status);
        Assert.Contains("Leverancier niet herkend.", gelezen.Melding, StringComparison.Ordinal);

        var verwerking = (await inkoop.Verwerking(wie, id, gelezen.DocumentId!.Value))!;
        Assert.Equal("Belnet B.V.", verwerking.Herkend?.Naam);
        Assert.Null(verwerking.Voorstel?.Leverancier);

        var nieuw = new NieuweRelatie("Belnet B.V.", verwerking.Herkend!.Iban, verwerking.Herkend.BtwNummer, verwerking.Herkend.KvkNummer);
        var uitkomst = await inkoop.Boek(wie, id, gelezen.DocumentId.Value, Invoer(null, nieuw, "BN-2026-0411"));

        Assert.True(uitkomst.IsGelukt, string.Join("; ", uitkomst.Fouten));
        var kaart = await app.Dienst<GrootboekDienst>().Kaart(wie, id, "1600", new(2026, 1, 1), new(2026, 12, 31));
        Assert.Equal(-24.99m, kaart.Eindsaldo);
        Assert.Equal(4.34m, (await app.Dienst<GrootboekDienst>().Proefbalans(wie, id, 2026)).Regels.Single(r => r.Rekening.Nummer == "1500").Saldo);
        await using var db = await app.Dienst<Toegang>().Open(wie, id, Recht.Lezen);
        var relatie = await db.Relaties.SingleAsync();
        Assert.Equal(("BELNET", "NL63TRIO0212345678", "NL123456782B01", "4310"), (relatie.Code, relatie.Ibans.Single(), relatie.BtwNummer, relatie.Tegenrekening));
        var open = await db.OpenstaandePosten.SingleAsync();
        Assert.Equal((Factuursoort.Inkoop, -24.99m, -24.99m, "BN-2026-0411"), (open.Soort, open.Bedrag, open.Openstaand, open.Factuurnummer));
        Assert.Equal(Documentstatus.Geboekt, (await db.Documenten.SingleAsync()).Status);
        Assert.Empty(await app.Dienst<GrootboekDienst>().ControleerKeten(wie, id));

        // In de lijst onder Verwerkt staat wat er geboekt is.
        var regel = (await inkoop.Lijst(wie, id)).Single();
        Assert.Equal(("Belnet B.V.", "BN-2026-0411", new DateOnly(2026, 4, 1), 24.99m), (regel.Leverancier, regel.Factuurnummer, regel.Factuurdatum, regel.Totaal));
    }

    [Fact]
    public async Task Historie_toont_de_laatste_facturen_van_de_leverancier_met_rekening_en_btw()
    {
        var wie = await app.Beheerder();
        var id = await app.Administratie();
        var inkoop = app.Dienst<InkoopDienst>();
        var eerste = await inkoop.Lees(wie, id, new MemoryStream(Belnet("H-1", "2026-03-01")), "h1.xml", null);
        var nieuw = new NieuweRelatie("Belnet B.V.", null, null, null);
        Assert.True((await inkoop.Boek(wie, id, eerste.DocumentId!.Value, Invoer(null, nieuw, "H-1"))).IsGelukt);
        var tweede = await inkoop.Lees(wie, id, new MemoryStream(Belnet("H-2", "2026-04-01")), "h2.xml", null);
        Assert.True((await inkoop.Boek(wie, id, tweede.DocumentId!.Value, Invoer("BELNET", null, "H-2", "4330") with { Datum = new(2026, 4, 2) })).IsGelukt);

        var historie = await inkoop.Historie(wie, id, "BELNET");

        Assert.Equal(["H-2", "H-1"], historie.Select(h => h.Factuurnummer));
        Assert.Equal(("4330", "I21", 24.99m, false), (historie[0].Rekening, historie[0].BtwCode, historie[0].Totaal, historie[0].Betaald));
        Assert.Empty(await inkoop.Historie(wie, id, "ONBEKEND"));
        var buiten = await app.Gebruiker("Buiten");
        await Assert.ThrowsAsync<GeenToegangException>(() => inkoop.Historie(buiten, id, "BELNET"));
    }

    [Fact]
    public async Task Eerst_kiezen_dan_een_voorstel_en_na_drie_keer_automatisch_geboekt()
    {
        var wie = await app.Beheerder();
        var id = await app.Administratie();
        var inkoop = app.Dienst<InkoopDienst>();

        var eerste = await inkoop.Lees(wie, id, new MemoryStream(Belnet("BN-1", "2026-04-01")), "1.xml", null);
        var herkend = (await inkoop.Verwerking(wie, id, eerste.DocumentId!.Value))!.Herkend!;
        await inkoop.Boek(wie, id, eerste.DocumentId.Value, Invoer(null, new("Belnet B.V.", herkend.Iban, herkend.BtwNummer, null), "BN-1"));

        var tweede = await inkoop.Lees(wie, id, new MemoryStream(Belnet("BN-2", "2026-05-01")), "2.xml", null);
        var voorstel = (await inkoop.Verwerking(wie, id, tweede.DocumentId!.Value))!.Voorstel!;
        Assert.Equal(Documentstatus.TeVerwerken, tweede.Status);
        Assert.Equal(("BELNET", "4310", "Geleerd: vorige keuze (1 van 3 voor automatisch)"), (voorstel.Leverancier?.Relatie.Code, voorstel.Advies.Rekeningnummer, voorstel.Advies.Reden));
        var f = voorstel.Factuur!;
        Assert.True((await inkoop.Boek(wie, id, tweede.DocumentId.Value, new Factuurinvoer("BELNET", null, f.Factuurnummer, f.Datum, f.Vervaldatum, f.Omschrijving, f.Regels))).IsGelukt);

        var derde = await inkoop.Lees(wie, id, new MemoryStream(Belnet("BN-3", "2026-06-01")), "3.xml", null);
        Assert.Equal(Documentstatus.TeVerwerken, derde.Status);
        Assert.True((await inkoop.Boek(wie, id, derde.DocumentId!.Value, new Factuurinvoer("BELNET", null, "BN-3", new(2026, 6, 1), new(2026, 6, 15), f.Omschrijving, f.Regels))).IsGelukt);

        var vierde = await inkoop.Lees(wie, id, new MemoryStream(Belnet("BN-4", "2026-07-01")), "4.xml", null);

        Assert.True(vierde.IsGeboekt, vierde.Melding);
        Assert.Contains("automatisch geboekt", vierde.Melding, StringComparison.Ordinal);
        Assert.Equal(4, (await app.Dienst<GrootboekDienst>().Posten(wie, id, "INK")).Count);
    }

    [Fact]
    public async Task Hoger_bedrag_of_ander_adres_komt_ter_controle_en_een_goedgekeurd_bedrag_verruimt_de_grens()
    {
        var wie = await app.Beheerder();
        var id = await app.Administratie();
        await app.ZetDrempel(wie, id, 2);
        var inkoop = app.Dienst<InkoopDienst>();
        var grootboek = app.Dienst<GrootboekDienst>();

        async Task<Inleesuitkomst> Lees(string nummer, int maand, bool hoog = false, string? postcode = null) =>
            await inkoop.Lees(wie, id, new MemoryStream(Belnet(nummer, $"2026-{maand:00}-01", hoog, postcode)), $"{nummer}.xml", null);

        async Task<Inkoopvoorstel> Bevestig(Inleesuitkomst gelezen)
        {
            Assert.Equal(Documentstatus.TeVerwerken, gelezen.Status);
            var voorstel = (await inkoop.Verwerking(wie, id, gelezen.DocumentId!.Value))!.Voorstel!;
            var f = voorstel.Factuur!;
            var uitkomst = await inkoop.Boek(wie, id, gelezen.DocumentId.Value, new Factuurinvoer("BELNET", null, f.Factuurnummer, f.Datum, f.Vervaldatum, f.Omschrijving, f.Regels));
            Assert.True(uitkomst.IsGelukt, string.Join("; ", uitkomst.Fouten));
            return voorstel;
        }

        // 1e keer kiezen, met een omschrijving met variabelen; 2e keer een voorstel; 3e keer automatisch.
        var eerste = await Lees("BN-1", 4);
        var herkend = (await inkoop.Verwerking(wie, id, eerste.DocumentId!.Value))!.Herkend!;
        Assert.Equal(["1234AB", "5678CD"], herkend.Postcodes);
        await inkoop.Boek(wie, id, eerste.DocumentId.Value, new Factuurinvoer(null, new("Belnet B.V.", herkend.Iban, herkend.BtwNummer, null), "BN-1",
            new(2026, 4, 1), new(2026, 4, 15), "Telefoon #maand #jaar (#factuurnummer)", [new Factuurregel("", "4310", "I21", 20.65m, 4.34m)]));
        Assert.Equal("Telefoon mei 2026 (BN-2)", (await Bevestig(await Lees("BN-2", 5))).Factuur!.Omschrijving);
        Assert.True((await Lees("BN-3", 6)).IsGeboekt);

        // Een veel hoger bedrag: ter controle. Na de goedkeuring gaat zo'n bedrag voortaan vanzelf.
        var hoog = await Lees("BN-4", 7, hoog: true);
        Assert.Contains("Het bedrag wijkt meer dan 10% af van de eerdere facturen (de vorige was € 24,99).", hoog.Melding, StringComparison.Ordinal);
        Assert.Equal("Geleerd: 3 keer dezelfde keuze, nu ter controle", (await Bevestig(hoog)).Advies.Reden);
        Assert.True((await Lees("BN-5", 8, hoog: true)).IsGeboekt);
        Assert.True((await Lees("BN-6", 9)).IsGeboekt);

        // Ineens een ander adres: ter controle.
        var verhuisd = await Lees("BN-7", 10, hoog: true, postcode: "9999 ZZ");
        Assert.Contains("Ander adres dan bij de eerdere facturen (postcode 9999 ZZ).", verhuisd.Melding, StringComparison.Ordinal);

        var posten = await grootboek.Posten(wie, id, "INK");
        Assert.Equal(6, posten.Count);
        Assert.Contains(posten, p => p.Post.Omschrijving == "Telefoon juni 2026 (BN-3)");
    }

    [Fact]
    public async Task Geboekte_factuur_komt_in_de_documentmap_van_de_administratie()
    {
        var wie = await app.Beheerder();
        var id = await app.Administratie("Kopie Voorbeeld B.V.");
        var inkoop = app.Dienst<InkoopDienst>();
        var inrichting = app.Dienst<InrichtingDienst>();
        var basis = Path.Combine(Path.GetTempPath(), "boekerhouden-tests", Guid.NewGuid().ToString("N"));
        var huidig = await inrichting.Instellingen(wie, id);
        await inrichting.WijzigInstellingen(wie, id, huidig with { Afwijkend = huidig.Afwijkend with { Documentmap = basis + "/#administratie/#jaar/#soort" } });
        try
        {
            var gelezen = await inkoop.Lees(wie, id, new MemoryStream(Belnet()), "belnet.xml", null);
            var herkend = (await inkoop.Verwerking(wie, id, gelezen.DocumentId!.Value))!.Herkend!;
            Assert.True((await inkoop.Boek(wie, id, gelezen.DocumentId.Value, Invoer(null, new("Belnet B.V.", herkend.Iban, herkend.BtwNummer, null), "BN-2026-0411"))).IsGelukt);

            var bestand = Path.Combine(basis, "Kopie Voorbeeld B.V", "2026", "Inkoop", "2026-04-01 Belnet B.V. BN-2026-0411.xml");
            Assert.True(File.Exists(bestand), bestand);
            Assert.Equal(Belnet(), await File.ReadAllBytesAsync(bestand));
            Assert.Contains(await app.Dienst<AuditDienst>().Recent(), r => r.Actie == AuditActies.DocumentOpgeslagen && r.Details == bestand);

            // Een map die niet te maken is (er staat een bestand op die plek): de boeking blijft staan, met een melding.
            await File.WriteAllTextAsync(Path.Combine(basis, "bezet"), "");
            await inrichting.WijzigInstellingen(wie, id, huidig with { Afwijkend = huidig.Afwijkend with { Documentmap = basis + "/bezet/#jaar" } });
            var tweede = await inkoop.Lees(wie, id, new MemoryStream(Belnet("BN-2", "2026-05-01")), "2.xml", null);
            Assert.True((await inkoop.Boek(wie, id, tweede.DocumentId!.Value, Invoer("BELNET", null, "BN-2"))).IsGelukt);
            var document = (await inkoop.Lijst(wie, id)).Single(d => d.Id == tweede.DocumentId);
            Assert.Equal(Documentstatus.Geboekt, document.Status);
            Assert.StartsWith("Geboekt, maar niet in de documentmap gezet", document.Melding, StringComparison.Ordinal);
            Assert.Contains(await app.Dienst<AuditDienst>().Recent(), r => r.Actie == AuditActies.DocumentNietOpgeslagen);
        }
        finally
        {
            Directory.Delete(basis, recursive: true);
        }
    }

    [Fact]
    public async Task Aangewezen_factuurnummer_onthoudt_het_pakket_per_leverancier()
    {
        var wie = await app.Beheerder();
        var id = await app.Administratie();
        var inkoop = app.Dienst<InkoopDienst>();

        // Het pakket vindt het nummer niet ("Ref."); de gebruiker wijst het aan op de factuur.
        var eerste = await inkoop.Lees(wie, id, new MemoryStream(Drukkerij("DV/77/2026", "01-03-2026")), "dv-77.pdf", "application/pdf");
        var verwerking = (await inkoop.Verwerking(wie, id, eerste.DocumentId!.Value))!;
        Assert.Null(verwerking.Herkend!.Factuurnummer);
        var plek = new Zoekgebied(Factuurveld.Factuurnummer, 1, 35, 698, 300, 712);
        Assert.Equal(["Ref. DV/77/2026"], await inkoop.TekstInGebied(wie, id, eerste.DocumentId.Value, plek.Pagina, plek.X0, plek.Y0, plek.X1, plek.Y1));
        var boeken = await inkoop.Boek(wie, id, eerste.DocumentId.Value, new Factuurinvoer(null, new("Drukkerij Voorbeeld", "NL20INGB0001234567", null, null),
            "DV/77/2026", new(2026, 3, 1), new(2026, 3, 31), "Drukwerk", [new Factuurregel("", "4500", "I21", 100m, 21m)], Aanwijzingen: [plek]));
        Assert.True(boeken.IsGelukt, string.Join("; ", boeken.Fouten));

        // De volgende factuur van dezelfde leverancier: het nummer komt van de aangewezen plek.
        var tweede = await inkoop.Lees(wie, id, new MemoryStream(Drukkerij("DV/91/2026", "01-04-2026")), "dv-91.pdf", "application/pdf");
        var volgende = (await inkoop.Verwerking(wie, id, tweede.DocumentId!.Value))!;
        Assert.Equal("DV/91/2026", volgende.Herkend!.Factuurnummer);
        Assert.Equal("DRUKKERIJ", volgende.Voorstel!.Leverancier?.Relatie.Code);
        Assert.DoesNotContain("Factuurnummer niet gevonden.", volgende.Voorstel.Belemmeringen);
        Assert.Contains(await app.Dienst<AuditDienst>().Recent(), r => r.Actie == AuditActies.ZoektemplateBijgewerkt && r.Onderwerp == "DRUKKERIJ");
    }

    [Fact]
    public async Task Vindplaatsen_van_herkende_waarden_op_een_pdf()
    {
        var wie = await app.Beheerder();
        var id = await app.Administratie();
        var inkoop = app.Dienst<InkoopDienst>();
        var pdf = await inkoop.Lees(wie, id, new MemoryStream(Drukkerij("DV-31", "05-03-2026")), "d.pdf", "application/pdf");
        var xml = await inkoop.Lees(wie, id, new MemoryStream(Belnet("V-1")), "v.xml", null);
        var velden = new Dictionary<string, IReadOnlyList<string>>
        {
            ["nummer"] = Tekstvormen.Tekst("DV-31"),
            ["datum"] = Tekstvormen.Datum(new DateOnly(2026, 3, 5)),
            ["totaal"] = Tekstvormen.Bedrag(121m),
            ["anders"] = Tekstvormen.Tekst("BN-1"),
        };

        var plekken = await inkoop.Vindplaatsen(wie, id, pdf.DocumentId!.Value, velden);

        Assert.Equal(1, Assert.Single(plekken["nummer"]).Pagina);
        Assert.Single(plekken["datum"]);
        Assert.Single(plekken["totaal"]);
        Assert.Empty(plekken["anders"]);
        Assert.All((await inkoop.Vindplaatsen(wie, id, xml.DocumentId!.Value, velden)).Values, Assert.Empty);
        var buiten = await app.Gebruiker("Buiten");
        await Assert.ThrowsAsync<GeenToegangException>(() => inkoop.Vindplaatsen(buiten, id, pdf.DocumentId.Value, velden));
    }

    [Fact]
    public async Task Opnieuw_herkennen_boekt_de_rest_van_de_stapel_na_twee_keer_zelf_boeken()
    {
        var wie = await app.Beheerder();
        var id = await app.Administratie();
        var inkoop = app.Dienst<InkoopDienst>();
        await app.ZetDrempel(wie, id, 2);
        var gelezen = new List<Guid>();
        for (var i = 1; i <= 4; i++)
        {
            var uitkomst = await inkoop.Lees(wie, id, new MemoryStream(Belnet($"S-{i}", $"2026-0{i}-01")), $"s{i}.xml", null);
            Assert.Equal(Documentstatus.TeVerwerken, uitkomst.Status);
            gelezen.Add(uitkomst.DocumentId!.Value);
        }

        var herkend = (await inkoop.Verwerking(wie, id, gelezen[0]))!.Herkend!;
        Assert.True((await inkoop.Boek(wie, id, gelezen[0], Invoer(null, new NieuweRelatie("Belnet B.V.", herkend.Iban, null, null), "S-1") with { Datum = new(2026, 1, 1) })).IsGelukt);
        Assert.True((await inkoop.Boek(wie, id, gelezen[1], Invoer("BELNET", null, "S-2") with { Datum = new(2026, 2, 1) })).IsGelukt);

        var opnieuw = await inkoop.VerwerkOpnieuw(wie, id);

        Assert.Equal(new Herverwerking(2, 2), opnieuw);
        Assert.Empty(await inkoop.Lijst(wie, id, Documentstatus.TeVerwerken));
        Assert.Equal(4 * 20.65m, (await app.Dienst<GrootboekDienst>().Proefbalans(wie, id, 2026)).Regels.Single(r => r.Rekening.Nummer == "4310").Saldo);
        Assert.Equal(new Herverwerking(0, 0), await inkoop.VerwerkOpnieuw(wie, id));
        var inzien = await app.Gebruiker("Inzien");
        await app.Dienst<AdministratieDienst>().ZetLid(id, inzien.Id!.Value, Lidmaatschapsrol.Inzien, wie);
        await Assert.ThrowsAsync<GeenToegangException>(() => inkoop.VerwerkOpnieuw(inzien, id));
    }

    [Fact]
    public async Task Creditnota_wordt_omgekeerd_geboekt_en_verrekend_met_de_factuur()
    {
        var wie = await app.Beheerder();
        var id = await app.Administratie();
        var inkoop = app.Dienst<InkoopDienst>();
        var factuur = await inkoop.Lees(wie, id, new MemoryStream(Belnet("C-1")), "c1.xml", null);
        Assert.True((await inkoop.Boek(wie, id, factuur.DocumentId!.Value, Invoer(null, new NieuweRelatie("Belnet B.V.", null, null, null), "C-1"))).IsGelukt);
        var open = (await inkoop.Historie(wie, id, "BELNET")).Single();
        var credit = await inkoop.Lees(wie, id, new MemoryStream(Belnet("CN-1")), "cn1.xml", null);

        var uitkomst = await inkoop.Boek(wie, id, credit.DocumentId!.Value, Invoer("BELNET", null, "CN-1") with { Creditnota = true, VerrekenMet = open.Post });

        Assert.True(uitkomst.IsGelukt, string.Join("; ", uitkomst.Fouten));
        var proef = await app.Dienst<GrootboekDienst>().Proefbalans(wie, id, 2026);
        Assert.Equal((0m, 0m, 0m), (Saldo(proef, "1600"), Saldo(proef, "4310"), Saldo(proef, "1500")));
        await using var db = await app.Dienst<Toegang>().Open(wie, id, Recht.Lezen);
        Assert.All(await db.OpenstaandePosten.ToListAsync(), p => Assert.Equal(0m, p.Openstaand));
        Assert.Equal(Documentsoort.Creditnota, (await db.Documenten.SingleAsync(d => d.Id == credit.DocumentId)).Soort);
        Assert.True((await inkoop.Geboekt(wie, id, credit.DocumentId.Value))!.Creditnota);
        Assert.Single(await db.Leerkeuzes.ToListAsync());
    }

    [Fact]
    public async Task Prive_bewaren_zonder_boeking_en_terugzetten()
    {
        var wie = await app.Beheerder();
        var id = await app.Administratie();
        var inkoop = app.Dienst<InkoopDienst>();
        var gelezen = await inkoop.Lees(wie, id, new MemoryStream(Belnet("P-1")), "p1.xml", null);

        Assert.False((await inkoop.Archiveer(wie, id, gelezen.DocumentId!.Value, Documentsoort.Creditnota, null)).IsGelukt);
        Assert.True((await inkoop.Archiveer(wie, id, gelezen.DocumentId.Value, Documentsoort.Prive, "Telefoon thuis")).IsGelukt);

        var regel = (await inkoop.Lijst(wie, id)).Single();
        Assert.Equal((Documentstatus.Gearchiveerd, Documentsoort.Prive, "Telefoon thuis"), (regel.Status, regel.Soort, regel.Melding));
        Assert.Empty(await inkoop.Lijst(wie, id, Documentstatus.TeVerwerken));
        Assert.Empty(await app.Dienst<GrootboekDienst>().Posten(wie, id));

        Assert.True((await inkoop.Terugzetten(wie, id, gelezen.DocumentId.Value)).IsGelukt);
        Assert.Single(await inkoop.Lijst(wie, id, Documentstatus.TeVerwerken));
        Assert.False((await inkoop.Terugzetten(wie, id, gelezen.DocumentId.Value)).IsGelukt);
    }

    [Fact]
    public async Task Terugdraaien_met_een_tegenboeking_en_daarna_opnieuw_boeken()
    {
        var wie = await app.Beheerder();
        var id = await app.Administratie();
        var inkoop = app.Dienst<InkoopDienst>();
        var gelezen = await inkoop.Lees(wie, id, new MemoryStream(Belnet("T-1")), "t1.xml", null);
        var document = gelezen.DocumentId!.Value;
        Assert.True((await inkoop.Boek(wie, id, document, Invoer(null, new NieuweRelatie("Belnet B.V.", null, null, null), "T-1", "4900"))).IsGelukt);

        var uitkomst = await inkoop.Terugdraaien(wie, id, document);

        Assert.True(uitkomst.IsGelukt, string.Join("; ", uitkomst.Fouten));
        var grootboek = app.Dienst<GrootboekDienst>();
        var proef = await grootboek.Proefbalans(wie, id, 2026);
        Assert.Equal((0m, 0m, 0m), (Saldo(proef, "1600"), Saldo(proef, "4900"), Saldo(proef, "1500")));
        Assert.Equal(2, (await grootboek.Posten(wie, id, "INK")).Count);
        Assert.Empty(await grootboek.ControleerKeten(wie, id));
        Assert.Equal(Documentstatus.TeVerwerken, (await inkoop.Lijst(wie, id)).Single().Status);
        Assert.False((await inkoop.Terugdraaien(wie, id, document)).IsGelukt);

        // Opnieuw boeken, nu op de goede rekening, met hetzelfde factuurnummer.
        Assert.True((await inkoop.Boek(wie, id, document, Invoer("BELNET", null, "T-1"))).IsGelukt);
        Assert.Equal(20.65m, Saldo(await grootboek.Proefbalans(wie, id, 2026), "4310"));
    }

    [Fact]
    public async Task Verwijderen_haalt_het_document_weg_en_draait_een_boeking_eerst_terug()
    {
        var wie = await app.Beheerder();
        var id = await app.Administratie();
        var inkoop = app.Dienst<InkoopDienst>();
        var open = (await inkoop.Lees(wie, id, new MemoryStream(Belnet("V-1")), "v1.xml", null)).DocumentId!.Value;
        var geboekt = (await inkoop.Lees(wie, id, new MemoryStream(Belnet("V-2", "2026-04-02")), "v2.xml", null)).DocumentId!.Value;
        Assert.True((await inkoop.Boek(wie, id, geboekt, Invoer(null, new NieuweRelatie("Belnet B.V.", null, null, null), "V-2"))).IsGelukt);
        var inzien = await app.Gebruiker("InzienVerwijderen");
        await app.Dienst<AdministratieDienst>().ZetLid(id, inzien.Id!.Value, Lidmaatschapsrol.Inzien, wie);
        await Assert.ThrowsAsync<GeenToegangException>(() => inkoop.Verwijder(inzien, id, open));

        Assert.True((await inkoop.Verwijder(wie, id, open)).IsGelukt);
        var uitkomst = await inkoop.Verwijder(wie, id, geboekt);

        Assert.True(uitkomst.IsGelukt, string.Join("; ", uitkomst.Fouten));
        Assert.Empty(await inkoop.Lijst(wie, id));
        Assert.Null(await inkoop.Inhoud(wie, id, geboekt));
        var grootboek = app.Dienst<GrootboekDienst>();
        Assert.Equal(0m, Saldo(await grootboek.Proefbalans(wie, id, 2026), "1600"));
        Assert.Equal(2, (await grootboek.Posten(wie, id, "INK")).Count);
        Assert.Empty(await grootboek.ControleerKeten(wie, id));
        Assert.False((await inkoop.Verwijder(wie, id, geboekt)).IsGelukt);

        // Hetzelfde bestand kan daarna gewoon opnieuw worden ingelezen.
        Assert.NotNull((await inkoop.Lees(wie, id, new MemoryStream(Belnet("V-1")), "v1.xml", null)).DocumentId);
    }

    [Fact]
    public async Task Periode_verdelen_boekt_transitorisch_en_per_maand_naar_de_kosten()
    {
        var wie = await app.Beheerder();
        var id = await app.Administratie();
        var inkoop = app.Dienst<InkoopDienst>();
        var grootboek = app.Dienst<GrootboekDienst>();
        var document = (await inkoop.Lees(wie, id, new MemoryStream(Belnet("P-1")), "p1.xml", null)).DocumentId!.Value;
        var verdeling = new Periodeverdeling(new(2026, 4, 1), new(2027, 3, 31), "1410");
        Assert.Contains("geen balansrekening", Assert.Single((await inkoop.Boek(wie, id, document,
            Invoer(null, new NieuweRelatie("Belnet B.V.", null, null, null), "P-1") with { Verdeling = verdeling with { Rekening = "4300" } })).Fouten), StringComparison.Ordinal);

        var uitkomst = await inkoop.Boek(wie, id, document, Invoer(null, new NieuweRelatie("Belnet B.V.", null, null, null), "P-1") with { Verdeling = verdeling });

        Assert.True(uitkomst.IsGelukt, string.Join("; ", uitkomst.Fouten));
        var proef2026 = await grootboek.Proefbalans(wie, id, 2026);
        Assert.Equal((15.48m, 5.17m, 4.34m), (Saldo(proef2026, "4310"), Saldo(proef2026, "1410"), Saldo(proef2026, "1500")));
        Assert.Equal(12, (await grootboek.Posten(wie, id, "MEM")).Count);
        var geboekt = (await inkoop.Geboekt(wie, id, document))!;
        Assert.Equal(verdeling, geboekt.Verdeling);
        Assert.Equal(12, geboekt.Verdeelboekstukken!.Count);
        Assert.Equal("4310", Assert.Single(geboekt.Regels).Rekeningnummer);
        Assert.Equal("4310", Assert.Single(await inkoop.Historie(wie, id, "BELNET")).Rekening);

        // Terugdraaien neemt de verdeling mee: alles weer op nul, de keten klopt.
        Assert.True((await inkoop.Terugdraaien(wie, id, document)).IsGelukt);
        var terug = await grootboek.Proefbalans(wie, id, 2026);
        Assert.Equal((0m, 0m, 0m), (Saldo(terug, "4310"), Saldo(terug, "1410"), Saldo(terug, "1600")));
        Assert.Equal(0m, Saldo(await grootboek.Proefbalans(wie, id, 2027), "4310"));
        Assert.Equal(24, (await grootboek.Posten(wie, id, "MEM")).Count);
        Assert.Empty(await grootboek.ControleerKeten(wie, id));
    }

    [Fact]
    public async Task Inkoopboek_toont_de_geboekte_facturen_van_de_periode_met_bedragen_en_openstaand()
    {
        var wie = await app.Beheerder();
        var id = await app.Administratie();
        var inkoop = app.Dienst<InkoopDienst>();
        var april = (await inkoop.Lees(wie, id, new MemoryStream(Belnet("IB-1")), "ib1.xml", null)).DocumentId!.Value;
        var credit = (await inkoop.Lees(wie, id, new MemoryStream(Belnet("IB-2", "2026-04-20")), "ib2.xml", null)).DocumentId!.Value;
        var maart = (await inkoop.Lees(wie, id, new MemoryStream(Belnet("IB-3", "2026-03-01")), "ib3.xml", null)).DocumentId!.Value;
        Assert.True((await inkoop.Boek(wie, id, april, Invoer(null, new NieuweRelatie("Belnet B.V.", null, null, null), "IB-1"))).IsGelukt);
        var c = await inkoop.Boek(wie, id, credit, Invoer("BELNET", null, "IB-2") with { Datum = new(2026, 4, 20), Vervaldatum = new(2026, 5, 20), Creditnota = true });
        Assert.True(c.IsGelukt, string.Join("; ", c.Fouten));
        var m = await inkoop.Boek(wie, id, maart, Invoer("BELNET", null, "IB-3") with { Datum = new(2026, 3, 1) });
        Assert.True(m.IsGelukt, string.Join("; ", m.Fouten));

        var boek = await inkoop.Inkoopboek(wie, id, new(2026, 4, 1), new(2026, 4, 30));

        Assert.Equal(["IB-1", "IB-2"], boek.Select(r => r.Factuurnummer));
        var factuur = boek[0];
        Assert.Equal(("Belnet B.V.", "INK", 20.65m, 4.34m, 24.99m, 24.99m, april), (factuur.Leverancier, factuur.Dagboek, factuur.Exclusief, factuur.Btw, factuur.Totaal, factuur.Openstaand, factuur.Document!.Value));
        Assert.Equal((-20.65m, -4.34m, -24.99m), (boek[1].Exclusief, boek[1].Btw, boek[1].Totaal));
        Assert.Single(await inkoop.Inkoopboek(wie, id, new(2026, 3, 1), new(2026, 3, 31)));

        // Zoeken: tekst (alle woorden), leverancier, bedrag van–tot (creditnota zonder minteken), alleen open; alle jaren.
        var alles = await inkoop.Inkoopboek(wie, id, DateOnly.MinValue, DateOnly.MaxValue);
        Assert.Equal(3, alles.Count);
        Assert.Equal(["IB-2"], alles.Where(new Inkoopboekfilter("belnet ib-2").Past).Select(r => r.Factuurnummer));
        Assert.Equal(3, alles.Count(new Inkoopboekfilter(Relatie: "BELNET").Past));
        Assert.DoesNotContain(alles, new Inkoopboekfilter(Relatie: "ANDERE").Past);
        Assert.Equal(3, alles.Count(new Inkoopboekfilter(BedragVan: 0m, BedragTot: 50m).Past));
        Assert.DoesNotContain(alles, new Inkoopboekfilter(BedragVan: 25m).Past);
        Assert.Equal(3, alles.Count(new Inkoopboekfilter(AlleenOpen: true).Past));
        Assert.Equal(["IB-1"], alles.Where(new Inkoopboekfilter(alles.Single(r => r.Factuurnummer == "IB-1").Boekstuk).Past).Select(r => r.Factuurnummer));
        Assert.Equal(2026, await inkoop.LaatsteFactuurjaar(wie, id));
        var buiten = await app.Gebruiker("BuitenInkoopboek");
        await Assert.ThrowsAsync<GeenToegangException>(() => inkoop.Inkoopboek(buiten, id, new(2026, 1, 1), new(2026, 12, 31)));
    }

    [Fact]
    public async Task Aanpassen_geeft_wat_er_geboekt_was_en_maakt_een_nieuwe_versie_van_dezelfde_boeking()
    {
        var wie = await app.Beheerder();
        var id = await app.Administratie();
        var inkoop = app.Dienst<InkoopDienst>();
        var gelezen = await inkoop.Lees(wie, id, new MemoryStream(Belnet("H-9")), "h9.xml", null);
        var document = gelezen.DocumentId!.Value;
        var invoer = Invoer(null, new NieuweRelatie("Belnet B.V.", null, null, null), "H-9") with
        {
            Omschrijving = "Abonnement april",
            Betalingskenmerk = "1234567890123456",
            Regels = [new Factuurregel("Abonnement", "4310", "I21", 20.65m, 4.34m), new Factuurregel("", "4300", "I9", 10m, null)],
        };
        Assert.True((await inkoop.Boek(wie, id, document, invoer)).IsGelukt);

        var geboekt = (await inkoop.Geboekt(wie, id, document))!;
        Assert.Equal(("BELNET", "H-9", new DateOnly(2026, 4, 1), new DateOnly(2026, 4, 15), "Abonnement april", "1234567890123456", false, 35.89m),
            (geboekt.Relatie, geboekt.Factuurnummer, geboekt.Datum, geboekt.Vervaldatum, geboekt.Omschrijving, geboekt.Betalingskenmerk, geboekt.Creditnota, geboekt.Totaal));
        Assert.Equal([new Factuurregel("Abonnement", "4310", "I21", 20.65m, 4.34m), new Factuurregel("", "4300", "I9", 10m, 0.90m)], geboekt.Regels);

        // Aanpassen met de waarden van toen: dezelfde boeking (zelfde boekstuk) krijgt een nieuwe versie.
        var grootboek = app.Dienst<GrootboekDienst>();
        var postVoor = (await app.Dienst<BankDienst>().OpenPosten(wie, id)).Single();
        var aangepast = new Factuurinvoer(geboekt.Relatie, null, geboekt.Factuurnummer, geboekt.Datum.AddDays(1), geboekt.Vervaldatum, geboekt.Omschrijving,
            [geboekt.Regels[0] with { Rekeningnummer = "4330" }, geboekt.Regels[1] with { Bedrag = 20m, Btw = null }], geboekt.Betalingskenmerk);
        var uitkomst = await inkoop.Boek(wie, id, document, aangepast);

        Assert.True(uitkomst.IsGelukt, string.Join("; ", uitkomst.Fouten));
        var proef = await grootboek.Proefbalans(wie, id, 2026);
        Assert.Equal((20.65m, 0m, 20m, -46.79m), (Saldo(proef, "4330"), Saldo(proef, "4310"), Saldo(proef, "4300"), Saldo(proef, "1600")));
        var inkoopboek = await grootboek.Posten(wie, id, "INK");
        Assert.Equal(geboekt.Boekstuk, Assert.Single(inkoopboek).Post.Boekstuk);
        var detail = (await grootboek.Boeking(wie, id, "INK", geboekt.Boekstuk))!;
        Assert.Equal((2, document), (detail.Versie, detail.Document));
        var nu = (await inkoop.Geboekt(wie, id, document))!;
        Assert.Equal((geboekt.Boekstuk, 46.79m, new DateOnly(2026, 4, 2)), (nu.Boekstuk, nu.Totaal, nu.Datum));
        var postNa = (await app.Dienst<BankDienst>().OpenPosten(wie, id)).Single();
        Assert.Equal(postVoor.Id, postNa.Id);
        Assert.Empty(await grootboek.ControleerKeten(wie, id));
        Assert.Contains(await app.Dienst<AuditDienst>().Recent(), r => r.Actie == AuditActies.BoekingAangepast && r.Onderwerp == $"INK {geboekt.Boekstuk}");
        await using (var db = await app.Dienst<Toegang>().Open(wie, id, Recht.Lezen))
        {
            // De factuur telt één keer in het leergeheugen, met de keuze van nu.
            Assert.Equal(("4330", 46.79m), (await db.Leerkeuzes.SingleAsync() is var k ? (k.Rekeningnummer, k.Bedrag) : default));
        }

        // Is de factuur (deels) betaald, dan niet meer.
        await using (var db = await app.Dienst<Toegang>().Open(wie, id, Recht.Boekhouden))
        {
            (await db.OpenstaandePosten.SingleAsync()).Openstaand = -10m;
            await db.SaveChangesAsync();
        }

        Assert.Contains("al (deels) betaald", Assert.Single((await inkoop.Boek(wie, id, document, aangepast with { Omschrijving = "Anders" })).Fouten), StringComparison.Ordinal);
    }

    [Fact]
    public async Task Aanpassen_houdt_een_aangepaste_btw_bij_meer_regels_met_dezelfde_code()
    {
        var wie = await app.Beheerder();
        var id = await app.Administratie();
        var inkoop = app.Dienst<InkoopDienst>();
        var document = (await inkoop.Lees(wie, id, new MemoryStream(Belnet("HB-1")), "hb1.xml", null)).DocumentId!.Value;
        // Berekend 21,00 + 10,50; op de factuur samen een cent meer.
        var invoer = Invoer(null, new NieuweRelatie("Belnet B.V.", null, null, null), "HB-1") with
        {
            Regels = [new Factuurregel("Abonnement", "4310", "I21", 100m, 21.01m), new Factuurregel("Extra", "4310", "I21", 50m, 10.50m)],
        };
        Assert.True((await inkoop.Boek(wie, id, document, invoer)).IsGelukt);

        var geboekt = (await inkoop.Geboekt(wie, id, document))!;

        Assert.Equal((null, 10.51m), (geboekt.Regels[0].Btw, geboekt.Regels[1].Btw));
        Assert.Equal(181.51m, geboekt.Totaal);
    }

    [Fact]
    public async Task Aanpassen_met_een_maandboeking_in_een_afgesloten_periode_meldt_dat_netjes()
    {
        var wie = await app.Beheerder();
        var id = await app.Administratie();
        var inkoop = app.Dienst<InkoopDienst>();
        var document = (await inkoop.Lees(wie, id, new MemoryStream(Belnet("PA-1")), "pa1.xml", null)).DocumentId!.Value;
        var invoer = Invoer(null, new NieuweRelatie("Belnet B.V.", null, null, null), "PA-1") with { Verdeling = new(new(2026, 2, 1), new(2026, 6, 30), "1410") };
        Assert.True((await inkoop.Boek(wie, id, document, invoer)).IsGelukt);
        Assert.True((await app.Dienst<PeriodeDienst>().SluitAf(wie, id, new(2026, 3, 31))).IsGelukt);

        var aanpassen = await inkoop.Boek(wie, id, document, invoer with { Relatie = "BELNET", Nieuw = null, Verdeling = new(new(2026, 4, 1), new(2026, 6, 30), "1410") });
        var terug = await inkoop.Terugdraaien(wie, id, document);

        Assert.Contains("afgesloten", string.Join(' ', aanpassen.Fouten), StringComparison.OrdinalIgnoreCase);
        Assert.Contains("afgesloten", string.Join(' ', terug.Fouten), StringComparison.OrdinalIgnoreCase);
        Assert.Empty(await app.Dienst<GrootboekDienst>().ControleerKeten(wie, id));
    }

    [Fact]
    public async Task Aanpassen_van_een_verdeelde_factuur_past_de_maandboekingen_aan()
    {
        var wie = await app.Beheerder();
        var id = await app.Administratie();
        var inkoop = app.Dienst<InkoopDienst>();
        var grootboek = app.Dienst<GrootboekDienst>();
        var document = (await inkoop.Lees(wie, id, new MemoryStream(Belnet("PV-1")), "pv1.xml", null)).DocumentId!.Value;
        var invoer = Invoer(null, new NieuweRelatie("Belnet B.V.", null, null, null), "PV-1") with { Verdeling = new(new(2026, 4, 1), new(2026, 6, 30), "1410") };
        Assert.True((await inkoop.Boek(wie, id, document, invoer)).IsGelukt);
        var stukken = (await inkoop.Geboekt(wie, id, document))!.Verdeelboekstukken!;

        // Twee maanden in plaats van drie, op een andere kostenrekening.
        var korter = invoer with { Relatie = "BELNET", Nieuw = null, Regels = [invoer.Regels[0] with { Rekeningnummer = "4330" }], Verdeling = new(new(2026, 4, 1), new(2026, 5, 31), "1410") };
        var uitkomst = await inkoop.Boek(wie, id, document, korter);

        Assert.True(uitkomst.IsGelukt, string.Join("; ", uitkomst.Fouten));
        var proef = await grootboek.Proefbalans(wie, id, 2026);
        Assert.Equal((20.65m, 0m, 0m), (Saldo(proef, "4330"), Saldo(proef, "4310"), Saldo(proef, "1410")));
        var nu = (await inkoop.Geboekt(wie, id, document))!;
        Assert.Equal(stukken.Take(2), nu.Verdeelboekstukken!);
        Assert.Equal(2, (await grootboek.Posten(wie, id, "MEM")).Count);
        var vervallen = stukken[2].Split(' ');
        Assert.Equal(("Deze boeking is vervallen.", 0), ((await grootboek.Boeking(wie, id, vervallen[0], vervallen[1]))!.Vast, (await grootboek.Boeking(wie, id, vervallen[0], vervallen[1]))!.Boeking.Post.Regels.Count));

        // Niet meer verdelen: alle maandboekingen vervallen, de kosten staan op de factuur.
        Assert.True((await inkoop.Boek(wie, id, document, korter with { Verdeling = null })).IsGelukt);
        Assert.Empty(await grootboek.Posten(wie, id, "MEM"));
        Assert.Equal(20.65m, Saldo(await grootboek.Proefbalans(wie, id, 2026), "4330"));
        Assert.Null((await inkoop.Geboekt(wie, id, document))!.Verdeling);
        Assert.Empty(await grootboek.ControleerKeten(wie, id));
    }

    [Fact]
    public async Task Inzoomen_van_kolommenbalans_via_boeking_naar_de_factuur()
    {
        var wie = await app.Beheerder();
        var id = await app.Administratie();
        var inkoop = app.Dienst<InkoopDienst>();
        var gelezen = await inkoop.Lees(wie, id, new MemoryStream(Belnet("Z-1")), "z1.xml", null);
        Assert.True((await inkoop.Boek(wie, id, gelezen.DocumentId!.Value, Invoer(null, new NieuweRelatie("Belnet B.V.", null, null, null), "Z-1"))).IsGelukt);
        var grootboek = app.Dienst<GrootboekDienst>();

        var april = await grootboek.Kolommenbalans(wie, id, new(2026, 4, 1), new(2026, 4, 30));
        var maart = await grootboek.Kolommenbalans(wie, id, new(2026, 3, 1), new(2026, 3, 31));
        var detail = await grootboek.Boeking(wie, id, "INK", "2026-0001");

        Assert.Equal(20.65m, april.Regels.Single(r => r.Rekening.Nummer == "4310").Saldo);
        Assert.Equal(-20.65m, april.Resultaat);
        Assert.Equal(0m, maart.Regels.Sum(r => r.Debet + r.Credit));
        Assert.Equal(gelezen.DocumentId, detail!.Document);
        Assert.Equal("z1.xml", detail.Documentnaam);
        Assert.Equal(-24.99m, detail.Boeking.Post.Regels.Single(r => r.Rekeningnummer == "1600").Bedrag);
        Assert.Null(await grootboek.Boeking(wie, id, "INK", "2026-0099"));
        var buiten = await app.Gebruiker("Buiten");
        await Assert.ThrowsAsync<GeenToegangException>(() => grootboek.Boeking(buiten, id, "INK", "2026-0001"));
    }

    [Fact]
    public async Task Terugdraaien_kan_niet_als_de_factuur_al_betaald_is()
    {
        var wie = await app.Beheerder();
        var id = await app.Administratie();
        var inkoop = app.Dienst<InkoopDienst>();
        var gelezen = await inkoop.Lees(wie, id, new MemoryStream(Belnet("BN-2026-0311")), "b.xml", null);
        Assert.True((await inkoop.Boek(wie, id, gelezen.DocumentId!.Value, Invoer(null, new NieuweRelatie("Belnet B.V.", "NL63TRIO0212345678", null, null), "BN-2026-0311"))).IsGelukt);
        await using (var db = await app.Dienst<Toegang>().Open(wie, id, Recht.Boekhouden))
        {
            (await db.OpenstaandePosten.SingleAsync()).Openstaand = -10m;
            await db.SaveChangesAsync();
        }

        var uitkomst = await inkoop.Terugdraaien(wie, id, gelezen.DocumentId.Value);

        Assert.Contains("al (deels) betaald", Assert.Single(uitkomst.Fouten), StringComparison.Ordinal);
        var inzien = await app.Gebruiker("Inzien");
        await app.Dienst<AdministratieDienst>().ZetLid(id, inzien.Id!.Value, Lidmaatschapsrol.Inzien, wie);
        await Assert.ThrowsAsync<GeenToegangException>(() => inkoop.Terugdraaien(inzien, id, gelezen.DocumentId.Value));
        await Assert.ThrowsAsync<GeenToegangException>(() => inkoop.Archiveer(inzien, id, gelezen.DocumentId.Value, Documentsoort.Prive, null));
        await Assert.ThrowsAsync<GeenToegangException>(() => inkoop.Terugzetten(inzien, id, gelezen.DocumentId.Value));
        Assert.Contains("al (deels) betaald", Assert.Single((await inkoop.Verwijder(wie, id, gelezen.DocumentId.Value)).Fouten), StringComparison.Ordinal);
        Assert.NotNull(await inkoop.Geboekt(wie, id, gelezen.DocumentId.Value));
    }

    private static decimal Saldo(Boekhouding.Grootboek.Proefbalans proef, string rekening) =>
        proef.Regels.Single(r => r.Rekening.Nummer == rekening).Saldo;

    [Fact]
    public async Task De_eigen_naam_van_de_administratie_is_nooit_de_leverancier()
    {
        var wie = await app.Beheerder();
        var id = await app.Administratie("Test BV");
        var builder = new UglyToad.PdfPig.Writer.PdfDocumentBuilder();
        var pagina = builder.AddPage(UglyToad.PdfPig.Content.PageSize.A4);
        var font = builder.AddStandard14Font(UglyToad.PdfPig.Fonts.Standard14Fonts.Standard14Font.Helvetica);
        var y = 800.0;
        foreach (var regel in new[] { "Test BV", "Industrieweg 5", "1234 AB Amersfoort", "FACTUUR", "Factuurnummer: 2026-118", "Datum: 02-05-2026", "Totaal incl. btw EUR 242,00", "Webbureau Pixel V.O.F. | Kanaalstraat 3 | 2011 AA Haarlem" })
        {
            pagina.AddText(regel, 10, new UglyToad.PdfPig.Core.PdfPoint(40, y), font);
            y -= 30;
        }

        var gelezen = await app.Dienst<InkoopDienst>().Lees(wie, id, new MemoryStream(builder.Build()), "pixel.pdf", "application/pdf");

        var herkend = (await app.Dienst<InkoopDienst>().Verwerking(wie, id, gelezen.DocumentId!.Value))!.Herkend!;
        Assert.Equal(("Webbureau Pixel V.O.F.", true), (herkend.Naam, herkend.OpEigenNaam));
    }

    /// <summary>Een verzonnen PDF-factuur met het factuurnummer achter "Ref." (dat herkent het pakket niet).</summary>
    private static byte[] Drukkerij(string nummer, string datum)
    {
        var builder = new UglyToad.PdfPig.Writer.PdfDocumentBuilder();
        var pagina = builder.AddPage(UglyToad.PdfPig.Content.PageSize.A4);
        var font = builder.AddStandard14Font(UglyToad.PdfPig.Fonts.Standard14Fonts.Standard14Font.Helvetica);
        var y = 800.0;
        foreach (var regel in new[] { "Drukkerij Voorbeeld", "IBAN NL20INGB0001234567", $"Datum {datum}", $"Ref. {nummer}", "Drukwerk folders", "Subtotaal EUR 100,00", "BTW 21% EUR 21,00", "Totaal EUR 121,00" })
        {
            pagina.AddText(regel, 10, new UglyToad.PdfPig.Core.PdfPoint(40, y), font);
            y -= 34;
        }

        return builder.Build();
    }

    [Fact]
    public async Task Regel_boekt_de_eerste_factuur_van_een_bekende_leverancier_meteen()
    {
        var wie = await app.Beheerder();
        var id = await app.Administratie();
        await using (var db = await app.Dienst<Toegang>().Open(wie, id, Recht.Boekhouden))
        {
            db.Relaties.Add(new Handelsrelatie { Id = Guid.NewGuid(), AdministratieId = id, Code = "BELNET", Naam = "Belnet B.V.", Ibans = ["NL63TRIO0212345678"], BtwNummer = "NL123456782B01" });
            db.Regels.Add(new Automatiseringsregel { Id = Guid.NewGuid(), AdministratieId = id, Naam = "Belnet is telefoon", Rekeningnummer = "4310", BtwCode = "I21", Automatisch = true, Soort = Verwerkingssoort.Inkoopfactuur, NaamBevat = "Belnet", BedragVan = 10, BedragTot = 30 });
            await db.SaveChangesAsync();
        }

        var gelezen = await app.Dienst<InkoopDienst>().Lees(wie, id, new MemoryStream(Belnet()), "belnet.xml", null);

        Assert.True(gelezen.IsGeboekt, gelezen.Melding);
        Assert.Contains("Regel: Belnet is telefoon", gelezen.Melding, StringComparison.Ordinal);
    }

    [Fact]
    public async Task Zelfde_bestand_of_zelfde_factuurnummer_wordt_niet_dubbel_geboekt()
    {
        var wie = await app.Beheerder();
        var id = await app.Administratie();
        var inkoop = app.Dienst<InkoopDienst>();
        var eerste = await inkoop.Lees(wie, id, new MemoryStream(Belnet()), "a.xml", null);
        await inkoop.Boek(wie, id, eerste.DocumentId!.Value, Invoer(null, new("Belnet B.V.", "NL63TRIO0212345678", "NL123456782B01", null), "BN-2026-0411"));

        var zelfdeBestand = await inkoop.Lees(wie, id, new MemoryStream(Belnet()), "a-kopie.xml", null);
        var andereKopie = await inkoop.Lees(wie, id, new MemoryStream(Belnet("BN2026-0411")), "b.xml", null);
        var nogmaals = await inkoop.Boek(wie, id, andereKopie.DocumentId!.Value, Invoer("BELNET", null, "BN2026-0411"));

        Assert.StartsWith("Dubbele factuur:", zelfdeBestand.Melding, StringComparison.Ordinal);
        Assert.True(zelfdeBestand.Dubbel);
        Assert.Contains("Lijkt al geboekt", andereKopie.Melding, StringComparison.Ordinal);
        Assert.Contains("Factuur BN2026-0411 van deze leverancier is al geboekt.", nogmaals.Fouten);
    }

    [Fact]
    public async Task Niet_herkenbaar_bestand_blijft_te_verwerken_met_een_melding()
    {
        var wie = await app.Beheerder();
        var id = await app.Administratie();

        var foto = await app.Dienst<InkoopDienst>().Lees(wie, id, new MemoryStream([0x89, 0x50, 0x4E, 0x47]), "bon.png", "image/png");
        var nep = await app.Dienst<InkoopDienst>().Lees(wie, id, new MemoryStream("geen pdf"u8.ToArray()), "nep.pdf", "application/pdf");

        Assert.Equal(Documentstatus.TeVerwerken, foto.Status);
        Assert.Contains("tekstherkenning", foto.Melding, StringComparison.Ordinal);
        Assert.Contains("Het bestand is geen PDF.", nep.Melding, StringComparison.Ordinal);
        Assert.Equal(2, (await app.Dienst<InkoopDienst>().Lijst(wie, id, Documentstatus.TeVerwerken)).Count);
    }

    [Fact]
    public async Task Alleen_leden_met_het_recht_lezen_in_en_boeken()
    {
        var beheerder = await app.Beheerder();
        var id = await app.Administratie();
        var buiten = await app.Gebruiker("Bas Buiten");
        var inzien = await app.Gebruiker("Ina Inzien");
        await app.Dienst<AdministratieDienst>().ZetLid(id, inzien.Id!.Value, Lidmaatschapsrol.Inzien, beheerder);
        var inkoop = app.Dienst<InkoopDienst>();
        var gelezen = await inkoop.Lees(beheerder, id, new MemoryStream(Belnet()), "belnet.xml", null);

        await Assert.ThrowsAsync<GeenToegangException>(() => inkoop.Lees(buiten, id, new MemoryStream(Belnet("X")), "x.xml", null));
        await Assert.ThrowsAsync<GeenToegangException>(() => inkoop.Lees(inzien, id, new MemoryStream(Belnet("Y")), "y.xml", null));
        await Assert.ThrowsAsync<GeenToegangException>(() => inkoop.Verwerking(buiten, id, gelezen.DocumentId!.Value));
        await Assert.ThrowsAsync<GeenToegangException>(() => inkoop.Inhoud(buiten, id, gelezen.DocumentId!.Value));
        await Assert.ThrowsAsync<GeenToegangException>(() => inkoop.Boek(inzien, id, gelezen.DocumentId!.Value, Invoer(null, new("X", null, null, null), "1")));
        Assert.NotNull(await inkoop.Inhoud(inzien, id, gelezen.DocumentId!.Value));
        Assert.Null(await inkoop.Verwerking(beheerder, await app.Administratie("Andere B.V."), gelezen.DocumentId.Value));
    }

    [Fact]
    public void Code_voor_een_nieuwe_relatie_is_uniek()
    {
        Assert.Equal("BELNET", InkoopDienst.NieuweCode("Belnet B.V.", []));
        Assert.Equal("BELNET2", InkoopDienst.NieuweCode("Belnet Zakelijk", [new("BELNET", "Belnet B.V.", [])]));
        Assert.Equal("REL", InkoopDienst.NieuweCode("B.V.", []));
    }

    [Fact]
    public async Task Een_factuur_met_twee_tarieven_leert_door_ook_als_de_regels_anders_staan()
    {
        var wie = await app.Beheerder();
        var id = await app.Administratie("Twee Tarieven B.V.");
        await app.ZetDrempel(wie, id, 2);
        var inkoop = app.Dienst<InkoopDienst>();
        var koffie = new Boekhouding.Verkoop.Partij("Koffie en Co B.V.", new Boekhouding.Verkoop.Adres("Laan 1", "3811 AA", "Amersfoort"), "NL800000006B01", Ibans: ["NL91ABNA0417164300"]);
        var klant = new Boekhouding.Verkoop.Partij("Bakkerij Voorbeeld", new Boekhouding.Verkoop.Adres("Dorpsstraat 1", "1234 AB", "Ergens"));
        byte[] Factuur(string nummer, DateOnly datum, decimal bonen) => Encoding.UTF8.GetBytes(Boekhouding.Verkoop.UblFactuurSchrijver.Schrijf(
            new Boekhouding.Verkoop.Verkoopfactuur("X", klant, nummer, datum, datum.AddDays(14), "Koffie",
                [new("Koffiebonen", 1, bonen, "4900", "V9"), new("Huur koffiemachine", 1, 39.50m, "4900", "V21")]), koffie, Boekhouding.Btw.BtwCodes.Standaard));
        async Task<Inleesuitkomst> Lees(string nummer, DateOnly datum, decimal bonen) =>
            await inkoop.Lees(wie, id, new MemoryStream(Factuur(nummer, datum, bonen)), nummer + ".xml", null);

        // Twee keer met de hand, de regels in een andere volgorde (eerst 21%, dan eerst 9%).
        var eerste = await Lees("KC1", new(2026, 1, 8), 100m);
        Assert.True((await inkoop.Boek(wie, id, eerste.DocumentId!.Value, new Factuurinvoer(null, new NieuweRelatie("Koffie en Co B.V.", "NL91ABNA0417164300", null, null), "KC1",
            new(2026, 1, 8), new(2026, 1, 22), "Koffie", [new Factuurregel("Machine", "4900", "I21", 39.50m, 8.30m), new Factuurregel("Bonen", "4900", "I9", 100m, 9m)]))).IsGelukt);
        var tweede = await Lees("KC2", new(2026, 1, 15), 110m);
        Assert.False(tweede.IsGeboekt);
        var code = (await app.Dienst<InrichtingDienst>().Relaties(wie, id)).Single(r => r.Naam == "Koffie en Co B.V.").Code;
        Assert.True((await inkoop.Boek(wie, id, tweede.DocumentId!.Value, new Factuurinvoer(code, null, "KC2", new(2026, 1, 15), new(2026, 1, 29), "Koffie",
            [new Factuurregel("Bonen", "4900", "I9", 110m, 9.90m), new Factuurregel("Machine", "4900", "I21", 39.50m, 8.30m)]))).IsGelukt);

        // De derde gaat vanzelf: twee keer dezelfde keuze (4900, btw per tarief).
        var derde = await Lees("KC3", new(2026, 1, 22), 105m);

        Assert.True(derde.IsGeboekt, derde.Melding);
        var geboekt = (await inkoop.Geboekt(wie, id, derde.DocumentId!.Value))!;
        Assert.Equal([("I9", 105m), ("I21", 39.50m)], geboekt.Regels.Select(r => (r.BtwCode, r.Bedrag)).OrderBy(r => r.BtwCode, StringComparer.Ordinal).Reverse());
    }
}

public sealed class VirusscanFixture : AdministratieFixture
{
    public NepScanner Scanner { get; } = new();

    protected override void Diensten(IServiceCollection diensten) => diensten.AddSingleton<IVirusscanner>(Scanner);

    public sealed class NepScanner : IVirusscanner
    {
        public bool Bereikbaar { get; set; } = true;

        public Task<Scanresultaat> ScanAsync(Stream inhoud, CancellationToken annulering = default)
        {
            using var lezer = new StreamReader(inhoud);
            var tekst = lezer.ReadToEnd();
            return Task.FromResult(!Bereikbaar ? new Scanresultaat(Scanuitslag.NietGescand, "De virusscanner is niet bereikbaar.")
                : tekst.Contains("EICAR-TEST", StringComparison.Ordinal) ? new Scanresultaat(Scanuitslag.Besmet, "Eicar-Test-Signature")
                : new Scanresultaat(Scanuitslag.Schoon));
        }
    }
}

public sealed class InkoopVirusscanTests(VirusscanFixture app) : IClassFixture<VirusscanFixture>
{
    [Fact]
    public async Task Besmet_bestand_in_quarantaine_zonder_inhoud_en_onbereikbare_scanner_leest_niets_in()
    {
        var wie = await app.Beheerder();
        var id = await app.Administratie();
        var inkoop = app.Dienst<InkoopDienst>();

        var besmet = await inkoop.Lees(wie, id, new MemoryStream("%PDF-1.7 EICAR-TEST"u8.ToArray()), "virus.pdf", "application/pdf");
        app.Scanner.Bereikbaar = false;
        var ongescand = await inkoop.Lees(wie, id, new MemoryStream(InkoopTests.Belnet()), "belnet.xml", null);
        app.Scanner.Bereikbaar = true;
        var schoon = await inkoop.Lees(wie, id, new MemoryStream(InkoopTests.Belnet()), "belnet.xml", null);

        Assert.Equal(Documentstatus.Quarantaine, besmet.Status);
        Assert.Null(await inkoop.Inhoud(wie, id, besmet.DocumentId!.Value));
        Assert.Null(ongescand.DocumentId);
        Assert.Contains("niet ingelezen", ongescand.Melding, StringComparison.Ordinal);
        Assert.Equal(Documentstatus.TeVerwerken, schoon.Status);
        Assert.Contains(await app.Dienst<AuditDienst>().Recent(), r => r.Actie == AuditActies.DocumentQuarantaine);
    }
}

/// <summary>Een ingelezen document bekijken via HTTP: alleen leden, met headers die de inhoud onschadelijk maken.</summary>
public sealed class DocumentEndpointTests(AdministratieFixture app) : IClassFixture<AdministratieFixture>
{
    [Fact]
    public async Task Lid_krijgt_het_document_in_een_sandbox_buitenstaander_niet()
    {
        var beheerder = await app.Beheerder();
        var id = await app.Administratie();
        var gelezen = await app.Dienst<InkoopDienst>().Lees(beheerder, id, new MemoryStream(InkoopTests.Belnet()), "belnet.xml", "application/xml");
        var pad = new Uri($"/a/{id}/documenten/{gelezen.DocumentId}", UriKind.Relative);
        var opties = new Microsoft.AspNetCore.Mvc.Testing.WebApplicationFactoryClientOptions { AllowAutoRedirect = false, HandleCookies = true };

        using var lid = app.CreateClient(opties);
        await Aanmelden.LogInMetCode(lid, "beheer@kantoor.test", AdministratieFixture.Wachtwoord, await app.Tweestap(beheerder), "/");
        var antwoord = await lid.GetAsync(pad);

        Assert.Equal(System.Net.HttpStatusCode.OK, antwoord.StatusCode);
        Assert.StartsWith("sandbox", antwoord.Headers.GetValues("Content-Security-Policy").Single(), StringComparison.Ordinal);
        Assert.Equal("application/octet-stream", antwoord.Content.Headers.ContentType?.MediaType);
        Assert.Equal("attachment", antwoord.Content.Headers.ContentDisposition?.DispositionType);
        Assert.Equal(InkoopTests.Belnet(), await antwoord.Content.ReadAsByteArrayAsync());

        var buiten = await app.Gebruiker("Bea Buiten");
        using var vreemd = app.CreateClient(opties);
        await Aanmelden.LogIn(vreemd, await app.Email(buiten), AdministratieFixture.Wachtwoord, "/");
        var geweigerd = await vreemd.GetAsync(pad);

        Assert.Equal(System.Net.HttpStatusCode.NotFound, geweigerd.StatusCode);
    }

    [Fact]
    public async Task Viewer_in_een_apart_venster_en_tekst_uit_een_gebied_alleen_voor_leden()
    {
        var beheerder = await app.Beheerder();
        var id = await app.Administratie();
        var inkoop = app.Dienst<InkoopDienst>();
        var gelezen = await inkoop.Lees(beheerder, id, new MemoryStream(Pdf()), "abonnement.pdf", "application/pdf");
        var document = gelezen.DocumentId!.Value;

        Assert.Equal(["Zakelijk abonnement oktober"], await inkoop.TekstInGebied(beheerder, id, document, 1, 35, 690, 300, 705));
        Assert.Empty(await inkoop.TekstInGebied(beheerder, id, document, 7, 0, 0, 10, 10));
        var buiten = await app.Gebruiker("Bram Buiten");
        await Assert.ThrowsAsync<GeenToegangException>(() => inkoop.TekstInGebied(buiten, id, document, 1, 35, 690, 300, 705));

        var opties = new Microsoft.AspNetCore.Mvc.Testing.WebApplicationFactoryClientOptions { AllowAutoRedirect = false, HandleCookies = true };
        var pad = new Uri($"/a/{id}/inkoop/{document}/document", UriKind.Relative);
        using var lid = app.CreateClient(opties);
        await Aanmelden.LogInMetCode(lid, "beheer@kantoor.test", AdministratieFixture.Wachtwoord, await app.Tweestap(beheerder), "/");
        var venster = await lid.GetStringAsync(pad);
        Assert.Contains($"data-url=\"/a/{id}/documenten/{document}\"", venster, StringComparison.Ordinal);
        Assert.Contains("factuurviewer-extern", venster, StringComparison.Ordinal);
        Assert.DoesNotContain("kopbalk", venster, StringComparison.Ordinal);

        using var vreemd = app.CreateClient(opties);
        await Aanmelden.LogIn(vreemd, await app.Email(buiten), AdministratieFixture.Wachtwoord, "/");
        var geweigerd = await vreemd.GetStringAsync(pad);
        Assert.Contains("geen toegang", geweigerd, StringComparison.Ordinal);
        Assert.DoesNotContain("data-url", geweigerd, StringComparison.Ordinal);

        // pdf.js en zijn lettertypen zijn gewone statische bestanden, ook in de juiste soort.
        using var anoniem = app.CreateClient(opties);
        Assert.Equal("text/javascript", (await anoniem.GetAsync(new Uri("/lib/pdfjs/pdf.worker.min.mjs", UriKind.Relative))).Content.Headers.ContentType?.MediaType);
        Assert.Equal("application/x-font-type1", (await anoniem.GetAsync(new Uri("/lib/pdfjs/standard_fonts/FoxitSerif.pfb", UriKind.Relative))).Content.Headers.ContentType?.MediaType);
    }

    private static byte[] Pdf()
    {
        var builder = new UglyToad.PdfPig.Writer.PdfDocumentBuilder();
        var pagina = builder.AddPage(UglyToad.PdfPig.Content.PageSize.A4);
        var font = builder.AddStandard14Font(UglyToad.PdfPig.Fonts.Standard14Fonts.Standard14Font.Helvetica);
        pagina.AddText("Belnet B.V.", 10, new UglyToad.PdfPig.Core.PdfPoint(40, 800), font);
        pagina.AddText("Factuurnummer: BN-77", 10, new UglyToad.PdfPig.Core.PdfPoint(40, 750), font);
        pagina.AddText("Zakelijk abonnement oktober", 10, new UglyToad.PdfPig.Core.PdfPoint(40, 695), font);
        pagina.AddText("Totaal EUR 24,99", 10, new UglyToad.PdfPig.Core.PdfPoint(40, 650), font);
        return builder.Build();
    }
}
