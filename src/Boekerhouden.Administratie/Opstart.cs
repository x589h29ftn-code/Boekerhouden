using Boekerhouden.Administratie.Components;
using Boekerhouden.Administratie.Data;
using Boekerhouden.Administratie.Diensten;
using Boekerhouden.Administratie.Identiteit;
using Boekerhouden.Documenten;
using Microsoft.AspNetCore.Antiforgery;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Components.Authorization;
using Microsoft.AspNetCore.DataProtection;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection.Extensions;

namespace Boekerhouden.Administratie;

/// <summary>Configuratie van diensten en de request-pijplijn; gedeeld door Program en de integratietests.</summary>
public static partial class Opstart
{
    public const string Verbindingsnaam = "Administratie";

    /// <summary>
    /// Hoe groot een bericht van de browser naar de server mag zijn (de schermen via de server: de webapp, de
    /// kantoorserver en dus elke werkplek). Bij kiezen of slepen stuurt het bestandsveld naam, grootte en soort van alle
    /// bestanden in één bericht. Met de standaard van 32 KB is dat bij ±200 bestanden vol: de verbinding valt weg en er
    /// wordt niets ingelezen, zonder melding. Dit is ruim genoeg voor 250 bestanden met de langste namen (±250 KB;
    /// sleepvlak.js geeft er nooit meer tegelijk aan het veld), en nog steeds begrensd.
    /// </summary>
    public const int MaximumBericht = 512 * 1024;

