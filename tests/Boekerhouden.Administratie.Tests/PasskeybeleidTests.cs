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
        Assert.Contains("Kees Kantoor", await app.Dienst<KantoorDienst>().ZonderPasskey());
        using var client = NieuweClient();

        // Met alleen een wachtwoord niet: wie dat afkijkt, zou zijn eigen passkey kunnen toevoegen.
        var alleenWachtwoord = await Aanmelden.LogIn(client, await app.Email(medewerker), AdministratieFixture.Wachtwoord, "/");
        Assert.Contains("Vraag een beheerder om je toegang te herstellen", await alleenWachtwoord.Content.ReadAsStringAsync(), StringComparison.Ordinal);

        // Met wachtwoord en code nog wel.
        var sleutel = await app.Tweestap(medewerker);
        var ingelogd = await Aanmelden.LogInMetCode(client, await app.Email(medewerker), AdministratieFixture.Wachtwoord, sleutel, "/");
        Assert.Equal("/", ingelogd.Doel());

        // Ook niet via een pagina met een punt in het adres: dat is geen statisch bestand.
        var id = await app.Administratie("Omweg met punt BV");
        foreach (var pad in new[] { $"/a/{id}/relaties", $"/a/{id}/relaties/x.y", $"/a/{id}/instellingen/x.y" })
        {
            Assert.Equal("/account/beveiliging", (await client.GetAsync(new Uri(pad, UriKind.Relative))).Doel());
        }

        Assert.Equal(HttpStatusCode.OK, (await client.GetAsync(new Uri("/administratie.css", UriKind.Relative))).StatusCode);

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

    [Fact]
    public async Task De_laatste_passkey_weghalen_zet_het_wachtwoord_niet_weer_open()
    {
        var beheerder = await ZetAan("Lars Laatste");
        var dienst = app.Dienst<BeveiligingDienst>();
        var eerste = Assert.Single(await dienst.Passkeys(beheerder.Id!.Value));

        var geweigerd = await dienst.VerwijderPasskey(beheerder.Id.Value, eerste.Id);
        Assert.Contains("Voeg eerst een andere toe", geweigerd.Fouten[0], StringComparison.Ordinal);

        await Passkeyhulp.GeefPasskey(app, beheerder);
        Assert.True((await dienst.VerwijderPasskey(beheerder.Id.Value, eerste.Id)).IsGelukt);
    }

    [Fact]
    public async Task Wie_zijn_passkey_kwijt_is_komt_er_na_herstel_door_een_beheerder_weer_in()
    {
        var beheerder = await ZetAan("Hanna Helpdesk");
        var medewerker = await app.Gebruiker("Kwint Kwijt");
        await Passkeyhulp.GeefRol(app, medewerker, Rollen.Kantoor);
        await app.Tweestap(medewerker);
        await Passkeyhulp.GeefPasskey(app, medewerker);
        var gebruikers = app.Dienst<GebruikerDienst>();

        // Alleen een beheerder, alleen met zijn eigen wachtwoord, en niet voor zichzelf.
        await Assert.ThrowsAsync<GeenToegangException>(() => gebruikers.HerstelToegang(beheerder.Id!.Value, AdministratieFixture.Wachtwoord, medewerker));
        Assert.False((await gebruikers.HerstelToegang(medewerker.Id!.Value, "verkeerd", beheerder)).IsGelukt);
        Assert.False((await gebruikers.HerstelToegang(beheerder.Id!.Value, AdministratieFixture.Wachtwoord, beheerder)).IsGelukt);
        Assert.Single(await app.Dienst<BeveiligingDienst>().Passkeys(medewerker.Id.Value));

        var hersteld = await gebruikers.HerstelToegang(medewerker.Id.Value, AdministratieFixture.Wachtwoord, beheerder);

        Assert.True(hersteld.IsGelukt, string.Join("; ", hersteld.Fouten));
        Assert.Empty(await app.Dienst<BeveiligingDienst>().Passkeys(medewerker.Id.Value));
        Assert.False((await app.Dienst<BeveiligingDienst>().Authenticator(medewerker.Id.Value)).Aan);
        Assert.Contains(await app.Dienst<BeveiligingDienst>().Wijzigingen(medewerker.Id.Value), w => w.Actie == AuditActies.ToegangHersteld);
        using var client = NieuweClient();
        Assert.Contains("Onjuist", await (await Aanmelden.LogIn(client, await app.Email(medewerker), AdministratieFixture.Wachtwoord, "/")).Content.ReadAsStringAsync(), StringComparison.Ordinal);
        Assert.Equal(Identiteit.WachtwoordWijzigenVerplicht.Pad, (await Aanmelden.LogIn(client, await app.Email(medewerker), hersteld.Waarde!, "/")).Doel());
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

/// <summary>De app met de nooduitgang aan: iemand die bij de server kan, zette "alleen passkeys" buiten Sifer om uit.</summary>
public sealed class NooduitgangFixture : AdministratieFixture
{
    protected override void ConfigureWebHost(Microsoft.AspNetCore.Hosting.IWebHostBuilder builder)
    {
        base.ConfigureWebHost(builder);
        builder.UseSetting(Identiteit.Passkeybeleid.Nooduitgang, "true");
    }
}

/// <summary>De enige beheerder is zijn passkey kwijt: met de nooduitgang op de server kan hij weer met wachtwoord en code in.</summary>
public sealed class NooduitgangTests(NooduitgangFixture app) : IClassFixture<NooduitgangFixture>
{
    [Fact]
    public async Task Met_de_nooduitgang_werkt_wachtwoord_en_code_weer()
    {
        var beheerder = await app.Gebruiker("Enno Enige");
        await app.MaakBeheerder(beheerder);
        var sleutel = await app.Tweestap(beheerder);
        await Passkeyhulp.GeefPasskey(app, beheerder);
        Assert.True((await app.Dienst<KantoorDienst>().ZetAlleenPasskeys(beheerder, true)).IsGelukt);
        using var client = app.CreateClient(new WebApplicationFactoryClientOptions { AllowAutoRedirect = false, HandleCookies = true });

        Assert.Equal("/", (await Aanmelden.LogInMetCode(client, await app.Email(beheerder), AdministratieFixture.Wachtwoord, sleutel, "/")).Doel());
    }
}
