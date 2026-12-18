using Boekerhouden.Administratie.Components.Gedeeld;
using Boekerhouden.Administratie.Diensten;

namespace Boekerhouden.Administratie.Tests;

/// <summary>
/// Overal slepen: Sifer herkent wat een bestand is (afschrift, loonjournaal, verkoop- of inkoopfactuur) en leest het in
/// de juiste werklijst in; alleen voor wie mag invoeren.
/// </summary>
public sealed class InleesDienstTests(AdministratieFixture app) : IClassFixture<AdministratieFixture>
{
    private static readonly Eigengegevens Eigen = new("Voorbeeld Handel B.V.", "87654321", "NL123456782B01", ["NL20INGB0001234567"]);

    private static byte[] Fictief(string naam) => File.ReadAllBytes(Path.Combine(AppContext.BaseDirectory, "Fictief", "administratie", naam));

    [Theory]
    [InlineData("ing-2026-03.mt940", Inleessoort.Bank)]
    [InlineData("abn-2026-03.sta", Inleessoort.Bank)]
    [InlineData("rabo-2026-03.swi", Inleessoort.Bank)]
    [InlineData("camt053-2026-04.xml", Inleessoort.Bank)]
    [InlineData("belnet-2026-0411.xml", Inleessoort.Inkoop)]
    [InlineData("verkoop-ander-pakket.xml", Inleessoort.Verkoop)]
    [InlineData("foto-bon-bouwmarkt.jpg", Inleessoort.Inkoop)]
    [InlineData("scan-kantoorvakhandel.png", Inleessoort.Inkoop)]
    public void Herkent_de_testbestanden(string bestand, Inleessoort soort) =>
        Assert.Equal(soort, InleesDienst.Herken(bestand, Fictief(bestand), Eigen, _ => []));

    [Fact]
    public void Een_pdf_op_zijn_tekst()
    {
        Assert.Equal(Inleessoort.Bank, InleesDienst.HerkenTekst("Rekeningafschrift 12 NL20 INGB 0001 2345 67 Vorig saldo 1.000,00 Nieuw saldo 1.250,00", Eigen));
        Assert.Equal(Inleessoort.Loonjournaal, InleesDienst.HerkenTekst("Loonjournaal periode 2026-3 Werkgever Voorbeeld Handel B.V. Bruto loon", Eigen));
        Assert.Equal(Inleessoort.Verkoop, InleesDienst.HerkenTekst("Factuur 2026-014 Graag betalen op NL20 INGB 0001 2345 67 t.n.v. Voorbeeld Handel", Eigen));
        Assert.Equal(Inleessoort.Verkoop, InleesDienst.HerkenTekst("Factuur 2026-015 KvK 87654321 Btw NL123456782B01", Eigen));
        Assert.Equal(Inleessoort.Inkoop, InleesDienst.HerkenTekst("Factuur BN-2026-0411 Belnet B.V. IBAN NL63 TRIO 0212 3456 78 aan Voorbeeld Handel B.V.", Eigen));

        // Een inkoopfactuur die via incasso wordt betaald, noemt het eigen IBAN als de rekening waarvan wordt afgeschreven:
        // dat is geen verkoopfactuur (de tankpasfactuur kwam anders bij Verkoop terecht en leek daarna dubbel).
        Assert.Equal(Inleessoort.Inkoop, InleesDienst.HerkenTekst("Factuur 7731 Tankstation De Brandstof Totaalbedrag 454,54 Het factuurbedrag zal worden afgeschreven van rekeningnummer NL20 INGB 0001 2345 67", Eigen));
        Assert.Equal(Inleessoort.Inkoop, InleesDienst.HerkenTekst("Factuur 7732 Wij incasseren het bedrag via automatische incasso van NL20INGB0001234567", Eigen));
        Assert.Equal(Inleessoort.Verkoop, InleesDienst.HerkenTekst("Factuur 2026-016 Graag betalen op NL20 INGB 0001 2345 67. Bij machtiging wordt niets afgeschreven.", Eigen));

        // Een PDF die niet geopend mag worden (geen schone virusscan) gaat naar inkoop: die zet hem in quarantaine.
        Assert.Equal(Inleessoort.Inkoop, InleesDienst.Herken("x.pdf", "%PDF-1.7 ..."u8.ToArray(), Eigen, null));
    }

