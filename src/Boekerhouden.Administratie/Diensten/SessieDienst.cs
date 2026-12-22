using System.Collections.Concurrent;
using System.Data.Common;
using System.Security.Claims;
using Boekerhouden.Administratie.Data;
using Boekerhouden.Administratie.Identiteit;
using Microsoft.EntityFrameworkCore;

namespace Boekerhouden.Administratie.Diensten;

/// <summary>
/// Hoe lang een sessie mag duren (beveiliging §4.1): <paramref name="Inactief"/> zonder iets te doen, en
/// <paramref name="Maximaal"/> na het inloggen, ook als je doorwerkt. Leeg = geen grens (de kantoorserver: daar logt de
/// gekoppelde werkplek zelf in, en vergrendelt Windows de pc).
/// </summary>
public sealed record Sessiegrenzen(TimeSpan? Inactief, TimeSpan? Maximaal)
{
    public const string InactiefMinuten = "Sessie:InactiefMinuten";
    public const string MaximaalUren = "Sessie:MaximaalUren";

    public static readonly Sessiegrenzen Geen = new(null, null);

    /// <summary>
    /// Standaard een uur zonder iets te doen en twaalf uur in totaal. Op de server te wijzigen, binnen grenzen: een
    /// tikfout zet de beveiliging niet uit.
    /// </summary>
    public static Sessiegrenzen Van(IConfiguration configuratie)
    {
        ArgumentNullException.ThrowIfNull(configuratie);
        return new(
            TimeSpan.FromMinutes(Math.Clamp(configuratie.GetValue(InactiefMinuten, 60), 5, 12 * 60)),
            TimeSpan.FromHours(Math.Clamp(configuratie.GetValue(MaximaalUren, 12), 1, 24)));
    }
}

public enum Sessiestand
{
    Geldig,

    /// <summary>Uitgelogd, door de gebruiker of de beheerder, of onbekend.</summary>
    Beeindigd,

    /// <summary>Te lang niets gedaan.</summary>
    Inactief,

    /// <summary>Langer ingelogd dan mag.</summary>
    TeLang,

    /// <summary>Het cookie kwam ineens uit een ander land of van een ander soort apparaat.</summary>
    Verplaatst,
}

/// <summary>Een plek waar een gebruiker is ingelogd, voor het overzicht bij Beveiliging.</summary>
public sealed record Sessieregel(Guid Id, string Apparaat, string? Land, string? Adres, DateTimeOffset Begonnen, DateTimeOffset LaatstActief, bool Deze);

/// <summary>
/// De sessies van de gebruikers (beveiliging §4.1). Een cookie alleen is niet genoeg: elke minuut kijkt Sifer of de
/// sessie erachter nog geldt, en een beëindigde sessie vervalt meteen, ook in een scherm dat openstaat
/// (<see cref="Beeindigd"/>). Zo heeft wie een cookie kopieert er na het uitloggen niets meer aan, ziet de gebruiker
/// waar hij is ingelogd en kan hij of de beheerder dat beëindigen.
/// </summary>
public sealed class SessieDienst(IDbContextFactory<AdministratieDbContext> dbFactory, AuditDienst audit, TimeProvider tijd, Sessiegrenzen grenzen)
{
    /// <summary>Zo lang weet Sifer nog waar iemand inlogde, om te zien wat voor hem gewoon is.</summary>
    public static readonly TimeSpan Bewaren = TimeSpan.FromDays(90);

    private static readonly TimeSpan Vastlegging = TimeSpan.FromMinutes(1);

    /// <summary>Beëindigd terwijl de app draait: die sessies vervallen bij het eerstvolgende verzoek, zonder de database.</summary>
    private readonly ConcurrentDictionary<Guid, (DateTimeOffset Op, Sessiestand Stand)> beeindigd = new();

    /// <summary>De laatste handeling per sessie, en wanneer die voor het laatst in de database is gezet.</summary>
    private readonly ConcurrentDictionary<Guid, (DateTimeOffset Laatst, DateTimeOffset Vastgelegd)> handelingen = new();

    /// <summary>
    /// Een andere plek die voor deze sessie ook gewoon is, met het land én het apparaat (<see cref="Sessieplek.Kenmerk"/>):
    /// een gewoon land zegt niets over een ander apparaat. Zo is één keer opzoeken genoeg.
    /// </summary>
    private readonly ConcurrentDictionary<(Guid Sessie, string Plek), DateTimeOffset> gewoon = new();

    /// <summary>Een sessie is beëindigd; een open scherm logt dan meteen uit.</summary>
    public event Action<Guid>? Beeindigd;

