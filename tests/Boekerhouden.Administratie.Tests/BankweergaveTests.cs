using System.Text.RegularExpressions;
using Boekerhouden.Administratie.Components.Gedeeld;
using Boekerhouden.Administratie.Data;
using Boekerhouden.Administratie.Diensten;

namespace Boekerhouden.Administratie.Tests;

/// <summary>
/// De bank als afschrift (zoals bij internetbankieren: per dag, met rondjes en bedragen met + of −) of als compacte
/// tabel (de oude lijst), te kiezen per administratie bij Instellingen › Verwerken › Weergave. Bij beide staat de
/// aansluiting op het afschrift als status met tooltip. In de browser: <c>scripts/ui/bankweergave.js</c>.
/// </summary>
public sealed class BankweergaveTests(AdministratieFixture app) : IClassFixture<AdministratieFixture>
{
    private static readonly DateOnly Vandaag = new(2026, 10, 31);
    private static readonly string[] Namen = ["Kantoorhandel Jansen", "J. de Vries", "Belnet B.V.", "Spaarrekening", "Bank"];
    private static readonly int[] Tinten = [212, 160, 28, 268, 190, 340];

    [Fact]
    public void De_kop_van_een_dag_noemt_vandaag_en_gisteren_bij_naam_en_anders_de_dag()
    {
        Assert.Equal("Vandaag", Afschriftweergave.Dagnaam(Vandaag, Vandaag));
        Assert.Equal("Gisteren", Afschriftweergave.Dagnaam(new DateOnly(2026, 10, 30), Vandaag));
        Assert.Equal("dinsdag 6 oktober", Afschriftweergave.Dagnaam(new DateOnly(2026, 10, 6), Vandaag));
        Assert.Equal("vrijdag 1 januari 2027", Afschriftweergave.Dagnaam(new DateOnly(2027, 1, 1), Vandaag));
        Assert.Equal("woensdag 31 december 2025", Afschriftweergave.Dagnaam(new DateOnly(2025, 12, 31), Vandaag));
    }

    [Theory]
    [InlineData("Kantoorhandel Jansen", "KJ")]
    [InlineData("J. de Vries", "JV")]
    [InlineData("Belnet B.V.", "B")]
    [InlineData("bakkerij van der berg bv", "BB")]
    [InlineData("Spaarrekening", "S")]
    [InlineData("Jansen-Smit", "JS")]
    [InlineData("  ", null)]
    [InlineData(null, null)]
    [InlineData("*ADS2164 Pas", "P")]
    public void De_initialen_komen_van_het_eerste_en_laatste_woord(string? naam, string? initialen) =>
        Assert.Equal(initialen, Afschriftweergave.Initialen(naam));

    [Fact]
    public void Dezelfde_naam_houdt_dezelfde_tint()
    {
        var tinten = Namen.Select(Afschriftweergave.Tint).ToList();
        Assert.All(tinten, t => Assert.Contains(t, Tinten));
        Assert.Equal(Afschriftweergave.Tint("Kantoorhandel Jansen"), Afschriftweergave.Tint("KANTOORHANDEL JANSEN"));
        Assert.True(tinten.Distinct().Count() > 1, "alle namen dezelfde kleur");
    }

    [Fact]
    public void Het_bedrag_heeft_een_plus_of_een_min()
    {
        Assert.Equal("+\u202F1.234,00", Afschriftweergave.Bedrag(1234m));
        Assert.Equal("\u2212\u202F199,65", Afschriftweergave.Bedrag(-199.65m));
        Assert.Equal("0,00", Afschriftweergave.Bedrag(0m));
    }

    [Fact]
    public async Task Compacte_weergave_is_een_instelling_van_de_administratie_en_staat_in_het_log()
    {
        var wie = await app.Beheerder();
        var id = await app.Administratie("Afschrift Handel B.V.");
        var andere = await app.Administratie("Compact Handel B.V.");
        var inrichting = app.Dienst<InrichtingDienst>();
        var administraties = app.Dienst<AdministratieDienst>();

        // Standaard als afschrift; compact zetten bij de ene laat de andere als afschrift.
        Assert.False((await administraties.Open(wie, id))!.CompacteBank);
        Assert.False((await inrichting.Instellingen(wie, id)).CompacteBank);
        Assert.True((await inrichting.WijzigInstellingen(wie, andere, await inrichting.Instellingen(wie, andere) with { CompacteBank = true })).IsGelukt);
        Assert.True((await administraties.Open(wie, andere))!.CompacteBank);
        Assert.True((await inrichting.Instellingen(wie, andere)).CompacteBank);
        Assert.False((await administraties.Open(wie, id))!.CompacteBank);
        Assert.Contains(await app.Dienst<AuditDienst>().Recent(), r => r.Actie == AuditActies.InstellingenGewijzigd && r.Details?.EndsWith("; bank compact", StringComparison.Ordinal) == true);

        // Zonder keuze (null) blijft het zoals het was; terug naar het afschrift komt ook in het log.
        Assert.True((await inrichting.WijzigInstellingen(wie, andere, await inrichting.Instellingen(wie, andere) with { CompacteBank = null })).IsGelukt);
        Assert.True((await administraties.Open(wie, andere))!.CompacteBank);
        Assert.True((await inrichting.WijzigInstellingen(wie, andere, await inrichting.Instellingen(wie, andere) with { CompacteBank = false })).IsGelukt);
        Assert.False((await administraties.Open(wie, andere))!.CompacteBank);
        Assert.Contains(await app.Dienst<AuditDienst>().Recent(), r => r.Details?.EndsWith("; bank als afschrift", StringComparison.Ordinal) == true);
    }

