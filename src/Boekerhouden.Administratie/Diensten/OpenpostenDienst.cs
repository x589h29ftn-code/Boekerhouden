using Boekerhouden.Administratie.Data;
using Boekerhouden.Administratie.Export;
using Boekerhouden.Boekhouding.Facturen;
using Boekerhouden.Boekhouding.Grootboek;
using Microsoft.EntityFrameworkCore;

namespace Boekerhouden.Administratie.Diensten;

/// <summary>
/// Eén openstaande post op de peildatum: de factuur (of creditnota) met het bedrag, wat er tot en met de peildatum
/// betaald of verrekend is, wat er openstaat en hoe oud de post is. Bedragen zoals op de factuur: een factuur positief,
/// een creditnota negatief.
/// </summary>
/// <param name="Ouderdom">Dagen tussen de factuurdatum en de peildatum.</param>
/// <param name="Bewegingen">Wat de post tot en met de peildatum betaald of verrekend heeft (de regels in het journaal
/// met dezelfde relatie en hetzelfde factuurnummer, en een verrekening met een creditnota), oudste eerst.</param>
public sealed record Openpost(
    Guid Id,
    DateOnly Datum,
    DateOnly Vervaldatum,
    string Omschrijving,
    string Factuurnummer,
    decimal Factuurbedrag,
    decimal Betaald,
    int Ouderdom,
    string Dagboek,
    string Boekstuk,
    Guid? Document,
    IReadOnlyList<Openpostbeweging>? Bewegingen = null)
{
    public decimal Openstaand => Factuurbedrag - Betaald;

    public IReadOnlyList<Openpostbeweging> Bewegingen { get; init; } = Bewegingen ?? [];
}

/// <summary>
/// Een betaling of correctie op een openstaande post: de boeking in het journaal (dagboek en boekstuk) met het bedrag
/// zoals in de kolom Betaald. Een verrekening met een creditnota heeft geen eigen boeking (leeg dagboek).
/// </summary>
public sealed record Openpostbeweging(DateOnly? Datum, string Dagboek, string Boekstuk, string Omschrijving, decimal Bedrag)
{
    public bool IsVerrekening => Dagboek.Length == 0;
}

/// <summary>De openstaande posten van één relatie, met de totalen.</summary>
public sealed record Openpostrelatie(string Relatie, string Naam, IReadOnlyList<Openpost> Posten)
{
    public decimal Factuurbedrag => Posten.Sum(p => p.Factuurbedrag);

    public decimal Betaald => Posten.Sum(p => p.Betaald);

    public decimal Openstaand => Posten.Sum(p => p.Openstaand);
}

/// <summary>De openstaande posten op een peildatum, per relatie, met het totaal generaal.</summary>
public sealed record Openpostenlijst(string Administratie, DateOnly Peildatum, Factuursoort Soort, IReadOnlyList<Openpostrelatie> Relaties)
{
    public decimal Factuurbedrag => Relaties.Sum(r => r.Factuurbedrag);

    public decimal Betaald => Relaties.Sum(r => r.Betaald);

    public decimal Openstaand => Relaties.Sum(r => r.Openstaand);
}

/// <summary>Hoe de lijst openstaande posten getoond en afgedrukt wordt.</summary>
public enum Openpostenweergave
{
    /// <summary>Per relatie de posten, met een subtotaal per relatie.</summary>
    PerRelatie,

    /// <summary>Alleen de subtotalen: één regel per relatie.</summary>
    Totalen,

    /// <summary>Alle posten in één lijst op datum, met de relatie erbij.</summary>
    Posten,
}

/// <summary>
/// De lijst openstaande posten (crediteuren) op een peildatum. Wat op die datum openstond, volgt uit het journaal:
/// de facturen tot en met de peildatum, min de betalingen tot en met de peildatum (de regels op crediteuren met dezelfde
/// leverancier en hetzelfde factuurnummer). Een verrekening van een creditnota met een factuur heeft geen eigen datum
/// en telt altijd mee. Andere regels op crediteuren staan er los bij, zodat het totaal sluit op het grootboek.
/// </summary>
public sealed class OpenpostenDienst(Toegang toegang, PdfDienst pdf, Inzagelog inzage)
{
    /// <summary>De groep voor regels op crediteuren zonder leverancier.</summary>
    public const string ZonderRelatie = "Zonder leverancier";

