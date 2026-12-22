using System.Net;
using System.Security.Claims;
using Boekerhouden.Administratie.Data;
using Boekerhouden.Administratie.Diensten;
using Boekerhouden.Administratie.Identiteit;
using Microsoft.AspNetCore.Components.Authorization;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.AspNetCore.Mvc.Testing.Handlers;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;

namespace Boekerhouden.Administratie.Tests;

/// <summary>
/// Sessies (beveiliging §4.1): uitloggen maakt een gekopieerd cookie waardeloos, een sessie die stilligt of te lang
/// duurt eindigt, je ziet waar je bent ingelogd, en een cookie dat ineens uit een ander land komt werkt niet meer.
/// </summary>
public sealed class SessieTests(KlokFixture app) : IClassFixture<KlokFixture>
{
    private const string Nederland = "145.53.1.1";
    private const string OokNederland = "84.80.1.1";
    private const string India = "117.196.1.1";
    private const string Windows = "Mozilla/5.0 (Windows NT 10.0; Win64; x64) AppleWebKit/537.36 (KHTML, like Gecko) Chrome/143.0.0.0 Safari/537.36";
    private const string IPhone = "Mozilla/5.0 (iPhone; CPU iPhone OS 19_1 like Mac OS X) AppleWebKit/605.1.15 (KHTML, like Gecko) Version/19.1 Mobile/15E148 Safari/604.1";

    private SessieDienst Sessies => app.Dienst<SessieDienst>();

    [Fact]
    public async Task Na_uitloggen_werkt_een_kopie_van_het_cookie_niet_meer()
    {
        var wie = await app.Gebruiker("Karin Kopie");
        var (client, cookies) = await LogIn(wie);
        using var dief = Client(cookies.GetAllCookies());
        Assert.Equal(HttpStatusCode.OK, (await dief.GetAsync(Pad("/"))).StatusCode);

        await client.PostAsync(Pad("/account/uitloggen"), new FormUrlEncodedContent(new Dictionary<string, string>
        {
            ["__RequestVerificationToken"] = Aanmelden.Token(await client.GetStringAsync(Pad("/account/beveiliging"))),
        }));

        // Meteen, niet pas na de controle van elke minuut.
        Assert.StartsWith("/inloggen", (await dief.GetAsync(Pad("/"))).Doel(), StringComparison.Ordinal);
        Assert.Empty(await Sessies.Lijst(wie.Id!.Value, null));
    }

    [Fact]
    public async Task Een_uur_niets_doen_logt_uit_en_doorwerken_niet()
    {
        var wie = await app.Gebruiker("Stef Stil");
        var (client, _) = await LogIn(wie);
        for (var i = 0; i < 3; i++)
        {
            app.Klok.Verder(TimeSpan.FromMinutes(50));
            Assert.Equal(HttpStatusCode.OK, (await client.GetAsync(Pad("/"))).StatusCode);
        }

        app.Klok.Verder(TimeSpan.FromMinutes(61));
        var weg = await client.GetAsync(Pad("/administraties/nieuw"));

        Assert.Equal("/inloggen?ReturnUrl=%2Fadministraties%2Fnieuw&einde=Inactief", weg.Doel());
        Assert.Contains("Je was een tijd niet bezig.", await client.GetStringAsync(Pad(weg.Doel()!)), StringComparison.Ordinal);
    }

    [Fact]
    public async Task Na_twaalf_uur_opnieuw_inloggen_ook_als_je_doorwerkt()
    {
        var wie = await app.Gebruiker("Dora Door");
        var (client, _) = await LogIn(wie);
        for (var i = 0; i < 14; i++)
        {
            app.Klok.Verder(TimeSpan.FromMinutes(50));
            Assert.Equal(HttpStatusCode.OK, (await client.GetAsync(Pad("/"))).StatusCode);
        }

        app.Klok.Verder(TimeSpan.FromMinutes(30));

        Assert.EndsWith("einde=TeLang", (await client.GetAsync(Pad("/"))).Doel(), StringComparison.Ordinal);
    }

