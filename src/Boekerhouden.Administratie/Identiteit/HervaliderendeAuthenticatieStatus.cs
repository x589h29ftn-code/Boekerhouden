using System.Security.Claims;
using Boekerhouden.Administratie.Data;
using Boekerhouden.Administratie.Diensten;
using Microsoft.AspNetCore.Components.Authorization;
using Microsoft.AspNetCore.Components.Server;
using Microsoft.AspNetCore.Identity;
using Microsoft.Extensions.Options;

namespace Boekerhouden.Administratie.Identiteit;

/// <summary>
/// Controleert elke minuut of de ingelogde gebruiker nog geldig is (security stamp). Wordt een gebruiker
/// gedeactiveerd, krijgt hij andere rollen of een nieuw wachtwoord, dan wordt een open scherm uitgelogd. Op de
/// kantoorserver ook als de werkplek van de sessie ontkoppeld of aan een ander gekoppeld is. Is de sessie te oud of te
/// lang stil, dan ook (<see cref="SessieDienst"/>); wordt hij elders beëindigd, dan meteen.
/// </summary>
public sealed class HervaliderendeAuthenticatieStatus(
        ILoggerFactory loggerFactory,
        IServiceScopeFactory scopeFactory,
        IOptions<IdentityOptions> options,
        ApparaatDienst apparaten,
        SessieDienst sessies)
    : RevalidatingServerAuthenticationStateProvider(loggerFactory)
{
    private Guid? gevolgd;

    protected override TimeSpan RevalidationInterval => TimeSpan.FromMinutes(1);

    protected override Task<bool> ValidateAuthenticationStateAsync(AuthenticationState authenticationState, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(authenticationState);
        return IsGeldig(authenticationState.User);
    }

    /// <summary>Volgt de sessie van dit scherm (bij het openen, <see cref="Sessieactiviteit"/>): eindigt hij, dan logt het scherm meteen uit.</summary>
    internal async Task Volg()
    {
        gevolgd = (await GetAuthenticationStateAsync()).User.SessieId();
        if (gevolgd is not null)
        {
            sessies.Beeindigd += BijEinde;
        }
    }

    private void BijEinde(Guid sessie)
    {
        if (sessie == gevolgd)
        {
            SetAuthenticationState(Task.FromResult(new AuthenticationState(new ClaimsPrincipal(new ClaimsIdentity()))));
        }
    }

    protected override void Dispose(bool disposing)
    {
        sessies.Beeindigd -= BijEinde;
        base.Dispose(disposing);
    }

    /// <summary>
    /// Is de gebruiker van deze sessie nog actief, met hetzelfde stempel als bij het inloggen, geldt de sessie zelf nog, en
    /// is hij (op de kantoorserver) nog gekoppeld aan de werkplek (<see cref="ApparaatDienst.HoortBijWerkplek"/>)?
    /// </summary>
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
        return stempel == await users.GetSecurityStampAsync(gebruiker) && await apparaten.HoortBijWerkplek(sessie, gebruiker.Id)
               && await sessies.Stand(sessie) == Sessiestand.Geldig;
    }
}