    /// <summary>De groep voor regels op debiteuren zonder klant.</summary>
    public const string ZonderKlant = "Zonder klant";

    /// <summary>De lijst als PDF (A4 liggend), voor de download.</summary>
    public async Task<Uitkomst<byte[]>> CrediteurenPdf(Uitvoerder wie, Guid administratie, DateOnly peildatum, string? relatie = null, Openpostenweergave weergave = Openpostenweergave.PerRelatie, CancellationToken stoppen = default) =>
        await Vastgelegd(wie, administratie, "Openstaande crediteuren (PDF)", async () => await pdf.Maak(OpenpostenHtml.Maak(await Crediteuren(wie, administratie, peildatum, relatie), weergave), stoppen));

    /// <summary>De openstaande debiteuren als PDF (A4 liggend).</summary>
    public async Task<Uitkomst<byte[]>> DebiteurenPdf(Uitvoerder wie, Guid administratie, DateOnly peildatum, string? relatie = null, Openpostenweergave weergave = Openpostenweergave.PerRelatie, CancellationToken stoppen = default) =>
        await Vastgelegd(wie, administratie, "Openstaande debiteuren (PDF)", async () => await pdf.Maak(OpenpostenHtml.Maak(await Debiteuren(wie, administratie, peildatum, relatie), weergave), stoppen));

    /// <summary>De openstaande crediteuren als Excel, in de gekozen weergave.</summary>
    public async Task<byte[]> CrediteurenExcel(Uitvoerder wie, Guid administratie, DateOnly peildatum, string? relatie = null, Openpostenweergave weergave = Openpostenweergave.PerRelatie) =>
        await Vastgelegd(wie, administratie, "Openstaande crediteuren (Excel)", async () => OverzichtExport.OpenpostenExcel(await Crediteuren(wie, administratie, peildatum, relatie), weergave));

    /// <summary>De openstaande debiteuren als Excel, in de gekozen weergave.</summary>
    public async Task<byte[]> DebiteurenExcel(Uitvoerder wie, Guid administratie, DateOnly peildatum, string? relatie = null, Openpostenweergave weergave = Openpostenweergave.PerRelatie) =>
        await Vastgelegd(wie, administratie, "Openstaande debiteuren (Excel)", async () => OverzichtExport.OpenpostenExcel(await Debiteuren(wie, administratie, peildatum, relatie), weergave));

    /// <summary>Een export maken en vastleggen wie hem maakte (Inzagelog); een mislukte PDF telt niet.</summary>
    private async Task<byte[]> Vastgelegd(Uitvoerder wie, Guid administratie, string onderwerp, Func<Task<byte[]>> maak)
    {
        var inhoud = await maak();
        await inzage.Registreer(wie, administratie, Inzagesoort.Export, onderwerp);
        return inhoud;
    }

    private async Task<Uitkomst<byte[]>> Vastgelegd(Uitvoerder wie, Guid administratie, string onderwerp, Func<Task<Uitkomst<byte[]>>> maak)
    {
        var uitkomst = await maak();
        if (uitkomst.IsGelukt)
        {
            await inzage.Registreer(wie, administratie, Inzagesoort.Export, onderwerp);
        }

        return uitkomst;
    }

    public Task<Openpostenlijst> Crediteuren(Uitvoerder wie, Guid administratie, DateOnly peildatum, string? relatie = null) =>
        Lijst(wie, administratie, Factuursoort.Inkoop, peildatum, relatie);

    /// <summary>De openstaande posten debiteuren op de peildatum (te ontvangen), op dezelfde manier als de crediteuren.</summary>
    public Task<Openpostenlijst> Debiteuren(Uitvoerder wie, Guid administratie, DateOnly peildatum, string? relatie = null) =>
        Lijst(wie, administratie, Factuursoort.Verkoop, peildatum, relatie);

