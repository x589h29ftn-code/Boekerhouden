using System.Collections.Concurrent;
using Boekerhouden.Administratie.Data;
using Microsoft.EntityFrameworkCore;

namespace Boekerhouden.Administratie.Diensten;

/// <summary>Wat iemand in een administratie wil doen.</summary>
public enum Recht
{
    /// <summary>Overzichten en documenten bekijken.</summary>
    Lezen,

    /// <summary>Inkoop, verkoop en bank verwerken.</summary>
    Invoeren,

    /// <summary>Memoriaal, rekeningschema, periodes: alleen het kantoor.</summary>
    Boekhouden,
}

/// <summary>Geen lid van de administratie, of niet het recht. Bewust zonder onderscheid met "bestaat niet".</summary>
public sealed class GeenToegangException : Exception
{
    public GeenToegangException()
        : base("Deze administratie bestaat niet of je hebt er geen toegang toe.")
    {
    }

    public GeenToegangException(string melding)
        : base(melding)
    {
    }

    public GeenToegangException(string melding, Exception binnen)
        : base(melding, binnen)
    {
    }
}

/// <summary>
/// De enige weg naar de gegevens van een administratie: controleert het lidmaatschap en het recht, en geeft een
/// databasecontext die alleen die administratie laat zien (en alleen daarin kan opslaan). Een poging in een administratie
/// waar iemand geen lid van is, komt in het wijzigingslog (hoogstens één keer per uur per administratie).
/// </summary>
public sealed class Toegang(IDbContextFactory<AdministratieDbContext> dbFactory, AuditDienst audit, TimeProvider tijd)
{
    private readonly ConcurrentDictionary<(Guid Gebruiker, Guid Administratie), DateTimeOffset> geweigerd = new();

    public static bool Mag(Lidmaatschapsrol rol, Recht recht) => recht switch
    {
        Recht.Lezen => true,
        Recht.Invoeren => rol is Lidmaatschapsrol.Ondernemer or Lidmaatschapsrol.Kantoor,
        _ => rol == Lidmaatschapsrol.Kantoor,
    };

    /// <summary>
    /// Wie de hele administratie in één keer mag downloaden (<see cref="MeeneemDienst"/>): de ondernemer zelf en het
    /// kantoor, niet wie alleen meekijkt. Ook na het archiveren: juist dan nemen klanten hun gegevens mee.
    /// </summary>
    public static bool MagMeenemen(Lidmaatschapsrol rol) => rol is Lidmaatschapsrol.Ondernemer or Lidmaatschapsrol.Kantoor;

    /// <summary>De rol van de gebruiker in de administratie, of leeg als hij er geen lid van is (of niet meer actief).</summary>
    public async Task<Lidmaatschapsrol?> Rol(Uitvoerder wie, Guid administratie)
    {
        ArgumentNullException.ThrowIfNull(wie);
        if (wie.Id is not { } gebruiker)
        {
            return null;
        }

        await using var db = await dbFactory.CreateDbContextAsync();
        return await (from l in db.Lidmaatschappen
                      join g in db.Users on l.GebruikerId equals g.Id
                      where l.AdministratieId == administratie && l.GebruikerId == gebruiker && g.Actief
                      select (Lidmaatschapsrol?)l.Rol).SingleOrDefaultAsync();
    }

    /// <summary>Of de gebruiker dit mag in de administratie: lid, het recht, en (behalve lezen) niet gearchiveerd.</summary>
    public async Task<bool> MagIn(Uitvoerder wie, Guid administratie, Recht recht)
    {
        if (await Rol(wie, administratie) is not { } rol || !Mag(rol, recht))
        {
            return false;
        }

        if (recht == Recht.Lezen)
        {
            return true;
        }

        await using var db = await dbFactory.CreateDbContextAsync();
        return !await db.Administraties.AnyAsync(a => a.Id == administratie && a.GearchiveerdOp != null);
    }

    /// <summary>Opent de administratie; een <see cref="GeenToegangException"/> zonder lidmaatschap of recht.</summary>
    public async Task<AdministratieDbContext> Open(Uitvoerder wie, Guid administratie, Recht recht)
    {
        var rol = await Rol(wie, administratie);
        if (rol is null)
        {
            await LogWeigering(wie, administratie);
            throw new GeenToegangException();
        }

        if (!Mag(rol.Value, recht))
        {
            throw new GeenToegangException("Je hebt in deze administratie niet het recht om dit te doen.");
        }

        var db = await dbFactory.CreateDbContextAsync();
        // Een gearchiveerde administratie is alleen nog in te zien.
        if (recht != Recht.Lezen && await db.Administraties.AnyAsync(a => a.Id == administratie && a.GearchiveerdOp != null))
        {
            await db.DisposeAsync();
            throw new GeenToegangException("Deze administratie is gearchiveerd: alleen inzien.");
        }

        db.Geopend = administratie;
        return db;
    }

    private async Task LogWeigering(Uitvoerder wie, Guid administratie)
    {
        if (wie.Id is not { } gebruiker)
        {
            return;
        }

        var nu = tijd.GetUtcNow();
        if (geweigerd.Count > 10_000)
        {
            geweigerd.Clear();
        }

        if (!geweigerd.TryGetValue((gebruiker, administratie), out var laatst) || nu - laatst > TimeSpan.FromHours(1))
        {
            geweigerd[(gebruiker, administratie)] = nu;
            await audit.Log(wie, AuditActies.ToegangGeweigerd, administratie.ToString(), "Geen lid van deze administratie, of hij bestaat niet.");
        }
    }

    /// <summary>
    /// Voor een overzicht over administraties heen (het kantooroverzicht op de startpagina): de administraties waarvan de
    /// gebruiker actief lid is, met hun rol, en een databasecontext zonder geopende administratie. Elke query in die
    /// context moet <c>IgnoreQueryFilters()</c> gebruiken met een filter op precies deze administraties.
    /// </summary>
    public async Task<(AdministratieDbContext Db, IReadOnlyDictionary<Guid, Lidmaatschapsrol> Leden)> OpenOverzicht(Uitvoerder wie)
    {
        ArgumentNullException.ThrowIfNull(wie);
        var db = await dbFactory.CreateDbContextAsync();
        if (wie.Id is not { } gebruiker)
        {
            return (db, new Dictionary<Guid, Lidmaatschapsrol>());
        }

        var leden = await (from l in db.Lidmaatschappen
                           join g in db.Users on l.GebruikerId equals g.Id
                           where l.GebruikerId == gebruiker && g.Actief
                           select new { l.AdministratieId, l.Rol }).ToDictionaryAsync(l => l.AdministratieId, l => l.Rol);
        db.Overzicht = [.. leden.Keys];
        return (db, leden);
    }
}
