using System.Text.RegularExpressions;
using Boekerhouden.Administratie.Components.Gedeeld;
using Boekerhouden.Administratie.Components.Pages;
using Boekerhouden.Administratie.Diensten;

namespace Boekerhouden.Administratie.Tests;

/// <summary>
/// Bestanden openen vanuit Windows (dubbelklikken, <i>Openen met</i>) en slepen: op elke pagina binnen een administratie
/// is een veld waar openen.js de bestanden in zet, ook op een pagina met een eigen sleepvlak of een detailpagina; de
/// pagina navigeert dan niet weg (niet-opgeslagen werk). Kan er niets worden ingelezen, dan zegt de pagina waarom. In de
/// browser: <c>scripts/ui/openen.js</c>.
/// </summary>
public sealed partial class OpenenTests(AdministratieFixture app) : IClassFixture<AdministratieFixture>
{
    [Fact]
    public void Na_het_inlezen_alleen_naar_de_werklijst_als_de_gebruiker_de_bestanden_zelf_losliet()
    {
        var a = Guid.NewGuid();
        IReadOnlyList<Overalingelezen> inkoop = [new("a.pdf", Inleessoort.Inkoop, true, ""), new("b.pdf", Inleessoort.Inkoop, false, "te groot")];
        Assert.Equal($"/a/{a}/inkoop", Overalinlezen.Naar(a, inkoop, navigeren: true));
        Assert.Null(Overalinlezen.Naar(a, inkoop, navigeren: false));
        Assert.Null(Overalinlezen.Naar(a, [.. inkoop, new("c.mt940", Inleessoort.Bank, true, "")], navigeren: true));
        Assert.Null(Overalinlezen.Naar(a, [new("d.pdf", Inleessoort.Inkoop, false, "al ingelezen", Dubbel: true)], navigeren: true));
    }

    [Fact]
    public void De_lijst_van_de_pagina_laadt_opnieuw_als_er_iets_in_haar_werklijst_bij_kwam()
    {
        IReadOnlyList<Overalingelezen> uitkomsten = [new("a.pdf", Inleessoort.Inkoop, true, ""), new("b.pdf", Inleessoort.Loonjournaal, true, ""),
            new("c.mt940", Inleessoort.Bank, false, "geen bankdagboek")];
        Assert.True(Overalinlezen.Raakt("/inkoop", uitkomsten));
        Assert.True(Overalinlezen.Raakt("/memoriaal", uitkomsten));
        Assert.False(Overalinlezen.Raakt("/bank", uitkomsten));
        Assert.False(Overalinlezen.Raakt("/verkoop", uitkomsten));
        Assert.False(Overalinlezen.Raakt("", uitkomsten));
    }

    [Fact]
    public void Een_bestand_dat_de_server_niet_kon_lezen_wordt_gemeld()
    {
        Assert.Equal("groot.pdf is groter dan 20 MB en is niet ingelezen.", Inleesvoortgang.Onleesbaar("groot.pdf", InleesDienst.MaximumBytes + 1L, InleesDienst.MaximumBytes));
        Assert.Equal("weg.pdf kon niet worden gelezen en is niet ingelezen; lees hem nog eens in.", Inleesvoortgang.Onleesbaar("weg.pdf", 1234, InleesDienst.MaximumBytes));
    }