    private async Task<Openpostenlijst> Lijst(Uitvoerder wie, Guid administratie, Factuursoort soort, DateOnly peildatum, string? relatie)
    {
        // Inkoop: facturen credit (negatief) en betalingen debet; verkoop andersom. Op de lijst staan beide positief.
        var s = soort == Factuursoort.Inkoop ? -1 : 1;
        await using var db = await toegang.Open(wie, administratie, Recht.Lezen);
        var naam = await db.Administraties.AsNoTracking().Where(a => a.Id == administratie).Select(a => a.Naam).SingleAsync();
        var (schema, _) = await GrootboekDienst.Inrichting(db);
        var crediteuren = schema.MetFunctie(soort == Factuursoort.Inkoop ? Rekeningfunctie.Crediteuren : Rekeningfunctie.Debiteuren).Select(r => r.Nummer).ToList();

        var allePosten = await db.OpenstaandePosten.AsNoTracking()
            .Where(p => p.Soort == soort && (relatie == null || p.Relatie == relatie))
            .ToListAsync();
        var posten = allePosten.Where(p => p.Datum <= peildatum).ToList();
        var factuurboekingen = allePosten.Select(p => p.BoekingId).ToList();
        var boekingIds = posten.Select(p => p.BoekingId).ToList();
        var boekingen = await db.Boekingen.AsNoTracking().Where(b => boekingIds.Contains(b.Id))
            .Select(b => new { b.Id, b.Dagboek, b.Boekstuk, b.Omschrijving }).ToDictionaryAsync(b => b.Id);
        var gemaakt = soort == Factuursoort.Verkoop
            ? await db.Verkoopdocumenten.AsNoTracking().Where(v => v.BoekingId != null && boekingIds.Contains(v.BoekingId.Value)).ToDictionaryAsync(v => v.BoekingId!.Value, v => v.Id)
            : [];

        // Alle andere regels op crediteuren: betalingen, correcties en wat er zonder factuur op crediteuren staat.
        var andere = await (from r in db.GeldendeRegels
                            join b in db.Boekingen on r.BoekingId equals b.Id
                            where crediteuren.Contains(r.Rekeningnummer) && !factuurboekingen.Contains(r.BoekingId) && (relatie == null || r.Relatie == relatie)
                            select new { r.Relatie, r.Factuurnummer, r.Bedrag, r.Omschrijving, b.Datum, b.Dagboek, b.Boekstuk, Boeking = b.Omschrijving, b.Volgnummer })
            .ToListAsync();
        var sleutels = posten.Select(p => (p.Relatie, p.Factuurnummer)).ToHashSet();
        var perFactuur = andere.Where(b => b.Relatie != null && b.Factuurnummer != null).ToLookup(b => (b.Relatie!, b.Factuurnummer!));
        var namen = await db.Relaties.AsNoTracking().ToDictionaryAsync(r => r.Code, r => r.Naam);

        // Wat een post zelf al vereffend is (afletteren, betalingen en correcties via het journaal, verrekenen) min die
        // regels in het journaal is de verrekening met een creditnota; die heeft geen eigen boeking. Een oudere betaling
        // die de post niet bijwerkte, maakt het verschil kleiner of tegengesteld: dan geen verrekening.
        decimal Verrekening(OpenstaandePost p)
        {
            var vereffend = p.Openstaand - p.Bedrag;
            var verschil = vereffend - perFactuur[(p.Relatie, p.Factuurnummer)].Sum(b => b.Bedrag);
            return Math.Sign(verschil) == Math.Sign(vereffend) && Math.Abs(vereffend) > Math.Abs(vereffend - verschil) ? verschil : 0m;
        }

        // Een verrekening heeft geen datum: op de peildatum telt hij alleen voor zover beide kanten (de factuur en de
        // creditnota van dezelfde relatie) dan al bestonden. Per relatie dus het kleinste van wat de facturen en wat de
        // creditnota's tot de peildatum verrekend zijn, verdeeld over de oudste eerst; zo blijft de lijst sluiten op
        // het grootboek, ook op een peildatum vóór de creditnota.
        var verrekening = new Dictionary<Guid, decimal>();
        foreach (var relatieposten in posten.Select(p => (Post: p, Bedrag: Verrekening(p))).Where(x => x.Bedrag != 0).GroupBy(x => x.Post.Relatie))
        {
            var omlaag = relatieposten.Where(x => x.Bedrag < 0).OrderBy(x => x.Post.Datum).ToList();
            var omhoog = relatieposten.Where(x => x.Bedrag > 0).OrderBy(x => x.Post.Datum).ToList();
            var samen = Math.Min(-omlaag.Sum(x => x.Bedrag), omhoog.Sum(x => x.Bedrag));
            foreach (var (kant, teken) in new[] { (omlaag, -1m), (omhoog, 1m) })
            {
                var rest = samen;
                foreach (var (post, bedrag) in kant)
                {
                    var deel = Math.Min(rest, Math.Abs(bedrag));
                    verrekening[post.Id] = teken * deel;
                    rest -= deel;
                }
            }
        }

        var regels = posten.Select(p =>
        {
            var alle = perFactuur[(p.Relatie, p.Factuurnummer)].ToList();
            var verrekend = verrekening.GetValueOrDefault(p.Id);
            var betaald = -s * (alle.Where(b => b.Datum <= peildatum).Sum(b => b.Bedrag) + verrekend);
            var boeking = boekingen.GetValueOrDefault(p.BoekingId);
            List<Openpostbeweging> bewegingen =
            [
                .. alle.Where(b => b.Datum <= peildatum).OrderBy(b => b.Datum).ThenBy(b => b.Volgnummer)
                    .Select(b => new Openpostbeweging(b.Datum, b.Dagboek, b.Boekstuk, b.Omschrijving ?? b.Boeking, -s * b.Bedrag)),
            ];
            if (verrekend != 0)
            {
                bewegingen.Add(new Openpostbeweging(null, "", "", s * p.Bedrag >= 0 ? "Verrekend met een creditnota" : "Verrekend met een factuur", -s * verrekend));
            }

            return (p.Relatie, Post: new Openpost(p.Id, p.Datum, p.Vervaldatum, boeking?.Omschrijving ?? "", p.Factuurnummer, s * p.Bedrag, betaald,
                peildatum.DayNumber - p.Datum.DayNumber, boeking?.Dagboek ?? "", boeking?.Boekstuk ?? "", gemaakt.TryGetValue(p.BoekingId, out var v) ? v : p.DocumentId, bewegingen));
        });

        // Regels die niet bij een factuur op de peildatum horen (geen of een onbekend factuurnummer, een vooruitbetaling,
        // een factuur buiten de inkoop om): per factuurnummer bij elkaar, zonder nummer elk apart. Zo sluit de lijst op
        // het saldo crediteuren in het grootboek.
        var los = andere.Where(b => b.Datum <= peildatum && !(b.Relatie != null && b.Factuurnummer != null && sleutels.Contains((b.Relatie, b.Factuurnummer))))
            .GroupBy(b => (Relatie: b.Relatie ?? "", b.Factuurnummer, Boeking: b.Factuurnummer == null ? b.Volgnummer : 0))
            .Select(g =>
            {
                var eerste = g.OrderBy(b => b.Datum).ThenBy(b => b.Volgnummer).First();
                return (Relatie: g.Key.Relatie, Post: new Openpost(Guid.Empty, eerste.Datum, eerste.Datum, eerste.Omschrijving ?? eerste.Boeking, eerste.Factuurnummer ?? "",
                    s * g.Where(b => s * b.Bedrag > 0).Sum(b => b.Bedrag), -s * g.Where(b => s * b.Bedrag < 0).Sum(b => b.Bedrag),
                    peildatum.DayNumber - eerste.Datum.DayNumber, eerste.Dagboek, eerste.Boekstuk, null,
                    [.. g.Where(b => s * b.Bedrag < 0).OrderBy(b => b.Datum).ThenBy(b => b.Volgnummer).Select(b => new Openpostbeweging(b.Datum, b.Dagboek, b.Boekstuk, b.Omschrijving ?? b.Boeking, -s * b.Bedrag))]));
            });

        var zonder = soort == Factuursoort.Inkoop ? ZonderRelatie : ZonderKlant;
        return new Openpostenlijst(naam, peildatum, soort,
        [
            .. regels.Concat(los).Where(x => x.Post.Openstaand != 0).GroupBy(x => x.Relatie)
                .Select(g => new Openpostrelatie(g.Key, g.Key.Length == 0 ? zonder : namen.GetValueOrDefault(g.Key) ?? g.Key, [.. g.Select(x => x.Post).OrderBy(p => p.Datum).ThenBy(p => p.Factuurnummer, StringComparer.Ordinal)]))
                .OrderBy(r => r.Relatie.Length == 0).ThenBy(r => r.Naam, StringComparer.CurrentCultureIgnoreCase),
        ]);
    }
}