    [Fact]
    public async Task Een_cookie_dat_ineens_uit_een_ander_land_komt_stopt_de_sessie()
    {
        var wie = await app.Gebruiker("Nora Nederland");
        var (client, cookies) = await LogIn(wie, Nederland, Windows);

        // Van wifi naar het netwerk van de telefoon: gewoon.
        using var elders = Client(cookies.GetAllCookies(), OokNederland, Windows);
        Assert.Equal(HttpStatusCode.OK, (await elders.GetAsync(Pad("/"))).StatusCode);

        using var dief = Client(cookies.GetAllCookies(), India, Windows);
        Assert.StartsWith("/inloggen", (await dief.GetAsync(Pad("/"))).Doel(), StringComparison.Ordinal);

        // Ook de echte gebruiker logt opnieuw in: Sifer weet niet wie van de twee de dief is.
        Assert.EndsWith("einde=Verplaatst", (await client.GetAsync(Pad("/"))).Doel(), StringComparison.Ordinal);
        var signaal = Assert.Single(await app.Dienst<Inzagelog>().Signalen(), s => s.GebruikerId == wie.Id);
        Assert.Equal("van Chrome op Windows, Nederland naar Chrome op Windows, India", signaal.Onderwerp);
    }

    [Fact]
    public async Task Een_ander_soort_apparaat_met_hetzelfde_cookie_ook()
    {
        var wie = await app.Gebruiker("Anna Apparaat");
        var (_, cookies) = await LogIn(wie, Nederland, Windows);

        using var dief = Client(cookies.GetAllCookies(), Nederland, IPhone);

        Assert.StartsWith("/inloggen", (await dief.GetAsync(Pad("/"))).Doel(), StringComparison.Ordinal);
    }

    [Fact]
    public async Task Inloggen_uit_een_nieuw_land_mag_maar_valt_op()
    {
        var wie = await app.Gebruiker("Vera Vakantie");
        var (thuis, _) = await LogIn(wie, Nederland, Windows);
        Assert.DoesNotContain("Was jij dat?", await thuis.GetStringAsync(Pad("/")), StringComparison.Ordinal);

        var (daar, _) = await LogIn(wie, India, Windows);

        // De beheerder ziet het, en de gebruiker ziet het op zijn andere plek; niet in de ongewone sessie zelf.
        Assert.Contains(await app.Dienst<Inzagelog>().Signalen(), s => s.GebruikerId == wie.Id && s.Actie == AuditActies.IngelogdUitAnderLand && s.Onderwerp == "India");
        Assert.DoesNotContain("Was jij dat?", await daar.GetStringAsync(Pad("/")), StringComparison.Ordinal);
        Assert.Contains("ingelogd vanuit India. Was jij dat?", WebUtility.HtmlDecode(await thuis.GetStringAsync(Pad("/"))), StringComparison.Ordinal);

        var lijst = await Sessies.Lijst(wie.Id!.Value, null);
        var (hier, ver) = (lijst.Single(s => s.Land == "NL"), lijst.Single(s => s.Land == "IN"));
        await Sessies.WasIk(Als(wie, ver.Id));
        Assert.Single(await Sessies.Ongewoon(Als(wie, hier.Id)));
        await Sessies.WasIk(Als(wie, hier.Id));
        Assert.Empty(await Sessies.Ongewoon(Als(wie, hier.Id)));

        // Nu is India gewoon voor deze gebruiker: geen nieuw signaal.
        await LogIn(wie, India, Windows);
        Assert.Single(await app.Dienst<Inzagelog>().Signalen(), s => s.GebruikerId == wie.Id);
    }

