using Boekerhouden.Administratie.Data;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Identity;
using Microsoft.Extensions.Options;

namespace Boekerhouden.Administratie.Identiteit;

/// <summary>
/// Inloggen (wachtwoord, passkey, tweede stap) alleen voor een gebruiker die actief is: een uitgezette gebruiker komt
/// er niet meer in, ook niet bij Beheer. Hij krijgt dezelfde melding als bij een verkeerd wachtwoord. Met "alleen
/// passkeys" komt wie een passkey heeft niet meer binnen met wachtwoord en code (<see cref="Passkeybeleid"/>).
/// </summary>
public sealed class Aanmelder(
    UserManager<Gebruiker> gebruikers,
    IHttpContextAccessor context,
    IUserClaimsPrincipalFactory<Gebruiker> claims,
    IOptions<IdentityOptions> opties,
    ILogger<SignInManager<Gebruiker>> logger,
    IAuthenticationSchemeProvider schemas,
    IUserConfirmation<Gebruiker> bevestiging,
    Passkeybeleid passkeys)
    : SignInManager<Gebruiker>(gebruikers, context, claims, opties, logger, schemas, bevestiging)
{
    /// <summary>
    /// Het wachtwoord wordt wel gecontroleerd (een fout telt mee voor de blokkade), maar wie alleen met een passkey
    /// inlogt, wordt nooit aangemeld en komt ook niet bij de tweede stap.
    /// </summary>
    public override async Task<SignInResult> PasswordSignInAsync(Gebruiker user, string password, bool isPersistent, bool lockoutOnFailure)
    {
        ArgumentNullException.ThrowIfNull(user);
        var geweigerd = await passkeys.MoetPasskey(user) ? PasskeyNodig.Resultaat
            : await passkeys.EerstHerstellen(user) ? PasskeyNodig.Geen
            : null;
        if (geweigerd is null)
        {
            return await base.PasswordSignInAsync(user, password, isPersistent, lockoutOnFailure);
        }

        var controle = await CheckPasswordSignInAsync(user, password, lockoutOnFailure);
        return controle.Succeeded ? geweigerd : controle;
    }

    public override async Task<bool> CanSignInAsync(Gebruiker user)
    {
        ArgumentNullException.ThrowIfNull(user);
        return user.Actief && await base.CanSignInAsync(user);
    }
}
