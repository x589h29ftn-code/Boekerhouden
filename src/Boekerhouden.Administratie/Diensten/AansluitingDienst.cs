using Boekerhouden.Administratie.Data;
using Boekerhouden.Boekhouding.Facturen;
using Boekerhouden.Boekhouding.Grootboek;
using Microsoft.EntityFrameworkCore;

namespace Boekerhouden.Administratie.Diensten;

/// <summary>Waar een aansluiting over gaat; bepaalt waar de regel naartoe linkt.</summary>
public enum Aansluitingsoort
{
    Bank,
    Crediteuren,
    Debiteuren,
    Vraagposten,
    Btw,

    /// <summary>Een activarekening (aanschafwaarde) of afschrijvingsrekening tegen de vaste activa.</summary>
    Activa,
}

/// <summary>Wat er bij de controle van een bankmutatie tegen het bankdagboek niet klopt.</summary>
public enum Bankverschilsoort
{
    /// <summary>De mutatie is geboekt, maar zijn boeking staat niet (meer) op de bank: verwijderd of vervallen.</summary>
    NietInGrootboek,

    /// <summary>De boeking van de mutatie staat met een ander bedrag op de bank.</summary>
    Afwijkend,

    /// <summary>Een boeking op de bank in de periode van de afschriften zonder bankmutatie (bijv. memoriaal of tegenboeking).</summary>
    ZonderMutatie,
}

/// <summary>
/// Eén verschil tussen de ingelezen bankmutaties en de bank in het grootboek.
/// </summary>
/// <param name="Bedrag">Het bedrag van de mutatie (bij <see cref="Bankverschilsoort.ZonderMutatie"/>: van de boeking op de bank).</param>
/// <param name="Grootboek">Wat er in het grootboek bij deze mutatie op de bank staat.</param>
/// <param name="Boekstuk">Dagboek en boekstuk, bijv. "BNK 2026-0003".</param>
public sealed record Bankverschil(Bankverschilsoort Soort, DateOnly Datum, decimal Bedrag, decimal Grootboek, string Omschrijving, string? Boekstuk, Guid? Mutatie);

/// <summary>
/// Eén saldo-aansluiting: het saldo in het grootboek tegenover de bron (het bankafschrift, de openstaande posten),
/// of alleen het saldo als er niets tegenover staat (vraagposten horen 0 te zijn, de btw is wat te betalen is).
/// </summary>
/// <param name="Grootboek">Het saldo in het grootboek (debet positief, credit negatief).</param>
/// <param name="Bron">Het saldo volgens de bron in dezelfde tekenconventie; leeg = geen bron.</param>
/// <param name="Toelichting">Bijv. "2 mutaties nog te verwerken" of de datum van het afschrift.</param>
/// <param name="Verschillen">Bij een bank: de mutaties die niet (goed) in het bankdagboek staan, en boekingen op de bank zonder mutatie.</param>
public sealed record Aansluiting(Aansluitingsoort Soort, string Onderwerp, string? Rekening, decimal Grootboek, decimal? Bron, string? Toelichting, string? Dagboek = null,
    IReadOnlyList<Bankverschil>? Verschillen = null)
{
    /// <summary>Grootboek min bron; bij vraagposten het saldo zelf (dat hoort 0 te zijn).</summary>
    public decimal? Verschil => Bron is { } bron ? Grootboek - bron : Soort == Aansluitingsoort.Vraagposten ? Grootboek : null;

    /// <summary>Bankmutaties die niet (goed) in het grootboek staan; een boeking zonder mutatie is ter informatie.</summary>
    public IEnumerable<Bankverschil> Ontbrekend => Verschillen?.Where(v => v.Soort != Bankverschilsoort.ZonderMutatie) ?? [];

    public bool Sluit => Verschil is null or 0m && !Ontbrekend.Any();
}

