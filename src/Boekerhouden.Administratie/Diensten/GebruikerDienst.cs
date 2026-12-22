using System.Security.Cryptography;
using Boekerhouden.Administratie.Data;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;

namespace Boekerhouden.Administratie.Diensten;

public sealed record GebruikerInvoer(string Email, string Naam, string Initialen, IReadOnlyCollection<string> Rollen);

public sealed record GebruikerRegel(Guid Id, string Email, string Naam, bool Actief, bool MoetWachtwoordWijzigen, IReadOnlyList<string> Rollen);

/// <summary>Gebruikers van het administratiepakket. Elke handeling krijgt een eigen scope (een Blazor-circuit leeft lang).</summary>
public sealed class GebruikerDienst(IServiceScopeFactory scopeFactory, AuditDienst audit, TimeProvider tijd)
{
    /// <summary>Zo lang geldt een tijdelijk wachtwoord: een vergeten briefje of oude e-mail opent daarna niets meer.</summary>
    public static readonly TimeSpan TijdelijkGeldig = TimeSpan.FromDays(3);

    private const string Letters = "abcdefghijkmnpqrstuvwxyzABCDEFGHJKLMNPQRSTUVWXYZ23456789";

    public async Task<bool> EersteBeheerderNodig()
    {
        await using var scope = scopeFactory.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<AdministratieDbContext>();
        return !await db.Users.AnyAsync();
    }

    /// <summary>Maakt bij een lege database de eerste gebruiker aan, met alle rollen. Daarna kan dit niet meer.</summary>
    public async Task<Uitkomst> MaakEersteBeheerder(GebruikerInvoer invoer, string wachtwoord)
    {
        ArgumentNullException.ThrowIfNull(invoer);
        // Eén tegelijk: anders maken twee gelijktijdige aanvragen op een lege database allebei een beheerder.
        await EersteBeheerderSlot.WaitAsync();
        try
        {
            return await MaakEersteBeheerderOnderSlot(invoer, wachtwoord);
        }
        finally
        {
            EersteBeheerderSlot.Release();
        }
    }

    private static readonly SemaphoreSlim EersteBeheerderSlot = new(1, 1);

    private async Task<Uitkomst> MaakEersteBeheerderOnderSlot(GebruikerInvoer invoer, string wachtwoord)
    {
        if (!await EersteBeheerderNodig())
        {
            return Uitkomst.Mislukt("Er is al een beheerder. Vraag die om een account.");
        }

        var fouten = Valideer(invoer);
        if (fouten.Count > 0)
        {
            return Uitkomst.Mislukt([.. fouten]);
        }

        await using var scope = scopeFactory.CreateAsyncScope();
        var users = scope.ServiceProvider.GetRequiredService<UserManager<Gebruiker>>();
        var gebruiker = Nieuw(invoer);
        var resultaat = await users.CreateAsync(gebruiker, wachtwoord);
        if (!resultaat.Succeeded)
        {
            return Uitkomst.Mislukt([.. resultaat.Errors.Select(e => e.Description)]);
        }

        await users.AddToRolesAsync(gebruiker, Rollen.Alle);
        await audit.Log(new Uitvoerder(gebruiker.Id, gebruiker.Naam), AuditActies.EersteBeheerderAangemaakt, gebruiker.Email);
        return Uitkomst.Gelukt;
    }