    [Fact]
    public async Task Een_verbinding_met_adressen_in_twee_landen_logt_niet_steeds_uit()
    {
        // Thuis twee adressen (IPv4 en IPv6) die in verschillende landen geregistreerd staan: beide zijn gewoon zodra de
        // gebruiker dat heeft gezegd, en dan stopt springen tussen die twee de sessie niet.
        var wie = await app.Gebruiker("Tom Tweeland");
        var (_, cookies) = await LogIn(wie, Nederland, Windows);
        await LogIn(wie, India, Windows);
        using var springt = Client(cookies.GetAllCookies(), India, Windows);
        var hier = (await Sessies.Lijst(wie.Id!.Value, null)).Single(s => s.Land == "NL").Id;
        await Sessies.WasIk(Als(wie, hier));

        Assert.Equal(HttpStatusCode.OK, (await springt.GetAsync(Pad("/"))).StatusCode);
        Assert.Equal(HttpStatusCode.OK, (await springt.GetAsync(Pad("/"))).StatusCode);

        // Een ander soort apparaat stopt hem nog altijd, ook in een gewoon land.
        using var dief = Client(cookies.GetAllCookies(), India, IPhone);
        Assert.StartsWith("/inloggen", (await dief.GetAsync(Pad("/"))).Doel(), StringComparison.Ordinal);
        Assert.StartsWith("/inloggen", (await springt.GetAsync(Pad("/"))).Doel(), StringComparison.Ordinal);
    }

    [Fact]
    public async Task De_eerste_keer_inloggen_is_nooit_ongewoon()
    {
        var wie = await app.Gebruiker("Eva Eerste");

        await LogIn(wie, India, IPhone);

        Assert.DoesNotContain(await app.Dienst<Inzagelog>().Signalen(), s => s.GebruikerId == wie.Id);
    }

    [Fact]
    public async Task Je_ziet_waar_je_bent_ingelogd_en_logt_elders_uit()
    {
        var wie = await app.Gebruiker("Omar Overal");
        var (laptop, _) = await LogIn(wie, Nederland, Windows);
        var (telefoon, _) = await LogIn(wie, Nederland, IPhone);

        var pagina = await laptop.GetStringAsync(Pad("/account/beveiliging"));
        Assert.Contains("Chrome op Windows, Nederland", pagina, StringComparison.Ordinal);
        Assert.Contains("Safari op iPhone, Nederland", pagina, StringComparison.Ordinal);
        Assert.Contains("deze sessie", pagina, StringComparison.Ordinal);

        await laptop.PostAsync(Pad("/account/beveiliging"), new FormUrlEncodedContent(new Dictionary<string, string>
        {
            ["__RequestVerificationToken"] = Aanmelden.Token(pagina),
            ["_handler"] = "sessies-elders",
        }));

        Assert.StartsWith("/inloggen", (await telefoon.GetAsync(Pad("/"))).Doel(), StringComparison.Ordinal);
        Assert.Equal(HttpStatusCode.OK, (await laptop.GetAsync(Pad("/"))).StatusCode);
    }

    [Fact]
    public async Task Een_ander_uitloggen_kan_alleen_de_beheerder_en_een_vreemde_sessie_niet()
    {
        var beheerder = await app.Beheerder();
        var wie = await app.Gebruiker("Lies Laptop");
        var ander = await app.Gebruiker("Arie Ander");
        var (client, _) = await LogIn(wie);
        var sessie = Assert.Single(await Sessies.Lijst(wie.Id!.Value, null));

        Assert.False((await Sessies.Beeindig(ander, sessie.Id)).IsGelukt);
        await Assert.ThrowsAsync<GeenToegangException>(() => Sessies.BeeindigAlle(ander, wie.Id.Value));
        Assert.Equal(HttpStatusCode.OK, (await client.GetAsync(Pad("/"))).StatusCode);

        Assert.Equal(1, await Sessies.BeeindigAlle(beheerder, wie.Id.Value));
        Assert.StartsWith("/inloggen", (await client.GetAsync(Pad("/"))).Doel(), StringComparison.Ordinal);
    }

