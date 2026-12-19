using System.Net;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;

namespace Boekerhouden.App.Tests;

/// <summary>Start de voorbeeldhost met vooraf renderen, zodat elk scherm als HTML te lezen is.</summary>
public sealed class VoorbeeldFixture : WebApplicationFactory<Program>
{
    protected override void ConfigureWebHost(IWebHostBuilder builder)
    {
        ArgumentNullException.ThrowIfNull(builder);
        builder.UseEnvironment("Development");
        builder.UseSetting("Voorbeeld:Vooraf", "true");
    }
}

/// <summary>Elk scherm komt op, met de juiste titel en inhoud, per rol en werkwijze.</summary>
public sealed class SchermenTests(VoorbeeldFixture app) : IClassFixture<VoorbeeldFixture>
{
    private const string Schilder = "00000004-0001-0000-0000-000000000000";
    private const string Vastgoed = "00000002-0001-0000-0000-000000000000";
    private const string Lunchroom = "00000003-0001-0000-0000-000000000000";

    [Theory]
    [InlineData("welkom", "Sifer")]
    [InlineData("activeren", "Activatiecode")]
    [InlineData("activeren/beveiligen", "Wachtwoord en tweestap")]
    [InlineData("koppelen", "Sifer openen met Face ID")]
    [InlineData("vergrendeld", "Welkom terug")]
    [InlineData("overzicht", "Overzicht")]
    [InlineData("bank", "Bank")]
    [InlineData("bank?filter=zonder-bon", "Bouwmarkt De Hamer")]
    [InlineData("scannen", "Houd de bon in beeld")]
    [InlineData("scannen/versturen?paginas=2", "2 pagina&#x27;s versturen")]
    [InlineData("ingestuurd", "Ingestuurd")]
    [InlineData("ingestuurd/00000001-0003-0000-0000-000000000000", "Bakkersgroothandel Zuid")]
    [InlineData("berichten", "Te beantwoorden")]
    [InlineData("berichten/00000001-0004-0000-0000-000000000000", "Investering nieuwe oven")]
    [InlineData("berichten/nieuw", "Nieuwe vraag")]
    [InlineData("vraag/00000006-0002-0000-0000-000000000000", "Is deze laptop voor de zaak?")]
    [InlineData("meer", "Jan de Vries")]
    [InlineData("verkoopfacturen", "Verkoopfacturen")]
    [InlineData("verkoopfacturen/20260143", "Catering Van Dam")]
    [InlineData("openstaand", "Openstaand")]
    [InlineData("apparaten", "iPad van Jan")]
    [InlineData("overzicht?a=" + Schilder, "Schildersbedrijf Voorbeeld")]
    [InlineData("ingestuurd?a=" + Lunchroom, "Groothandel Vers")]
    public async Task Elk_scherm_komt_op(string adres, string verwacht)
    {
        using var client = app.CreateClient();
        var antwoord = await client.GetAsync(new Uri(adres, UriKind.Relative));
        var html = await antwoord.Content.ReadAsStringAsync();

        Assert.Equal(HttpStatusCode.OK, antwoord.StatusCode);
        Assert.Contains(verwacht, html, StringComparison.Ordinal);
        Assert.DoesNotContain("blazor-error-ui", html, StringComparison.Ordinal);
    }

    [Fact]
    public async Task Een_onbekend_adres_geeft_niet_gevonden()
    {
        using var client = app.CreateClient();
        var antwoord = await client.GetAsync(new Uri("bestaat-niet", UriKind.Relative));
        Assert.Equal(HttpStatusCode.NotFound, antwoord.StatusCode);
    }

    [Fact]
    public async Task Met_bank_staat_bank_in_de_tabbalk_bij_alleen_uploaden_ingestuurd()
    {
        using var client = app.CreateClient();
        var bank = await client.GetStringAsync(new Uri("overzicht", UriKind.Relative));
        var uploaden = await client.GetStringAsync(new Uri("overzicht?a=" + Schilder, UriKind.Relative));

        Assert.Contains("href=\"bank\"", bank, StringComparison.Ordinal);
        Assert.DoesNotContain("href=\"ingestuurd\" class=\"tab", bank, StringComparison.Ordinal);
        Assert.DoesNotContain("href=\"bank\"", uploaden, StringComparison.Ordinal);
        Assert.Contains("href=\"ingestuurd\" class=\"tab", uploaden, StringComparison.Ordinal);
    }

    [Fact]
    public async Task Bij_alleen_uploaden_alleen_inkoop_of_verkoop_en_een_opmerking()
    {
        using var client = app.CreateClient();
        var html = await client.GetStringAsync(new Uri("scannen/versturen?paginas=1&a=" + Schilder, UriKind.Relative));

        Assert.Contains(">Inkoop</button>", html, StringComparison.Ordinal);
        Assert.Contains(">Verkoop</button>", html, StringComparison.Ordinal);
        Assert.Contains("Opmerking", html, StringComparison.Ordinal);
        Assert.DoesNotContain("Betaald met", html, StringComparison.Ordinal);
    }

    [Fact]
    public async Task Alleen_inzien_ziet_de_bank_zonder_vegen()
    {
        using var client = app.CreateClient();
        var html = await client.GetStringAsync(new Uri("bank?a=" + Vastgoed, UriKind.Relative));

        Assert.Contains("Dakwerken Hoog", html, StringComparison.Ordinal);
        Assert.DoesNotContain("data-veeg=\"aan\"", html, StringComparison.Ordinal);
        Assert.DoesNotContain("data-veeg-rechts", html, StringComparison.Ordinal);
    }

    [Fact]
    public async Task Een_ondernemer_met_bank_kan_vegen_bij_een_betaling_zonder_bon()
    {
        using var client = app.CreateClient();
        var html = await client.GetStringAsync(new Uri("bank?filter=zonder-bon", UriKind.Relative));

        Assert.Contains("data-veeg=\"aan\"", html, StringComparison.Ordinal);
        Assert.Contains("data-veeg-rechts", html, StringComparison.Ordinal);
        Assert.Contains("Bon ontbreekt", html, StringComparison.Ordinal);
    }

    [Fact]
    public async Task Wie_alleen_aanlevert_heeft_geen_overzicht_en_geen_bank_in_de_tabbalk()
    {
        using var client = app.CreateClient();
        var html = await client.GetStringAsync(new Uri("ingestuurd?a=" + Lunchroom, UriKind.Relative));

        Assert.DoesNotContain("href=\"overzicht\" class=\"tab", html, StringComparison.Ordinal);
        Assert.DoesNotContain("href=\"bank\"", html, StringComparison.Ordinal);
        Assert.Contains("href=\"scannen\"", html, StringComparison.Ordinal);
    }
}