/// <summary>
/// De saldo-aansluitingen van een administratie, zoals het nu staat: elke bank op het laatste ingelezen afschrift,
/// crediteuren en debiteuren op de openstaande posten, de vaste activa op de activa- en afschrijvingsrekeningen, de
/// vraagposten (horen leeg te zijn) en de btw-rekeningen.
/// </summary>
public sealed class AansluitingDienst(Toegang toegang)
{
    public async Task<IReadOnlyList<Aansluiting>> Aansluitingen(Uitvoerder wie, Guid administratie)
    {
        await using var db = await toegang.Open(wie, administratie, Recht.Lezen);
        var (schema, dagboeken) = await GrootboekDienst.Inrichting(db);
        // De saldi van de rekeningen met een functie (bank, debiteuren, crediteuren, btw, vraagposten); de database telt op.
        var nodig = schema.Alle.Where(r => r.Functie is not Rekeningfunctie.Geen).Select(r => r.Nummer).ToList();
        var saldi = await (from r in db.GeldendeRegels
                           where nodig.Contains(r.Rekeningnummer)
                           group r.Bedrag by r.Rekeningnummer into g
                           select new { Rekening = g.Key, Saldo = g.Sum() }).ToDictionaryAsync(g => g.Rekening, g => g.Saldo, StringComparer.Ordinal);
        decimal Saldo(IEnumerable<Rekening> rekeningen) => rekeningen.Sum(r => saldi.GetValueOrDefault(r.Nummer));
        string? Nummers(IEnumerable<Rekening> rekeningen) => string.Join(", ", rekeningen.Select(r => r.Nummer)) is { Length: > 0 } t ? t : null;
        var lijst = new List<Aansluiting>();

        // Elke bank op het eindsaldo van het laatste afschrift; het grootboek tot en met die datum.
        var afschriften = await db.Afschriften.AsNoTracking().Where(a => a.Einddatum != null).ToListAsync();
        foreach (var dagboek in dagboeken.Where(d => d.Soort == Dagboeksoort.Bank && d.Rekeningnummer is not null))
        {
            var rekening = dagboek.Rekeningnummer!;
            if (afschriften.Where(a => a.Dagboek == dagboek.Code).OrderBy(a => a.Einddatum).ThenBy(a => a.IngelezenOp).LastOrDefault() is not { } laatste)
            {
                lijst.Add(new Aansluiting(Aansluitingsoort.Bank, dagboek.Naam, rekening, saldi.GetValueOrDefault(rekening), null, "nog geen afschrift ingelezen", dagboek.Code));
                continue;
            }

            var tot = laatste.Einddatum!.Value;
            var grootboek = await db.GeldendeRegelsVan(b => b.Datum <= tot).Where(r => r.Rekeningnummer == rekening).SumAsync(r => r.Bedrag);
            var open = await db.Banktransacties.AsNoTracking().CountAsync(t => t.Dagboek == dagboek.Code && t.Status == Banktransactiestatus.TeVerwerken && t.Datum <= tot);
            var verschillen = await Bankcontrole(db, dagboek.Code, rekening,
                afschriften.Where(a => a.Dagboek == dagboek.Code).Min(a => a.Begindatum) ?? DateOnly.MinValue, tot);
            var toelichting = $"afschrift t/m {Weergave.Datum(tot)}" + (open > 0 ? $", {open} {(open == 1 ? "mutatie" : "mutaties")} te verwerken" : "")
                + (verschillen.Count(v => v.Soort != Bankverschilsoort.ZonderMutatie) is > 0 and var mis ? $", {mis} {(mis == 1 ? "mutatie" : "mutaties")} niet in het bankdagboek" : "");
            lijst.Add(new Aansluiting(Aansluitingsoort.Bank, dagboek.Naam, rekening, grootboek, laatste.Eindsaldo, toelichting, dagboek.Code, verschillen));
        }

        // Crediteuren en debiteuren op de openstaande posten (in de tekenconventie van het grootboek): per soort het aantal
        // dat nog open staat en het totaal, opgeteld in de database.
        var perSoort = await db.OpenstaandePosten.GroupBy(p => p.Soort)
            .Select(g => new { Soort = g.Key, Open = g.Count(p => p.Openstaand != 0), Totaal = g.Sum(p => p.Openstaand) })
            .ToDictionaryAsync(g => g.Soort);
        foreach (var (soort, functie, factuursoort, naam) in new[]
                 {
                     (Aansluitingsoort.Crediteuren, Rekeningfunctie.Crediteuren, Factuursoort.Inkoop, "Crediteuren"),
                     (Aansluitingsoort.Debiteuren, Rekeningfunctie.Debiteuren, Factuursoort.Verkoop, "Debiteuren"),
                 })
        {
            var rekeningen = schema.MetFunctie(functie).ToList();
            var posten = perSoort.GetValueOrDefault(factuursoort);
            if (rekeningen.Count == 0 && posten is null)
            {
                continue;
            }

            var aantal = posten?.Open ?? 0;
            lijst.Add(new Aansluiting(soort, naam, Nummers(rekeningen), Saldo(rekeningen), posten?.Totaal ?? 0m,
                $"{aantal} openstaande {(aantal == 1 ? "post" : "posten")}"));
        }

        // Vaste activa: elke activarekening op de aanschafwaarde van de activa, elke afschrijvingsrekening op de
        // cumulatieve afschrijving (na afschrijvingen en desinvesteringen).
        foreach (var r in await ActivaDienst.Aansluiting(db, schema))
        {
            var saldo = await db.GeldendeRegels.Where(x => x.Rekeningnummer == r.Rekening).SumAsync(x => x.Bedrag);
            lijst.Add(new Aansluiting(Aansluitingsoort.Activa, r.Onderwerp, r.Rekening, saldo, r.Bron, r.Toelichting));
        }

        if (schema.MetFunctie(Rekeningfunctie.Vraagposten).ToList() is { Count: > 0 } vraag)
        {
            lijst.Add(new Aansluiting(Aansluitingsoort.Vraagposten, "Vraagposten", Nummers(vraag), Saldo(vraag), null, null));
        }

        foreach (var (functie, naam) in new[] { (Rekeningfunctie.Voorbelasting, "Voorbelasting"), (Rekeningfunctie.AfTeDragenBtw, "Af te dragen btw") })
        {
            if (schema.MetFunctie(functie).ToList() is { Count: > 0 } btw)
            {
                lijst.Add(new Aansluiting(Aansluitingsoort.Btw, naam, Nummers(btw), Saldo(btw), null, null));
            }
        }

        return lijst;
    }