    [Fact]
    public void Bestemming_en_adres_in_de_voortgang()
    {
        var a = Guid.NewGuid();
        var d = Guid.NewGuid();
        Assert.Equal("/memoriaal", Overalinlezen.Pad(Inleessoort.Loonjournaal));
        Assert.Equal("/verkoop", Overalinlezen.Pad(Inleessoort.Verkoop));
        Assert.Equal("bank", Overalinlezen.Plek(Inleessoort.Bank));
        Assert.Equal($"/a/{a}/inkoop/{d}", Overalinlezen.Adres(a, new("a.pdf", Inleessoort.Inkoop, true, "", Document: d)));
        Assert.Equal($"/a/{a}/verkoop/{d}", Overalinlezen.Adres(a, new("b.xml", Inleessoort.Verkoop, false, "", Dubbel: true, Document: d)));
        Assert.Equal($"/a/{a}/bank", Overalinlezen.Adres(a, new("c.mt940", Inleessoort.Bank, true, "")));
        Assert.Null(Overalinlezen.Adres(a, new("d.pdf", Inleessoort.Inkoop, false, "te groot")));

        IReadOnlyList<Overalingelezen> uitkomsten =
        [
            new("a.pdf", Inleessoort.Inkoop, true, "", Geboekt: true), new("b.pdf", Inleessoort.Inkoop, true, "", Nakijken: true),
            new("c.mt940", Inleessoort.Bank, true, ""), new("d.pdf", Inleessoort.Inkoop, false, "te groot"),
            new("e.pdf", Inleessoort.Inkoop, false, "al ingelezen", Dubbel: true),
        ];
        Assert.Equal(
            [Inleestoestand.Geboekt, Inleestoestand.Nakijken, Inleestoestand.TeVerwerken, Inleestoestand.Mislukt, Inleestoestand.Dubbel],
            uitkomsten.Select(Inleesvoortgang.Toestand));
        Assert.Equal("eh.mt940: 3 mutaties ingelezen, 2 automatisch verwerkt, 1 al eerder ingelezen.",
            InleesDienst.Afschriftmelding("eh.mt940", new Bankinlezing(1, 3, 1, 2, [])));
        Assert.Equal("x.sta: 1 mutatie ingelezen.", InleesDienst.Afschriftmelding("x.sta", new Bankinlezing(1, 1, 0, 0, [])));
    }

    [Fact]
    public async Task Leest_in_de_juiste_werklijst_in()
    {
        var wie = await app.Beheerder();
        var id = await app.Administratie("Overal Slepen B.V.");
        var inrichting = app.Dienst<InrichtingDienst>();
        var nu = await inrichting.Instellingen(wie, id);
        Assert.True((await inrichting.WijzigInstellingen(wie, id, nu with { Naam = "Voorbeeld Handel B.V.", BtwNummer = "NL123456782B01" })).IsGelukt);
        var inlezen = app.Dienst<InleesDienst>();

        var inkoop = await inlezen.Lees(wie, id, Fictief("belnet-2026-0411.xml"), "belnet-2026-0411.xml", "application/xml");
        Assert.Equal((Inleessoort.Inkoop, true), (inkoop.Soort, inkoop.Gelukt));
        var verkoop = await inlezen.Lees(wie, id, Fictief("verkoop-ander-pakket.xml"), "verkoop-ander-pakket.xml", "application/xml");
        Assert.Equal((Inleessoort.Verkoop, true), (verkoop.Soort, verkoop.Gelukt));
        var bank = await inlezen.Lees(wie, id, Fictief("ing-2026-03.mt940"), "ing-2026-03.mt940", null);
        Assert.Equal((Inleessoort.Bank, true), (bank.Soort, bank.Gelukt));

        Assert.NotNull(inkoop.Document);
        Assert.NotNull(verkoop.Document);
        Assert.Contains("mutaties ingelezen", bank.Melding, StringComparison.Ordinal);

        // Nog eens: al ingelezen, met het eerdere document om te openen (de voortgang toont "al ingelezen").
        var nogEens = await inlezen.Lees(wie, id, Fictief("belnet-2026-0411.xml"), "belnet-kopie.xml", "application/xml");
        Assert.Equal((false, true, inkoop.Document), (nogEens.Gelukt, nogEens.Dubbel, nogEens.Document));
        Assert.Equal(Inleestoestand.Dubbel, Inleesvoortgang.Toestand(nogEens));
        var verkoopNogEens = await inlezen.Lees(wie, id, Fictief("verkoop-ander-pakket.xml"), "verkoop-kopie.xml", "application/xml");
        Assert.Equal((true, verkoop.Document), (verkoopNogEens.Dubbel, verkoopNogEens.Document));
        var bankNogEens = await inlezen.Lees(wie, id, Fictief("ing-2026-03.mt940"), "ing-kopie.mt940", null);
        Assert.Equal((false, true), (bankNogEens.Gelukt, bankNogEens.Dubbel));

        var aantallen = await app.Dienst<KantooroverzichtDienst>().Aantallen(wie, id);
        Assert.True(aantallen.Bank > 0);
        Assert.Equal(1, aantallen.Verkoop);
        Assert.True(aantallen.Inkoop + (await app.Dienst<InkoopDienst>().Lijst(wie, id, Data.Documentstatus.Geboekt)).Count >= 1);

        var buiten = await app.Gebruiker("Bert Buiten Slepen");
        await Assert.ThrowsAsync<GeenToegangException>(() => inlezen.Lees(buiten, id, Fictief("belnet-2026-0411.xml"), "belnet.xml", null));
    }

