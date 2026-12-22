using System.Net;
using System.Text;
using System.Text.Encodings.Web;
using System.Text.Json;
using System.Text.RegularExpressions;
using Boekerhouden.Administratie.Data;
using Boekerhouden.Administratie.Diensten;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.AspNetCore.SignalR;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;

namespace Boekerhouden.Administratie.Tests;

/// <summary>Inloggen, pagina's en headers via echte HTTP-verzoeken (zoals een browser zonder JavaScript).</summary>
public sealed class WebTests(AdministratieFixture app) : IClassFixture<AdministratieFixture>
{
    private HttpClient NieuweClient() => app.CreateClient(new WebApplicationFactoryClientOptions { AllowAutoRedirect = false, HandleCookies = true });

    [Fact]
    public async Task Zonder_inloggen_naar_de_inlogpagina()
    {
        await app.Beheerder();
        using var client = NieuweClient();

        foreach (var pad in new[] { "/", "/administraties/nieuw", $"/a/{Guid.NewGuid()}", "/beheer/gebruikers" })
        {
            var antwoord = await client.GetAsync(new Uri(pad, UriKind.Relative));
            Assert.Equal(HttpStatusCode.Redirect, antwoord.StatusCode);
            Assert.StartsWith("/inloggen?ReturnUrl=", antwoord.Doel(), StringComparison.Ordinal);
        }
    }

    [Fact]
    public async Task Beveiligingsheaders_op_elk_antwoord()
    {
        using var client = NieuweClient();

        var antwoord = await client.GetAsync(new Uri("/inloggen", UriKind.Relative));

        Assert.Contains("frame-ancestors 'none'", antwoord.Headers.GetValues("Content-Security-Policy").Single(), StringComparison.Ordinal);
        Assert.Equal("nosniff", antwoord.Headers.GetValues("X-Content-Type-Options").Single());
        Assert.Equal("DENY", antwoord.Headers.GetValues("X-Frame-Options").Single());
        Assert.Equal("same-origin", antwoord.Headers.GetValues("Referrer-Policy").Single());
        Assert.Equal("no-store", antwoord.Headers.GetValues("Cache-Control").Single());

        // De stijl en de scripts mag de browser wel bewaren.
        var stijl = await client.GetAsync(new Uri("/administratie.css", UriKind.Relative));
        Assert.DoesNotContain("no-store", stijl.Headers.CacheControl?.ToString() ?? string.Empty, StringComparison.Ordinal);
    }

    [Fact]
    public async Task Gedeelde_huisstijl_wordt_geserveerd_ook_gecomprimeerd()
    {
        using var client = NieuweClient();
        var html = await client.GetStringAsync(new Uri("/inloggen", UriKind.Relative));

        foreach (var bestand in new[] { "app", "bootstrap.min", "administratie" })
        {
            var pad = Regex.Match(html, $"href=\"([^\"]*{Regex.Escape(bestand)}[.][a-z0-9]+[.]css)\"").Groups[1].Value;
            using var verzoek = new HttpRequestMessage(HttpMethod.Get, new Uri("/" + pad, UriKind.Relative));
            verzoek.Headers.AcceptEncoding.ParseAdd("gzip, br");
            var antwoord = await client.SendAsync(verzoek);

            Assert.Equal(HttpStatusCode.OK, antwoord.StatusCode);
            Assert.Equal("text/css", antwoord.Content.Headers.ContentType?.MediaType);
            Assert.True((await antwoord.Content.ReadAsByteArrayAsync()).Length > 100, $"{pad} is leeg");
        }

        Assert.Contains("_content/Boekerhouden.Huisstijl/", html, StringComparison.Ordinal);
    }

