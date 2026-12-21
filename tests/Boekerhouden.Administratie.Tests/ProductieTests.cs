using System.Net;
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