    [Fact]
    public void Een_loonjournaal_uit_windows_wacht_tot_het_werk_op_het_memoriaal_klaar_is()
    {
        // Op het memoriaal halverwege het koppelen van een loonjournaal, of met de boeking ervan nog niet bewaard: het
        // volgende loonjournaal (vanuit Windows geopend) wacht in de overdracht, en komt na bewaren of annuleren.
        Assert.True(MemoriaalPagina.KanLoonjournaalOpenen(loonjournaalOpen: false, boekingOpen: false));
        Assert.False(MemoriaalPagina.KanLoonjournaalOpenen(loonjournaalOpen: true, boekingOpen: false));
        Assert.False(MemoriaalPagina.KanLoonjournaalOpenen(loonjournaalOpen: false, boekingOpen: true));

        var overdracht = new Bestandoverdracht();
        var doel = Overalinlezen.Memoriaaldoel(Guid.NewGuid());
        overdracht.Geef(doel, "april.pdf", [1, 2, 3]);
        Assert.Null(overdracht.Neem(Overalinlezen.Memoriaaldoel(Guid.NewGuid())));
        Assert.Equal("april.pdf", overdracht.Neem(doel)?.Naam);
        Assert.Null(overdracht.Neem(doel));
    }

    [Fact]
    public void Twee_loonjournaals_tegelijk_komen_allebei_in_het_memoriaal()
    {
        // Januari en februari samen losgelaten: het memoriaal koppelt januari en daarna februari; geen van beide is weg.
        var overdracht = new Bestandoverdracht();
        var doel = Overalinlezen.Memoriaaldoel(Guid.NewGuid());
        var activa = $"activastaat:{Guid.NewGuid()}";
        Assert.True(overdracht.Geef(doel, "januari.pdf", [1]));
        overdracht.Vervang(activa, "staat.xlsx", [9]);
        Assert.True(overdracht.Geef(doel, "februari.pdf", [2]));
        Assert.Equal(2, overdracht.Aantal(doel));

        Assert.Equal(("januari.pdf", new byte[] { 1 }), overdracht.Neem(doel));
        Assert.Equal(1, overdracht.Aantal(doel));
        Assert.Equal(("staat.xlsx", new byte[] { 9 }), overdracht.Neem(activa));
        Assert.Equal(("februari.pdf", new byte[] { 2 }), overdracht.Neem(doel));
        Assert.Null(overdracht.Neem(doel));

        // Een staat die de pagina meteen inleest: de laatste telt.
        overdracht.Vervang(activa, "oud.xlsx", [1]);
        overdracht.Vervang(activa, "nieuw.xlsx", [2]);
        Assert.Equal("nieuw.xlsx", overdracht.Neem(activa)?.Naam);
        Assert.Null(overdracht.Neem(activa));

        // Begrensd (ze staan in het geheugen): wat niet meer past, wordt gemeld en niet stil weggegooid.
        for (var i = 0; i < Bestandoverdracht.MaximumPerDoel; i++)
        {
            Assert.True(overdracht.Geef(doel, $"periode-{i}.pdf", [1]));
        }

        Assert.False(overdracht.Geef(doel, "te-veel.pdf", [1]));
        Assert.Equal(Bestandoverdracht.MaximumPerDoel, overdracht.Aantal(doel));
        Assert.Equal("periode-0.pdf", overdracht.Neem(doel)?.Naam);
        Assert.Equal(
            $"te-veel.pdf: er wachten al {Bestandoverdracht.MaximumPerDoel} loonjournaals in het memoriaal; lees dit in als die gekoppeld zijn.",
            Overalinlezen.TeVeelLoonjournaals("te-veel.pdf"));
    }

