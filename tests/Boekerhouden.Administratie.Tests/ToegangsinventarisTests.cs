using System.Net;
using System.Reflection;
using Boekerhouden.Administratie.Components;
using Boekerhouden.Administratie.Diensten;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Components;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.AspNetCore.Routing;
using Microsoft.AspNetCore.StaticAssets;
using Microsoft.Extensions.DependencyInjection;

namespace Boekerhouden.Administratie.Tests;

/// <summary>
/// Elke pagina en elk adres op een rij (beveiliging §4.2): wat zonder inloggen te bereiken is staat hier vast, en elke
/// pagina van een administratie weigert wie er geen lid van is. Een nieuwe pagina valt vanzelf onder deze tests.
/// </summary>
public sealed class ToegangsinventarisTests(AdministratieFixture app) : IClassFixture<AdministratieFixture>
{
    private const string Geheim = "Geheime Voorbeeld Holding B.V.";

    [Fact]
    public void Zonder_inloggen_alleen_wat_hier_staat()
    {
        var open = app.Services.GetRequiredService<EndpointDataSource>().Endpoints.OfType<RouteEndpoint>()
            .Where(e => e.Metadata.GetMetadata<IAllowAnonymous>() is not null && e.Metadata.GetMetadata<StaticAssetDescriptor>() is null)
            .Select(e => "/" + e.RoutePattern.RawText!.TrimStart('/')).Distinct().Order(StringComparer.Ordinal);

        Assert.Equal(
            ["/account/passkey/opties-inloggen", "/eerste-gebruiker", "/fout", "/geblokkeerd", "/inloggen", "/inloggen/tweede-stap", "/werkplek-nodig"],
            open);
    }

    [Fact]
    public async Task Elke_pagina_van_een_administratie_weigert_wie_geen_lid_is()
    {
        var id = await app.Administratie(Geheim);
        var paden = Paginas().Where(p => p.StartsWith("/a/{", StringComparison.Ordinal)).Select(p => Vul(p, id)).ToList();
        Assert.True(paden.Count > 40, $"{paden.Count} pagina's");
        using var lid = Client();
        await app.LogIn(lid, await app.Beheerder());
        using var buiten = Client();
        await app.LogIn(buiten, await app.Gebruiker("Bram Buiten"));

        // De proef op de som: het lid ziet de naam wel.
        Assert.Contains(Geheim, await lid.GetStringAsync(new Uri($"/a/{id}", UriKind.Relative)), StringComparison.Ordinal);
        foreach (var pad in paden)
        {
            var antwoord = await buiten.GetAsync(new Uri(pad, UriKind.Relative));
            var tekst = WebUtility.HtmlDecode(await antwoord.Content.ReadAsStringAsync());
            Assert.True((int)antwoord.StatusCode < 500, $"{pad}: {antwoord.StatusCode}");
            Assert.False(tekst.Contains(Geheim, StringComparison.Ordinal), $"{pad} toont de naam aan een buitenstaander");
        }

        // En het staat één keer in het log, niet bij elke pagina opnieuw.
        Assert.Single(await app.Dienst<AuditDienst>().Recent(), r => r.Actie == AuditActies.ToegangGeweigerd && r.Onderwerp == id.ToString());
    }

    [Fact]
    public async Task Elke_pagina_van_Beheer_is_alleen_voor_de_beheerder()
    {
        await app.Beheerder();
        using var client = Client();
        await app.LogIn(client, await app.Gebruiker("Gijs Gewoon"));
        var paden = Paginas().Where(p => p.StartsWith("/beheer", StringComparison.Ordinal)).ToList();
        Assert.True(paden.Count >= 5, $"{paden.Count} pagina's");

        foreach (var pad in paden)
        {
            Assert.StartsWith("/geen-toegang", (await client.GetAsync(new Uri(pad, UriKind.Relative))).Doel() ?? pad, StringComparison.Ordinal);
        }

        await client.GetAsync(new Uri("/geen-toegang?ReturnUrl=%2Fbeheer%2Fgebruikers", UriKind.Relative));
        Assert.Contains(await app.Dienst<AuditDienst>().Recent(), r => r.Gebruiker == "Gijs Gewoon" && r.Actie == AuditActies.ToegangGeweigerd && r.Onderwerp == "/beheer/gebruikers");
    }

    private HttpClient Client() => app.CreateClient(new WebApplicationFactoryClientOptions { AllowAutoRedirect = false, HandleCookies = true });

    private static IEnumerable<string> Paginas() =>
        typeof(App).Assembly.GetTypes().SelectMany(t => t.GetCustomAttributes<RouteAttribute>()).Select(r => r.Template);

    /// <summary>Vult de parameters: de echte administratie, en verder een id of een tekst die nergens bij hoort.</summary>
    private static string Vul(string sjabloon, Guid administratie)
    {
        var delen = sjabloon.Split('/').Select((deel, i) => i == 2 ? administratie.ToString()
            : !deel.StartsWith('{') ? deel
            : deel.Contains(":guid", StringComparison.Ordinal) ? Guid.NewGuid().ToString()
            : deel.Contains(":int", StringComparison.Ordinal) ? "2026" : "x");
        return string.Join('/', delen);
    }
}
