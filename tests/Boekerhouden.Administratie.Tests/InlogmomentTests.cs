using System.Net;
using Boekerhouden.Administratie.Diensten;
using Boekerhouden.Administratie.Identiteit;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.Extensions.DependencyInjection;

namespace Boekerhouden.Administratie.Tests;

/// <summary>Een klok die vooruit kan, voor tests over tijd (de rest van de app loopt gewoon mee).</summary>
public sealed class Verschuifklok : TimeProvider
{
    private TimeSpan verschuiving;

    public void Verder(TimeSpan tijd) => verschuiving += tijd;

    public override DateTimeOffset GetUtcNow() => DateTimeOffset.UtcNow + verschuiving;
}

/// <summary>De app met een klok die vooruit kan.</summary>
public sealed class KlokFixture : AdministratieFixture
{
    public Verschuifklok Klok { get; } = new();

    protected override void Diensten(IServiceCollection diensten) => diensten.AddSingleton<TimeProvider>(Klok);
}

/// <summary>
/// Inlogmethoden wijzigen kan alleen kort na het inloggen, en een wijziging logt de andere sessies van de gebruiker uit
/// (beveiliging §4.14: een gestolen cookie of een sessie die al uren openstaat, mag geen eigen passkey toevoegen).
/// </summary>
public sealed class InlogmomentTests(KlokFixture app) : IClassFixture<KlokFixture>
{
    private const string Pagina = "/account/beveiliging";
    private const string OpnieuwInloggen = "Log opnieuw in om je inlogmethoden te wijzigen.";

    private HttpClient NieuweClient() => app.CreateClient(new WebApplicationFactoryClientOptions { AllowAutoRedirect = false, HandleCookies = true });

    [Fact]
    public async Task Kort_na_inloggen_mag_het_later_niet_meer()
    {
        var wie = await app.Gebruiker("Ilse Inlog");
        await app.Tweestap(wie);
        var codes = await app.Dienst<BeveiligingDienst>().NieuweHerstelcodes(wie.Id!.Value);
        using var client = NieuweClient();
        await InloggenMetHerstelcode(client, wie, codes[0], Pagina);

        var vers = await client.GetStringAsync(new Uri(Pagina, UriKind.Relative));
        Assert.DoesNotContain(OpnieuwInloggen, vers, StringComparison.Ordinal);
        Assert.DoesNotContain("<fieldset class=\"row g-4\" disabled", vers, StringComparison.Ordinal);

        app.Klok.Verder(TimeSpan.FromMinutes(11));
        var oud = await client.GetStringAsync(new Uri(Pagina, UriKind.Relative));
        Assert.Contains(OpnieuwInloggen, oud, StringComparison.Ordinal);
        Assert.Contains("<fieldset class=\"row g-4\" disabled", oud, StringComparison.Ordinal);

        // Ook een formulier dat toch wordt ingestuurd, wordt geweigerd.
        var aantal = await Aantal(wie, AuditActies.HerstelcodesVernieuwd);
        var antwoord = await Verstuur(client, oud, "herstelcodes");
        Assert.Contains(OpnieuwInloggen, await antwoord.Content.ReadAsStringAsync(), StringComparison.Ordinal);
        Assert.DoesNotContain("Je herstelcodes", await antwoord.Content.ReadAsStringAsync(), StringComparison.Ordinal);
        Assert.Equal(aantal, await Aantal(wie, AuditActies.HerstelcodesVernieuwd));
    }

    [Fact]
    public async Task Opnieuw_inloggen_brengt_je_terug_en_dan_mag_het_weer()
    {
        var wie = await app.Gebruiker("Otto Opnieuw");
        await app.Tweestap(wie);
        var codes = await app.Dienst<BeveiligingDienst>().NieuweHerstelcodes(wie.Id!.Value);
        using var client = NieuweClient();
        await InloggenMetHerstelcode(client, wie, codes[0], Pagina);
        app.Klok.Verder(TimeSpan.FromMinutes(11));
        var oud = await client.GetStringAsync(new Uri(Pagina, UriKind.Relative));

        var uit = await client.PostAsync(new Uri("/account/uitloggen", UriKind.Relative), new FormUrlEncodedContent(new Dictionary<string, string>
        {
            ["__RequestVerificationToken"] = Aanmelden.Token(oud),
            ["terug"] = Pagina,
        }));
        Assert.Equal("/inloggen?ReturnUrl=%2Faccount%2Fbeveiliging", uit.Doel());

        var terug = await InloggenMetHerstelcode(client, wie, codes[1], Pagina);
        Assert.Equal(Pagina, terug.Doel());
        Assert.DoesNotContain(OpnieuwInloggen, await client.GetStringAsync(new Uri(Pagina, UriKind.Relative)), StringComparison.Ordinal);
    }