    [Fact]
    public async Task Een_loonjournaal_dat_niet_te_lezen_is_houdt_de_volgende_niet_tegen()
    {
        // Januari heeft alleen het woord loonjournaal (geen journaal): de fout blijft staan, en februari opent meteen
        // (niet pas na nog eens openen van het memoriaal). Maart wacht tot februari bewaard is.
        var overdracht = new Bestandoverdracht();
        var doel = Overalinlezen.Memoriaaldoel(Guid.NewGuid());
        overdracht.Geef(doel, "januari.pdf", [1]);
        overdracht.Geef(doel, "februari.pdf", [2]);
        overdracht.Geef(doel, "maart.pdf", [3]);
        string? open = null;
        var gelezen = new List<string>();
        var fouten = await MemoriaalPagina.LeesTotEenOpen(
            () => open is null ? overdracht.Neem(doel) : null,
            (inhoud, naam) =>
            {
                gelezen.Add(naam);
                if (inhoud[0] == 1)
                {
                    return Task.FromResult<IReadOnlyList<string>?>([$"In {naam} is geen loonjournaal gevonden."]);
                }

                open = naam;
                return Task.FromResult<IReadOnlyList<string>?>(null);
            });

        Assert.Equal(["januari.pdf", "februari.pdf"], gelezen);
        Assert.Equal("februari.pdf", open);
        Assert.Equal(["In januari.pdf is geen loonjournaal gevonden."], fouten);
        Assert.Equal(1, overdracht.Aantal(doel));

        // Niets te lezen: geen fouten (wat er stond, blijft staan).
        Assert.Empty(await MemoriaalPagina.LeesTotEenOpen(() => null, (_, _) => throw new InvalidOperationException("Niets te lezen.")));
    }

    [Fact]
    public async Task Meer_loonjournaals_op_het_memoriaal_zelf_losgelaten_komen_allemaal()
    {
        // Eerst nam het veld er één en liet de browser de rest stil vallen. Nu opent het eerste dat te lezen is en wachten
        // de andere in de rij, achter wat er al wachtte; wat niet meer past, wordt gemeld.
        var overdracht = new Bestandoverdracht();
        var doel = Overalinlezen.Memoriaaldoel(Guid.NewGuid());
        overdracht.Geef(doel, "december.pdf", [0]);
        var geopend = new List<string>();
        Task<IReadOnlyList<string>?> Lees(byte[] inhoud, string naam)
        {
            if (inhoud[0] == 9)
            {
                return Task.FromResult<IReadOnlyList<string>?>([$"In {naam} is geen loonjournaal gevonden."]);
            }

            geopend.Add(naam);
            return Task.FromResult<IReadOnlyList<string>?>(null);
        }

        (string, byte[])[] losgelaten = [("leeg.pdf", [9]), ("januari.pdf", [1]), ("februari.pdf", [2]), ("maart.pdf", [3])];
        var fouten = await MemoriaalPagina.Verdeel(losgelaten, meteen: true, Lees, (naam, inhoud) => overdracht.Geef(doel, naam, inhoud));
        Assert.Equal(["In leeg.pdf is geen loonjournaal gevonden."], fouten);
        Assert.Equal(["januari.pdf"], geopend);
        Assert.Equal(["december.pdf", "februari.pdf", "maart.pdf"], [overdracht.Neem(doel)!.Value.Naam, overdracht.Neem(doel)!.Value.Naam, overdracht.Neem(doel)!.Value.Naam]);

        // Door openen.js neergezet terwijl er nog een loonjournaal open staat: niets vervangen, alles wacht.
        fouten = await MemoriaalPagina.Verdeel(losgelaten[1..], meteen: false, Lees, (naam, inhoud) => overdracht.Geef(doel, naam, inhoud));
        Assert.Empty(fouten);
        Assert.Equal(["januari.pdf"], geopend);
        Assert.Equal(3, overdracht.Aantal(doel));

        // De rij is vol: gemeld, niet stil weg.
        var vol = Enumerable.Range(0, Bestandoverdracht.MaximumPerDoel).Select(i => ($"periode-{i}.pdf", new byte[] { 1 })).ToList();
        fouten = await MemoriaalPagina.Verdeel([.. vol, ("te-veel.pdf", [1])], meteen: false, Lees, (naam, inhoud) => overdracht.Geef(doel, naam, inhoud));
        Assert.Equal(
            [.. vol.Skip(Bestandoverdracht.MaximumPerDoel - 3).Select(b => Overalinlezen.TeVeelLoonjournaals(b.Item1)), Overalinlezen.TeVeelLoonjournaals("te-veel.pdf")],
            fouten);
    }

