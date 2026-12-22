using Boekerhouden.Administratie.Data;
using Microsoft.EntityFrameworkCore;

namespace Boekerhouden.Administratie.Diensten;

/// <summary>
/// Inzage vastleggen (beveiliging §4.14): wie welk document opende en wat hij downloadde (overzichten, verkoopfacturen,
/// auditfile), in het wijzigingslog. Wie gegevens wil stelen, haalt ze in bulk binnen; veel slachtoffers merkten dat pas
/// door het bericht van de daders. Daarom:
/// <list type="bullet">
/// <item>bij meer dan <see cref="Signaalgrens"/> keer in een uur komt er één signaal per uur in het log
/// (<see cref="AuditActies.OngewoonVeelInzage"/>), dat de beheerder bovenaan het wijzigingslog ziet;</item>
/// <item>boven <see cref="Maximum"/> keer in een uur weigert Sifer verdere documenten (<see cref="MagNogDocumenten"/>).</item>
/// </list>
/// Niet vastgelegd: wat iemand op een scherm leest (een lijst, een grootboekkaart).
/// </summary>
public sealed class Inzagelog(IDbContextFactory<AdministratieDbContext> dbFactory, AuditDienst audit, TimeProvider tijd)
{
    public const int Signaalgrens = 300;
    public const int Maximum = 1500;

    /// <summary>Wat als inzage telt.</summary>
    public static readonly IReadOnlySet<string> Acties = new HashSet<string>(StringComparer.Ordinal)
    {
        AuditActies.DocumentBekeken, AuditActies.ExportGemaakt, AuditActies.AuditfileGemaakt, AuditActies.DownloadGestart,
    };

    /// <summary>Iemand opende een document, een stapel of het origineel van een verkoopfactuur.</summary>
    public Task Document(Uitvoerder wie, Guid administratie, Guid document, string naam) =>
        Leg(wie, administratie, AuditActies.DocumentBekeken, naam, document.ToString());

    /// <summary>
    /// Als <see cref="Document"/>, voor een document dat de browser via zijn adres ophaalt. Een viewer haalt een grote PDF
    /// in delen op (Range); een vervolgdeel telt niet nog eens, maar alleen als deze gebruiker dit document in het
    /// laatste uur al opende. Zo is een document niet ongemerkt op te halen door om "alles vanaf byte 1" te vragen.
    /// </summary>
    public async Task Verzoek(Uitvoerder wie, Guid administratie, Guid document, string naam, HttpRequest verzoek)
    {
        ArgumentNullException.ThrowIfNull(wie);
        if (IsVervolgdeel(verzoek))
        {
            var (vanaf, id) = (Uur(), document.ToString());
            await using var db = await dbFactory.CreateDbContextAsync();
            if (await db.AuditRegels.AnyAsync(a => a.GebruikerId == wie.Id && a.Tijdstip >= vanaf && a.Actie == AuditActies.DocumentBekeken && a.Details == id))
            {
                return;
            }
        }

        await Document(wie, administratie, document, naam);
    }

    /// <summary>Maakt een download en legt hem vast.</summary>
    public async Task<byte[]> Export(Uitvoerder wie, Guid administratie, string onderwerp, Func<Task<byte[]>> maak)
    {
        ArgumentNullException.ThrowIfNull(maak);
        var inhoud = await maak();
        await Leg(wie, administratie, AuditActies.ExportGemaakt, onderwerp);
        return inhoud;
    }

    /// <summary>Maakt een download die kan mislukken (een PDF) en legt hem vast als hij gelukt is.</summary>
    public async Task<Uitkomst<T>> Export<T>(Uitvoerder wie, Guid administratie, string onderwerp, Func<Task<Uitkomst<T>>> maak)
    {
        ArgumentNullException.ThrowIfNull(maak);
        var uitkomst = await maak();
        if (uitkomst.IsGelukt)
        {
            await Leg(wie, administratie, AuditActies.ExportGemaakt, onderwerp);
        }

        return uitkomst;
    }