    /// <summary>De webapp: de kern, plus inloggen met cookies, tweestapsverificatie en de schermen via de server.</summary>
    public static void ConfigureerDiensten(WebApplicationBuilder builder)
    {
        ArgumentNullException.ThrowIfNull(builder);
        var services = builder.Services;

        // Geen "Server: Kestrel" in elk antwoord: wie zoekt naar een lek in een bepaalde webserver, hoeft dat niet te weten.
        builder.WebHost.ConfigureKestrel(o => o.AddServerHeader = false);
        services.AddRazorComponents().AddInteractiveServerComponents().AddHubOptions(o => o.MaximumReceiveMessageSize = MaximumBericht);

        // Buiten het ontwikkelen gaan cookies alleen over https, en met "__Host-" ervoor: de browser neemt ze dan alleen
        // aan van precies deze site, dus een ander adres in hetzelfde domein kan er geen onderschuiven.
        var veilig = !builder.Environment.IsDevelopment();
        // X-Frame-Options en frame-ancestors zet Beveiligingsheaders zelf (strenger: DENY / 'none').
        services.AddAntiforgery(o =>
        {
            o.SuppressXFrameOptionsHeader = true;
            Verstrak(o.Cookie, "Boekerhouden.Formulier", veilig);
        });
        services.AddHsts(o => (o.MaxAge, o.IncludeSubDomains) = (TimeSpan.FromDays(365), true));
        services.AddCascadingAuthenticationState();
        services.AddScoped<Doorverwijzer>();
        services.AddScoped<AuthenticationStateProvider, HervaliderendeAuthenticatieStatus>();
        services.AddScoped<Microsoft.AspNetCore.Components.Server.Circuits.CircuitHandler, Sessieactiviteit>();

        var kantoorserver = Lokaal.Kantoorserver.Configureer(builder);
        var identiteit = ConfigureerKern(services, builder.Configuration, builder.Environment.IsDevelopment(), lokaal: false);
        identiteit.AddSignInManager<Identiteit.Aanmelder>();
        Identiteit.Inlogrem.Voegtoe(services);

        // De sleutels voor cookies en tokens staan in de database, zodat inloggen een herstart overleeft en de sleutels
        // niet als los bestand op de server rondslingeren; versleuteld met een certificaat of DPAPI, anders start een
        // server niet (Sleutelbescherming, beveiliging §4.7).
        var sleutels = services.AddDataProtection().PersistKeysToDbContext<AdministratieDbContext>();
        Identiteit.Sleutelbescherming.Bescherm(sleutels, builder.Configuration, builder.Environment.IsDevelopment());

        services.AddAuthentication(o =>
            {
                o.DefaultScheme = IdentityConstants.ApplicationScheme;
                o.DefaultSignInScheme = IdentityConstants.ExternalScheme;
            })
            .AddIdentityCookies();
        foreach (var stap in new[] { IdentityConstants.ExternalScheme, IdentityConstants.TwoFactorUserIdScheme, IdentityConstants.TwoFactorRememberMeScheme })
        {
            services.Configure<Microsoft.AspNetCore.Authentication.Cookies.CookieAuthenticationOptions>(stap, o => Verstrak(o.Cookie, stap, veilig));
        }

        services.ConfigureApplicationCookie(o =>
        {
            Verstrak(o.Cookie, "Boekerhouden.Administratie", veilig);
            // Kantoorserver: er is geen inlogpagina; een onbekende bezoeker ziet dat hij een gekoppelde werkplek nodig heeft.
            o.LoginPath = kantoorserver ? Lokaal.Kantoorserver.GeenWerkplek : "/inloggen";
            o.LogoutPath = "/account/uitloggen";
            o.AccessDeniedPath = "/geen-toegang";
            // Hoe lang een sessie echt duurt, bepaalt SessieDienst (Sessiegrenzen); het cookie gaat hoogstens zo lang mee.
            o.ExpireTimeSpan = TimeSpan.FromHours(12);
            o.SlidingExpiration = true;
            // Het moment van echt inloggen, voor het wijzigen van inlogmethoden (Inlogmoment, beveiliging §4.14).
            o.Events.OnSigningIn = Identiteit.Inlogmoment.ZetBijAanmelden;
            o.Events.OnValidatePrincipal = Identiteit.Stempelcontrole.Controleer;
            o.Events.OnRedirectToLogin = Identiteit.Stempelcontrole.NaarInloggen;
        });
        services.Configure<SecurityStampValidatorOptions>(o =>
        {
            o.ValidationInterval = TimeSpan.FromMinutes(1);
            o.OnRefreshingPrincipal = Identiteit.Stempelcontrole.HoudSessie;
        });

        // Het cookie controleert naast het stempel ook de werkplek van de sessie (kantoorserver).
        services.Replace(ServiceDescriptor.Scoped<ISecurityStampValidator, Identiteit.Stempelcontrole>());

        services.AddAuthorizationBuilder()
            .SetFallbackPolicy(new AuthorizationPolicyBuilder().RequireAuthenticatedUser().Build())
            .AddPolicy(Rollen.Beheerder, p => p.RequireRole(Rollen.Beheerder));
    }

    /// <summary>Een cookie alleen voor de server (niet voor scripts) en deze site, en buiten het ontwikkelen alleen over https.</summary>
    internal static void Verstrak(CookieBuilder cookie, string naam, bool veilig)
    {
        ArgumentNullException.ThrowIfNull(cookie);
        cookie.Name = veilig ? $"__Host-{naam}" : naam;
        cookie.Path = "/";
        cookie.Domain = null;
        cookie.HttpOnly = true;
        cookie.SameSite = SameSiteMode.Strict;
        cookie.SecurePolicy = veilig ? CookieSecurePolicy.Always : CookieSecurePolicy.SameAsRequest;
    }