    /// <summary>
    /// Een nieuwe sessie na het inloggen. Komt hij uit een land waar deze gebruiker anders niet is, of van een nieuw soort
    /// apparaat, dan staat dat in het log; een ander land ziet de beheerder bovenaan het wijzigingslog en de gebruiker
    /// zelf bij de volgende keer (<see cref="Ongewoon"/>). Weigeren doet Sifer niet: op vakantie moet je er ook in
    /// kunnen, en een aanvaller kiest met een VPN zelf een land.
    /// </summary>
    public async Task<Guid> Begin(Gebruiker gebruiker, Sessieplek plek)
    {
        ArgumentNullException.ThrowIfNull(gebruiker);
        ArgumentNullException.ThrowIfNull(plek);
        var nu = tijd.GetUtcNow();
        await using var db = await dbFactory.CreateDbContextAsync();
        var oud = nu - Bewaren;
        await db.Sessies.Where(s => s.LaatstActief < oud).ExecuteDeleteAsync();
        foreach (var weg in beeindigd.Where(b => b.Value.Op < nu.AddDays(-2)))
        {
            beeindigd.TryRemove(weg);
        }

        foreach (var weg in handelingen.Where(h => h.Value.Laatst < nu.AddDays(-2)))
        {
            handelingen.TryRemove(weg);
        }

        foreach (var weg in gewoon.Where(g => g.Value < nu.AddDays(-2)))
        {
            gewoon.TryRemove(weg);
        }

        var eerder = await db.Sessies.AsNoTracking().Where(s => s.GebruikerId == gebruiker.Id).Select(s => new { s.Land, s.Apparaat, s.Ongewoon }).ToListAsync();
        var anderLand = plek.Land is { } land && eerder.Exists(e => e.Land is not null) && !eerder.Exists(e => e.Land == land && !e.Ongewoon);
        var sessie = new Sessie
        {
            Id = Guid.NewGuid(),
            GebruikerId = gebruiker.Id,
            Begonnen = nu,
            LaatstActief = nu,
            Apparaat = plek.Apparaat,
            Adres = plek.Adres,
            Land = plek.Land,
            Ongewoon = anderLand,
        };
        db.Sessies.Add(sessie);
        await db.SaveChangesAsync();

        var wie = new Uitvoerder(gebruiker.Id, gebruiker.Naam);
        if (anderLand)
        {
            await audit.Log(wie, AuditActies.IngelogdUitAnderLand, Landen.Naam(plek.Land!), $"{plek.Apparaat}, {plek.Adres}");
        }
        else if (eerder.Count > 0 && !eerder.Exists(e => e.Apparaat == plek.Apparaat))
        {
            await audit.Log(wie, AuditActies.IngelogdOpNieuwApparaat, plek.Apparaat, plek.Adres);
        }

        return sessie.Id;
    }

    /// <summary>
    /// Het cookie van deze sessie kwam ineens van een andere plek (<see cref="Sessieplek.AndersDan"/>): de sessie stopt, en
    /// de beheerder ziet het bovenaan het wijzigingslog. Behalve als hetzelfde apparaat in een land opduikt dat voor deze
    /// gebruiker gewoon is: een thuisverbinding kan twee adressen hebben (IPv4 en IPv6) die in verschillende landen
    /// geregistreerd staan, en die gebruiker zou anders steeds opnieuw moeten inloggen.
    /// </summary>
    public async Task Verplaatst(ClaimsPrincipal gebruiker, Sessieplek nieuw)
    {
        ArgumentNullException.ThrowIfNull(gebruiker);
        ArgumentNullException.ThrowIfNull(nieuw);
        if (gebruiker.SessieId() is not { } id || gewoon.ContainsKey((id, nieuw.Kenmerk)))
        {
            return;
        }

        await using var db = await dbFactory.CreateDbContextAsync();
        var oud = await db.Sessies.AsNoTracking().SingleOrDefaultAsync(s => s.Id == id);
        if (oud is { Beeindigd: null } && oud.Apparaat == nieuw.Apparaat && nieuw.Land is { } land
            && await db.Sessies.AnyAsync(s => s.GebruikerId == oud.GebruikerId && s.Land == land && !s.Ongewoon))
        {
            gewoon[(id, nieuw.Kenmerk)] = tijd.GetUtcNow();
            return;
        }

        await Sluit([id], Sessiestand.Verplaatst);
        if (oud is { Beeindigd: null })
        {
            await audit.Log(gebruiker.AlsUitvoerder(), AuditActies.SessieVerplaatst, $"van {Plek(oud.Apparaat, oud.Land)} naar {Plek(nieuw.Apparaat, nieuw.Land)}", $"{oud.Adres} → {nieuw.Adres}");
        }
    }

