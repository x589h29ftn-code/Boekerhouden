using System.Net;
using System.Security.Cryptography;
using Boekerhouden.Administratie.Data;
using Boekerhouden.Administratie.Diensten;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.Extensions.DependencyInjection;

namespace Boekerhouden.Administratie.Tests;

/// <summary>Hulp voor de passkeytests: een opgeslagen passkey zonder browser (inloggen ermee test de browser niet).</summary>
internal static class Passkeyhulp
{
    public static async Task GeefPasskey(AdministratieFixture app, Uitvoerder wie)
    {
        await using var scope = app.Services.CreateAsyncScope();
        var users = scope.ServiceProvider.GetRequiredService<UserManager<Gebruiker>>();
        var gebruiker = (await users.FindByIdAsync(wie.Id!.Value.ToString()))!;
        var passkey = new UserPasskeyInfo(RandomNumberGenerator.GetBytes(16), RandomNumberGenerator.GetBytes(77), DateTimeOffset.UtcNow, 0, [], true, false, false, [1], [1])
        {
            Name = "Laptop",
        };
        Assert.True((await users.AddOrUpdatePasskeyAsync(gebruiker, passkey)).Succeeded);
    }

    public static async Task GeefRol(AdministratieFixture app, Uitvoerder wie, string rol)
    {
        await using var scope = app.Services.CreateAsyncScope();
        var users = scope.ServiceProvider.GetRequiredService<UserManager<Gebruiker>>();
        await users.AddToRoleAsync((await users.FindByIdAsync(wie.Id!.Value.ToString()))!, rol);
    }
}

/// <summary>
/// "Alleen passkeys" (beveiliging §4.14): beheerders en kantoormedewerkers met een passkey komen er met wachtwoord en
/// code niet meer in; wie er nog geen heeft, moet er eerst een toevoegen; een ondernemer merkt er niets van.
/// </summary>
public sealed class PasskeybeleidTests(AdministratieFixture app) : IClassFixture<AdministratieFixture>
{
    private HttpClient NieuweClient() => app.CreateClient(new WebApplicationFactoryClientOptions { AllowAutoRedirect = false, HandleCookies = true });

    [Fact]
    public async Task Aanzetten_alleen_door_de_beheerder_en_alleen_met_een_eigen_passkey()
    {
        var beheerder = await app.Gebruiker("Bart Zonder Passkey");
        await app.MaakBeheerder(beheerder);
        var kantoor = app.Dienst<KantoorDienst>();

        var zonder = await kantoor.ZetAlleenPasskeys(beheerder, true);
        Assert.Contains("Voeg eerst zelf een passkey toe", zonder.Fouten[0], StringComparison.Ordinal);

        await Passkeyhulp.GeefPasskey(app, beheerder);
        Assert.True((await kantoor.ZetAlleenPasskeys(beheerder, true)).IsGelukt);
        Assert.True(await kantoor.AlleenPasskeys());

        var ander = await app.Gebruiker("Olga Ondernemer");
        await Assert.ThrowsAsync<GeenToegangException>(() => kantoor.ZetAlleenPasskeys(ander, false));
    }

    [Fact]
    public async Task Met_een_passkey_geen_wachtwoord_en_code_meer()
    {
        var beheerder = await ZetAan("Bea Passkey");
        await app.Tweestap(beheerder);
        await Passkeyhulp.GeefPasskey(app, beheerder);
        using var client = NieuweClient();

        var antwoord = await Aanmelden.LogIn(client, await app.Email(beheerder), AdministratieFixture.Wachtwoord, "/");

        Assert.Equal(HttpStatusCode.OK, antwoord.StatusCode);
        Assert.Contains("Log in met je passkey.", await antwoord.Content.ReadAsStringAsync(), StringComparison.Ordinal);
        Assert.Equal(HttpStatusCode.Redirect, (await client.GetAsync(new Uri("/", UriKind.Relative))).StatusCode);
        Assert.Contains(await app.Dienst<AuditDienst>().Recent(), r => r.GebruikerId == beheerder.Id && r.Actie == AuditActies.WachtwoordGeweigerdPasskey);

        // Een verkeerd wachtwoord blijft gewoon een verkeerd wachtwoord (en telt mee voor de blokkade).
        var fout = await Aanmelden.LogIn(client, await app.Email(beheerder), "verkeerd-wachtwoord-1", "/");
        Assert.Contains("Onjuist e-mailadres of wachtwoord", await fout.Content.ReadAsStringAsync(), StringComparison.Ordinal);
    }

    [Fact]
    public async Task Een_kantoormedewerker_zonder_passkey_moet_er_eerst_een_toevoegen()
    {
        await ZetAan("Bob Aanzetter");
        var medewerker = await app.Gebruiker("Kees Kantoor");
        await Passkeyhulp.GeefRol(app, medewerker, Rollen.Kantoor);
        using var client = NieuweClient();

        var ingelogd = await Aanmelden.LogIn(client, await app.Email(medewerker), AdministratieFixture.Wachtwoord, "/");
        Assert.Equal("/", ingelogd.Doel());

        var start = await client.GetAsync(new Uri("/", UriKind.Relative));
        Assert.Equal("/account/beveiliging", start.Doel());
        Assert.Contains("Het kantoor logt alleen nog in met een passkey", await client.GetStringAsync(new Uri("/account/beveiliging", UriKind.Relative)), StringComparison.Ordinal);
    }

    [Fact]
    public async Task Een_ondernemer_merkt_er_niets_van()
    {
        await ZetAan("Ben Aanzetter");
        var ondernemer = await app.Gebruiker("Olaf Ondernemer");
        await Passkeyhulp.GeefPasskey(app, ondernemer);
        using var client = NieuweClient();

        Assert.Equal("/", (await Aanmelden.LogIn(client, await app.Email(ondernemer), AdministratieFixture.Wachtwoord, "/")).Doel());
        Assert.Equal(HttpStatusCode.OK, (await client.GetAsync(new Uri("/", UriKind.Relative))).StatusCode);
    }

    /// <summary>Een beheerder met een passkey zet "alleen passkeys" aan; hij wordt teruggegeven.</summary>
    private async Task<Uitvoerder> ZetAan(string naam)
    {
        var beheerder = await app.Gebruiker(naam);
        await app.MaakBeheerder(beheerder);
        await Passkeyhulp.GeefPasskey(app, beheerder);
        Assert.True((await app.Dienst<KantoorDienst>().ZetAlleenPasskeys(beheerder, true)).IsGelukt);
        return beheerder;
    }
}

/// <summary>Zolang "alleen passkeys" uit staat, logt ook een beheerder met een passkey in met wachtwoord en code.</summary>
public sealed class PasskeybeleidUitTests(AdministratieFixture app) : IClassFixture<AdministratieFixture>
{
    [Fact]
    public async Task Uit_gaat_inloggen_met_wachtwoord_en_code_gewoon()
    {
        var beheerder = await app.Gebruiker("Bas Gewoon");
        await app.MaakBeheerder(beheerder);
        var sleutel = await app.Tweestap(beheerder);
        await Passkeyhulp.GeefPasskey(app, beheerder);
        using var client = app.CreateClient(new WebApplicationFactoryClientOptions { AllowAutoRedirect = false, HandleCookies = true });

        Assert.False(await app.Dienst<KantoorDienst>().AlleenPasskeys());
        Assert.Equal("/", (await Aanmelden.LogInMetCode(client, await app.Email(beheerder), AdministratieFixture.Wachtwoord, sleutel, "/")).Doel());
    }
}