    /// <summary>
    /// Wat de webapp en de Windows-app delen: de database, gebruikers en rollen (zonder inlogcookies), de diensten en de
    /// virusscan. <paramref name="lokaal"/> is de Windows-app op één pc: één gebruiker, zonder inloggen.
    /// </summary>
    public static IdentityBuilder ConfigureerKern(IServiceCollection services, IConfiguration configuratie, bool ontwikkeling, bool lokaal)
    {
        ArgumentNullException.ThrowIfNull(services);
        ArgumentNullException.ThrowIfNull(configuratie);
        // De Windows-app heeft geen host die de instellingen aanmeldt; de diensten vragen er wel om (Passkeybeleid).
        services.TryAddSingleton(configuratie);
        var kantoorserver = !lokaal && Lokaal.Kantoorserver.Aan(configuratie);
        services.AddSingleton(new Werkomgeving(lokaal, kantoorserver, kantoorserver ? configuratie["Kantoorserver:EigenWerkplek"] : null));

        var verbinding = configuratie.GetConnectionString(Verbindingsnaam)
                         ?? throw new InvalidOperationException($"Verbindingsgegevens '{Verbindingsnaam}' ontbreken in appsettings.json.");
        VoegDatabaseToe(services, verbinding);
        services.AddDataProtection().SetApplicationName("Boekerhouden.Administratie");

        var identiteit = services.AddIdentityCore<Gebruiker>(o =>
            {
                o.User.RequireUniqueEmail = true;
                // De lengte en hoe makkelijk het te raden is tellen (VeelgebruiktWachtwoordValidator), niet welke tekens.
                o.Password.RequiredLength = VeelgebruiktWachtwoordValidator.Minimum;
                o.Password.RequireDigit = false;
                o.Password.RequireLowercase = false;
                o.Password.RequireUppercase = false;
                o.Password.RequireNonAlphanumeric = false;
                o.Password.RequiredUniqueChars = 4;
                o.Lockout.MaxFailedAccessAttempts = 5;
                o.Lockout.DefaultLockoutTimeSpan = TimeSpan.FromMinutes(15);
                o.Lockout.AllowedForNewUsers = true;
                o.Stores.SchemaVersion = IdentitySchemaVersions.Version3;
            })
            .AddRoles<IdentityRole<Guid>>()
            .AddEntityFrameworkStores<AdministratieDbContext>()
            .AddDefaultTokenProviders()
            .AddTokenProvider<EenmaligeCode>(TokenOptions.DefaultAuthenticatorProvider)
            .AddErrorDescriber<NederlandseIdentityFoutmeldingen>()
            .AddPasswordValidator<VeelgebruiktWachtwoordValidator>()
            .AddClaimsPrincipalFactory<GebruikerClaimsFactory>();

        services.AddSingleton(TimeProvider.System);
        services.AddSingleton<AuditDienst>();
        services.AddSingleton<Inzagelog>();
        services.AddSingleton<GebruikerDienst>();
        services.AddSingleton(lokaal || kantoorserver ? Sessiegrenzen.Geen : Sessiegrenzen.Van(configuratie));
        services.AddSingleton<SessieDienst>();
        services.AddSingleton<ApparaatDienst>();
        services.AddSingleton<Toegang>();
        services.AddSingleton<AdministratieDienst>();
        services.AddSingleton<GrootboekDienst>();
        services.AddSingleton<BeveiligingDienst>();
        services.AddScoped<Identiteit.Passkeybeleid>();
        services.AddSingleton<InkoopDienst>();
        services.AddSingleton<VerkoopDienst>();
        services.AddSingleton<FactuuropmaakDienst>();
        services.AddSingleton<AbonnementDienst>();
        services.AddSingleton<VerkoopimportDienst>();
        services.AddSingleton<StapelDienst>();
        services.AddSingleton<BankDienst>();
        services.AddSingleton<AuditfileDienst>();
        services.AddSingleton<DashboardDienst>();
        services.AddSingleton<BtwDienst>();
        services.AddSingleton<InrichtingDienst>();
        services.AddSingleton<KantoorDienst>();
        services.AddSingleton<RgsDienst>();
        services.AddSingleton<OpenpostenDienst>();
        services.AddSingleton<OverzichtDienst>();
        services.AddSingleton<AansluitingDienst>();
        services.AddSingleton<PeriodeDienst>();
        services.AddSingleton<AfsluitDienst>();
        services.AddSingleton<InleesDienst>();
        services.AddSingleton<ActivaDienst>();
        services.AddSingleton<KostenplaatsDienst>();
        services.AddSingleton<BeginbalansDienst>();
        services.AddSingleton<ActivastaatDienst>();
        services.AddSingleton<ConceptDienst>();
        services.AddSingleton<BtwaangifteDienst>();
        services.AddSingleton<VpbDienst>();
        services.AddSingleton<LoonjournaalDienst>();
        services.AddSingleton<ZoekDienst>();
        services.AddSingleton<MeeneemDienst>();
        services.AddSingleton<KantooroverzichtDienst>();
        services.AddScoped<Meldingen>();
        services.AddScoped<Inleesvoortgang>();
        services.AddScoped<Bestandoverdracht>();
        services.AddScoped<Zijbalkstand>();
        services.Configure<Export.PdfOpties>(configuratie.GetSection("Pdf"));
        services.AddSingleton<Export.PdfDienst>();

        // Virusscan vóór het openen van elk document (besluit B3). Zonder instelling: op de server fail closed; in
        // ontwikkeling (zonder ClamAV) en in de Windows-app (eigen bestanden van de gebruiker, op één pc of gedeeld
        // met de collega's op kantoor) zonder scan.
        if (configuratie["Virusscan:Adres"] is { Length: > 0 } adres)
        {
            services.AddSingleton<IVirusscanner>(ClamAvScanner.Van(adres));
        }
        else if (!ontwikkeling && !lokaal && !kantoorserver)
        {
            services.AddSingleton<IVirusscanner, OntbrekendeVirusscanner>();
        }

        // Documenten van buiten opent de app nooit zelf, maar een apart, afgeschermd proces (beveiliging §4.15).
        Documentlezing.Voegtoe(services, configuratie);

        return identiteit;
    }