    /// <summary>
    /// Iemand begint een hele administratie te downloaden (<see cref="MeeneemDienst"/>). Vastgelegd bij het begin, niet
    /// pas als het klaar is: ook wie halverwege afbreekt, heeft gegevens. De beheerder ziet het bij de signalen.
    /// </summary>
    public Task Download(Uitvoerder wie, Guid administratie, string naam) => Leg(wie, administratie, AuditActies.DownloadGestart, naam);

    /// <summary>Hoeveel administraties deze gebruiker in het laatste uur is gaan downloaden.</summary>
    public async Task<int> DownloadsInHetLaatsteUur(Uitvoerder wie)
    {
        ArgumentNullException.ThrowIfNull(wie);
        var vanaf = Uur();
        await using var db = await dbFactory.CreateDbContextAsync();
        return await db.AuditRegels.CountAsync(a => a.GebruikerId == wie.Id && a.Tijdstip >= vanaf && a.Actie == AuditActies.DownloadGestart);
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
        if (!await DitUurAl(wie, AuditActies.InzageGeweigerd))
        {
            await audit.Log(wie, AuditActies.InzageGeweigerd, wie.Naam, $"Meer dan {Maximum} documenten en downloads in een uur.", administratie);
        }
    }

    /// <summary>De signalen van de laatste <paramref name="dagen"/> dagen, nieuwste eerst (voor de beheerder).</summary>
    public async Task<IReadOnlyList<AuditRegel>> Signalen(int dagen = 7)
    {
        var vanaf = tijd.GetUtcNow().AddDays(-dagen);
        await using var db = await dbFactory.CreateDbContextAsync();
        return await db.AuditRegels.AsNoTracking()
            .Where(a => a.Tijdstip >= vanaf && (a.Actie == AuditActies.OngewoonVeelInzage || a.Actie == AuditActies.IngelogdUitAnderLand || a.Actie == AuditActies.SessieVerplaatst || a.Actie == AuditActies.DownloadGestart))
            .OrderByDescending(a => a.Id).Take(20).ToListAsync();
    }

    /// <summary>Vraagt de browser een deel dat niet bij het begin van het bestand begint?</summary>
    internal static bool IsVervolgdeel(HttpRequest verzoek)
    {
        ArgumentNullException.ThrowIfNull(verzoek);
        var bereik = verzoek.Headers.Range.ToString().Replace(" ", "", StringComparison.Ordinal);
        return bereik.Length > 0 && !bereik.StartsWith("bytes=0-", StringComparison.OrdinalIgnoreCase);
    }

    private async Task Leg(Uitvoerder wie, Guid administratie, string actie, string onderwerp, string? details = null)
    {
        ArgumentNullException.ThrowIfNull(wie);
        await audit.Log(wie, actie, onderwerp, details, administratie);

        // Boven de grens, niet precies erop: bij gelijktijdige verzoeken kan de teller een getal overslaan.
        if (wie.Id is { } id && await AantalInHetLaatsteUur(id) > Signaalgrens && !await DitUurAl(wie, AuditActies.OngewoonVeelInzage))
        {
            await audit.Log(wie, AuditActies.OngewoonVeelInzage, wie.Naam, $"Meer dan {Signaalgrens} documenten en downloads in een uur.", administratie);
        }
    }

    private DateTimeOffset Uur() => tijd.GetUtcNow().AddHours(-1);

    private async Task<bool> DitUurAl(Uitvoerder wie, string actie)
    {
        var vanaf = Uur();
        await using var db = await dbFactory.CreateDbContextAsync();
        return await db.AuditRegels.AnyAsync(a => a.GebruikerId == wie.Id && a.Tijdstip >= vanaf && a.Actie == actie);
    }

    private async Task<int> AantalInHetLaatsteUur(Guid gebruiker)
    {
        var vanaf = Uur();
        string[] acties = [.. Acties];
        await using var db = await dbFactory.CreateDbContextAsync();
        return await db.AuditRegels.CountAsync(a => a.GebruikerId == gebruiker && a.Tijdstip >= vanaf && acties.Contains(a.Actie));
    }
}
