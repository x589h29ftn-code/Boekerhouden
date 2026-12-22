using System.Security.Claims;
using Boekerhouden.Administratie.Data;
using Boekerhouden.Administratie.Diensten;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Authentication.Cookies;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.WebUtilities;
using Microsoft.Extensions.Options;

namespace Boekerhouden.Administratie.Identiteit;

/// <summary>
/// De controle van het inlogcookie (elke minuut, zie <see cref="SecurityStampValidatorOptions.ValidationInterval"/>):
/// het stempel van de gebruiker, of zijn sessie nog geldt (<see cref="SessieDienst"/>), en op de kantoorserver ook of de werkplek van de sessie nog aan hem
/// gekoppeld is (<see cref="ApparaatDienst.HoortBijWerkplek"/>). Zo niet, dan vervalt het cookie en stuurt de app de
/// werkplek naar "niet gekoppeld"; een open scherm controleert hetzelfde (<see cref="HervaliderendeAuthenticatieStatus"/>).
/// </summary>
public sealed class Stempelcontrole(
        IOptions<SecurityStampValidatorOptions> opties,
        SignInManager<Gebruiker> aanmelder,
        ILoggerFactory logger,
        ApparaatDienst apparaten,
        SessieDienst sessies,
        IHttpContextAccessor verzoek)
    : SecurityStampValidator<Gebruiker>(opties, aanmelder, logger)
{
    /// <summary>Waarom deze sessie eindigde, voor de melding op de inlogpagina (<see cref="HttpContext.Items"/>).</summary>
    public const string Reden = "sessie-einde";

    /// <summary>De reden in het adres van de inlogpagina, na het doorverwijzen.</summary>
    public const string Einde = "einde";

    /// <summary>
    /// Bij elk verzoek: een beëindigde sessie vervalt meteen (niet pas na een minuut), en een cookie dat ineens van een
    /// andere plek komt ook (<see cref="Sessieplek"/>). Daarna de gewone controle van het stempel. Een verzoek telt als
    /// handeling van de gebruiker, behalve de verbinding van een openstaand scherm.
    /// </summary>
    public static async Task Controleer(CookieValidatePrincipalContext context)
    {
        ArgumentNullException.ThrowIfNull(context);
        var sessies = context.HttpContext.RequestServices.GetRequiredService<SessieDienst>();
        if (context.Principal is { } wie && wie.FindFirstValue(AdministratieClaims.Sessieplek) is { } kenmerk
            && Sessieplek.Van(context.HttpContext) is var plek && plek.AndersDan(kenmerk))
        {
            await sessies.Verplaatst(wie, plek);
        }

        if (sessies.Einde(context.Principal) is { } einde)
        {
            context.HttpContext.Items[Reden] = einde;
            context.RejectPrincipal();
            await context.HttpContext.SignOutAsync(IdentityConstants.ApplicationScheme);
            return;
        }

        await SecurityStampValidator.ValidatePrincipalAsync(context);
        if (context.Principal?.SessieId() is { } sessie && !context.HttpContext.Request.Path.StartsWithSegments("/_blazor", StringComparison.OrdinalIgnoreCase))
        {
            await sessies.Handeling(sessie);
        }
    }

    /// <summary>Naar de inlogpagina, met waarom de sessie eindigde: daar staat dan wat er gebeurde.</summary>
    public static Task NaarInloggen(RedirectContext<CookieAuthenticationOptions> context)
    {
        ArgumentNullException.ThrowIfNull(context);
        context.Response.Redirect(context.HttpContext.Items[Reden] is Sessiestand stand
            ? QueryHelpers.AddQueryString(context.RedirectUri, Einde, stand.ToString())
            : context.RedirectUri);
        return Task.CompletedTask;
    }

    protected override async Task<Gebruiker?> VerifySecurityStamp(ClaimsPrincipal? principal)
    {
        var gebruiker = await base.VerifySecurityStamp(principal);
        if (gebruiker is null || principal is null || !await apparaten.HoortBijWerkplek(principal, gebruiker.Id))
        {
            return null;
        }

        var stand = await sessies.Stand(principal);
        if (stand != Sessiestand.Geldig && verzoek.HttpContext is { } context)
        {
            context.Items[Reden] = stand;
        }

        return stand == Sessiestand.Geldig ? gebruiker : null;
    }

    /// <summary>
    /// Na een geslaagde controle maakt Identity het cookie opnieuw op uit de gebruiker (nieuwe rollen of naam); de sessie
    /// en de werkplek komen daar niet vanzelf in mee, dus die zetten we er weer in.
    /// </summary>
    public static Task HoudSessie(SecurityStampRefreshingPrincipalContext context)
    {
        ArgumentNullException.ThrowIfNull(context);
        if (context.NewPrincipal?.Identity is ClaimsIdentity nieuw)
        {
            foreach (var soort in new[] { AdministratieClaims.Werkplek, AdministratieClaims.Sessie, AdministratieClaims.Sessieplek })
            {
                if (context.CurrentPrincipal?.FindFirst(soort) is { } claim && !nieuw.HasClaim(c => c.Type == soort))
                {
                    nieuw.AddClaim(new Claim(claim.Type, claim.Value));
                }
            }
        }

        return Task.CompletedTask;
    }
}