    /// <summary>
    /// PostgreSQL (de server op kantoor), of één SQLite-bestand als de verbinding met <c>Data Source=</c> begint (de
    /// Windows-app). SQLite heeft een eigen context met eigen migraties; de diensten zien gewoon een
    /// <see cref="AdministratieDbContext"/>.
    /// </summary>
    public static void VoegDatabaseToe(IServiceCollection services, string verbinding)
    {
        ArgumentNullException.ThrowIfNull(verbinding);
        if (IsSqlite(verbinding))
        {
            services.AddDbContextFactory<SqliteAdministratieDbContext>(o => o.UseSqlite(verbinding));
            services.AddSingleton<IDbContextFactory<AdministratieDbContext>, SqliteFabriek>();
            services.AddScoped<AdministratieDbContext>(sp => sp.GetRequiredService<SqliteAdministratieDbContext>());
        }
        else
        {
            // Row Level Security: de geopende administratie gaat met elke verbinding mee (Rijbeveiliging).
            services.AddDbContextFactory<AdministratieDbContext>(o => o.UseNpgsql(verbinding).AddInterceptors(new Rijbeveiliging()));
        }
    }

    public static bool IsSqlite(string verbinding) =>
        verbinding.TrimStart().StartsWith("Data Source=", StringComparison.OrdinalIgnoreCase);

    private sealed class SqliteFabriek(IDbContextFactory<SqliteAdministratieDbContext> sqlite) : IDbContextFactory<AdministratieDbContext>
    {
        public AdministratieDbContext CreateDbContext() => sqlite.CreateDbContext();
    }