    [Fact]
    public async Task Een_auditfile_komt_niet_als_document_in_inkoop()
    {
        var auditfile = """
            <?xml version="1.0" encoding="UTF-8"?>
            <auditfile xmlns="http://www.auditfiles.nl/XAF/3.2"><header><fiscalYear>2026</fiscalYear></header></auditfile>
            """u8.ToArray();
        Assert.True(InleesDienst.IsAuditfile("voorbeeld.xaf", "willekeurig"u8.ToArray()));
        Assert.True(InleesDienst.IsAuditfile("export.xml", auditfile));
        Assert.True(InleesDienst.IsAuditfile("export.XML", [0xEF, 0xBB, 0xBF, .. auditfile]));
        Assert.False(InleesDienst.IsAuditfile("belnet-2026-0411.xml", Fictief("belnet-2026-0411.xml")));
        Assert.False(InleesDienst.IsAuditfile("camt053-2026-04.xml", Fictief("camt053-2026-04.xml")));
        Assert.False(InleesDienst.IsAuditfile("ing-2026-03.mt940", Fictief("ing-2026-03.mt940")));
        Assert.False(InleesDienst.IsAuditfile("kapot.xml", "<auditfile"u8.ToArray()[..5]));
        Assert.False(InleesDienst.IsAuditfile("leeg.xml", []));

        // Losgelaten op een administratie: niet ingelezen, met de reden, en er staat niets in inkoop.
        var wie = await app.Beheerder();
        var id = await app.Administratie("Auditfile Slepen B.V.");
        var inlezen = app.Dienst<InleesDienst>();
        foreach (var (naam, inhoud) in new[] { ("voorbeeld.xaf", auditfile), ("export.xml", auditfile) })
        {
            var uitkomst = await inlezen.Lees(wie, id, inhoud, naam, null);
            Assert.Equal((false, false, null), (uitkomst.Gelukt, uitkomst.Dubbel, uitkomst.Document));
            Assert.Equal($"{naam}: {InleesDienst.Auditfilemelding}", uitkomst.Melding);
            Assert.Equal(Inleestoestand.Mislukt, Inleesvoortgang.Toestand(uitkomst));
        }

        Assert.Empty(await app.Dienst<InkoopDienst>().Lijst(wie, id));
        var buiten = await app.Gebruiker("Bert Buiten Auditfile");
        await Assert.ThrowsAsync<GeenToegangException>(() => inlezen.Lees(buiten, id, auditfile, "voorbeeld.xaf", null));
    }

    [Fact]
    public async Task Ook_in_het_sleepvlak_van_inkoop_of_verkoop_wordt_een_auditfile_niet_bewaard()
    {
        // Losgelaten op het eigen sleepvlak van Inkoop of Verkoop (of bij een bankmutatie): niet als document of concept
        // bewaard, maar met dezelfde reden als bij overal inlezen.
        var auditfile = """
            <?xml version="1.0" encoding="UTF-8"?>
            <auditfile xmlns="http://www.auditfiles.nl/XAF/3.2"><header><fiscalYear>2026</fiscalYear></header></auditfile>
            """u8.ToArray();
        var wie = await app.Beheerder();
        var id = await app.Administratie("Auditfile Sleepvlak B.V.");
        var inkoop = app.Dienst<InkoopDienst>();
        var verkoop = app.Dienst<VerkoopimportDienst>();
        foreach (var (naam, inhoudstype) in new[] { ("voorbeeld.xaf", (string?)null), ("export.xml", "application/xml") })
        {
            var gekocht = await inkoop.Lees(wie, id, new MemoryStream(auditfile), naam, inhoudstype);
            Assert.Equal((null, null, $"{naam}: {InleesDienst.Auditfilemelding}"), (gekocht.DocumentId, gekocht.Status, gekocht.Melding));
            var verkocht = await verkoop.Lees(wie, id, new MemoryStream(auditfile), naam, inhoudstype);
            Assert.Equal((null, false, $"{naam}: {InleesDienst.Auditfilemelding}"), (verkocht.Id, verkocht.Geboekt, verkocht.Melding));
        }

        Assert.Empty(await inkoop.Lijst(wie, id));
        Assert.Empty(await app.Dienst<VerkoopDienst>().Lijst(wie, id, DateOnly.MinValue, DateOnly.MaxValue));

        // Een gewone e-factuur komt er nog wel in.
        Assert.NotNull((await inkoop.Lees(wie, id, new MemoryStream(Fictief("belnet-2026-0411.xml")), "belnet-2026-0411.xml", "application/xml")).DocumentId);
        var buiten = await app.Gebruiker("Bert Buiten Sleepvlak");
        await Assert.ThrowsAsync<GeenToegangException>(() => inkoop.Lees(buiten, id, new MemoryStream(auditfile), "voorbeeld.xaf", null));
        await Assert.ThrowsAsync<GeenToegangException>(() => verkoop.Lees(buiten, id, new MemoryStream(auditfile), "voorbeeld.xaf", null));
    }