    /// <summary>Maakt een gebruiker aan met een tijdelijk wachtwoord, dat bij de eerste keer inloggen moet worden gewijzigd.</summary>
    public async Task<Uitkomst<string>> Maak(GebruikerInvoer invoer, Uitvoerder wie)
    {
        ArgumentNullException.ThrowIfNull(invoer);
        ArgumentNullException.ThrowIfNull(wie);
        await AlleenBeheerder(wie);
        var fouten = Valideer(invoer);
        if (fouten.Count > 0)
        {
            return Uitkomst<string>.Mislukt([.. fouten]);
        }

        await using var scope = scopeFactory.CreateAsyncScope();
        var users = scope.ServiceProvider.GetRequiredService<UserManager<Gebruiker>>();
        var gebruiker = Nieuw(invoer);
        gebruiker.MoetWachtwoordWijzigen = true;
        gebruiker.TijdelijkWachtwoordTot = tijd.GetUtcNow() + TijdelijkGeldig;
        var wachtwoord = TijdelijkWachtwoord();
        var resultaat = await users.CreateAsync(gebruiker, wachtwoord);
        if (!resultaat.Succeeded)
        {
            return Uitkomst<string>.Mislukt([.. resultaat.Errors.Select(e => e.Description)]);
        }

        if (invoer.Rollen.Count > 0)
        {
            await users.AddToRolesAsync(gebruiker, invoer.Rollen.Distinct());
        }

        await audit.Log(wie, AuditActies.GebruikerAangemaakt, gebruiker.Email, $"Rollen: {string.Join(", ", invoer.Rollen)}");
        return Uitkomst<string>.Met(wachtwoord);
    }

    /// <summary>
    /// Maakt een gebruiker zonder wachtwoord (kantoorserver): inloggen gaat met een gekoppelde werkplek. Het e-mailadres
    /// mag leeg blijven; dan krijgt de gebruiker een intern adres als gebruikersnaam.
    /// </summary>
    public async Task<Uitkomst<Guid>> MaakZonderWachtwoord(string naam, string? initialen, string? email, IReadOnlyCollection<string> rollen, Uitvoerder wie)
    {
        ArgumentNullException.ThrowIfNull(rollen);
        ArgumentNullException.ThrowIfNull(wie);
        await AlleenBeheerder(wie);
        naam = (naam ?? "").Trim();
        var adres = string.IsNullOrWhiteSpace(email) ? $"{Guid.NewGuid():N}@werkplek.sifer.local" : email.Trim();
        var letters = string.IsNullOrWhiteSpace(initialen)
            ? string.Concat(naam.Split([' ', '.', '_', '-'], StringSplitOptions.RemoveEmptyEntries).Select(w => char.ToUpperInvariant(w[0])).Take(2))
            : initialen.Trim();
        var invoer = new GebruikerInvoer(adres, naam, letters, rollen);
        var fouten = Valideer(invoer);
        if (fouten.Count > 0)
        {
            return Uitkomst<Guid>.Mislukt([.. fouten]);
        }

        await using var scope = scopeFactory.CreateAsyncScope();
        var users = scope.ServiceProvider.GetRequiredService<UserManager<Gebruiker>>();
        var gebruiker = Nieuw(invoer);
        var resultaat = await users.CreateAsync(gebruiker);
        if (!resultaat.Succeeded)
        {
            return Uitkomst<Guid>.Mislukt([.. resultaat.Errors.Select(e => e.Description)]);
        }

        if (rollen.Count > 0)
        {
            await users.AddToRolesAsync(gebruiker, rollen.Distinct());
        }

        await audit.Log(wie, AuditActies.GebruikerAangemaakt, gebruiker.Naam, $"zonder wachtwoord; rollen: {string.Join(", ", rollen)}");
        return Uitkomst<Guid>.Met(gebruiker.Id);
    }

