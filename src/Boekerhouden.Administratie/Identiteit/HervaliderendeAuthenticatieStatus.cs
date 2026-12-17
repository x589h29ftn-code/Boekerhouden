using System.Security.Claims;
using Boekerhouden.Administratie.Data;
using Microsoft.AspNetCore.Components.Authorization;
using Microsoft.AspNetCore.Components.Server;
using Microsoft.AspNetCore.Identity;
using Microsoft.Extensions.Options;

namespace Boekerhouden.Administratie.Identiteit;

/// <summary>
/// Controleert elke minuut of de ingelogde gebruiker nog geldig is (security stamp). Wordt een gebruiker
/// gedeactiveerd, krijgt hij andere rollen of een nieuw wachtwoord, of wordt zijn werkplek ontkoppeld, dan wordt een
/// open scherm uitgelogd.
/// </summary>
public sealed class HervaliderendeAuthenticatieStatus(
        ILoggerFactory loggerFactory,
        IServiceScopeFactory scopeFactory,
        IOptions<IdentityOptions> options)
    : RevalidatingServerAuthenticationStateProvider(loggerFactory)
{
    protected override TimeSpan RevalidationInterval => TimeSpan.FromMinutes(1);

    protected override Task<bool> ValidateAuthenticationStateAsync(AuthenticationState authenticationState, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(authenticationState);
        return IsGeldig(authenticationState.User);
    }

    /// <summary>Is de gebruiker van deze sessie nog actief, met hetzelfde stempel als bij het inloggen?</summary>
    internal async Task<bool> IsGeldig(ClaimsPrincipal sessie)
    {
        await using var scope = scopeFactory.CreateAsyncScope();
        var users = scope.ServiceProvider.GetRequiredService<UserManager<Gebruiker>>();
        var gebruiker = await users.GetUserAsync(sessie);
        if (gebruiker is null || !gebruiker.Actief)
        {
            return false;
        }

        var stempel = sessie.FindFirstValue(options.Value.ClaimsIdentity.SecurityStampClaimType);
        return stempel == await users.GetSecurityStampAsync(gebruiker);
    }
}