    [Fact]
    public async Task Een_open_scherm_houdt_de_sessie_in_leven_als_je_werkt_en_logt_meteen_uit_als_hij_eindigt()
    {
        var wie = await app.Gebruiker("Sara Scherm");
        await LogIn(wie);
        var sessie = Assert.Single(await Sessies.Lijst(wie.Id!.Value, null)).Id;
        await using var scope = app.Services.CreateAsyncScope();
        var status = (HervaliderendeAuthenticatieStatus)scope.ServiceProvider.GetRequiredService<AuthenticationStateProvider>();
        status.SetAuthenticationState(Task.FromResult(new AuthenticationState(Als(wie, sessie))));
        await status.Volg();
        var handeling = new Sessieactiviteit(status, Sessies).CreateInboundActivityHandler(_ => Task.CompletedTask);

        for (var i = 0; i < 3; i++)
        {
            app.Klok.Verder(TimeSpan.FromMinutes(45));
            await handeling(null!);
            Assert.Equal(Sessiestand.Geldig, await Sessies.Stand(Als(wie, sessie)));
        }

        // Alleen openstaan telt niet.
        app.Klok.Verder(TimeSpan.FromMinutes(61));
        Assert.Equal(Sessiestand.Inactief, await Sessies.Stand(Als(wie, sessie)));
        Assert.False((await status.GetAuthenticationStateAsync()).User.Identity?.IsAuthenticated);

        // Eenmaal beëindigd komt een sessie niet terug.
        await handeling(null!);
        Assert.NotEqual(Sessiestand.Geldig, await Sessies.Stand(Als(wie, sessie)));
    }

    [Fact]
    public async Task Een_tijdelijk_wachtwoord_verloopt_na_drie_dagen()
    {
        var beheerder = await app.Beheerder();
        var nieuw = await app.Dienst<GebruikerDienst>().Maak(new GebruikerInvoer("tijdelijk@klant.test", "Tijs Tijdelijk", "TT", []), beheerder);
        app.Klok.Verder(TimeSpan.FromDays(4));
        using var client = Client([]);

        var antwoord = await Aanmelden.LogIn(client, "tijdelijk@klant.test", nieuw.Waarde!, "/");

        Assert.Contains("Je tijdelijke wachtwoord is verlopen.", await antwoord.Content.ReadAsStringAsync(), StringComparison.Ordinal);
        Assert.Contains(await app.Dienst<AuditDienst>().Recent(), r => r.Gebruiker == "Tijs Tijdelijk" && r.Actie == AuditActies.TijdelijkWachtwoordVerlopen);
    }

    [Fact]
    public async Task Oude_sessies_verdwijnen_uit_de_database()
    {
        var wie = await app.Gebruiker("Olga Oud");
        await LogIn(wie, Nederland, Windows);
        app.Klok.Verder(SessieDienst.Bewaren + TimeSpan.FromDays(1));

        await LogIn(wie, Nederland, Windows);

        await using var db = await app.Dienst<IDbContextFactory<AdministratieDbContext>>().CreateDbContextAsync();
        Assert.Equal(1, await db.Sessies.CountAsync(s => s.GebruikerId == wie.Id));
    }

    [Theory]
    [InlineData(null, null, 60, 12)]
    [InlineData("30", "8", 30, 8)]
    [InlineData("0", "0", 5, 1)]
    [InlineData("99999", "99999", 720, 24)]
    public void De_grenzen_zijn_in_te_stellen_maar_niet_uit_te_zetten(string? minuten, string? uren, int inactief, int maximaal)
    {
        var instellingen = new ConfigurationBuilder().AddInMemoryCollection(new Dictionary<string, string?>
        {
            [Sessiegrenzen.InactiefMinuten] = minuten,
            [Sessiegrenzen.MaximaalUren] = uren,
        }).Build();

        Assert.Equal(new Sessiegrenzen(TimeSpan.FromMinutes(inactief), TimeSpan.FromHours(maximaal)), Sessiegrenzen.Van(instellingen));
    }

    private static Uri Pad(string pad) => new(pad, UriKind.Relative);

    private static ClaimsPrincipal Als(Uitvoerder wie, Guid sessie) => new(new ClaimsIdentity(
        [new(ClaimTypes.NameIdentifier, wie.Id!.Value.ToString()), new(AdministratieClaims.Naam, wie.Naam), new(AdministratieClaims.Sessie, sessie.ToString())], "test"));