    /// <summary>
    /// Zet een gebruiker op actief of niet actief. Niet actief = geen toegang meer (ook niet met een gekoppelde
    /// werkplek); zijn naam blijft in het log staan. De laatste actieve beheerder kan niet uit.
    /// </summary>
    public async Task<Uitkomst> ZetActief(Guid gebruiker, bool actief, Uitvoerder wie)
    {
        ArgumentNullException.ThrowIfNull(wie);
        await AlleenBeheerder(wie);
        await using var scope = scopeFactory.CreateAsyncScope();
        var users = scope.ServiceProvider.GetRequiredService<UserManager<Gebruiker>>();
        if (await users.FindByIdAsync(gebruiker.ToString()) is not { } persoon)
        {
            return Uitkomst.Mislukt("Deze gebruiker bestaat niet (meer).");
        }

        if (!actief && await users.IsInRoleAsync(persoon, Rollen.Beheerder)
            && !(await users.GetUsersInRoleAsync(Rollen.Beheerder)).Any(g => g.Id != gebruiker && g.Actief))
        {
            return Uitkomst.Mislukt("Dit is de enige actieve beheerder; maak eerst iemand anders beheerder.");
        }

        if (persoon.Actief != actief)
        {
            persoon.Actief = actief;
            // Een nieuw stempel maakt lopende sessies van deze gebruiker ongeldig.
            await users.UpdateSecurityStampAsync(persoon);
            await users.UpdateAsync(persoon);
            await audit.Log(wie, AuditActies.GebruikerGewijzigd, persoon.Naam, actief ? "actief" : "niet actief");
        }

        return Uitkomst.Gelukt;
    }

    /// <summary>
    /// Herstelt de toegang van een gebruiker die zijn telefoon, passkey of wachtwoord kwijt is (docs procedures.md §1):
    /// zijn passkeys en tweestapsverificatie gaan weg, hij krijgt een tijdelijk wachtwoord en een blokkade vervalt. Zijn
    /// lopende sessies eindigen. Alleen een beheerder, met zijn eigen wachtwoord erbij: anders kan wie een openstaande
    /// sessie van een beheerder te pakken krijgt, elk account overnemen. Niet voor jezelf (dat gaat bij Beveiliging).
    /// </summary>
    public async Task<Uitkomst<string>> HerstelToegang(Guid gebruiker, string eigenWachtwoord, Uitvoerder wie)
    {
        ArgumentNullException.ThrowIfNull(wie);
        await AlleenBeheerder(wie);
        if (wie.Id == gebruiker)
        {
            return Uitkomst<string>.Mislukt("Je eigen inlogmethoden wijzig je bij Beveiliging.");
        }

        await using var scope = scopeFactory.CreateAsyncScope();
        var users = scope.ServiceProvider.GetRequiredService<UserManager<Gebruiker>>();
        var beheerder = (await users.FindByIdAsync(wie.Id!.Value.ToString()))!;
        if (await users.IsLockedOutAsync(beheerder) || string.IsNullOrEmpty(eigenWachtwoord) || !await users.CheckPasswordAsync(beheerder, eigenWachtwoord))
        {
            // Telt mee voor de blokkade, net als bij het inloggen: hier is het wachtwoord niet uit te proberen.
            await users.AccessFailedAsync(beheerder);
            return Uitkomst<string>.Mislukt("Bevestig met je eigen wachtwoord; het ingevulde wachtwoord klopt niet.");
        }

        if (await users.FindByIdAsync(gebruiker.ToString()) is not { Actief: true } persoon)
        {
            return Uitkomst<string>.Mislukt("Deze gebruiker bestaat niet (meer) of staat uit.");
        }

        // Alles of niets: een half herstelde gebruiker kan er nergens meer in.
        await using var db = scope.ServiceProvider.GetRequiredService<AdministratieDbContext>();
        await using var transactie = await db.Database.BeginTransactionAsync();
        var passkeys = await users.GetPasskeysAsync(persoon);
        foreach (var passkey in passkeys)
        {
            await users.RemovePasskeyAsync(persoon, passkey.CredentialId);
        }

        await users.SetTwoFactorEnabledAsync(persoon, false);
        await users.ResetAuthenticatorKeyAsync(persoon);
        await users.SetLockoutEndDateAsync(persoon, null);
        await users.ResetAccessFailedCountAsync(persoon);
        var wachtwoord = TijdelijkWachtwoord();
        await users.RemovePasswordAsync(persoon);
        var resultaat = await users.AddPasswordAsync(persoon, wachtwoord);
        if (!resultaat.Succeeded)
        {
            return Uitkomst<string>.Mislukt([.. resultaat.Errors.Select(e => e.Description)]);
        }

        persoon.MoetWachtwoordWijzigen = true;
        persoon.TijdelijkWachtwoordTot = tijd.GetUtcNow() + TijdelijkGeldig;
        await users.UpdateSecurityStampAsync(persoon);
        await transactie.CommitAsync();
        await audit.Log(wie, AuditActies.ToegangHersteld, persoon.Email, $"{passkeys.Count} passkey(s) en tweestap weg, tijdelijk wachtwoord");
        return Uitkomst<string>.Met(wachtwoord);
    }

