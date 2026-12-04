using Boekerhouden.Administratie.Data;
using Boekerhouden.Import;
using Microsoft.EntityFrameworkCore;

namespace Boekerhouden.Administratie.Diensten;

/// <summary>Wat er van het RGS-werkboek is ingelezen: de versie en het aantal codes, of leeg.</summary>
public sealed record Rgsstand(string? Versie, int Aantal, string? Bestand, DateTimeOffset? Op, string? Door);

/// <summary>
/// Het RGS-werkboek van het kantoor: de beheerder leest het officiële werkboek één keer in (Beheer, Kantoorinstellingen),
/// daarna zijn alle codes te kiezen bij het rekeningschema. Het werkboek zelf zit niet in het pakket. Een nieuwe versie
/// vervangt de vorige.
/// </summary>
public sealed class RgsDienst(IDbContextFactory<AdministratieDbContext> dbFactory, KantoorDienst kantoor, AuditDienst audit, TimeProvider tijd)
{
    public const long MaximaleBestandsgrootte = 50 * 1024 * 1024;

    /// <summary>De codes vanaf niveau 3 (rubriek), zonder de vervallen; met de omschrijving.</summary>
    public async Task<IReadOnlyList<(string Code, string Naam)>> Codes()
    {
        await using var db = await dbFactory.CreateDbContextAsync();
        return [.. (await db.Rgscodes.AsNoTracking().Where(r => r.Niveau >= 3).OrderBy(r => r.Volgorde).Select(r => new { r.Code, r.Omschrijving }).ToListAsync())
            .Select(r => (r.Code, r.Omschrijving))];
    }

    public async Task<Rgsstand> Stand()
    {
        await using var db = await dbFactory.CreateDbContextAsync();
        var k = await db.Kantoorinstellingen.AsNoTracking().FirstOrDefaultAsync();
        return new Rgsstand(k?.RgsVersie, await db.Rgscodes.CountAsync(), k?.RgsBestand, k?.RgsIngelezenOp, k?.RgsIngelezenDoor);
    }

    /// <summary>Het werkboek inlezen (alleen de beheerder); de codes van een eerder werkboek worden vervangen.</summary>
    public async Task<Uitkomst<int>> LeesIn(Uitvoerder wie, byte[] inhoud, string bestandsnaam)
    {
        ArgumentNullException.ThrowIfNull(wie);
        ArgumentNullException.ThrowIfNull(inhoud);
        if (!await kantoor.IsBeheerder(wie))
        {
            throw new GeenToegangException();
        }

        if (inhoud.LongLength > MaximaleBestandsgrootte)
        {
            return Uitkomst<int>.Mislukt("Het bestand is groter dan 50 MB. Is dit het RGS-werkboek?");
        }

        var werkboek = RgsWerkboekLezer.Lees(new MemoryStream(inhoud, writable: false), bestandsnaam);
        if (!werkboek.IsGeslaagd)
        {
            return Uitkomst<int>.Mislukt([.. werkboek.Meldingen.Where(m => m.Ernst == MeldingErnst.Fout).Select(m => m.Tekst).DefaultIfEmpty("In dit bestand staan geen RGS-codes.")]);
        }

        var codes = werkboek.Codes.Where(c => !c.Inactief).GroupBy(c => c.Code, StringComparer.Ordinal).Select(g => g.First()).ToList();
        await using var db = await dbFactory.CreateDbContextAsync();
        await using var transactie = await db.Database.BeginTransactionAsync();
        await db.Rgscodes.ExecuteDeleteAsync();
        db.Rgscodes.AddRange(codes.Select(c => new Rgscoderegel
        {
            Code = c.Code,
            Omschrijving = Kort(string.IsNullOrWhiteSpace(c.OmschrijvingLang) ? c.Omschrijving : c.OmschrijvingLang, 500),
            Niveau = c.Niveau,
            Volgorde = c.Volgorde,
        }));
        var k = await db.Kantoorinstellingen.FirstOrDefaultAsync();
        if (k is null)
        {
            k = new Kantoorinstellingen();
            db.Kantoorinstellingen.Add(k);
        }

        (k.RgsVersie, k.RgsBestand, k.RgsIngelezenOp, k.RgsIngelezenDoor) = (Kort(werkboek.Versie, 20), Kort(Path.GetFileName(bestandsnaam), 260), tijd.GetUtcNow(), Kort(wie.Naam, 200));
        await db.SaveChangesAsync();
        await transactie.CommitAsync();
        await audit.Log(wie, AuditActies.RgsIngelezen, Path.GetFileName(bestandsnaam), $"versie {werkboek.Versie ?? "onbekend"}; {codes.Count} codes");
        return Uitkomst<int>.Met(codes.Count);
    }

    [return: System.Diagnostics.CodeAnalysis.NotNullIfNotNull(nameof(tekst))]
    private static string? Kort(string? tekst, int lengte) => tekst is null ? null : tekst.Length > lengte ? tekst[..lengte] : tekst;
}