    [Fact]
    public async Task Ingelogd_lid_ziet_de_administratie_en_een_buitenstaander_niet()
    {
        var id = await app.Administratie("Webwinkel Voorbeeld B.V.");
        await app.Dienst<GrootboekDienst>().Boek(await app.Beheerder(), id,
            new("MEM", "2026-0001", new(2026, 1, 1), "Beginbalans", [new("1100", 1234.56m), new("0500", -1234.56m)]));
        using var beheerder = NieuweClient();
        var sleutel = await app.Tweestap(await app.Beheerder());
        Assert.Equal("/", (await Aanmelden.LogInMetCode(beheerder, "beheer@kantoor.test", AdministratieFixture.Wachtwoord, sleutel, "/")).Doel());

        var lijst = await beheerder.GetStringAsync(new Uri("/", UriKind.Relative));
        var kaart = await beheerder.GetStringAsync(new Uri($"/a/{id}/grootboek?rekening=1100&jaar=2026", UriKind.Relative));

        Assert.Contains("Webwinkel Voorbeeld B.V.", lijst, StringComparison.Ordinal);
        // Weergave: het themascript in de kop (vóór de pagina zichtbaar wordt), de donkere stijl, en de keuzes in het menu.
        Assert.Matches("<head>[\\s\\S]*donker[^\"]*\\.css[\\s\\S]*thema[^\"]*\\.js[\\s\\S]*</head>", lijst);
        foreach (var keuze in new[] { "data-thema=\"licht\"", "data-thema=\"donker\"", "data-thema=\"systeem\"", "data-dichtheid=\"compact\"", "data-dichtheid=\"ruim\"" })
        {
            Assert.Contains(keuze, lijst, StringComparison.Ordinal);
        }

        Assert.Contains("1.234,56", kaart, StringComparison.Ordinal);

        // Het menu in groepen, met de kolommenbalans onder Overzichten.
        var koba = await beheerder.GetStringAsync(new Uri($"/a/{id}/kolommenbalans", UriKind.Relative));
        Assert.Contains("Verwerken", koba, StringComparison.Ordinal);
        Assert.Contains("Overzichten", koba, StringComparison.Ordinal);
        Assert.Contains("Inrichting", koba, StringComparison.Ordinal);
        Assert.Contains("Debet balans", koba, StringComparison.Ordinal);
        Assert.Contains("Totaal generaal", koba, StringComparison.Ordinal);
        Assert.Contains("1.234,56", koba, StringComparison.Ordinal);
        // Het verwerkscherm met de werkvoorraad: van factuur naar factuur zonder de lijst.
        var inkoop = app.Dienst<InkoopDienst>();
        var eerste = await inkoop.Lees(await app.Beheerder(), id, new MemoryStream(InkoopTests.Belnet("W-1")), "w1.xml", null);
        await inkoop.Lees(await app.Beheerder(), id, new MemoryStream(InkoopTests.Belnet("W-2")), "w2.xml", null);
        var verwerken = await beheerder.GetStringAsync(new Uri($"/a/{id}/inkoop/{eerste.DocumentId}", UriKind.Relative));
        Assert.Equal(2, Regex.Count(verwerken, "werkvoorraad-item"));
        Assert.Contains("2 van 2", verwerken, StringComparison.Ordinal);

        var bank = await beheerder.GetStringAsync(new Uri($"/a/{id}/bank", UriKind.Relative));
        Assert.Contains("Afschrift inlezen", bank, StringComparison.Ordinal);
        Assert.Contains($"href=\"/a/{id}/bank\"", koba, StringComparison.Ordinal);

        var buiten = await app.Gebruiker("Bert Buiten");
        using var client = NieuweClient();
        await app.LogIn(client, buiten);
        var geweigerd = await client.GetStringAsync(new Uri($"/a/{id}/grootboek?rekening=1100&jaar=2026", UriKind.Relative));

        Assert.Contains("bestaat niet of je hebt er geen toegang toe", geweigerd, StringComparison.Ordinal);
        Assert.DoesNotContain("1.234,56", geweigerd, StringComparison.Ordinal);
    }