    public static void ConfigureerPijplijn(WebApplication app)
    {
        ArgumentNullException.ThrowIfNull(app);
        // Achter een reverse proxy op dezelfde server (beveiliging §5): https en het IP-adres van de bezoeker, zodat
        // de cookie Secure wordt, HSTS werkt en de inlogrem per bezoeker telt. Alleen een proxy op loopback telt.
        app.UseForwardedHeaders(Identiteit.Inlogrem.Proxy());
        if (!app.Environment.IsDevelopment())
        {
            app.UseExceptionHandler("/fout", createScopeForErrors: true);
            app.UseHsts();
        }

        app.UseMiddleware<Beveiligingsheaders>();
        // Achtergebleven bestanden (.git, .env, .bak) nooit, en security.txt (Verborgenpaden, beveiliging §4.14).
        app.UseMiddleware<Identiteit.Verborgenpaden>();
        app.UseStatusCodePagesWithReExecute("/niet-gevonden", createScopeForStatusCodePages: true);
        var kantoorserver = app.Services.GetRequiredService<Werkomgeving>().Kantoorserver;
        app.UseRateLimiter();
        app.UseAuthentication();
        app.UseAuthorization();
        if (kantoorserver)
        {
            // Geen wachtwoorden: de pagina's om in te loggen, een wachtwoord te kiezen of tweestap in te stellen bestaan niet.
            app.Use(Lokaal.Kantoorserver.ZonderWachtwoordpaginas);
        }
        else
        {
            app.UseMiddleware<WachtwoordWijzigenVerplicht>();
            app.UseMiddleware<TweestapVerplicht>();
        }

        app.UseAntiforgery();

        app.MapStaticAssets().AllowAnonymous();
        app.MapRazorComponents<App>().AddInteractiveServerRenderMode(o => o.ContentSecurityFrameAncestorsPolicy = null);

        if (kantoorserver)
        {
            Lokaal.Kantoorserver.MapWerkplekken(app);
        }

        // Uitloggen; met "terug" (een pad binnen Sifer) daarna opnieuw inloggen en daarheen, bijv. om inlogmethoden te
        // wijzigen (Inlogmoment).
        app.MapPost("/account/uitloggen", async (SignInManager<Gebruiker> signIn, AuditDienst audit, HttpContext context) =>
        {
            if (context.User.Identity?.IsAuthenticated == true)
            {
                await audit.Log(context.User.AlsUitvoerder(), AuditActies.Uitgelogd);
            }

            await signIn.SignOutAsync();
            var terug = context.Request.HasFormContentType ? context.Request.Form["terug"].ToString() : "";
            return TypedResults.LocalRedirect(IsLokaalPad(terug) ? $"~/inloggen?ReturnUrl={Uri.EscapeDataString(terug)}" : "~/inloggen");
        });

        // Een ingelezen document bekijken: alleen voor leden, een PDF in de pdf-viewer van de browser (in een sandbox,
        // zonder scripts), al het andere als download (beveiliging §4.5).
        // Met ?beeld=1 (de viewer): wat er te bekijken is, bij een e-factuur de meegestuurde PDF.
        app.MapGet("/a/{administratie:guid}/documenten/{document:guid}", async (Guid administratie, Guid document, HttpContext context, InkoopDienst inkoop, Inzagelog inzage) =>
        {
            var wie = context.User.AlsUitvoerder();
            if (!await inzage.MagNogDocumenten(wie))
            {
                await inzage.Weiger(wie, administratie);
                return Results.StatusCode(StatusCodes.Status429TooManyRequests);
            }

            (byte[] Inhoud, string Inhoudstype, string Bestandsnaam)? bestand;
            try
            {
                bestand = await inkoop.Inhoud(wie, administratie, document);
                if (bestand is { } origineel && context.Request.Query.ContainsKey("beeld") && InkoopDienst.Beeldvan(origineel.Inhoud) is { } beeld)
                {
                    bestand = (beeld, "application/pdf", Path.ChangeExtension(origineel.Bestandsnaam, ".pdf"));
                }
            }
            catch (GeenToegangException)
            {
                bestand = null;
            }

            if (bestand is not { } b)
            {
                return Results.NotFound("Dit document bestaat niet of je hebt er geen toegang toe.");
            }

            await inzage.Verzoek(wie, administratie, document, b.Bestandsnaam, context.Request);

            var pdf = b.Inhoud.AsSpan(0, Math.Min(b.Inhoud.Length, 1024)).IndexOf("%PDF-"u8) >= 0;
            context.Response.Headers.ContentSecurityPolicy = "sandbox; default-src 'none'; object-src 'self'; style-src 'unsafe-inline'";
            return pdf
                ? Results.File(b.Inhoud, "application/pdf", enableRangeProcessing: true)
                : Results.File(b.Inhoud, "application/octet-stream", b.Bestandsnaam);
        });

        // De PDF van een stapel (voor de miniaturen bij het splitsen): alleen voor leden, als PDF in een sandbox.
        app.MapGet("/a/{administratie:guid}/stapels/{stapel:guid}", async (Guid administratie, Guid stapel, HttpContext context, StapelDienst stapels, Inzagelog inzage) =>
        {
            var wie = context.User.AlsUitvoerder();
            if (!await inzage.MagNogDocumenten(wie))
            {
                await inzage.Weiger(wie, administratie);
                return Results.StatusCode(StatusCodes.Status429TooManyRequests);
            }

            byte[]? inhoud;
            try
            {
                inhoud = await stapels.Inhoud(wie, administratie, stapel);
            }
            catch (GeenToegangException)
            {
                inhoud = null;
            }

            if (inhoud is null)
            {
                return Results.NotFound("Deze stapel bestaat niet of je hebt er geen toegang toe.");
            }

            await inzage.Verzoek(wie, administratie, stapel, "Stapel", context.Request);

            context.Response.Headers.ContentSecurityPolicy = "sandbox; default-src 'none'; object-src 'self'; style-src 'unsafe-inline'";
            return Results.File(inhoud, "application/pdf", enableRangeProcessing: true);
        });

        // Alles van een administratie downloaden (MeeneemDienst): een formulier op de pagina, geen adres om op te klikken,
        // en pas kort na het inloggen. De zip gaat rechtstreeks naar de browser, zonder kopie op de server.
        app.MapPost("/a/{administratie:guid}/downloaden/zip", async (Guid administratie, HttpContext context, MeeneemDienst meenemen, Werkomgeving omgeving, IAntiforgery antiforgery, ILoggerFactory logger) =>
        {
            if (!await antiforgery.IsRequestValidAsync(context))
            {
                return Results.BadRequest("Ongeldig verzoek.");
            }

            var pagina = $"~/a/{administratie}/downloaden";
            if (!omgeving.ZonderWachtwoord && !await Identiteit.Inlogmoment.IsRecent(context))
            {
                return Results.LocalRedirect($"{pagina}?opnieuw=1");
            }

            Uitkomst<Meeneembestand> begin;
            try
            {
                begin = await meenemen.Begin(context.User.AlsUitvoerder(), administratie);
            }
            catch (GeenToegangException)
            {
                return Results.NotFound("Deze administratie bestaat niet of je hebt er geen toegang toe.");
            }

            if (!begin.IsGelukt)
            {
                // De pagina zoekt zelf op waarom (Belet): een tekst in het adres zou iedereen kunnen verzinnen.
                return Results.LocalRedirect($"{pagina}?geweigerd=1");
            }

            using var bestand = begin.Waarde!;
            context.Response.ContentType = "application/zip";
            context.Response.Headers.ContentDisposition = new Microsoft.Net.Http.Headers.ContentDispositionHeaderValue("attachment") { FileNameStar = bestand.Bestandsnaam }.ToString();
            try
            {
                // Meteen beginnen: dan laat de browser direct zien dat de download loopt.
                await context.Response.StartAsync(context.RequestAborted);
                await bestand.Schrijf(context.Response.Body, stoppen: context.RequestAborted);
            }
            catch (Exception fout)
            {
                // De browser moet het zien als een mislukte download, niet als een korter bestand.
                if (fout is not OperationCanceledException)
                {
                    DownloadMislukt(logger.CreateLogger<MeeneemDienst>(), fout, administratie);
                }

                context.Abort();
            }

            return Results.Empty;
        });

        // Passkeys: de opties voor de browser (navigator.credentials.create/get). De uitdaging staat in een cookie;
        // het antwoord van de browser gaat met het formulier mee (Beveiliging en Inloggen).
        app.MapPost("/account/passkey/opties-nieuw", async (HttpContext context, UserManager<Gebruiker> users, SignInManager<Gebruiker> signIn, IAntiforgery antiforgery) =>
        {
            if (!await antiforgery.IsRequestValidAsync(context))
            {
                return Results.BadRequest("Ongeldig verzoek.");
            }

            var gebruiker = await users.GetUserAsync(context.User);
            if (gebruiker is null)
            {
                return Results.Unauthorized();
            }

            var opties = await signIn.MakePasskeyCreationOptionsAsync(new PasskeyUserEntity { Id = gebruiker.Id.ToString(), Name = gebruiker.Email!, DisplayName = gebruiker.Naam });
            return Results.Content(opties, "application/json");
        });
        app.MapPost("/account/passkey/opties-inloggen", async (HttpContext context, SignInManager<Gebruiker> signIn, IAntiforgery antiforgery) =>
        {
            if (!await antiforgery.IsRequestValidAsync(context))
            {
                return Results.BadRequest("Ongeldig verzoek.");
            }

            // Zonder gebruiker: de browser biedt de passkeys aan die bij deze site horen.
            var opties = await signIn.MakePasskeyRequestOptionsAsync(null);
            return Results.Content(opties, "application/json");
        }).AllowAnonymous();
    }