    /// <summary>
    /// Vergelijkt elke geboekte bankmutatie tot en met <paramref name="tot"/> met zijn boeking: staat die nog met
    /// hetzelfde bedrag op de bankrekening? Een boeking die vervallen of verwijderd is, of met een ander bedrag op de
    /// bank staat, komt in de lijst. Daarnaast de boekingen op de bank na het begin van het eerste afschrift die bij
    /// geen mutatie horen (de beginbalans valt daarvoor). Mutaties die nog te verwerken zijn, staan al in de toelichting.
    /// </summary>
    private static async Task<IReadOnlyList<Bankverschil>> Bankcontrole(AdministratieDbContext db, string dagboek, string rekening, DateOnly begin, DateOnly tot)
    {
        var mutaties = await db.Banktransacties.AsNoTracking()
            .Where(t => t.Dagboek == dagboek && t.Status == Banktransactiestatus.Geboekt && t.Datum <= tot)
            .Select(t => new { t.Id, t.Datum, t.Bedrag, t.TegenNaam, t.Omschrijving, t.BoekingId }).ToListAsync();
        // Op de bank: per geldende boeking het saldo van de bankregels, opgeteld in de database (alleen de regels van de
        // rekening, zonder join; zie GeldendeRegelsVan).
        var opBank = await (from r in db.GeldendeRegels
                            where r.Rekeningnummer == rekening
                            group r.Bedrag by r.BoekingId into g
                            select new { Boeking = g.Key, Bedrag = g.Sum() }).ToDictionaryAsync(b => b.Boeking, b => b.Bedrag);

        var afwijkend = mutaties.GroupBy(m => m.BoekingId)
            .Select(g => (Boeking: g.Key, Mutaties: g.ToList(), Gevonden: g.Key is { } id ? opBank.GetValueOrDefault(id) : 0m))
            .Where(g => g.Gevonden != g.Mutaties.Sum(m => m.Bedrag))
            .ToList();
        var bijMutatie = mutaties.Select(m => m.BoekingId).OfType<Guid>().ToHashSet();
        var zonder = opBank.Where(b => !bijMutatie.Contains(b.Key) && b.Value != 0).Select(b => b.Key).ToList();

        // De gegevens van de boekingen alleen voor wat in de lijst komt (ook een vervallen versie: die staat niet op de bank).
        // Van de boekingen zonder mutatie alleen die na het begin van het eerste afschrift: na een ingelezen auditfile
        // zijn dat anders alle bankboekingen van eerdere jaren, bij elke aansluiting (ook op het dashboard).
        var boekingen = new Dictionary<Guid, (string Dagboek, string Boekstuk, DateOnly Datum, string Omschrijving)>();
        foreach (var (ids, inVenster) in new[] { (afwijkend.Select(g => g.Boeking).OfType<Guid>().ToList(), false), (zonder, true) })
        {
            foreach (var deel in ids.Chunk(500))
            {
                var query = db.Boekingen.AsNoTracking().Where(b => deel.Contains(b.Id));
                if (inVenster)
                {
                    query = query.Where(b => b.Datum > begin && b.Datum <= tot);
                }

                foreach (var b in await query.Select(b => new { b.Id, b.Dagboek, b.Boekstuk, b.Datum, b.Omschrijving }).ToListAsync())
                {
                    boekingen[b.Id] = (b.Dagboek, b.Boekstuk, b.Datum, b.Omschrijving);
                }
            }
        }

        var verschillen = afwijkend.SelectMany(g => g.Mutaties.Select(m => new Bankverschil(g.Gevonden == 0 ? Bankverschilsoort.NietInGrootboek : Bankverschilsoort.Afwijkend,
            m.Datum, m.Bedrag, g.Gevonden, Tekst(m.TegenNaam, m.Omschrijving),
            g.Boeking is { } id && boekingen.TryGetValue(id, out var b) ? $"{b.Dagboek} {b.Boekstuk}" : null, m.Id))).ToList();
        // Boekingen op de bank zonder mutatie, na het begin van het eerste afschrift (de beginbalans valt daarvoor).
        verschillen.AddRange(zonder.Where(boekingen.ContainsKey).Select(id => (Bedrag: opBank[id], Boeking: boekingen[id]))
            .Select(x => new Bankverschil(Bankverschilsoort.ZonderMutatie, x.Boeking.Datum, x.Bedrag, x.Bedrag, x.Boeking.Omschrijving, $"{x.Boeking.Dagboek} {x.Boeking.Boekstuk}", null)));
        return [.. verschillen.OrderBy(v => v.Datum).ThenBy(v => v.Bedrag)];
    }

    private static string Tekst(string? naam, string omschrijving) =>
        string.Join(" - ", new[] { naam, omschrijving }.Where(t => !string.IsNullOrWhiteSpace(t)));
}
