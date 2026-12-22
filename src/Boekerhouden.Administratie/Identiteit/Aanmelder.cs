using System.Security.Claims;
using Boekerhouden.Administratie.Data;
using Boekerhouden.Administratie.Diensten;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Identity;
using Microsoft.Extensions.Options;

namespace Boekerhouden.Administratie.Identiteit;

/// <summary>
/// Inloggen (wachtwoord, passkey, tweede stap) alleen voor een gebruiker die actief is: een uitgezette gebruiker komt
/// er niet meer in, ook niet bij Beheer. Hij krijgt dezelfde melding als bij een verkeerd wachtwoord. Met "alleen
/// passkeys" komt wie een passkey heeft niet meer binnen met wachtwoord en code (<see cref="Passkeybeleid"/>). Elke
/// keer inloggen is een eigen sessie (<see cref="SessieDienst"/>), en uitloggen beëindigt hem.
/// </summary>
public sealed class Aanmelder(
    UserManager<Gebruiker> gebruikers,
    IHttpContextAccessor context,
    IUserClaimsPrincipalFactory<Gebruiker> claims,
    IOptions<IdentityOptions> opties,
    ILogger<SignInManager<Gebruiker>> logger,
    IAuthenticationSchemeProvider schemas,
    IUserConfirmation<Gebruiker> bevestiging,
    Passkeybeleid passkeys,
    SessieDienst sessies,
    TimeProvider tijd)
    : SignInManager<Gebruiker>(gebruikers, context, claims, opties, logger, schemas, bevestiging)
{
    private const string Sessiesleutel = ".sessie";
    private const string Pleksleutel = ".sessieplek";

    /// <summary>
    /// Het wachtwoord wordt wel gecontroleerd (een fout telt mee voor de blokkade), maar wie alleen met een passkey
    /// inlogt, wordt nooit aangemeld en komt ook niet bij de tweede stap.
    /// </summary>
    public override async Task<SignInResult> PasswordSignInAsync(Gebruiker user, string password, bool isPersistent, bool lockoutOnFailure)
    {
        ArgumentNullException.ThrowIfNull(user);
        var geweigerd = await passkeys.MoetPasskey(user) ? PasskeyNodig.Resultaat
            : await passkeys.EerstHerstellen(user) ? PasskeyNodig.Geen
            : user is { MoetWachtwoordWijzigen: true, TijdelijkWachtwoordTot: { } tot } && tot < tijd.GetUtcNow() ? PasskeyNodig.Verlopen
            : null;
        if (geweigerd is null)
        {
            return await base.PasswordSignInAsync(user, password, isPersistent, lockoutOnFailure);
        }

        var controle = await CheckPasswordSignInAsync(user, password, lockoutOnFailure);
        return controle.Succeeded ? geweigerd : controle;
    }

    /// <summary>
    /// Een nieuwe aanmelding krijgt een nieuwe sessie; verversen van het cookie (een nieuw stempel, een andere naam) houdt
    /// de sessie die hij had. Die staat, net als het <see cref="Inlogmoment"/>, in de eigenschappen van het cookie.
    /// </summary>
    public override async Task SignInWithClaimsAsync(Gebruiker user, AuthenticationProperties? authenticationProperties, IEnumerable<Claim> additionalClaims)
    {
        authenticationProperties ??= new AuthenticationProperties();
        if (!authenticationProperties.Items.TryGetValue(Sessiesleutel, out var sessie) || sessie is null
            || !authenticationProperties.Items.TryGetValue(Pleksleutel, out var kenmerk) || kenmerk is null)
        {
            if (Context.User.SessieId() is { } vorige)
            {
                await sessies.LogUit(vorige);
            }

            var plek = Sessieplek.Van(Context);
            authenticationProperties.Items[Sessiesleutel] = sessie = (await sessies.Begin(user, plek)).ToString();
            authenticationProperties.Items[Pleksleutel] = kenmerk = plek.Kenmerk;
        }

        await base.SignInWithClaimsAsync(user, authenticationProperties,
            [.. additionalClaims, new Claim(AdministratieClaims.Sessie, sessie), new Claim(AdministratieClaims.Sessieplek, kenmerk)]);
    }

    /// <summary>Uitloggen beëindigt de sessie zelf, niet alleen het cookie in deze browser.</summary>
    public override async Task SignOutAsync()
    {
        if (Context.User.SessieId() is { } sessie)
        {
            await sessies.LogUit(sessie);
        }

        await base.SignOutAsync();
    }

    public override async Task<bool> CanSignInAsync(Gebruiker user)
    {
        ArgumentNullException.ThrowIfNull(user);
        return user.Actief && await base.CanSignInAsync(user);
    }
}