    public async Task<IReadOnlyList<GebruikerRegel>> Lijst()
    {
        await using var scope = scopeFactory.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<AdministratieDbContext>();
        var rollen = await (from ur in db.UserRoles join r in db.Roles on ur.RoleId equals r.Id select new { ur.UserId, r.Name }).ToListAsync();
        // Sorteren na het ophalen (Weergave.Namen): SQLite sorteert op tekencodes, 'Ziggo' vóór 'bol.com'.
        var gebruikers = await db.Users.AsNoTracking().ToListAsync();
        return [.. gebruikers.OrderBy(g => g.Naam, Weergave.Namen).ThenBy(g => g.Email, StringComparer.Ordinal).Select(g => new GebruikerRegel(g.Id, g.Email ?? string.Empty, g.Naam, g.Actief, g.MoetWachtwoordWijzigen,
            [.. rollen.Where(r => r.UserId == g.Id).Select(r => r.Name!)]))];
    }

    /// <summary>Een tijdelijk wachtwoord van 4 × 4 tekens zonder verwarrende tekens, dat aan het wachtwoordbeleid voldoet.</summary>
    internal static string TijdelijkWachtwoord()
    {
        while (true)
        {
            var tekens = RandomNumberGenerator.GetItems<char>(Letters, 16);
            if (tekens.Any(char.IsUpper) && tekens.Any(char.IsLower) && tekens.Any(char.IsDigit) && tekens.Distinct().Count() >= 8)
            {
                var s = new string(tekens);
                return $"{s[..4]}-{s[4..8]}-{s[8..12]}-{s[12..]}";
            }
        }
    }

    private static Gebruiker Nieuw(GebruikerInvoer invoer) => new()
    {
        Id = Guid.NewGuid(),
        UserName = invoer.Email.Trim(),
        Email = invoer.Email.Trim(),
        EmailConfirmed = true,
        Naam = invoer.Naam.Trim(),
        Initialen = invoer.Initialen.Trim(),
        LockoutEnabled = true,
    };

    private static List<string> Valideer(GebruikerInvoer invoer)
    {
        var fouten = new List<string>();
        if (string.IsNullOrWhiteSpace(invoer.Naam))
        {
            fouten.Add("Vul de naam in.");
        }

        if (string.IsNullOrWhiteSpace(invoer.Initialen))
        {
            fouten.Add("Vul de initialen in.");
        }

        if (string.IsNullOrWhiteSpace(invoer.Email) || !invoer.Email.Contains('@', StringComparison.Ordinal))
        {
            fouten.Add("Vul een geldig e-mailadres in; dat is ook de gebruikersnaam.");
        }

        if (invoer.Rollen.Any(r => !Rollen.Alle.Contains(r)))
        {
            fouten.Add("Onbekende rol.");
        }

        return fouten;
    }

    /// <summary>Gebruikers beheren mag alleen een actieve beheerder; de pagina controleert dat ook, de dienst zelf ook.</summary>
    private async Task AlleenBeheerder(Uitvoerder wie)
    {
        await using var scope = scopeFactory.CreateAsyncScope();
        var users = scope.ServiceProvider.GetRequiredService<UserManager<Gebruiker>>();
        if (wie.Id is not { } id || await users.FindByIdAsync(id.ToString()) is not { Actief: true } persoon || !await users.IsInRoleAsync(persoon, Rollen.Beheerder))
        {
            throw new GeenToegangException();
        }
    }
}