    [Fact]
    public async Task Elke_pagina_binnen_een_administratie_heeft_een_veld_voor_bestanden_uit_windows()
    {
        var wie = await app.Beheerder();
        var id = await app.Administratie("Openen Voorbeeld B.V.");
        using var client = app.CreateClient(new() { AllowAutoRedirect = false, HandleCookies = true });
        await Aanmelden.LogInMetCode(client, "beheer@kantoor.test", AdministratieFixture.Wachtwoord, await app.Tweestap(wie), "/");
        async Task<string> Pagina(string pad) => await client.GetStringAsync(new Uri($"/a/{id}{pad}", UriKind.Relative));

        // Het overzicht: overal slepen (het veld is ook het doel van slepen op de pagina).
        var overzicht = await Pagina("");
        Assert.Contains("data-sleepdoel", Veld(overzicht, "overal-inlezen"), StringComparison.Ordinal);

        // Inkoop heeft een eigen sleepvlak (slepen gaat daarheen), en het veld voor openen.js zonder slepen.
        var inkoop = await Pagina("/inkoop");
        Assert.Contains("data-sleepdoel", Veld(inkoop, "bestanden"), StringComparison.Ordinal);
        Assert.DoesNotContain("data-sleepdoel", Veld(inkoop, "overal-inlezen"), StringComparison.Ordinal);

        // Een detailpagina (een nieuwe verkoopfactuur, half ingevuld): ook het veld, zonder slepen.
        var factuur = await Pagina("/verkoop/nieuw");
        Assert.DoesNotContain("data-sleepdoel", Veld(factuur, "overal-inlezen"), StringComparison.Ordinal);
        Assert.DoesNotContain("data-inlezen-niet", factuur, StringComparison.Ordinal);

        // Gearchiveerd: alleen inzien, dus geen veld maar de reden.
        Assert.True((await app.Dienst<AdministratieDienst>().Archiveer(wie, id)).IsGelukt);
        var archief = await Pagina("/journaal");
        Assert.DoesNotContain("id=\"overal-inlezen\"", archief, StringComparison.Ordinal);
        Assert.Contains($"data-inlezen-niet=\"{AdministratieKader.Inlezenniet(new(id, "x", Boekhouding.Grootboek.Ondernemingsvorm.BV, null, null, Data.Lidmaatschapsrol.Kantoor, DateTimeOffset.Now))}\"",
            archief, StringComparison.Ordinal);
        Assert.Equal("deze administratie is gearchiveerd", AdministratieKader.Inlezenniet(new(id, "x", Boekhouding.Grootboek.Ondernemingsvorm.BV, null, null, Data.Lidmaatschapsrol.Kantoor, DateTimeOffset.Now)));
        Assert.Equal("je mag in deze administratie alleen inzien", AdministratieKader.Inlezenniet(new(id, "x", Boekhouding.Grootboek.Ondernemingsvorm.BV, null, null, Data.Lidmaatschapsrol.Inzien)));

        // Een administratie die niet bestaat (of zonder lidmaatschap): ook de reden, niet wachten op een veld.
        Assert.Contains("data-inlezen-niet=", await client.GetStringAsync(new Uri($"/a/{Guid.NewGuid()}", UriKind.Relative)), StringComparison.Ordinal);
    }

