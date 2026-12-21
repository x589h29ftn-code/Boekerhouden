using System.Globalization;
using Boekerhouden.Administratie.Data;
using Boekerhouden.Boekhouding.Regels;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;

namespace Boekerhouden.Administratie.Diensten;

/// <summary>Hoe de overzichten (kolommenbalans) getoond worden: lettergrootte en afronding.</summary>
/// <param name="Lettergrootte">In procenten van normaal, bijv. 85 (klein) of 115 (groot).</param>
/// <param name="HeleEuros">Afgerond op hele euro's (1.200 in plaats van 1.200,45), zonder euroteken.</param>
public sealed record Overzichtsweergave(int Lettergrootte, bool HeleEuros)
{
    public static Overzichtsweergave Standaard { get; } = new(100, false);

    /// <summary>De lettergroottes om uit te kiezen.</summary>
    public static IReadOnlyList<(int Procent, string Naam)> Groottes { get; } = [(80, "Kleiner"), (90, "Klein"), (100, "Normaal"), (115, "Groot")];
}

/// <summary>
/// De instellingen van het kantoor: de standaard voor elke administratie, die daarin per instelling kan afwijken.
/// Alleen de beheerder wijzigt ze; dat controleert de dienst zelf, niet alleen de pagina.
/// </summary>
public sealed class KantoorDienst(IDbContextFactory<AdministratieDbContext> dbFactory, IServiceScopeFactory scopeFactory, AuditDienst audit)
{
    public async Task<Verwerkingsinstellingen> Instellingen()
    {
        await using var db = await dbFactory.CreateDbContextAsync();
        return await Lees(db);
    }

    public async Task<Uitkomst> Wijzig(Uitvoerder wie, Verwerkingsinstellingen nieuw)
    {
        ArgumentNullException.ThrowIfNull(wie);
        ArgumentNullException.ThrowIfNull(nieuw);
        if (!await IsBeheerder(wie))
        {
            throw new GeenToegangException();
        }

        if (nieuw.Controleer() is { Count: > 0 } fouten)
        {
            return Uitkomst.Mislukt([.. fouten]);
        }

        await using var db = await dbFactory.CreateDbContextAsync();
        var rij = await db.Kantoorinstellingen.FirstOrDefaultAsync(k => k.Id == Kantoorinstellingen.EnigeId);
        if (rij is null)
        {
            rij = new Kantoorinstellingen();
            db.Kantoorinstellingen.Add(rij);
        }

        var oud = rij.NaarDomein();
        rij.DrempelAutomatisch = nieuw.Drempel;
        rij.Bandbreedte = nieuw.Bandbreedte;
        rij.LimietAutomatisch = nieuw.Limiet;
        rij.Betalingstermijn = nieuw.Betalingstermijn;
        rij.Adrescontrole = nieuw.Adrescontrole;
        rij.Documentmap = string.IsNullOrWhiteSpace(nieuw.Documentmap) ? null : nieuw.Documentmap.Trim();
        rij.Betaalverschil = nieuw.Betaalverschil is { } grens ? decimal.Round(grens, 2) : null;
        rij.Verschilrekening = string.IsNullOrWhiteSpace(nieuw.Verschilrekening) ? null : nieuw.Verschilrekening.Trim();
        rij.Standaardomschrijving = string.IsNullOrWhiteSpace(nieuw.Omschrijving) ? null : nieuw.Omschrijving.Trim();
        rij.StandaardomschrijvingVerkoop = string.IsNullOrWhiteSpace(nieuw.OmschrijvingVerkoop) ? null : nieuw.OmschrijvingVerkoop.Trim();
        await db.SaveChangesAsync();
        await audit.Log(wie, AuditActies.KantoorinstellingenGewijzigd, "Kantoor", Verschil(oud, rij.NaarDomein()));
        return Uitkomst.Gelukt;
    }

    /// <summary>Of beheerders en kantoormedewerkers alleen met een passkey inloggen (<see cref="Kantoorinstellingen.AlleenPasskeys"/>).</summary>
    public async Task<bool> AlleenPasskeys()
    {
        await using var db = await dbFactory.CreateDbContextAsync();
        return await db.Kantoorinstellingen.AsNoTracking().Where(k => k.Id == Kantoorinstellingen.EnigeId).Select(k => k.AlleenPasskeys).FirstOrDefaultAsync();
    }