    [Fact]
    public async Task Relaties_regels_en_instellingen_tonen_wat_de_rol_mag()
    {
        var wie = await app.Beheerder();
        var id = await app.Administratie("Inrichting Voorbeeld B.V.");
        var inrichting = app.Dienst<InrichtingDienst>();
        await inrichting.VoegRelatieToe(wie, id, new RelatieInvoer("Belnet B.V.", null, null, "4310"), "NL91ABNA0417164300");
        await inrichting.VoegRegelToe(wie, id, new Boekhouding.Regels.Verwerkingsregel("Belnet is telefoon", "4310", "I21", NaamBevat: "Belnet", BedragVan: 10, BedragTot: 30));
        var ondernemer = await app.Gebruiker("Olga Ondernemer");
        await app.Dienst<AdministratieDienst>().ZetLid(id, ondernemer.Id!.Value, Lidmaatschapsrol.Ondernemer, wie);

        using var beheerder = NieuweClient();
        await Aanmelden.LogInMetCode(beheerder, "beheer@kantoor.test", AdministratieFixture.Wachtwoord, await app.Tweestap(wie), "/");
        var relaties = await beheerder.GetStringAsync(new Uri($"/a/{id}/relaties", UriKind.Relative));
        var regels = WebUtility.HtmlDecode(await beheerder.GetStringAsync(new Uri($"/a/{id}/regels", UriKind.Relative)));
        var instellingen = await beheerder.GetStringAsync(new Uri($"/a/{id}/instellingen", UriKind.Relative));

        Assert.Contains("NL91 ABNA 0417 1643 00", relaties, StringComparison.Ordinal);
        Assert.Contains("naam bevat ‘Belnet’", regels, StringComparison.Ordinal);
        Assert.Contains("Nieuwe regel", regels, StringComparison.Ordinal);
        Assert.Contains("Inrichting Voorbeeld B.V.", instellingen, StringComparison.Ordinal);
        var verwerken = await beheerder.GetStringAsync(new Uri($"/a/{id}/instellingen/verwerken", UriKind.Relative));
        Assert.Contains("Inkoop vanzelf verwerken", verwerken, StringComparison.Ordinal);
        Assert.Contains("Zoals het kantoor", verwerken, StringComparison.Ordinal);

        using var client = NieuweClient();
        await app.LogIn(client, ondernemer);
        var regelsOndernemer = await client.GetStringAsync(new Uri($"/a/{id}/regels", UriKind.Relative));
        var instellingenOndernemer = await client.GetStringAsync(new Uri($"/a/{id}/instellingen/verwerken", UriKind.Relative));

        Assert.Contains("Belnet is telefoon", regelsOndernemer, StringComparison.Ordinal);
        Assert.DoesNotContain("Nieuwe regel", regelsOndernemer, StringComparison.Ordinal);
        Assert.Contains("Alleen het kantoor kan de instellingen wijzigen.", instellingenOndernemer, StringComparison.Ordinal);
        Assert.DoesNotContain("Zoals het kantoor", instellingenOndernemer, StringComparison.Ordinal);
    }

    [Fact]
    public async Task Kantoorinstellingen_alleen_voor_de_beheerder()
    {
        var wie = await app.Beheerder();
        using var beheerder = NieuweClient();
        await Aanmelden.LogInMetCode(beheerder, "beheer@kantoor.test", AdministratieFixture.Wachtwoord, await app.Tweestap(wie), "/");
        var pagina = await beheerder.GetStringAsync(new Uri("/beheer/instellingen", UriKind.Relative));
        Assert.Contains("Documentmap", pagina, StringComparison.Ordinal);
        Assert.Contains("Nieuw adres van een leverancier nakijken", pagina, StringComparison.Ordinal);

        var medewerker = await app.Gebruiker("Max Medewerker");
        using var client = NieuweClient();
        await app.LogIn(client, medewerker);
        var geweigerd = await client.GetAsync(new Uri("/beheer/instellingen", UriKind.Relative));
        Assert.NotEqual(HttpStatusCode.OK, geweigerd.StatusCode);
        Assert.DoesNotContain("Documentmap", await geweigerd.Content.ReadAsStringAsync(), StringComparison.Ordinal);
    }