    [Fact]
    public async Task Alleen_het_kantoor_kiest_de_weergave()
    {
        var wie = await app.Beheerder();
        var id = await app.Administratie("Weergave Toegang B.V.");
        var ondernemer = await app.Gebruiker("Ondernemer Weergave");
        var vreemde = await app.Gebruiker("Vreemde Weergave");
        await app.Dienst<AdministratieDienst>().ZetLid(id, ondernemer.Id!.Value, Lidmaatschapsrol.Ondernemer, wie);
        var inrichting = app.Dienst<InrichtingDienst>();
        var compact = await inrichting.Instellingen(wie, id) with { CompacteBank = true };

        await Assert.ThrowsAsync<GeenToegangException>(() => inrichting.WijzigInstellingen(ondernemer, id, compact));
        await Assert.ThrowsAsync<GeenToegangException>(() => inrichting.WijzigInstellingen(vreemde, id, compact));
        Assert.Null(await app.Dienst<AdministratieDienst>().Open(vreemde, id));

        // De ondernemer ziet wel de weergave die het kantoor koos.
        Assert.True((await inrichting.WijzigInstellingen(wie, id, compact)).IsGelukt);
        Assert.True((await app.Dienst<AdministratieDienst>().Open(ondernemer, id))!.CompacteBank);
    }

    private static string Lees(params string[] delen) =>
        File.ReadAllText(Path.Combine([ViewerwisselTests.Repository(), "src", "Boekerhouden.Administratie", .. delen]));

    [Fact]
    public void De_bank_toont_het_afschrift_of_de_compacte_tabel_naar_de_instelling()
    {
        var bank = Lees("Components", "Pages", "BankPagina.razor");
        Assert.Contains("private bool Afschrift => geopend is { Kop.CompacteBank: false };", bank, StringComparison.Ordinal);

        // Eén keer de lijst als afschrift en één keer de tabel, elk in een eigen tak.
        var afschrift = bank.IndexOf("<table @key=\"ookGeboekt\" class=\"afschriftlijst", StringComparison.Ordinal);
        var tabel = bank.IndexOf("class=\"table table-sm table-hover align-middle mb-0 bankmutaties", StringComparison.Ordinal);
        Assert.True(afschrift > 0 && tabel > afschrift, "afschrift en tabel");
        var tussen = bank[afschrift..tabel];
        Assert.Matches(@"\}\s*else\s*\{\s*<div class=""card"">", tussen);
        var tak = bank.LastIndexOf("@if (Afschrift)", afschrift, StringComparison.Ordinal);
        Assert.True(tak > bank.IndexOf("var teKiezen =", StringComparison.Ordinal), "het afschrift hangt niet van de instelling af");

        // Als afschrift altijd nieuwste eerst (elke dag één kop, de datum is de @key), ook voor de volgende mutatie na het boeken.
        Assert.Contains("return [.. Afschrift ? gefilterd.OrderByDescending(m => m.Datum) : mutatiesortering.Pas(gefilterd)];", bank, StringComparison.Ordinal);
        Assert.Equal(1, Regex.Count(bank, @"mutatiesortering\.Pas\("));
        Assert.Equal(3, Regex.Count(bank, @"= Zichtbaar\(\);"));

        // Per dag een kop (met het jaar van vandaag) en rijen die het toetsenbord kent; het zoekveld heet zoals het filter van de tabel.
        Assert.Contains("@Afschriftweergave.Dagnaam(m.Datum, Vandaag)", tussen, StringComparison.Ordinal);
        Assert.Contains("tabindex=\"0\" data-toetsrij @key=\"m.Id\"", tussen, StringComparison.Ordinal);
        Assert.Equal(2, Regex.Count(bank, "aria-label=\"Filter op naam of omschrijving\""));

        // Als afschrift staat het saldo op de rekeningkaart, niet ook in de kop.
        var kenmerken = bank[bank.IndexOf("<Kenmerken>", StringComparison.Ordinal)..bank.IndexOf("</Kenmerken>", StringComparison.Ordinal)];
        Assert.Matches(@"@if \(!Afschrift\)\s*\{\s*<span title=""@b.Dagboek"">", kenmerken);
        Assert.Contains("<div class=\"card afschrift-rekening mb-3\">", bank, StringComparison.Ordinal);
        Assert.Equal(2, Regex.Count(bank, @"@Aansluiting\(gs\)"));

        // Het paneel: rondje en bedrag met teken alleen als afschrift.
        Assert.Matches(@"@if \(Afschrift\)\s*\{\s*@Rondje\(g\.Mutatie\.TegenNaam, groot: true\)", bank);
    }

