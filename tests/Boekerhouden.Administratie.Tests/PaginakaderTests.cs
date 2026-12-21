using System.Security.Claims;
using Boekerhouden.Administratie.Components.Gedeeld;
using Boekerhouden.Administratie.Diensten;
using Microsoft.AspNetCore.Components;
using Microsoft.AspNetCore.Components.Authorization;
using Microsoft.AspNetCore.Components.Rendering;
using Microsoft.AspNetCore.Components.Routing;
using Microsoft.AspNetCore.Components.Web;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;

namespace Boekerhouden.Administratie.Tests;

/// <summary>
/// Het kader om elke pagina van een administratie: een pagina laadt haar gegevens één keer per bezoek (het laden begon
/// steeds opnieuw als de pagina zich tussendoor tekende), en bij het verder klikken staan de zijbalk en de titel er
/// meteen (het hele venster was even leeg). In de browser: <c>scripts/ui/beweging.js</c>.
/// </summary>
public sealed class PaginakaderTests(AdministratieFixture app) : IClassFixture<AdministratieFixture>
{
    [Fact]
    public async Task Een_pagina_laadt_haar_gegevens_een_keer()
    {
        var wie = await app.Beheerder();
        var id = await app.Administratie("Kader Voorbeeld B.V.");
        await using var venster = new Venster(app, wie, id);

        var geladen = 0;
        var html = await venster.Toon("Journaal", "/journaal", async () =>
        {
            geladen++;
            await Task.Delay(20);
            await Task.Delay(20);
        });

        Assert.Equal(1, geladen);
        Assert.Contains("de inhoud van Journaal", html, StringComparison.Ordinal);
        Assert.DoesNotContain("laadschets", html, StringComparison.Ordinal);
        Assert.DoesNotContain("aria-busy", html, StringComparison.Ordinal);
    }

    [Fact]
    public async Task Bij_verder_klikken_staan_de_zijbalk_en_de_titel_er_meteen_en_de_inhoud_na_het_laden()
    {
        var wie = await app.Beheerder();
        var id = await app.Administratie("Kader Vervolg B.V.");
        await using var venster = new Venster(app, wie, id);

        await venster.Toon("Journaal", "/journaal", () => Task.CompletedTask);

        var tweede = await venster.Begin("Relaties", "/relaties");
        Assert.Contains("Kader Vervolg B.V.", tweede.Direct, StringComparison.Ordinal);
        Assert.Contains("class=\"zijmenu\"", tweede.Direct, StringComparison.Ordinal);
        Assert.Contains("aria-busy=\"true\"", tweede.Direct, StringComparison.Ordinal);
        // De knoppen en de inhoud pas na de controle en het laden: die rekenen op geladen gegevens.
        Assert.DoesNotContain("de knoppen van", tweede.Direct, StringComparison.Ordinal);
        Assert.DoesNotContain("de inhoud van", tweede.Direct, StringComparison.Ordinal);
        var html = await tweede.Klaar;
        Assert.Contains("de knoppen van Relaties", html, StringComparison.Ordinal);
        Assert.Contains("de inhoud van Relaties", html, StringComparison.Ordinal);
    }

    [Fact]
    public async Task Zonder_toegang_blijft_er_niets_staan_van_de_vorige_pagina()
    {
        var beheerder = await app.Beheerder();
        var id = await app.Administratie("Kader Gesloten B.V.");
        var wie = await app.Gebruiker("Kim Kader");
        var beheer = app.Dienst<AdministratieDienst>();
        Assert.True((await beheer.ZetLid(id, wie.Id!.Value, Data.Lidmaatschapsrol.Ondernemer, beheerder)).IsGelukt);
        await using var venster = new Venster(app, wie, id);
        Assert.Contains("de inhoud van Journaal", await venster.Toon("Journaal", "/journaal", () => Task.CompletedTask), StringComparison.Ordinal);

        Assert.True((await beheer.VerwijderLid(id, wie.Id.Value, beheerder)).IsGelukt);
        var geladen = 0;
        var html = await venster.Toon("Relaties", "/relaties", () =>
        {
            geladen++;
            return Task.CompletedTask;
        });

        Assert.Equal(0, geladen);
        Assert.Contains("je hebt er geen toegang toe", html, StringComparison.Ordinal);
        Assert.DoesNotContain("zijmenu", html, StringComparison.Ordinal);
        // En ook daarna niet meer vooraf.
        Assert.DoesNotContain("Kader Gesloten", (await venster.Begin("Journaal", "/journaal")).Direct, StringComparison.Ordinal);
    }