    /// <summary>Waar met dit account is ingelogd vanuit een ongewoon land, en de gebruiker nog niets van gezegd heeft.</summary>
    public async Task<IReadOnlyList<Sessieregel>> Ongewoon(ClaimsPrincipal gebruiker)
    {
        ArgumentNullException.ThrowIfNull(gebruiker);
        if (gebruiker.AlsUitvoerder().Id is not { } wie || gebruiker.SessieId() is not { } deze)
        {
            return [];
        }

        await using var db = await dbFactory.CreateDbContextAsync();
        var sessies = await db.Sessies.AsNoTracking().Where(s => s.GebruikerId == wie && s.Ongewoon).ToListAsync();

        // Niet in de ongewone sessie zelf: anders zegt de aanvaller dat hij het was.
        return sessies.Exists(s => s.Id == deze) ? [] : [.. sessies.OrderByDescending(s => s.Begonnen)
            .Select(s => new Sessieregel(s.Id, s.Apparaat, s.Land, s.Adres, s.Begonnen, s.LaatstActief, false))];
    }

    /// <summary>"Dat was ik": dat land is voortaan gewoon voor deze gebruiker. Niet vanuit de ongewone sessie zelf.</summary>
    public async Task WasIk(ClaimsPrincipal gebruiker)
    {
        if ((await Ongewoon(gebruiker)).Count > 0)
        {
            var wie = gebruiker.AlsUitvoerder().Id;
            await using var db = await dbFactory.CreateDbContextAsync();
            await db.Sessies.Where(s => s.GebruikerId == wie && s.Ongewoon).ExecuteUpdateAsync(s => s.SetProperty(x => x.Ongewoon, false));
        }
    }

    /// <summary>"Chrome op Windows, Nederland".</summary>
    public static string Plek(string apparaat, string? land) => land is null ? apparaat : $"{apparaat}, {Landen.Naam(land)}";

    /// <summary>Hoort dit cookie bij een sessie die nog geldt? Een te oude sessie eindigt hier voorgoed.</summary>
    public async Task<Sessiestand> Stand(ClaimsPrincipal gebruiker)
    {
        ArgumentNullException.ThrowIfNull(gebruiker);
        if (gebruiker.SessieId() is not { } id || gebruiker.AlsUitvoerder().Id is not { } eigenaar)
        {
            return Sessiestand.Beeindigd;
        }

        if (Einde(gebruiker) is { } einde)
        {
            return einde;
        }

        await using var db = await dbFactory.CreateDbContextAsync();
        if (await db.Sessies.AsNoTracking().SingleOrDefaultAsync(s => s.Id == id && s.GebruikerId == eigenaar) is not { Beeindigd: null } sessie)
        {
            return Sessiestand.Beeindigd;
        }

        var nu = tijd.GetUtcNow();
        var laatst = handelingen.TryGetValue(id, out var h) && h.Laatst > sessie.LaatstActief ? h.Laatst : sessie.LaatstActief;
        var stand = grenzen.Maximaal is { } maximaal && nu - sessie.Begonnen > maximaal ? Sessiestand.TeLang
            : grenzen.Inactief is { } inactief && nu - laatst > inactief ? Sessiestand.Inactief
            : Sessiestand.Geldig;
        if (stand != Sessiestand.Geldig)
        {
            await Sluit([id], stand);
        }

        return stand;
    }

    /// <summary>
    /// Is deze sessie beëindigd terwijl de app draait, en waarom? Zonder de database, dus bij elk verzoek te vragen.
    /// </summary>
    public Sessiestand? Einde(ClaimsPrincipal? gebruiker) =>
        gebruiker?.SessieId() is { } id && beeindigd.TryGetValue(id, out var einde) ? einde.Stand : null;

    /// <summary>De gebruiker doet iets: de sessie blijft in leven. Hoogstens één keer per minuut naar de database.</summary>
    public async Task Handeling(Guid sessie)
    {
        var nu = tijd.GetUtcNow();
        var oud = handelingen.TryGetValue(sessie, out var h) ? h : (Laatst: DateTimeOffset.MinValue, Vastgelegd: DateTimeOffset.MinValue);
        var vastleggen = nu - oud.Vastgelegd >= Vastlegging;
        handelingen[sessie] = (nu, vastleggen ? nu : oud.Vastgelegd);
        if (!vastleggen)
        {
            return;
        }

        try
        {
            await using var db = await dbFactory.CreateDbContextAsync();
            await db.Sessies.Where(s => s.Id == sessie && s.Beeindigd == null).ExecuteUpdateAsync(s => s.SetProperty(x => x.LaatstActief, nu));
        }
        catch (DbException)
        {
            // De database is even bezet: de handeling zelf gaat voor. De stand staat in het geheugen en volgt later.
        }
    }