    [Fact]
    public async Task Een_wijziging_logt_de_andere_sessies_uit_maar_deze_niet()
    {
        var wie = await app.Gebruiker("Sanne Sessie");
        await app.Tweestap(wie);
        var codes = await app.Dienst<BeveiligingDienst>().NieuweHerstelcodes(wie.Id!.Value);
        using var hier = NieuweClient();
        using var elders = NieuweClient();
        await InloggenMetHerstelcode(hier, wie, codes[0], "/");
        await InloggenMetHerstelcode(elders, wie, codes[1], "/");
        Assert.Equal(HttpStatusCode.OK, (await elders.GetAsync(new Uri("/", UriKind.Relative))).StatusCode);

        var antwoord = await Verstuur(hier, await hier.GetStringAsync(new Uri(Pagina, UriKind.Relative)), "herstelcodes");
        var html = await antwoord.Content.ReadAsStringAsync();
        Assert.Contains("Je herstelcodes", html, StringComparison.Ordinal);
        Assert.Contains("Laatste wijzigingen", html, StringComparison.Ordinal);

        // Na de controle van het stempel (elke minuut) is de andere sessie uitgelogd, deze niet.
        app.Klok.Verder(TimeSpan.FromMinutes(2));
        Assert.Equal(HttpStatusCode.OK, (await hier.GetAsync(new Uri("/", UriKind.Relative))).StatusCode);
        var weg = await elders.GetAsync(new Uri("/", UriKind.Relative));
        Assert.Equal(HttpStatusCode.Redirect, weg.StatusCode);
        Assert.StartsWith("/inloggen", weg.Doel(), StringComparison.Ordinal);
    }

    [Fact]
    public async Task Nieuwe_herstelcodes_vernieuwen_het_stempel_en_staan_bij_de_wijzigingen()
    {
        var wie = await app.Gebruiker("Peter Stempel");
        var voor = await Stempel(wie);

        await app.Dienst<BeveiligingDienst>().NieuweHerstelcodes(wie.Id!.Value);

        Assert.NotEqual(voor, await Stempel(wie));
        Assert.Contains(await app.Dienst<BeveiligingDienst>().Wijzigingen(wie.Id.Value), w => w.Actie == AuditActies.HerstelcodesVernieuwd);
    }

    [Theory]
    [InlineData("/account/beveiliging", true)]
    [InlineData("/", true)]
    [InlineData("//elders.nl", false)]
    [InlineData("/\\elders.nl", false)]
    [InlineData("https://elders.nl", false)]
    [InlineData("elders", false)]
    [InlineData("", false)]
    public void Terug_alleen_naar_een_pad_binnen_Sifer(string pad, bool lokaal) => Assert.Equal(lokaal, Opstart.IsLokaalPad(pad));

    [Fact]
    public void Het_moment_moet_kort_geleden_en_niet_in_de_toekomst_liggen()
    {
        var nu = new DateTimeOffset(2026, 12, 20, 10, 0, 0, TimeSpan.Zero);

        Assert.True(Inlogmoment.IsRecent(nu.AddMinutes(-9).ToString("O"), nu));
        Assert.False(Inlogmoment.IsRecent(nu.AddMinutes(-11).ToString("O"), nu));
        Assert.False(Inlogmoment.IsRecent(nu.AddMinutes(5).ToString("O"), nu));
        Assert.False(Inlogmoment.IsRecent(null, nu));
        Assert.False(Inlogmoment.IsRecent("gisteren", nu));
    }

    private async Task<HttpResponseMessage> InloggenMetHerstelcode(HttpClient client, Uitvoerder wie, string code, string terugNaar)
    {
        var stap = await Aanmelden.LogIn(client, await app.Email(wie), AdministratieFixture.Wachtwoord, terugNaar);
        return await Aanmelden.TweedeStap(client, stap.Doel()!, herstelcode: code);
    }

    private async Task<string?> Stempel(Uitvoerder wie)
    {
        await using var scope = app.Services.CreateAsyncScope();
        var users = scope.ServiceProvider.GetRequiredService<Microsoft.AspNetCore.Identity.UserManager<Data.Gebruiker>>();
        return await users.GetSecurityStampAsync((await users.FindByIdAsync(wie.Id!.Value.ToString()))!);
    }

    private static Task<HttpResponseMessage> Verstuur(HttpClient client, string pagina, string formulier) =>
        client.PostAsync(new Uri(Pagina, UriKind.Relative), new FormUrlEncodedContent(new Dictionary<string, string>
        {
            ["__RequestVerificationToken"] = Aanmelden.Token(pagina),
            ["_handler"] = formulier,
        }));

    private async Task<int> Aantal(Uitvoerder wie, string actie) =>
        (await app.Dienst<AuditDienst>().Recent()).Count(r => r.GebruikerId == wie.Id && r.Actie == actie);
}