    /// <summary>De actieve beheerders en kantoormedewerkers die nog geen passkey hebben, op naam.</summary>
    public async Task<IReadOnlyList<string>> ZonderPasskey()
    {
        await using var scope = scopeFactory.CreateAsyncScope();
        var users = scope.ServiceProvider.GetRequiredService<UserManager<Gebruiker>>();
        var namen = new SortedSet<string>(StringComparer.CurrentCulture);
        foreach (var rol in Rollen.Alle)
        {
            foreach (var gebruiker in (await users.GetUsersInRoleAsync(rol)).Where(g => g.Actief))
            {
                if ((await users.GetPasskeysAsync(gebruiker)).Count == 0)
                {
                    namen.Add(gebruiker.Naam);
                }
            }
        }

        return [.. namen];
    }

    /// <summary>
    /// Zet "alleen passkeys" aan of uit; alleen de beheerder, en aanzetten alleen als hij zelf een passkey heeft (anders
    /// sluit hij zichzelf buiten). Wie nog geen passkey heeft, logt daarna nog één keer met wachtwoord en code in en
    /// moet dan eerst een passkey toevoegen.
    /// </summary>
    public async Task<Uitkomst> ZetAlleenPasskeys(Uitvoerder wie, bool aan)
    {
        ArgumentNullException.ThrowIfNull(wie);
        if (!await IsBeheerder(wie))
        {
            throw new GeenToegangException();
        }

        if (aan)
        {
            await using var scope = scopeFactory.CreateAsyncScope();
            var users = scope.ServiceProvider.GetRequiredService<UserManager<Gebruiker>>();
            if (await users.FindByIdAsync(wie.Id!.Value.ToString()) is not { } beheerder || (await users.GetPasskeysAsync(beheerder)).Count == 0)
            {
                return Uitkomst.Mislukt("Voeg eerst zelf een passkey toe (Beveiliging), anders kun je na het aanzetten niet meer inloggen.");
            }
        }

        await using var db = await dbFactory.CreateDbContextAsync();
        var rij = await db.Kantoorinstellingen.FirstOrDefaultAsync(k => k.Id == Kantoorinstellingen.EnigeId);
        if (rij is null)
        {
            rij = new Kantoorinstellingen();
            db.Kantoorinstellingen.Add(rij);
        }

        if (rij.AlleenPasskeys == aan)
        {
            return Uitkomst.Gelukt;
        }

        rij.AlleenPasskeys = aan;
        await db.SaveChangesAsync();
        await audit.Log(wie, AuditActies.KantoorinstellingenGewijzigd, "Kantoor", aan ? "alleen passkeys aan" : "alleen passkeys uit");
        return Uitkomst.Gelukt;
    }

    public async Task<Overzichtsweergave> Weergave()
    {
        await using var db = await dbFactory.CreateDbContextAsync();
        return await db.Kantoorinstellingen.AsNoTracking().Where(k => k.Id == Kantoorinstellingen.EnigeId)
            .Select(k => new Overzichtsweergave(k.OverzichtLetter, k.OverzichtHeleEuros)).FirstOrDefaultAsync() ?? Overzichtsweergave.Standaard;
    }