    /// <summary>De plekken waar de gebruiker nu is ingelogd, deze eerst.</summary>
    public async Task<IReadOnlyList<Sessieregel>> Lijst(Guid gebruiker, Guid? deze)
    {
        var nu = tijd.GetUtcNow();
        await using var db = await dbFactory.CreateDbContextAsync();
        var sessies = await db.Sessies.AsNoTracking().Where(s => s.GebruikerId == gebruiker && s.Beeindigd == null).ToListAsync();
        return [.. sessies
            .Where(s => !(nu - s.Begonnen > grenzen.Maximaal) && !(nu - s.LaatstActief > grenzen.Inactief))
            .OrderByDescending(s => s.Id == deze).ThenByDescending(s => s.LaatstActief)
            .Select(s => new Sessieregel(s.Id, s.Apparaat, s.Land, s.Adres, s.Begonnen, s.LaatstActief, s.Id == deze))];
    }

    /// <summary>Uitloggen op deze plek: het cookie is daarna niets meer waard.</summary>
    public Task LogUit(Guid sessie) => Sluit([sessie]);

    /// <summary>Een eigen sessie elders beëindigen (bij Beveiliging).</summary>
    public async Task<Uitkomst> Beeindig(Uitvoerder wie, Guid sessie)
    {
        ArgumentNullException.ThrowIfNull(wie);
        await using var db = await dbFactory.CreateDbContextAsync();
        if (await db.Sessies.AsNoTracking().SingleOrDefaultAsync(s => s.Id == sessie && s.GebruikerId == wie.Id && s.Beeindigd == null) is not { } gevonden)
        {
            return Uitkomst.Mislukt("Deze sessie is al beëindigd.");
        }

        await Sluit([sessie]);
        await audit.Log(wie, AuditActies.SessieBeeindigd, gevonden.Apparaat);
        return Uitkomst.Gelukt;
    }

    /// <summary>
    /// Alle sessies van een gebruiker beëindigen, behalve <paramref name="behalve"/> (de sessie waarin hij werkt). Voor
    /// jezelf, of door een beheerder voor een ander.
    /// </summary>
    public async Task<int> BeeindigAlle(Uitvoerder wie, Guid gebruiker, Guid? behalve = null)
    {
        ArgumentNullException.ThrowIfNull(wie);
        await using var db = await dbFactory.CreateDbContextAsync();
        if (wie.Id != gebruiker && !await IsBeheerder(db, wie))
        {
            throw new GeenToegangException("Alleen een beheerder kan een ander uitloggen.");
        }

        var ids = await db.Sessies.Where(s => s.GebruikerId == gebruiker && s.Beeindigd == null && s.Id != behalve).Select(s => s.Id).ToListAsync();
        if (ids.Count > 0)
        {
            await Sluit(ids);
            var naam = await db.Users.Where(u => u.Id == gebruiker).Select(u => u.Naam).SingleOrDefaultAsync();
            await audit.Log(wie, AuditActies.SessieBeeindigd, naam, behalve is null ? $"overal ({ids.Count})" : $"alle andere ({ids.Count})");
        }

        return ids.Count;
    }

    private static Task<bool> IsBeheerder(AdministratieDbContext db, Uitvoerder wie) =>
        (from ur in db.UserRoles
         join r in db.Roles on ur.RoleId equals r.Id
         join g in db.Users on ur.UserId equals g.Id
         where ur.UserId == wie.Id && r.Name == Rollen.Beheerder && g.Actief
         select ur.UserId).AnyAsync();

    private async Task Sluit(IReadOnlyCollection<Guid> ids, Sessiestand stand = Sessiestand.Beeindigd)
    {
        var nu = tijd.GetUtcNow();
        foreach (var id in ids)
        {
            beeindigd.TryAdd(id, (nu, stand));
            handelingen.TryRemove(id, out _);
        }

        await using (var db = await dbFactory.CreateDbContextAsync())
        {
            await db.Sessies.Where(s => ids.Contains(s.Id) && s.Beeindigd == null).ExecuteUpdateAsync(s => s.SetProperty(x => x.Beeindigd, nu));
        }

        foreach (var id in ids)
        {
            Beeindigd?.Invoke(id);
        }
    }
}