    /// <summary>
    /// De openstaande migraties, als systeemtaak: de rijbeveiliging geldt ook voor de eigenaar van de tabellen, en een
    /// migratie die gegevens bijwerkt zou anders niets doen, zonder fout (<see cref="Rijbeveiliging"/>).
    /// </summary>
    internal static async Task Migreer(AdministratieDbContext db)
    {
        db.Systeemtaak = true;
        try
        {
            if ((await db.Database.GetPendingMigrationsAsync()).Any())
            {
                await db.Database.MigrateAsync();
            }
        }
        finally
        {
            db.Systeemtaak = false;
        }
    }

    /// <summary>
    /// Werkt de database bij naar de laatste versie en zorgt dat de vaste rollen bestaan. Alleen als er een migratie
    /// openstaat: migreren zonder iets te doen kost bij elke start toch het slot en een vergelijking van het hele model
    /// met de migraties. Starten er twee tegelijk, dan wacht de tweede in het migreren op het slot en ziet dan dat alles
    /// al gedaan is.
    /// </summary>
    public static async Task InitialiseerDatabase(IServiceProvider services)
    {
        await using var scope = services.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<AdministratieDbContext>();
        await Migreer(db);
        await Identiteit.Sleutelbescherming.TrekIn(services, scope.ServiceProvider.GetRequiredService<IConfiguration>());

        var rollen = scope.ServiceProvider.GetRequiredService<RoleManager<IdentityRole<Guid>>>();
        foreach (var rol in Rollen.Alle)
        {
            if (!await rollen.RoleExistsAsync(rol))
            {
                await rollen.CreateAsync(new IdentityRole<Guid>(rol) { Id = Guid.NewGuid() });
            }
        }
    }

    [LoggerMessage(Level = LogLevel.Error, Message = "Downloaden van administratie {Administratie} mislukt; de verbinding is verbroken")]
    private static partial void DownloadMislukt(ILogger log, Exception fout, Guid administratie);

    /// <summary>Een pad binnen Sifer ("/account/beveiliging"), geen adres elders ("//elders.nl", "https://...").</summary>
    internal static bool IsLokaalPad(string? pad) =>
        !string.IsNullOrEmpty(pad) && pad[0] == '/' && (pad.Length == 1 || (pad[1] != '/' && pad[1] != '\\')) && !pad.Contains("://", StringComparison.Ordinal);
}
