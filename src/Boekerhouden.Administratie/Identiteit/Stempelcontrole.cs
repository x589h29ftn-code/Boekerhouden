using System.Security.Claims;
using Boekerhouden.Administratie.Data;
using Boekerhouden.Administratie.Diensten;
using Microsoft.AspNetCore.Identity;
using Microsoft.Extensions.Options;

namespace Boekerhouden.Administratie.Identiteit;

/// <summary>
/// De controle van het inlogcookie (elke minuut, zie <see cref="SecurityStampValidatorOptions.ValidationInterval"/>):
/// het stempel van de gebruiker, zoals altijd, en op de kantoorserver ook of de werkplek van de sessie nog aan hem
/// gekoppeld is (<see cref="ApparaatDienst.HoortBijWerkplek"/>). Zo niet, dan vervalt het cookie en stuurt de app de
/// werkplek naar "niet gekoppeld"; een open scherm controleert hetzelfde (<see cref="HervaliderendeAuthenticatieStatus"/>).
/// </summary>
public sealed class Stempelcontrole(
        IOptions<SecurityStampValidatorOptions> opties,
        SignInManager<Gebruiker> aanmelder,
        ILoggerFactory logger,
        ApparaatDienst apparaten)
    : SecurityStampValidator<Gebruiker>(opties, aanmelder, logger)
{
    protected override async Task<Gebruiker?> VerifySecurityStamp(ClaimsPrincipal? principal)
    {
        var gebruiker = await base.VerifySecurityStamp(principal);
        return gebruiker is not null && principal is not null && await apparaten.HoortBijWerkplek(principal, gebruiker.Id) ? gebruiker : null;
    }

    /// <summary>
    /// Na een geslaagde controle maakt Identity het cookie opnieuw op uit de gebruiker (nieuwe rollen of naam); de
    /// werkplek van de sessie komt daar niet vanzelf in mee, dus die zetten we er weer in.
    /// </summary>
    public static Task HoudWerkplek(SecurityStampRefreshingPrincipalContext context)
    {
        ArgumentNullException.ThrowIfNull(context);
        if (context.CurrentPrincipal?.FindFirst(AdministratieClaims.Werkplek) is { } werkplek
            && context.NewPrincipal?.Identity is ClaimsIdentity nieuw && !nieuw.HasClaim(c => c.Type == AdministratieClaims.Werkplek))
        {
            nieuw.AddClaim(new Claim(werkplek.Type, werkplek.Value));
        }

        return Task.CompletedTask;
    }
}