    [Fact]
    public void Een_pdf_wordt_ook_zonder_pdf_extensie_herkend_en_dus_gescand()
    {
        Assert.True(InleesDienst.IsPdf("%PDF-1.7\n%âãÏÓ"u8.ToArray()));
        Assert.False(InleesDienst.IsPdf("<?xml version=\"1.0\"?>"u8.ToArray()));
        Assert.False(InleesDienst.IsPdf([]));
    }
}

/// <summary>Overal slepen met een virusscanner: een PDF wordt één keer gescand en gelezen, ook als hij bij inkoop of verkoop komt.</summary>
public sealed class InleesDienstScanTests(StapelFixture app) : IClassFixture<StapelFixture>
{
    /// <summary>Een verzonnen PDF-factuur van één pagina.</summary>
    private static byte[] Pdf(params string[] regels)
    {
        var builder = new UglyToad.PdfPig.Writer.PdfDocumentBuilder();
        var pagina = builder.AddPage(UglyToad.PdfPig.Content.PageSize.A4);
        var font = builder.AddStandard14Font(UglyToad.PdfPig.Fonts.Standard14Fonts.Standard14Font.Helvetica);
        var y = 800.0;
        foreach (var regel in regels)
        {
            pagina.AddText(regel, 10, new UglyToad.PdfPig.Core.PdfPoint(40, y), font);
            y -= 30;
        }

        return builder.Build();
    }

    [Fact]
    public async Task Een_pdf_wordt_een_keer_gescand_en_komt_herkend_in_de_juiste_werklijst()
    {
        var wie = await app.Beheerder();
        var id = await app.Administratie("Een Keer Scannen B.V.");
        var inrichting = app.Dienst<InrichtingDienst>();
        Assert.True((await inrichting.WijzigInstellingen(wie, id, await inrichting.Instellingen(wie, id) with { KvkNummer = "87654321" })).IsGelukt);
        var inlezen = app.Dienst<InleesDienst>();

        var voor = app.Scanner.Gescand;
        var inkoop = await inlezen.Lees(wie, id, Pdf("Drukkerij Voorbeeld", "IBAN NL20INGB0001234567", "Factuurnummer: DV-12", "Factuurdatum: 01-03-2026",
            "Subtotaal EUR 100,00", "BTW 21% EUR 21,00", "Totaal EUR 121,00"), "dv-12.pdf", "application/pdf");
        Assert.Equal((Inleessoort.Inkoop, true, 1), (inkoop.Soort, inkoop.Gelukt, app.Scanner.Gescand - voor));
        var herkend = (await app.Dienst<InkoopDienst>().Verwerking(wie, id, inkoop.Document!.Value))!.Herkend!;
        Assert.Equal(("DV-12", 121m), (herkend.Factuurnummer, herkend.TotaalInclusief));

        voor = app.Scanner.Gescand;
        var verkoop = await inlezen.Lees(wie, id, Pdf("Een Keer Scannen B.V.", "KvK 87654321", "Factuur 2026-007", "Factuurdatum: 02-03-2026", "Klant B.V.",
            "Totaal EUR 242,00"), "2026-007.pdf", "application/pdf");
        Assert.Equal((Inleessoort.Verkoop, 1), (verkoop.Soort, app.Scanner.Gescand - voor));
        Assert.NotNull(verkoop.Document);

        // Een bestand dat niet schoon gescand is, wordt niet geopend: inkoop scant het zelf nog eens.
        app.Scanner.NogGoed = 0;
        try
        {
            voor = app.Scanner.Gescand;
            var niet = await inlezen.Lees(wie, id, Pdf("Drukkerij Voorbeeld", "Factuurnummer: DV-13"), "dv-13.pdf", "application/pdf");
            Assert.Equal((Inleessoort.Inkoop, false, 2), (niet.Soort, niet.Gelukt, app.Scanner.Gescand - voor));
        }
        finally
        {
            app.Scanner.NogGoed = null;
        }
    }
}