    /// <summary>De weergave van de overzichten voor het hele kantoor; alleen de beheerder.</summary>
    public async Task<Uitkomst> WijzigWeergave(Uitvoerder wie, Overzichtsweergave nieuw)
    {
        ArgumentNullException.ThrowIfNull(wie);
        ArgumentNullException.ThrowIfNull(nieuw);
        if (!await IsBeheerder(wie))
        {
            throw new GeenToegangException();
        }

        if (Overzichtsweergave.Groottes.All(g => g.Procent != nieuw.Lettergrootte))
        {
            return Uitkomst.Mislukt("Kies een van de lettergroottes.");
        }

        await using var db = await dbFactory.CreateDbContextAsync();
        var rij = await db.Kantoorinstellingen.FirstOrDefaultAsync(k => k.Id == Kantoorinstellingen.EnigeId);
        if (rij is null)
        {
            rij = new Kantoorinstellingen();
            db.Kantoorinstellingen.Add(rij);
        }

        var oud = $"letter {rij.OverzichtLetter}%, hele euro's {(rij.OverzichtHeleEuros ? "aan" : "uit")}";
        (rij.OverzichtLetter, rij.OverzichtHeleEuros) = (nieuw.Lettergrootte, nieuw.HeleEuros);
        await db.SaveChangesAsync();
        await audit.Log(wie, AuditActies.KantoorinstellingenGewijzigd, "Weergave overzichten",
            $"{oud} → letter {nieuw.Lettergrootte}%, hele euro's {(nieuw.HeleEuros ? "aan" : "uit")}");
        return Uitkomst.Gelukt;
    }

    /// <summary>De instellingen van het kantoor, of de standaard als ze nog nooit zijn opgeslagen.</summary>
    internal static async Task<Verwerkingsinstellingen> Lees(AdministratieDbContext db) =>
        (await db.Kantoorinstellingen.AsNoTracking().FirstOrDefaultAsync(k => k.Id == Kantoorinstellingen.EnigeId))?.NaarDomein()
        ?? Verwerkingsinstellingen.Standaard;

    /// <summary>Wat er veranderd is, voor het wijzigingslog: "drempel 2 → 3; adrescontrole aan → uit".</summary>
    internal static string Verschil(Verwerkingsinstellingen oud, Verwerkingsinstellingen nieuw)
    {
        static string Tekst(object? waarde) => waarde switch
        {
            null => "geen",
            bool b => b ? "aan" : "uit",
            decimal d => d.ToString("0.00", CultureInfo.InvariantCulture),
            _ => Convert.ToString(waarde, CultureInfo.InvariantCulture) ?? "geen",
        };

        var delen = new (string Naam, object? Oud, object? Nieuw)[]
        {
            ("drempel", oud.Drempel, nieuw.Drempel),
            ("bandbreedte", oud.Bandbreedte, nieuw.Bandbreedte),
            ("limiet", oud.Limiet, nieuw.Limiet),
            ("betalingstermijn", oud.Betalingstermijn, nieuw.Betalingstermijn),
            ("adrescontrole", oud.Adrescontrole, nieuw.Adrescontrole),
            ("documentmap", oud.Documentmap, nieuw.Documentmap),
            ("betaalverschil", oud.Betaalverschil, nieuw.Betaalverschil),
            ("verschilrekening", oud.Verschilrekening, nieuw.Verschilrekening),
            ("standaardomschrijving", oud.Omschrijving, nieuw.Omschrijving),
            ("standaardomschrijving verkoop", oud.OmschrijvingVerkoop, nieuw.OmschrijvingVerkoop),
        };
        var anders = delen.Where(d => !Equals(d.Oud, d.Nieuw)).Select(d => $"{d.Naam} {Tekst(d.Oud)} → {Tekst(d.Nieuw)}").ToList();
        return anders.Count == 0 ? "geen wijziging" : string.Join("; ", anders);
    }

    /// <summary>Een actieve gebruiker met de rol Kantoor (mag administraties aanmaken).</summary>
    internal async Task<bool> IsKantoor(Uitvoerder wie)
    {
        if (wie.Id is not { } id)
        {
            return false;
        }

        using var scope = scopeFactory.CreateScope();
        var users = scope.ServiceProvider.GetRequiredService<UserManager<Gebruiker>>();
        return await users.FindByIdAsync(id.ToString()) is { Actief: true } gebruiker && await users.IsInRoleAsync(gebruiker, Rollen.Kantoor);
    }

    internal async Task<bool> IsBeheerder(Uitvoerder wie)
    {
        if (wie.Id is not { } id)
        {
            return false;
        }

        using var scope = scopeFactory.CreateScope();
        var users = scope.ServiceProvider.GetRequiredService<UserManager<Gebruiker>>();
        return await users.FindByIdAsync(id.ToString()) is { Actief: true } gebruiker && await users.IsInRoleAsync(gebruiker, Rollen.Beheerder);
    }
}
