using System.Net;
using System.Security.Cryptography;
using System.Security.Cryptography.X509Certificates;
using Boekerhouden.Administratie.Identiteit;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;

namespace Boekerhouden.Administratie.Tests;

/// <summary>
/// Productie dicht (beveiliging §4.14): achtergebleven bestanden (.git, .env, .bak) geven altijd "niet gevonden", nog
/// vóór het inloggen; security.txt alleen als er een meldadres is ingesteld.
/// </summary>
public sealed class ProductieTests(AdministratieFixture app) : IClassFixture<AdministratieFixture>
{
    [Theory]
    [InlineData("/.git/config")]
    [InlineData("/.env")]
    [InlineData("/.aws/credentials")]
    [InlineData("/backup.sql")]
    [InlineData("/appsettings.json.bak")]
    [InlineData("/web.config")]
    [InlineData("/sleutels/server.pfx")]
    public async Task Achtergebleven_bestanden_zijn_er_nooit(string pad)
    {
        using var client = app.CreateClient(new WebApplicationFactoryClientOptions { AllowAutoRedirect = false });

        var antwoord = await client.GetAsync(new Uri(pad, UriKind.Relative));

        Assert.Equal(HttpStatusCode.NotFound, antwoord.StatusCode);
        Assert.Equal("nosniff", antwoord.Headers.GetValues("X-Content-Type-Options").Single());
    }

    [Theory]
    [InlineData("/inloggen", HttpStatusCode.OK)]
    [InlineData("/administratie.css", HttpStatusCode.OK)]
    [InlineData("/", HttpStatusCode.Redirect)]
    public async Task De_app_zelf_werkt_gewoon(string pad, HttpStatusCode verwacht)
    {
        await app.Beheerder();
        using var client = app.CreateClient(new WebApplicationFactoryClientOptions { AllowAutoRedirect = false });

        Assert.Equal(verwacht, (await client.GetAsync(new Uri(pad, UriKind.Relative))).StatusCode);
    }

    [Fact]
    public async Task Zonder_meldadres_geen_security_txt()
    {
        using var client = app.CreateClient(new WebApplicationFactoryClientOptions { AllowAutoRedirect = false });

        Assert.Equal(HttpStatusCode.NotFound, (await client.GetAsync(new Uri(Verborgenpaden.SecurityTxt, UriKind.Relative))).StatusCode);
    }

    [Theory]
    [InlineData("/.well-known/security.txt", false)]
    [InlineData("/_framework/blazor.web.js", false)]
    [InlineData("/lib/pdfjs/pdf.mjs", false)]
    [InlineData("/b/.hidden/x", true)]
    [InlineData("/a/00000000-0000-0000-0000-000000000001/relaties/KLANT.OLD", false)]
    [InlineData("/a/00000000-0000-0000-0000-000000000001/boeking/MEM/.2025-001", false)]
    [InlineData("/db.sqlite~", true)]
    public void Verborgen_paden(string pad, bool verborgen) => Assert.Equal(verborgen, Verborgenpaden.IsVerborgen(pad));
}

/// <summary>De app met een meldadres voor lekken.</summary>
public sealed class MeldadresFixture : AdministratieFixture
{
    protected override void ConfigureWebHost(IWebHostBuilder builder)
    {
        base.ConfigureWebHost(builder);
        builder.UseSetting("Beveiliging:Meldadres", "mailto:security@kantoor.test");
    }
}

/// <summary>security.txt (RFC 9116) met het meldadres, een verloopdatum en de talen.</summary>
public sealed class SecurityTxtTests(MeldadresFixture app) : IClassFixture<MeldadresFixture>
{
    [Fact]
    public async Task Met_meldadres_staat_security_txt_er_zonder_inloggen()
    {
        using var client = app.CreateClient(new WebApplicationFactoryClientOptions { AllowAutoRedirect = false });

        var antwoord = await client.GetAsync(new Uri(Verborgenpaden.SecurityTxt, UriKind.Relative));
        var tekst = await antwoord.Content.ReadAsStringAsync();

        Assert.Equal(HttpStatusCode.OK, antwoord.StatusCode);
        Assert.Equal("text/plain", antwoord.Content.Headers.ContentType?.MediaType);
        Assert.Contains("Contact: mailto:security@kantoor.test", tekst, StringComparison.Ordinal);
        Assert.Matches(@"Expires: \d{4}-\d{2}-\d{2}T00:00:00Z", tekst);
        Assert.Contains("Preferred-Languages: nl, en", tekst, StringComparison.Ordinal);
    }
}