    /// <summary>Logt in met een herstelcode: de klok van de app loopt voor, dus een code uit de telefoon klopt hier niet.</summary>
    private async Task<(HttpClient Client, CookieContainer Cookies)> LogIn(Uitvoerder wie, string? adres = null, string? browser = null)
    {
        await using (var scope = app.Services.CreateAsyncScope())
        {
            var users = scope.ServiceProvider.GetRequiredService<UserManager<Gebruiker>>();
            await users.SetTwoFactorEnabledAsync((await users.FindByIdAsync(wie.Id!.Value.ToString()))!, true);
        }

        var codes = await app.Dienst<BeveiligingDienst>().NieuweHerstelcodes(wie.Id!.Value);
        var cookies = new CookieContainer();
        var client = Client(cookies, adres, browser);
        var stap = await Aanmelden.LogIn(client, await app.Email(wie), AdministratieFixture.Wachtwoord, "/");
        Assert.Equal("/", (await Aanmelden.TweedeStap(client, stap.Doel()!, herstelcode: codes[0])).Doel());
        return (client, cookies);
    }

    private HttpClient Client(CookieCollection cookies, string? adres = null, string? browser = null)
    {
        var eigen = new CookieContainer();
        eigen.Add(cookies);
        return Client(eigen, adres, browser);
    }

    private HttpClient Client(CookieContainer cookies, string? adres, string? browser)
    {
        var client = app.CreateDefaultClient(new CookieContainerHandler(cookies));
        if (adres is not null)
        {
            client.DefaultRequestHeaders.Add("X-Forwarded-For", adres);
        }

        if (browser is not null)
        {
            client.DefaultRequestHeaders.TryAddWithoutValidation("User-Agent", browser);
        }

        return client;
    }
}

/// <summary>Land en apparaat herkennen.</summary>
public sealed class SessieplekTests
{
    [Theory]
    [InlineData("145.53.1.1", "NL")]
    [InlineData("::ffff:145.53.1.1", "NL")]
    [InlineData("117.196.1.1", "IN")]
    [InlineData("81.241.1.1", "BE")]
    [InlineData("8.8.8.8", "US")]
    [InlineData("2a02:a400::1", "NL")]
    [InlineData("192.168.1.10", null)]
    [InlineData("10.0.0.5", null)]
    [InlineData("127.0.0.1", null)]
    [InlineData("::1", null)]
    [InlineData("fe80::1", null)]
    [InlineData("0.0.0.0", null)]
    [InlineData("255.255.255.255", null)]
    [InlineData("ffff:ffff:ffff:ffff:ffff:ffff:ffff:ffff", null)]
    public void Het_land_van_een_adres(string adres, string? land) => Assert.Equal(land, Landen.Van(IPAddress.Parse(adres)));

    [Fact]
    public void Landnamen_in_het_Nederlands()
    {
        Assert.Equal("Duitsland", Landen.Naam("DE"));
        Assert.Equal("India", Landen.Naam("IN"));
        Assert.Equal("België", Landen.Naam("BE"));
        Assert.Equal("??", Landen.Naam("??"));
        Assert.Matches(@"\.\d{10}$", Landen.Versie);
    }

    [Theory]
    [InlineData("Mozilla/5.0 (Windows NT 10.0; Win64; x64) AppleWebKit/537.36 (KHTML, like Gecko) Chrome/143.0.0.0 Safari/537.36 Edg/143.0.0.0", "Edge op Windows")]
    [InlineData("Mozilla/5.0 (Windows NT 10.0; Win64; x64; rv:146.0) Gecko/20100101 Firefox/146.0", "Firefox op Windows")]
    [InlineData("Mozilla/5.0 (Macintosh; Intel Mac OS X 10_15_7) AppleWebKit/605.1.15 (KHTML, like Gecko) Version/19.1 Safari/605.1.15", "Safari op Mac")]
    [InlineData("Mozilla/5.0 (Linux; Android 16; K) AppleWebKit/537.36 (KHTML, like Gecko) Chrome/143.0.0.0 Mobile Safari/537.36", "Chrome op Android")]
    [InlineData("", "Onbekende browser")]
    [InlineData(null, "Onbekende browser")]
    public void Het_apparaat_in_gewone_woorden(string? browser, string naam) => Assert.Equal(naam, Sessieplek.Apparaatnaam(browser));

