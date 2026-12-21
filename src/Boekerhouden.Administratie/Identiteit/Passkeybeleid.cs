using Boekerhouden.Administratie.Data;
using Boekerhouden.Administratie.Diensten;
using Microsoft.AspNetCore.Identity;

namespace Boekerhouden.Administratie.Identiteit;

/// <summary>
/// "Alleen passkeys" (kantoorinstelling, beveiliging §4.14): beheerders en kantoormedewerkers loggen dan alleen met een
/// passkey in. Wie al een passkey heeft, komt er met wachtwoord en code niet meer in (<see cref="Aanmelder"/>); wie er
/// nog geen heeft, mag nog met wachtwoord en code en moet dan eerst een passkey toevoegen (<see cref="TweestapVerplicht"/>).
/// Niet in de Windows-app en op de kantoorserver: daar logt niemand met een wachtwoord in.
/// <para>
/// Een passkey kwijt: een beheerder herstelt de toegang (<see cref="GebruikerDienst.HerstelToegang"/>). Is de enige
/// beheerder zijn passkey kwijt, dan zet wie bij de server kan het beleid tijdelijk uit met <see cref="Nooduitgang"/>.
/// </para>
/// </summary>
public sealed class Passkeybeleid(UserManager<Gebruiker> gebruikers, KantoorDienst kantoor, Werkomgeving omgeving, IConfiguration configuratie)
{
    /// <summary>Instelling op de server (niet in Sifer zelf): <c>true</c> laat iedereen weer met wachtwoord en code in.</summary>
    public const string Nooduitgang = "Inloggen:PasskeysNietVerplicht";

    /// <summary>Mag deze gebruiker alleen nog met een passkey inloggen?</summary>
    public async Task<bool> MoetPasskey(Gebruiker gebruiker) =>
        await GeldtVoor(gebruiker) && (await gebruikers.GetPasskeysAsync(gebruiker)).Count > 0;

    /// <summary>Moet deze gebruiker nog een passkey toevoegen voordat hij verder kan?</summary>
    public async Task<bool> PasskeyOntbreekt(Gebruiker gebruiker) =>
        await GeldtVoor(gebruiker) && (await gebruikers.GetPasskeysAsync(gebruiker)).Count == 0;

    /// <summary>
    /// Mag deze gebruiker zonder passkey nog met zijn wachtwoord naar binnen om er een toe te voegen? Alleen met een tweede
    /// bewijs: de code uit zijn authenticator, of een tijdelijk wachtwoord dat hij van de beheerder kreeg. Met een eigen
    /// wachtwoord alleen zou wie dat wachtwoord afkijkt zijn eigen passkey kunnen toevoegen en de gebruiker buitensluiten.
    /// </summary>
    public async Task<bool> EerstHerstellen(Gebruiker gebruiker)
    {
        ArgumentNullException.ThrowIfNull(gebruiker);
        return !gebruiker.TwoFactorEnabled && !gebruiker.MoetWachtwoordWijzigen && await PasskeyOntbreekt(gebruiker);
    }

    private async Task<bool> GeldtVoor(Gebruiker gebruiker)
    {
        ArgumentNullException.ThrowIfNull(gebruiker);
        return !omgeving.ZonderWachtwoord
               && !configuratie.GetValue(Nooduitgang, false)
               && await kantoor.AlleenPasskeys()
               && (await gebruikers.IsInRoleAsync(gebruiker, Rollen.Beheerder) || await gebruikers.IsInRoleAsync(gebruiker, Rollen.Kantoor));
    }
}

/// <summary>Het wachtwoord klopte, maar deze gebruiker logt alleen met een passkey in.</summary>
public sealed class PasskeyNodig : SignInResult
{
    public static readonly PasskeyNodig Resultaat = new("Log in met je passkey.");

    public static readonly PasskeyNodig Geen = new("Je hebt nog geen passkey. Vraag een beheerder om je toegang te herstellen; je krijgt dan een tijdelijk wachtwoord.");

    private PasskeyNodig(string melding) => (IsNotAllowed, Melding) = (true, melding);

    public string Melding { get; }
}
