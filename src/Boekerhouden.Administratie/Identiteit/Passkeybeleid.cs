using Boekerhouden.Administratie.Data;
using Boekerhouden.Administratie.Diensten;
using Microsoft.AspNetCore.Identity;

namespace Boekerhouden.Administratie.Identiteit;

/// <summary>
/// "Alleen passkeys" (kantoorinstelling, beveiliging §4.14): beheerders en kantoormedewerkers loggen dan alleen met een
/// passkey in. Wie al een passkey heeft, komt er met wachtwoord en code niet meer in (<see cref="Aanmelder"/>); wie er
/// nog geen heeft, mag nog met wachtwoord en code en moet dan eerst een passkey toevoegen (<see cref="TweestapVerplicht"/>).
/// Niet in de Windows-app en op de kantoorserver: daar logt niemand met een wachtwoord in.
/// </summary>
public sealed class Passkeybeleid(UserManager<Gebruiker> gebruikers, KantoorDienst kantoor, Werkomgeving omgeving)
{
    /// <summary>Mag deze gebruiker alleen nog met een passkey inloggen?</summary>
    public async Task<bool> MoetPasskey(Gebruiker gebruiker) =>
        await GeldtVoor(gebruiker) && (await gebruikers.GetPasskeysAsync(gebruiker)).Count > 0;

    /// <summary>Moet deze gebruiker nog een passkey toevoegen voordat hij verder kan?</summary>
    public async Task<bool> PasskeyOntbreekt(Gebruiker gebruiker) =>
        await GeldtVoor(gebruiker) && (await gebruikers.GetPasskeysAsync(gebruiker)).Count == 0;

    private async Task<bool> GeldtVoor(Gebruiker gebruiker)
    {
        ArgumentNullException.ThrowIfNull(gebruiker);
        return !omgeving.ZonderWachtwoord
               && await kantoor.AlleenPasskeys()
               && (await gebruikers.IsInRoleAsync(gebruiker, Rollen.Beheerder) || await gebruikers.IsInRoleAsync(gebruiker, Rollen.Kantoor));
    }
}

/// <summary>Het wachtwoord klopte, maar deze gebruiker logt alleen met een passkey in.</summary>
public sealed class PasskeyNodig : SignInResult
{
    public static readonly PasskeyNodig Resultaat = new();

    private PasskeyNodig() => IsNotAllowed = true;
}