    [Fact]
    public void Een_onbekend_land_telt_niet_mee()
    {
        var kantoor = new Sessieplek(null, "Edge op Windows", null);

        Assert.False(kantoor.AndersDan("NL|Edge op Windows"));
        Assert.False(new Sessieplek("NL", "Edge op Windows", null).AndersDan("|Edge op Windows"));
        Assert.True(new Sessieplek("IN", "Edge op Windows", null).AndersDan("NL|Edge op Windows"));
        Assert.True(kantoor.AndersDan("NL|Chrome op Windows"));
    }
}

/// <summary>Elke code uit de authenticator-app werkt één keer (beveiliging §4.1).</summary>
public sealed class EenmaligeCodeTests(AdministratieFixture app) : IClassFixture<AdministratieFixture>
{
    [Fact]
    public async Task Dezelfde_code_werkt_geen_tweede_keer()
    {
        var wie = await app.Gebruiker("Tom Tweekeer");
        var sleutel = await app.Tweestap(wie);
        var nu = DateTimeOffset.UtcNow;

        Assert.False(await Controleer(wie, Totp.Code(sleutel, nu.AddMinutes(-2))));
        Assert.False(await Controleer(wie, "12345"));
        Assert.False(await Controleer(wie, "abcdef"));
        Assert.True(await Controleer(wie, Totp.Code(sleutel, nu)));
        Assert.False(await Controleer(wie, Totp.Code(sleutel, nu)));

        // Een oudere code dan de laatste ook niet; de volgende wel.
        Assert.False(await Controleer(wie, Totp.Code(sleutel, nu.AddSeconds(-30))));
        Assert.True(await Controleer(wie, Totp.Code(sleutel, nu.AddSeconds(30))));
    }

    private async Task<bool> Controleer(Uitvoerder wie, string code)
    {
        await using var scope = app.Services.CreateAsyncScope();
        var users = scope.ServiceProvider.GetRequiredService<UserManager<Gebruiker>>();
        return await users.VerifyTwoFactorTokenAsync((await users.FindByIdAsync(wie.Id!.Value.ToString()))!, users.Options.Tokens.AuthenticatorTokenProvider, code);
    }
}

/// <summary>Wat een wachtwoord goed maakt: lang en niet te raden, geen verplichte tekens.</summary>
public sealed class WachtwoordsterkteTests
{
    [Theory]
    [InlineData("lamp fiets gordijn mok")]
    [InlineData("paraplu-kaas-lantaarn")]
    [InlineData("Groene-Appel-Boom-42")]
    [InlineData("x7Kp-m2Qv-9TzR-b4Wn")]
    public void Losse_woorden_of_willekeurig_is_goed(string wachtwoord) => Assert.True(VeelgebruiktWachtwoordValidator.IsSterk(wachtwoord));

    [Theory]
    [InlineData("Welkom2026!!")]
    [InlineData("Wachtwoord123")]
    [InlineData("W@chtwoord01")]
    [InlineData("password1234")]
    [InlineData("qwertyuiop12")]
    [InlineData("aaaaaaaaaaaaaaaa")]
    [InlineData("123456789012")]
    [InlineData("December2026")]
    [InlineData("Administratie1")]
    public void Wat_iedereen_kiest_niet(string wachtwoord) => Assert.False(VeelgebruiktWachtwoordValidator.IsSterk(wachtwoord));

    [Fact]
    public void Een_tijdelijk_wachtwoord_van_Sifer_is_sterk_genoeg()
    {
        for (var i = 0; i < 50; i++)
        {
            Assert.True(VeelgebruiktWachtwoordValidator.IsSterk(GebruikerDienst.TijdelijkWachtwoord()));
        }
    }
}