    [Fact]
    public void De_aansluiting_is_een_status_met_tooltip_en_de_balk_heeft_een_label()
    {
        var bank = Lees("Components", "Pages", "BankPagina.razor").ReplaceLineEndings("\n");
        var begin = bank.IndexOf("private RenderFragment Aansluiting(Bankstand gs)", StringComparison.Ordinal);
        var aansluiting = bank[begin..bank.IndexOf("</text>;", begin, StringComparison.Ordinal)];

        // Eén korte status met bolletje; wat erachter zit (bedragen, wat nog te verwerken is) in de tooltip.
        foreach (var status in new[]
        {
            "<Statusstip Soort=\"Stipsoort.Uit\" Titel=\"@Toelichting(gs)\">geen afschrift</Statusstip>",
            "<Statusstip Soort=\"Stipsoort.Klaar\" Titel=\"@Toelichting(gs)\">sluit aan</Statusstip>",
            "<Statusstip Soort=\"Stipsoort.Open\" Titel=\"@Toelichting(gs)\">wacht op verwerken</Statusstip>",
            "<a class=\"text-reset\" href=\"/a/@Id/aansluitingen\"><Statusstip Soort=\"Stipsoort.LetOp\" Titel=\"@Toelichting(gs)\">verschil @Weergave.Bedrag(verschil)</Statusstip></a>",
        })
        {
            Assert.Contains(status, aansluiting, StringComparison.Ordinal);
        }

        Assert.Matches(@"<a class=""text-reset"" href=""/a/@Id/beginbalans""><Statusstip Soort=""Stipsoort.LetOp"" Titel=""@\(\$""De beginstand in het grootboek wijkt \{Weergave\.Bedrag\(bv\)\} af [^\n]*"">beginbalans wijkt af</Statusstip></a>", aansluiting);
        Assert.DoesNotContain("te vergelijken met het afschrift", aansluiting, StringComparison.Ordinal);
        Assert.DoesNotContain("<span>", aansluiting, StringComparison.Ordinal);
        Assert.Contains("daarna is het grootboek met het afschrift te vergelijken.", bank, StringComparison.Ordinal);

        // De tooltip zit op de status, niet op de hele regel (dan zou hij ook bij het IBAN en de rekening opduiken).
        Assert.DoesNotMatch(@"bankaansluiting""? title=", bank);

        // In de balk voor gekozen mutaties staat het rekeningveld niet meer zonder naam.
        Assert.Matches(@"<label class=""small text-secondary text-nowrap mb-0"" for=""selectie-rekening"">Rekening</label>\s*<div class=""flex-grow-1""[^>]*><RekeningKeuze Id=""selectie-rekening""", bank);
    }

    [Fact]
    public void De_schakelaar_staat_bij_instellingen_verwerken_en_de_opmaak_hoort_erbij()
    {
        var instellingen = Lees("Components", "Pages", "InstellingenPagina.razor");
        var verwerken = instellingen[instellingen.IndexOf("<InstellingenVelden", StringComparison.Ordinal)..instellingen.IndexOf("<Opslaanbalk", StringComparison.Ordinal)];
        Assert.Matches(@"<Formulierblok Titel=""Weergave"">\s*<span class=""form-check form-switch mb-0"">\s*<input id=""compactebank""[^>]*@bind=""gegevens.CompacteBank""", verwerken);
        Assert.Contains("CompacteBank: gegevens.CompacteBank", instellingen, StringComparison.Ordinal);

        var css = Lees("wwwroot", "administratie.css");
        foreach (var regel in new[] { ".card.afschrift-rekening {", ".afschriftlijst .afschriftdag > th {", ".naamrondje {", "[data-bs-theme=\"dark\"] .naamrondje:not(.zonder-naam) {", ".afschrift-bedrag > .bij, .paneelbedrag.bij {", ".bankaansluiting .scheiding { margin: 0 .4rem; }" })
        {
            Assert.Contains(regel, css, StringComparison.Ordinal);
        }

        // Geen .initialen: die naam heeft het gebruikersmenu van de samenstelapp al.
        Assert.DoesNotContain("class=\"initialen", Lees("Components", "Pages", "BankPagina.razor"), StringComparison.Ordinal);
    }
}