    [Fact]
    public async Task Bestanden_uit_windows_zet_de_pagina_zelf_neer_in_beide_apps()
    {
        // De webapp en de werkplek (Kantoorvenster) laden openen.js met de pagina; de Windows-app ook (index.html).
        using var client = app.CreateClient();
        var openen = await client.GetStringAsync(new Uri("/openen.js", UriKind.Relative));
        Assert.Contains("window.siferOpen", openen, StringComparison.Ordinal);
        Assert.Contains("window.siferDeel", openen, StringComparison.Ordinal);
        Assert.Matches("<script type=\"module\" src=\"openen(\\.[a-z0-9]+)?\\.js\"", await client.GetStringAsync(new Uri("/", UriKind.Relative)));
        Assert.Contains("src=\"openen.js\"", File.ReadAllText(Path.Combine(Repository(), "src", "Boekerhouden.Administratie.Windows", "wwwroot", "index.html")),
            StringComparison.Ordinal);

        // Het script van het venster zelf navigeert niet meer en zet geen bestanden meer in een veld.
        var venster = File.ReadAllText(Path.Combine(Repository(), "src", "Boekerhouden.Administratie.Windows", "Vensterstijl.cs"));
        Assert.DoesNotContain("siferOpen", venster, StringComparison.Ordinal);
        Assert.DoesNotContain("navigateTo", venster, StringComparison.Ordinal);
    }

    /// <summary>
    /// Een ronde met scans kan minuten duren. Vult de gebruiker intussen iets in op de pagina, dan gaat die na het
    /// inlezen niet naar de werklijst: anders is het ingetypte weg. In de browser: <c>scripts/ui/inslepen.js</c>.
    /// </summary>
    [Fact]
    public void Na_het_inlezen_blijft_de_pagina_staan_als_de_gebruiker_intussen_iets_invulde()
    {
        // sleepvlak.js telt typen en kiezen (input en change), maar geen bestanden; elke koppeling geeft de teller.
        var script = File.ReadAllText(Path.Combine(Repository(), "src", "Boekerhouden.Administratie", "wwwroot", "sleepvlak.js"));
        Assert.Contains("for (const soort of ['input', 'change'])", script, StringComparison.Ordinal);
        Assert.Contains("if (!(e.target instanceof HTMLInputElement && e.target.type === 'file')) invoer++;", script, StringComparison.Ordinal);
        Assert.Equal(3, Regex.Count(script, @"invoer: \(\) => invoer,"));

        // Het sleepvlak leest de stand bij het kiezen, vóór de pagina de bestanden krijgt; overal inlezen navigeert
        // alleen als die stand na de ronde nog gelijk is.
        var vlak = File.ReadAllText(Path.Combine(Repository(), "src", "Boekerhouden.Administratie", "Components", "Gedeeld", "Sleepvlak.razor"));
        Assert.True(vlak.IndexOf("InvokeAsync<int>(\"invoer\")", StringComparison.Ordinal) is > 0 and var stand
            && stand < vlak.IndexOf("await BijKeuze.InvokeAsync(keuze)", StringComparison.Ordinal), "de stand wordt niet vóór het inlezen gelezen");
        var overal = File.ReadAllText(Path.Combine(Repository(), "src", "Boekerhouden.Administratie", "Components", "Gedeeld", "Overalinlezen.razor"));
        var navigeren = overal.IndexOf("Navigatie.NavigateTo(naar);", StringComparison.Ordinal);
        var voorwaarde = overal.LastIndexOf("if (", navigeren, StringComparison.Ordinal);
        Assert.Contains("!await vlak.IngevuldSinds(stand)", overal[voorwaarde..navigeren], StringComparison.Ordinal);
        Assert.Contains("var stand = vlak?.Invoerstand", overal, StringComparison.Ordinal);
    }

    private static string Repository()
    {
        var map = new DirectoryInfo(AppContext.BaseDirectory);
        while (map is not null && !File.Exists(Path.Combine(map.FullName, "Boekerhouden.slnx")))
        {
            map = map.Parent;
        }

        return map?.FullName ?? throw new InvalidOperationException("De map van de repository is niet gevonden.");
    }

    /// <summary>Het bestandsveld met dit id in de HTML.</summary>
    private static string Veld(string html, string id) =>
        Bestandsveld().Matches(html).Select(m => m.Value).Single(v => v.Contains($"id=\"{id}\"", StringComparison.Ordinal));

    [GeneratedRegex("<input[^>]*>")]
    private static partial Regex Bestandsveld();
}