    [Fact]
    public void Wat_vooraf_getoond_wordt_is_van_deze_gebruiker_en_deze_administratie()
    {
        var stand = new Zijbalkstand();
        var (wie, ander) = (new Uitvoerder(Guid.NewGuid(), "Bea"), new Uitvoerder(Guid.NewGuid(), "Kim"));
        var kop = new AdministratieKop(Guid.NewGuid(), "Voorbeeld B.V.", Boekhouding.Grootboek.Ondernemingsvorm.BV, null, null, Data.Lidmaatschapsrol.Kantoor);
        Assert.Null(stand.Vorige(wie, kop.Id));

        stand.Onthoud(wie, kop, null);
        Assert.Equal(kop, stand.Vorige(wie, kop.Id)?.Kop);
        Assert.Null(stand.Vorige(ander, kop.Id));
        Assert.Null(stand.Vorige(wie, Guid.NewGuid()));

        stand.Vergeet();
        Assert.Null(stand.Vorige(wie, kop.Id));
    }

    /// <summary>Eén venster van één gebruiker (één scope, zoals een circuit) waarin pagina's na elkaar opengaan.</summary>
    private sealed class Venster : IAsyncDisposable
    {
        private readonly AsyncServiceScope scope;
        private readonly HtmlRenderer renderer;
        private readonly Task<AuthenticationState> wie;
        private readonly Guid id;

        public Venster(AdministratieFixture app, Uitvoerder wie, Guid id)
        {
            this.id = id;
            scope = app.Services.CreateAsyncScope();
            ((IHostEnvironmentNavigationManager)scope.ServiceProvider.GetRequiredService<NavigationManager>()).Initialize("http://localhost/", $"http://localhost/a/{id}");
            renderer = new HtmlRenderer(scope.ServiceProvider, scope.ServiceProvider.GetRequiredService<ILoggerFactory>());
            this.wie = Task.FromResult(new AuthenticationState(new ClaimsPrincipal(new ClaimsIdentity([new Claim(ClaimTypes.NameIdentifier, wie.Id!.Value.ToString())], "proef"))));
        }

        /// <summary>Wat er staat vóór het laden, en (als het klaar is) daarna.</summary>
        public Task<(string Direct, Task<string> Klaar)> Begin(string titel, string pad, Func<Task>? laad = null) => renderer.Dispatcher.InvokeAsync(() =>
        {
            var pagina = renderer.BeginRenderingComponent<Proefpagina>(ParameterView.FromDictionary(new Dictionary<string, object?>
            {
                [nameof(Proefpagina.Id)] = id,
                [nameof(Proefpagina.Wie)] = wie,
                [nameof(Proefpagina.Titel)] = titel,
                [nameof(Proefpagina.Pad)] = pad,
                [nameof(Proefpagina.Laad)] = laad ?? (async () => await Task.Delay(10)),
            }));
            var direct = pagina.ToHtmlString();
            return (direct, renderer.Dispatcher.InvokeAsync(async () =>
            {
                await pagina.QuiescenceTask;
                return pagina.ToHtmlString();
            }));
        });

        public async Task<string> Toon(string titel, string pad, Func<Task> laad) => await (await Begin(titel, pad, laad)).Klaar;

        public async ValueTask DisposeAsync()
        {
            await renderer.DisposeAsync();
            await scope.DisposeAsync();
        }
    }

    /// <summary>Een pagina zoals de echte: het kader eromheen, laden in BijOpenen, en tekenen terwijl er geladen wordt.</summary>
    private sealed class Proefpagina : ComponentBase
    {
        [Parameter]
        public Guid Id { get; set; }

        [Parameter]
        public Task<AuthenticationState> Wie { get; set; } = default!;

        [Parameter]
        public string Titel { get; set; } = "";

        [Parameter]
        public string Pad { get; set; } = "";

        [Parameter]
        public Func<Task> Laad { get; set; } = () => Task.CompletedTask;

        protected override void BuildRenderTree(RenderTreeBuilder builder)
        {
            builder.OpenComponent<CascadingValue<Task<AuthenticationState>>>(0);
            builder.AddComponentParameter(1, "Value", Wie);
            builder.AddComponentParameter(2, "ChildContent", (RenderFragment)(kader =>
            {
                kader.OpenComponent<AdministratieKader>(0);
                kader.AddComponentParameter(1, nameof(AdministratieKader.Id), Id);
                kader.AddComponentParameter(2, nameof(AdministratieKader.Titel), Titel);
                kader.AddComponentParameter(3, nameof(AdministratieKader.Actief), Pad);
                kader.AddComponentParameter(4, nameof(AdministratieKader.BijOpenen), EventCallback.Factory.Create<Geopend>(this, _ => Laad()));
                kader.AddComponentParameter(5, nameof(AdministratieKader.Acties), (RenderFragment)(b => b.AddContent(0, $"de knoppen van {Titel}")));
                kader.AddComponentParameter(6, nameof(AdministratieKader.ChildContent), (RenderFragment<AdministratieKop>)(_ => b => b.AddContent(0, $"de inhoud van {Titel}")));
                kader.CloseComponent();
            }));
            builder.CloseComponent();
        }
    }
}
