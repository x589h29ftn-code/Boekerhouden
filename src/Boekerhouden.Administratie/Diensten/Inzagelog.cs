using Boekerhouden.Administratie.Data;
using Microsoft.EntityFrameworkCore;

namespace Boekerhouden.Administratie.Diensten;

public enum Inzagesoort
{
    /// <summary>Een ingelezen document of een stapel geopend of gedownload.</summary>
    Document,

    /// <summary>Een overzicht als Excel of PDF gedownload.</summary>
    Export,
}

/// <summary>
/// Inzage vastleggen (beveiliging §4.14): wie welk document opende en welk overzicht hij downloadde, in het
/// wijzigingslog. Wie gegevens wil stelen, haalt ze in bulk binnen; veel slachtoffers merkten dat pas door het bericht
/// van de daders. Daarom:
/// <list type="bullet">
/// <item>bij meer dan <see cref="Signaalgrens"/> keer in een uur komt er één signaal in het log
/// (<see cref="AuditActies.OngewoonVeelInzage"/>), dat de beheerder bovenaan het wijzigingslog ziet;</item>
/// <item>boven <see cref="Maximum"/> keer in een uur weigert Sifer verdere documenten (<see cref="MagNogDocumenten"/>).</item>
/// </list>
/// </summary>
public sealed class Inzagelog(IDbContextFactory<AdministratieDbContext> dbFactory, AuditDienst audit, TimeProvider tijd)
{
    public const int Signaalgrens = 300;
    public const int Maximum = 1500;

    /// <summary>Wat als inzage telt.</summary>
    public static readonly IReadOnlySet<string> Acties = new HashSet<string>(StringComparer.Ordinal)
    {
        AuditActies.DocumentBekeken, AuditActies.ExportGemaakt, AuditActies.AuditfileGemaakt,
    };

    public async Task Registreer(Uitvoerder wie, Guid administratie, Inzagesoort soort, string onderwerp)
    {
        ArgumentNullException.ThrowIfNull(wie);
        await audit.Log(wie, soort == Inzagesoort.Document ? AuditActies.DocumentBekeken : AuditActies.ExportGemaakt, onderwerp, administratie: administratie);
        if (wie.Id is { } id && await AantalInHetLaatsteUur(id) == Signaalgrens + 1)
        {
            await audit.Log(wie, AuditActies.OngewoonVeelInzage, wie.Naam, $"Meer dan {Signaalgrens} documenten en downloads in een uur.", administratie);
        }
    }

    /// <summary>Mag deze gebruiker in dit uur nog documenten openen? (Een harde grens tegen leeghalen.)</summary>
    public async Task<bool> MagNogDocumenten(Uitvoerder wie)
    {
        ArgumentNullException.ThrowIfNull(wie);
        return wie.Id is not { } id || await AantalInHetLaatsteUur(id) < Maximum;
    }

    /// <summary>Een document geweigerd omdat de grens van dit uur bereikt is: één regel in het log per uur.</summary>
    public async Task Weiger(Uitvoerder wie, Guid administratie)
    {
        ArgumentNullException.ThrowIfNull(wie);
        var vanaf = tijd.GetUtcNow().AddHours(-1);
        await using var db = await dbFactory.CreateDbContextAsync();
        if (!await db.AuditRegels.AnyAsync(a => a.GebruikerId == wie.Id && a.Actie == AuditActies.InzageGeweigerd && a.Tijdstip >= vanaf))
        {
            await audit.Log(wie, AuditActies.InzageGeweigerd, wie.Naam, $"Meer dan {Maximum} documenten en downloads in een uur.", administratie);
        }
    }

    /// <summary>
    /// Telt dit verzoek als het openen van het document? De viewer haalt een grote PDF in delen op (Range); alleen het
    /// verzoek zonder Range of vanaf het begin telt, zodat één keer bekijken één regel is.
    /// </summary>
    public static bool IsEersteDeel(HttpRequest verzoek)
    {
        ArgumentNullException.ThrowIfNull(verzoek);
        var bereik = verzoek.Headers.Range.ToString();
        return bereik.Length == 0 || bereik.Replace(" ", "", StringComparison.Ordinal).StartsWith("bytes=0-", StringComparison.OrdinalIgnoreCase);
    }

    /// <summary>De signalen van de laatste <paramref name="dagen"/> dagen, nieuwste eerst (voor de beheerder).</summary>
    public async Task<IReadOnlyList<AuditRegel>> Signalen(int dagen = 7)
    {
        var vanaf = tijd.GetUtcNow().AddDays(-dagen);
        await using var db = await dbFactory.CreateDbContextAsync();
        return await db.AuditRegels.AsNoTracking()
            .Where(a => a.Actie == AuditActies.OngewoonVeelInzage && a.Tijdstip >= vanaf)
            .OrderByDescending(a => a.Id).Take(20).ToListAsync();
    }

    private async Task<int> AantalInHetLaatsteUur(Guid gebruiker)
    {
        var vanaf = tijd.GetUtcNow().AddHours(-1);
        string[] acties = [.. Acties];
        await using var db = await dbFactory.CreateDbContextAsync();
        return await db.AuditRegels.CountAsync(a => a.GebruikerId == gebruiker && a.Tijdstip >= vanaf && acties.Contains(a.Actie));
    }
}