    [Fact]
    public async Task Inloggen_en_uitloggen_komen_in_het_log()
    {
        await app.Beheerder();
        using var client = NieuweClient();

        await Aanmelden.LogIn(client, "beheer@kantoor.test", AdministratieFixture.Wachtwoord, "/");
        await Aanmelden.LogIn(NieuweClient(), "beheer@kantoor.test", "fout-wachtwoord", "/");

        var log = await app.Dienst<AuditDienst>().Recent();
        Assert.Contains(log, r => r.Actie == AuditActies.Ingelogd && r.Gebruiker == "Bea Beheer");
        Assert.Contains(log, r => r.Actie == AuditActies.InloggenMislukt);
        Assert.Equal(2, Rollen.Alle.Count);
    }

    [Fact]
    public async Task Een_uitgezette_gebruiker_kan_niet_meer_inloggen()
    {
        var beheerder = await app.Beheerder();
        var medewerker = await app.Gebruiker("Uitgezet Medewerker");
        using (var client = NieuweClient())
        {
            Assert.Equal("/", (await Aanmelden.LogIn(client, await app.Email(medewerker), AdministratieFixture.Wachtwoord, "/")).Doel());
        }

        Assert.True((await app.Dienst<GebruikerDienst>().ZetActief(medewerker.Id!.Value, false, beheerder)).IsGelukt);
        using var opnieuw = NieuweClient();
        var antwoord = await Aanmelden.LogIn(opnieuw, await app.Email(medewerker), AdministratieFixture.Wachtwoord, "/");
        Assert.NotEqual("/", antwoord.Doel());
        Assert.Contains("Onjuist e-mailadres of wachtwoord", await antwoord.Content.ReadAsStringAsync(), StringComparison.Ordinal);

        // Ook een uitgezette beheerder is geen beheerder meer voor de diensten (gebruikers beheren, btw-tabel).
        await Assert.ThrowsAsync<GeenToegangException>(() => app.Dienst<GebruikerDienst>().ZetActief(medewerker.Id.Value, true, medewerker));
    }

    [Fact]
    public void De_namen_van_250_bestanden_passen_in_een_bericht_naar_de_server()
    {
        // Kiezen of slepen: het bestandsveld stuurt alle bestanden in één bericht (zoals blazor.web.js het opbouwt). Het
        // ergste geval: 250 bestanden (meer geeft sleepvlak.js niet tegelijk aan het veld) met de langste naam die Windows
        // toestaat, in tekens van drie bytes, een lange soort en de grootste getallen.
        var bestand = new
        {
            id = int.MaxValue,
            lastModified = "2026-12-17T10:11:12.000Z",
            name = new string('€', 255),
            size = long.MaxValue,
            contentType = new string('x', 100),
            blob = new { },
        };
        var zoalsDeBrowser = new JsonSerializerOptions { Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping };
        var argumenten = JsonSerializer.Serialize(Enumerable.Repeat(bestand, 250), zoalsDeBrowser);
        var bericht = JsonSerializer.Serialize(new { type = 1, target = "BeginInvokeDotNetFromJS", arguments = new object?[] { "1", null, "NotifyChange", int.MaxValue, argumenten } }, zoalsDeBrowser);
        var bytes = Encoding.UTF8.GetByteCount(bericht);

        // Met de standaard van SignalR (32 KB) viel de verbinding hierbij weg en werd er niets ingelezen.
        Assert.True(bytes > 32 * 1024, $"{bytes} bytes");
        Assert.True(bytes < Opstart.MaximumBericht, $"{bytes} bytes");

        // En dat is wat de server (de webapp, de kantoorserver en dus elke werkplek) aanneemt.
        var hub = typeof(Microsoft.AspNetCore.Components.Server.CircuitOptions).Assembly.GetType("Microsoft.AspNetCore.Components.Server.ComponentHub", throwOnError: true)!;
        var soort = typeof(IOptions<>).MakeGenericType(typeof(HubOptions<>).MakeGenericType(hub));
        var opties = (HubOptions)soort.GetProperty(nameof(IOptions<HubOptions>.Value))!.GetValue(app.Services.GetRequiredService(soort))!;
        Assert.Equal(Opstart.MaximumBericht, opties.MaximumReceiveMessageSize);
    }
}