/// <summary>De app zoals op de server: omgeving Production, met een certificaat voor de sleutels (beveiliging §4.7).</summary>
public sealed class ProductieFixture : AdministratieFixture
{
    private readonly string certificaat = Path.Combine(Path.GetTempPath(), $"sifer-sleutels-{Guid.NewGuid():N}.pfx");

    protected override void ConfigureWebHost(IWebHostBuilder builder)
    {
        base.ConfigureWebHost(builder);
        using var rsa = RSA.Create(2048);
        var aanvraag = new CertificateRequest("CN=Sifer sleutels proef", rsa, HashAlgorithmName.SHA256, RSASignaturePadding.Pkcs1);
        using var eigen = aanvraag.CreateSelfSigned(DateTimeOffset.UtcNow.AddDays(-1), DateTimeOffset.UtcNow.AddYears(1));
        File.WriteAllBytes(certificaat, eigen.Export(X509ContentType.Pfx, "proef"));
        builder.UseEnvironment("Production");
        builder.UseSetting("Sleutels:Certificaat", certificaat);
        builder.UseSetting("Sleutels:Wachtwoord", "proef");
    }

    protected override void Dispose(bool disposing)
    {
        base.Dispose(disposing);
        File.Delete(certificaat);
    }
}

/// <summary>Cookies en headers op de server: alleen over https, niet voor andere (sub)domeinen, en niets in de cache.</summary>
public sealed class ProductiecookieTests(ProductieFixture app) : IClassFixture<ProductieFixture>
{
    private HttpClient Client() => app.CreateClient(new WebApplicationFactoryClientOptions
    {
        // HSTS slaat localhost over; daarom een echte naam.
        BaseAddress = new Uri("https://sifer.kantoor.test"),
        AllowAutoRedirect = false,
    });

    [Fact]
    public async Task Elke_cookie_is_van_deze_server_alleen_en_gaat_alleen_over_https()
    {
        await app.Beheerder();
        using var client = Client();

        var inlogscherm = await client.GetAsync(new Uri("/inloggen", UriKind.Relative));
        var ingelogd = await app.LogIn(client, await app.Beheerder());

        var cookies = Cookies(inlogscherm).Concat(Cookies(ingelogd)).Where(c => !c.Contains("expires=Thu, 01 Jan 1970", StringComparison.OrdinalIgnoreCase)).ToList();
        Assert.True(cookies.Count >= 2, string.Join(" | ", cookies));
        Assert.All(cookies, c =>
        {
            Assert.StartsWith("__Host-", c, StringComparison.Ordinal);
            Assert.Contains("; secure", c, StringComparison.OrdinalIgnoreCase);
            Assert.Contains("; httponly", c, StringComparison.OrdinalIgnoreCase);
            Assert.Contains("; samesite=", c, StringComparison.OrdinalIgnoreCase);
            Assert.Contains("; path=/", c, StringComparison.OrdinalIgnoreCase);
            Assert.DoesNotContain("domain=", c, StringComparison.OrdinalIgnoreCase);
        });
    }

    [Fact]
    public async Task Een_jaar_alleen_https_en_schermen_niet_in_de_cache()
    {
        await app.Beheerder();
        using var client = Client();

        var antwoord = await client.GetAsync(new Uri("/inloggen", UriKind.Relative));

        Assert.Contains("max-age=31536000", antwoord.Headers.GetValues("Strict-Transport-Security").Single(), StringComparison.Ordinal);
        Assert.True(antwoord.Headers.CacheControl?.NoStore);
        Assert.Equal("same-origin", antwoord.Headers.GetValues("Cross-Origin-Resource-Policy").Single());

        // De vormgeving mag wel in de cache: die is voor iedereen gelijk.
        var opmaak = await client.GetAsync(new Uri("/administratie.css", UriKind.Relative));
        Assert.NotEqual(true, opmaak.Headers.CacheControl?.NoStore);
    }

    private static IEnumerable<string> Cookies(HttpResponseMessage antwoord) =>
        antwoord.Headers.TryGetValues("Set-Cookie", out var waarden) ? waarden : [];
}
