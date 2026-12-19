using System.Globalization;
using Boekerhouden.Administratie.Data;
using Boekerhouden.Boekhouding.Activa;
using Boekerhouden.Boekhouding.Grootboek;
using Microsoft.EntityFrameworkCore;
using ActivumEntiteit = Boekerhouden.Administratie.Data.Activum;

namespace Boekerhouden.Administratie.Diensten;

/// <summary>Wat de gebruiker van een actief invult (zie <see cref="Boekhouding.Activa.Activum"/>).</summary>
public sealed record ActivumInvoer(
    string Omschrijving,
    DateOnly Aanschafdatum,
    decimal Aanschafwaarde,
    decimal Restwaarde,
    DateOnly BeginAfschrijving,
    int Looptijd,
    Afschrijvingsmethode Methode,
    string Activarekening,
    string Afschrijvingsrekening,
    string Kostenrekening,
    decimal AfgeschrevenVoorBegin = 0m,
    string? Bron = null,
    string? Notitie = null,
    Privegebruik Privegebruik = Privegebruik.Onbekend,
    decimal? Cataloguswaarde = null)
{
    public Boekhouding.Activa.Activum NaarDomein() =>
        new(Omschrijving.Trim(), Aanschafdatum, Aanschafwaarde, Restwaarde, BeginAfschrijving, Looptijd, Methode, Activarekening.Trim(), Afschrijvingsrekening.Trim(),
            Kostenrekening.Trim(), AfgeschrevenVoorBegin);
}

/// <summary>Een actief in de lijst, met de stand van nu (na gedeeltelijke desinvesteringen).</summary>
/// <param name="Afgeschreven">Cumulatieve afschrijving nu (ook vóór de eerste maand, min wat met een desinvestering wegging).</param>
/// <param name="PerMaand">De afschrijving van de volgende maand volgens het plan; 0 als hij klaar is.</param>
/// <param name="Achterstand">Maanden tot en met de vorige maand die nog niet geboekt zijn.</param>
/// <param name="Gedesinvesteerd">Voor een deel gedesinvesteerd (verkocht, ingeruild of gesloopt).</param>
public sealed record Activaregel(
    Guid Id, int Nummer, string Omschrijving, DateOnly Aanschafdatum, decimal Aanschafwaarde, decimal Afgeschreven, decimal Restwaarde, decimal PerMaand,
    string Activarekening, DateOnly? BuitenGebruikOp, int Achterstand, bool Gedesinvesteerd = false)
{
    public decimal Boekwaarde => BuitenGebruikOp is null ? Aanschafwaarde - Afgeschreven : 0m;
}

/// <summary>Een desinvestering van een actief zoals geboekt.</summary>
/// <param name="Deel">In procenten.</param>
/// <param name="Tegenboeking">Teruggedraaid met deze boeking; leeg = geldt.</param>
/// <param name="Laatste">De laatste die nog geldt: alleen die kan worden teruggedraaid.</param>
public sealed record Desinvesteringsregel(
    long Id, DateOnly Datum, Desinvesteringssoort Soort, decimal Deel, decimal Aanschaf, decimal Afschrijving, decimal Opbrengst, string Boekstuk,
    string? Tegenboeking, bool Laatste)
{
    public decimal Boekwaarde => Aanschaf - Afschrijving;

    public decimal Resultaat => Opbrengst - Boekwaarde;
}

/// <summary>Een actief met zijn plan; <see cref="Vast"/> als er al geboekt is (aanschaf en rekeningen liggen dan vast).</summary>
/// <param name="Boekstukken">Per geboekte maand de boeking, bijv. "MEM 2026-0040".</param>
/// <param name="Aanschafwaarde">Nu, na gedeeltelijke desinvesteringen.</param>
/// <param name="Afgeschreven">Cumulatieve afschrijving nu.</param>
/// <param name="Restwaarde">Restwaarde nu.</param>
/// <param name="TeBoeken">De maanden tot en met de vorige maand die nog niet geboekt zijn.</param>
public sealed record Activumdetail(
    Guid Id, int Nummer, ActivumInvoer Invoer, IReadOnlyList<Afschrijvingsmaand> Plan, IReadOnlyDictionary<DateOnly, string> Boekstukken,
    DateOnly? BuitenGebruikOp, IReadOnlyList<Desinvesteringsregel> Desinvesteringen, bool Vast, DateTimeOffset AangemaaktOp, string AangemaaktDoor,
    decimal Aanschafwaarde, decimal Afgeschreven, decimal Restwaarde, int TeBoeken, IReadOnlyList<Herziening>? Herzieningen = null,
    IReadOnlyList<Extraregel>? Extra = null)
{
    public decimal Boekwaarde => Aanschafwaarde - Afgeschreven;

    /// <summary>De afschrijving van de eerste maand die nog niet geboekt is.</summary>
    public decimal PerMaand => BuitenGebruikOp is null ? Plan.FirstOrDefault(m => !m.Geboekt && m.Bedrag != 0)?.Bedrag ?? 0m : 0m;
}

/// <summary>Een extra afschrijving op de activakaart; <see cref="KanTerug"/> als ze nog terug te draaien is.</summary>
public sealed record Extraregel(long Id, DateOnly Datum, decimal Bedrag, string Kostenrekening, string? Omschrijving, string Boekstuk, string? Tegenboeking, bool KanTerug);

/// <summary>Wat de gebruiker bij een extra afschrijving invult; zonder kostenrekening die van het actief.</summary>
public sealed record Extrainvoer(DateOnly Datum, decimal Bedrag, string? Kostenrekening = null, string? Omschrijving = null);

/// <summary>Wat de gebruiker bij desinvesteren invult.</summary>
/// <param name="Deel">In procenten: 100 = het hele actief.</param>
/// <param name="Opbrengst">Zonder btw; 0 bij sloop.</param>
/// <param name="Opbrengstrekening">Waar de opbrengst nu op staat (een tussenrekening van de verkoop- of inkoopfactuur).</param>
/// <param name="Resultaatrekening">Voor de boekwinst of het boekverlies (winst-en-verliesrekening).</param>
/// <param name="EerstAfschrijven">De afschrijvingen tot en met de maand van de desinvestering eerst boeken (per maand).</param>
public sealed record Desinvesteringsinvoer(
    DateOnly Datum, Desinvesteringssoort Soort, decimal Deel, decimal Opbrengst, string? Opbrengstrekening, string? Resultaatrekening, bool EerstAfschrijven = true);

/// <summary>Een regel van de boeking zoals hij zal worden: rekening met naam, omschrijving en bedrag (debet positief).</summary>
public sealed record Voorstelregel(string Rekening, string Naam, string? Omschrijving, decimal Bedrag);

/// <summary>Wat een desinvestering zal boeken, zonder iets te wijzigen.</summary>
/// <param name="EerstAfschrijven">De afschrijvingen per maand die eerst nog geboekt moeten worden.</param>
/// <param name="Fouten">Waarom het (nog) niet kan; leeg = boeken kan.</param>
public sealed record Desinvesteringsvoorstel(
    IReadOnlyList<Afschrijvingsvoorstel> EerstAfschrijven, Desinvesteringsbedragen? Bedragen, string Omschrijving, IReadOnlyList<Voorstelregel> Boeking, IReadOnlyList<string> Fouten);

/// <summary>Een aanschaf op een activarekening die nog niet als actief is opgenomen, met een voorstel.</summary>
public sealed record Activakandidaat(string Boekstuk, DateOnly Datum, string Omschrijving, string Rekening, decimal Bedrag, ActivumInvoer Voorstel);

/// <summary>Eén afschrijvingsboeking die <see cref="ActivaDienst.Afschrijven"/> zou maken: de datum, hoeveel activa en het bedrag.</summary>
public sealed record Afschrijvingsvoorstel(DateOnly Datum, string Omschrijving, int Activa, decimal Bedrag);

/// <summary>Een actief in de activastaat.</summary>
/// <param name="Vervoermiddel">Een vervoermiddel: dan is het privégebruik vast te leggen.</param>
public sealed record Activastaatpost(Guid Id, int Nummer, string Omschrijving, Activastaatregel Regel, bool Vervoermiddel = false, Privegebruik Privegebruik = Privegebruik.Onbekend);

/// <summary>
/// De activa op één activarekening in de activastaat, met het totaal en het saldo in het grootboek aan het eind van het
/// jaar (aanschaf op de activarekening, cumulatieve afschrijving als positief bedrag).
/// </summary>
public sealed record Activastaatgroep(
    string Activarekening, string Naam, string Afschrijvingsrekening, IReadOnlyList<Activastaatpost> Posten, Activastaatregel Totaal,
    decimal GrootboekAanschaf, decimal GrootboekAfschrijving)
{
    public bool Sluit => GrootboekAanschaf == Totaal.AanschafEind && GrootboekAfschrijving == Totaal.AfschrijvingEind;
}

/// <summary>
/// Vaste activa (Boekhouden, Vaste activa): de activakaart met het afschrijvingsplan, afschrijvingen boeken in het
/// memoriaal (per maand, kwartaal of jaar), desinvesteren (verkoop, inruil, sloop, ook voor een deel) met het boekresultaat, de activastaat met de
/// aansluiting op het grootboek, en voorstellen uit aanschaffingen die al op een activarekening geboekt zijn.
/// Inzien voor iedereen met toegang; wijzigen en boeken alleen het kantoor (recht Boekhouden).
/// </summary>
public sealed class ActivaDienst(Toegang toegang, GrootboekDienst grootboek, AuditDienst audit, TimeProvider tijd)
{
    private static readonly CultureInfo Nederlands = CultureInfo.GetCultureInfo("nl-NL");

    private DateOnly Vandaag => DateOnly.FromDateTime(tijd.GetLocalNow().DateTime);

    public async Task<IReadOnlyList<Activaregel>> Lijst(Uitvoerder wie, Guid administratie)
    {
        await using var db = await toegang.Open(wie, administratie, Recht.Lezen);
        var activa = await db.Activa.AsNoTracking().OrderBy(a => a.Nummer).ToListAsync();
        var geboekt = await Geboekt(db);
        var stappen = await Stappen(db);
        var extras = await Extras(db);
        var vorigeMaand = VorigeMaand;
        return [.. activa.Select(a =>
        {
            var g = geboekt.GetValueOrDefault(a.Id) ?? [];
            var d = stappen.GetValueOrDefault(a.Id) ?? [];
            var x = extras.GetValueOrDefault(a.Id) ?? [];
            var plan = Afschrijvingsplan.Maak(a.NaarDomein(), g, d, x);
            var samen = Samen(g, x);
            var (aanschaf, afgeschreven, rest) = a.BuitenGebruikOp is null ? Stand(a, samen, d) : (a.Aanschafwaarde, a.AfgeschrevenVoorBegin + samen.Values.Sum(), 0m);
            var open = a.BuitenGebruikOp is null ? plan.Where(m => !m.Geboekt && m.Bedrag != 0).ToList() : [];
            return new Activaregel(a.Id, a.Nummer, a.Omschrijving, a.Aanschafdatum, aanschaf, afgeschreven, rest, open.FirstOrDefault()?.Bedrag ?? 0m,
                a.Activarekening, a.BuitenGebruikOp, open.Count(m => m.Maand <= vorigeMaand && m.Bedrag != 0), d.Count > 0);
        })];
    }

    private DateOnly VorigeMaand => new DateOnly(Vandaag.Year, Vandaag.Month, 1).AddMonths(-1);

    public async Task<Activumdetail?> Open(Uitvoerder wie, Guid administratie, Guid id)
    {
        await using var db = await toegang.Open(wie, administratie, Recht.Lezen);
        if (await db.Activa.AsNoTracking().FirstOrDefaultAsync(a => a.Id == id) is not { } a)
        {
            return null;
        }

        var rijen = await db.Afschrijvingen.AsNoTracking().Where(x => x.ActivumId == id).ToListAsync();
        var desinvesteringen = await db.Desinvesteringen.AsNoTracking().Where(x => x.ActivumId == id).OrderBy(x => x.Datum).ThenBy(x => x.Id).ToListAsync();
        var extrarijen = await db.ExtraAfschrijvingen.AsNoTracking().Where(x => x.ActivumId == id).OrderBy(x => x.Datum).ThenBy(x => x.Id).ToListAsync();
        var geboekt = rijen.ToDictionary(r => r.Maand, r => r.Bedrag);
        var stappen = desinvesteringen.Where(x => x.Tegenboeking is null).Select(x => x.NaarStap()).ToList();
        var extra = extrarijen.Where(x => x.Tegenboeking is null).Select(x => x.NaarDomein()).ToList();
        var plan = Afschrijvingsplan.Maak(a.NaarDomein(), geboekt, stappen, extra);
        if (a.BuitenGebruikOp is { } weg)
        {
            plan = [.. plan.Where(m => m.Geboekt || m.Maand <= weg)];
        }

        var laatste = desinvesteringen.LastOrDefault(x => x.Tegenboeking is null)?.Id;
        var (aanschaf, afgeschreven, rest) = Stand(a, Samen(geboekt, extra), stappen);
        var laatstGeboekt = rijen.Count == 0 ? (DateOnly?)null : rijen.Max(x => x.Maand);
        return new Activumdetail(a.Id, a.Nummer, Invoer(a), plan, rijen.ToDictionary(r => r.Maand, r => r.Boekstuk), a.BuitenGebruikOp,
            [.. desinvesteringen.Select(x => new Desinvesteringsregel(x.Id, x.Datum, x.Soort, x.Deel, x.Aanschaf, x.Afschrijving, x.Opbrengst, x.Boekstuk, x.Tegenboeking, x.Id == laatste))],
            rijen.Count > 0 || desinvesteringen.Count > 0 || extrarijen.Count > 0, a.AangemaaktOp, a.AangemaaktDoor, aanschaf, afgeschreven, rest,
            a.BuitenGebruikOp is null ? plan.Count(m => !m.Geboekt && m.Maand <= VorigeMaand && m.Bedrag != 0) : 0, a.HerzieningLijst(),
            [.. extrarijen.Select(x => new Extraregel(x.Id, x.Datum, x.Bedrag, x.Kostenrekening, x.Omschrijving, x.Boekstuk, x.Tegenboeking,
                x.Tegenboeking is null && a.BuitenGebruikOp is null && (laatstGeboekt is not { } l || l <= new DateOnly(x.Datum.Year, x.Datum.Month, 1))))]);
    }

    /// <summary>
    /// De afschrijving wijzigen per datum: vanaf de maand van <paramref name="ingang"/> een ander percentage per jaar
    /// (bijv. van 20% naar 10%). Alleen vooruit: na de laatst geboekte maand. Een herziening in dezelfde maand vervangt
    /// de vorige. Recht Boekhouden; in het wijzigingslog.
    /// </summary>
    public async Task<Uitkomst> Herzie(Uitvoerder wie, Guid administratie, Guid id, DateOnly ingang, decimal percentagePerJaar)
    {
        ArgumentNullException.ThrowIfNull(wie);
        await using var db = await toegang.Open(wie, administratie, Recht.Boekhouden);
        if (await db.Activa.FirstOrDefaultAsync(a => a.Id == id) is not { } a)
        {
            return Uitkomst.Mislukt("Dit actief bestaat niet (meer).");
        }

        if (a.BuitenGebruikOp is not null)
        {
            return Uitkomst.Mislukt("Dit actief is buiten gebruik.");
        }

        var laatst = await db.Afschrijvingen.Where(x => x.ActivumId == id).Select(x => (DateOnly?)x.Maand).MaxAsync();
        var herziening = new Herziening(ingang, Math.Round(percentagePerJaar, 2, MidpointRounding.AwayFromZero));
        if (herziening.Controleer(a.NaarDomein(), laatst).ToList() is { Count: > 0 } fouten)
        {
            return Uitkomst.Mislukt([.. fouten]);
        }

        audit.Voeg(db, wie, AuditActies.ActivumHerzien, $"{a.Nummer} {a.Omschrijving}", $"vanaf {herziening.Maand:MM-yyyy} {Tekst(herziening)}", administratie);
        await BewaarHerziening(db, a, herziening);
        return Uitkomst.Gelukt;
    }

    /// <summary>
    /// De restwaarde wijzigen per datum: vanaf de maand van <paramref name="ingang"/> geldt een andere restwaarde; wat er
    /// dan nog af moet, gaat over de maanden die nog komen. Alleen vooruit (na de laatst geboekte maand), en niet hoger dan
    /// de boekwaarde op dat moment. Recht Boekhouden; in het wijzigingslog.
    /// </summary>
    public async Task<Uitkomst> WijzigRestwaarde(Uitvoerder wie, Guid administratie, Guid id, DateOnly ingang, decimal restwaarde)
    {
        ArgumentNullException.ThrowIfNull(wie);
        await using var db = await toegang.Open(wie, administratie, Recht.Boekhouden);
        if (await db.Activa.FirstOrDefaultAsync(a => a.Id == id) is not { } a)
        {
            return Uitkomst.Mislukt("Dit actief bestaat niet (meer).");
        }

        if (a.BuitenGebruikOp is not null)
        {
            return Uitkomst.Mislukt("Dit actief is buiten gebruik.");
        }

        var laatst = await db.Afschrijvingen.Where(x => x.ActivumId == id).Select(x => (DateOnly?)x.Maand).MaxAsync();
        var herziening = new Herziening(ingang, null, Math.Round(restwaarde, 2, MidpointRounding.AwayFromZero));
        if (herziening.Controleer(a.NaarDomein(), laatst).ToList() is { Count: > 0 } fouten)
        {
            return Uitkomst.Mislukt([.. fouten]);
        }

        // De boekwaarde aan het begin van de ingangsmaand, volgens het plan zoals het nu is.
        var geboekt = await db.Afschrijvingen.AsNoTracking().Where(x => x.ActivumId == id).ToDictionaryAsync(x => x.Maand, x => x.Bedrag);
        var plan = Afschrijvingsplan.Maak(a.NaarDomein(), geboekt, (await Stappen(db)).GetValueOrDefault(id), (await Extras(db)).GetValueOrDefault(id));
        var boekwaarde = plan.LastOrDefault(m => m.Maand < herziening.Maand)?.Boekwaarde ?? a.Aanschafwaarde - a.AfgeschrevenVoorBegin;
        if (herziening.Restwaarde > boekwaarde)
        {
            return Uitkomst.Mislukt($"De restwaarde is hoger dan de boekwaarde aan het begin van {herziening.Maand.ToString("MMMM yyyy", Nederlands)} ({Weergave.Bedrag(boekwaarde)}).");
        }

        audit.Voeg(db, wie, AuditActies.ActivumHerzien, $"{a.Nummer} {a.Omschrijving}", $"vanaf {herziening.Maand:MM-yyyy} {Tekst(herziening)}", administratie);
        await BewaarHerziening(db, a, herziening);
        return Uitkomst.Gelukt;
    }

    /// <summary>Een wijziging in dezelfde maand vult de vorige aan (percentage en restwaarde samen).</summary>
    private static async Task BewaarHerziening(AdministratieDbContext db, ActivumEntiteit a, Herziening herziening)
    {
        var bestaand = a.HerzieningLijst().FirstOrDefault(h => h.Maand == herziening.Maand);
        var nieuw = bestaand?.Met(herziening) ?? herziening with { Ingang = herziening.Maand };
        a.ZetHerzieningen([.. a.HerzieningLijst().Where(h => h.Maand != herziening.Maand), nieuw]);
        await db.SaveChangesAsync();
    }

    /// <summary>De wijziging in woorden, bijv. "10% per jaar, restwaarde 500,00".</summary>
    public static string Tekst(Herziening herziening)
    {
        ArgumentNullException.ThrowIfNull(herziening);
        return string.Join(", ", new[]
        {
            herziening.PercentagePerJaar is { } p ? $"{p.ToString("0.##", Nederlands)}% per jaar" : null,
            herziening.Restwaarde is { } r ? $"restwaarde {Weergave.Bedrag(r)}" : null,
        }.OfType<string>());
    }

    /// <summary>
    /// Een extra afschrijving op een datum (bijv. een bijzondere waardevermindering): één memoriaalboeking, kosten
    /// (debet) tegen de cumulatieve afschrijving (credit). Het plan schrijft daarna minder af; wat ervoor ligt, blijft. Niet
    /// meer dan de boekwaarde en niet in een afgesloten periode. Recht Boekhouden; in het wijzigingslog.
    /// </summary>
    public async Task<Uitkomst> ExtraAfschrijven(Uitvoerder wie, Guid administratie, Guid id, Extrainvoer invoer)
    {
        ArgumentNullException.ThrowIfNull(wie);
        ArgumentNullException.ThrowIfNull(invoer);
        await using var db = await toegang.Open(wie, administratie, Recht.Boekhouden);
        await using var transactie = await db.Database.BeginTransactionAsync();
        await db.Vergrendel(administratie);
        if (await db.Activa.FirstOrDefaultAsync(a => a.Id == id) is not { } a)
        {
            return Uitkomst.Mislukt("Dit actief bestaat niet (meer).");
        }

        var fouten = new List<string>();
        if (a.BuitenGebruikOp is not null)
        {
            fouten.Add("Dit actief is buiten gebruik.");
        }

        var bedrag = Math.Round(invoer.Bedrag, 2, MidpointRounding.AwayFromZero);
        if (bedrag <= 0 || bedrag != invoer.Bedrag)
        {
            fouten.Add("Vul een bedrag groter dan 0 in, met hoogstens twee decimalen.");
        }

        if (invoer.Datum < a.Aanschafdatum)
        {
            fouten.Add("Een extra afschrijving kan niet vóór de aanschafdatum.");
        }

        var geboekt = Samen(await db.Afschrijvingen.AsNoTracking().Where(x => x.ActivumId == id).ToDictionaryAsync(x => x.Maand, x => x.Bedrag),
            (await Extras(db)).GetValueOrDefault(id) ?? []);
        var stand = Stand(a, geboekt, (await Stappen(db)).GetValueOrDefault(id) ?? []);
        if (bedrag > stand.Aanschaf - stand.Afgeschreven)
        {
            fouten.Add($"Het bedrag is hoger dan de boekwaarde ({Weergave.Bedrag(stand.Aanschaf - stand.Afgeschreven)}).");
        }

        var (schema, dagboeken) = await GrootboekDienst.Inrichting(db);
        var kosten = string.IsNullOrWhiteSpace(invoer.Kostenrekening) ? a.Kostenrekening : invoer.Kostenrekening.Trim();
        if (schema.Zoek(kosten) is not { IsBalans: false, Functie: Rekeningfunctie.Geen })
        {
            fouten.Add("Kies een kostenrekening in de winst-en-verliesrekening.");
        }

        if (await GrootboekDienst.Afgesloten(db, administratie, invoer.Datum) is { } afgesloten)
        {
            fouten.Add(afgesloten);
        }

        if (dagboeken.FirstOrDefault(d => d.Soort == Dagboeksoort.Memoriaal) is not { } memoriaal)
        {
            fouten.Add("Er is geen memoriaal.");
        }
        else if (fouten.Count == 0)
        {
            var omschrijving = Kort(Leeg(invoer.Omschrijving, 200) ?? $"Extra afschrijving {a.Nummer} {a.Omschrijving}");
            var boekstuk = await GrootboekDienst.VolgendBoekstuk(db, memoriaal.Code, invoer.Datum.Year);
            var post = new Journaalpost(memoriaal.Code, boekstuk, invoer.Datum, omschrijving,
                [new Journaalregel(kosten, bedrag, omschrijving), new Journaalregel(a.Afschrijvingsrekening, -bedrag, omschrijving)]);
            if (Journaalcontrole.Controleer(post, schema, dagboeken) is { Count: > 0 } controle)
            {
                return Uitkomst.Mislukt([.. controle]);
            }

            await grootboek.VoegToeAanKeten(db, administratie, post, wie);
            db.ExtraAfschrijvingen.Add(new ActivumExtraAfschrijving
            {
                AdministratieId = administratie,
                ActivumId = a.Id,
                Datum = invoer.Datum,
                Bedrag = bedrag,
                Kostenrekening = kosten,
                Omschrijving = Leeg(invoer.Omschrijving, 200),
                Boekstuk = $"{memoriaal.Code} {boekstuk}",
                GeboektOp = tijd.GetUtcNow(),
                GeboektDoor = wie.Naam,
            });
            audit.Voeg(db, wie, AuditActies.ActivumExtraAfgeschreven, $"{a.Nummer} {a.Omschrijving}",
                $"{Weergave.Datum(invoer.Datum)} {bedrag:0.00} op {kosten}; {memoriaal.Code} {boekstuk}", administratie);
            await db.SaveChangesAsync();
            await transactie.CommitAsync();
            return Uitkomst.Gelukt;
        }

        return Uitkomst.Mislukt([.. fouten]);
    }

    /// <summary>
    /// Draait een extra afschrijving terug met een tegenboeking op dezelfde datum. Niet als er na haar maand al gewoon is
    /// afgeschreven (die bedragen gaan uit van wat er toen over was).
    /// </summary>
    public async Task<Uitkomst> TerugdraaienExtra(Uitvoerder wie, Guid administratie, long extra)
    {
        ArgumentNullException.ThrowIfNull(wie);
        await using var db = await toegang.Open(wie, administratie, Recht.Boekhouden);
        await using var transactie = await db.Database.BeginTransactionAsync();
        await db.Vergrendel(administratie);
        if (await db.ExtraAfschrijvingen.FirstOrDefaultAsync(d => d.Id == extra && d.Tegenboeking == null) is not { } x)
        {
            return Uitkomst.Mislukt("Deze extra afschrijving bestaat niet (meer) of is al teruggedraaid.");
        }

        var maand = new DateOnly(x.Datum.Year, x.Datum.Month, 1);
        if (await db.Afschrijvingen.AnyAsync(a => a.ActivumId == x.ActivumId && a.Maand > maand))
        {
            return Uitkomst.Mislukt("Na deze extra afschrijving is er al afgeschreven. Draai die afschrijvingen eerst terug.");
        }

        if (await db.Desinvesteringen.AnyAsync(d => d.ActivumId == x.ActivumId && d.Tegenboeking == null && d.Datum >= x.Datum))
        {
            return Uitkomst.Mislukt("Na deze extra afschrijving is het actief (deels) gedesinvesteerd; draai dat eerst terug.");
        }

        if (await GrootboekDienst.GeldendeBoeking(db, x.Boekstuk) is not { Regels.Count: > 0 } boeking)
        {
            return Uitkomst.Mislukt($"Boeking {x.Boekstuk} bestaat niet meer.");
        }

        if (await GrootboekDienst.Afgesloten(db, administratie, boeking.Datum) is { } afgesloten)
        {
            return Uitkomst.Mislukt(afgesloten);
        }

        var boekstuk = await GrootboekDienst.VolgendBoekstuk(db, boeking.Dagboek, boeking.Datum.Year);
        var tegen = boeking.NaarDomein().Tegenboeking(boekstuk, boeking.Datum, Kort($"Terugdraaien {x.Boekstuk}: {boeking.Omschrijving}"));
        (await grootboek.VoegToeAanKeten(db, administratie, tegen, wie)).Herstelt = boeking.Id;
        x.Tegenboeking = $"{boeking.Dagboek} {boekstuk}";
        var a = await db.Activa.SingleAsync(y => y.Id == x.ActivumId);
        audit.Voeg(db, wie, AuditActies.ExtraAfschrijvingTeruggedraaid, $"{a.Nummer} {a.Omschrijving}", $"{x.Boekstuk}; tegenboeking {x.Tegenboeking}", administratie);
        await db.SaveChangesAsync();
        await transactie.CommitAsync();
        return Uitkomst.Gelukt;
    }

    /// <summary>Een herziening weer weghalen, zolang er vanaf haar maand nog niets is geboekt.</summary>
    public async Task<Uitkomst> VerwijderHerziening(Uitvoerder wie, Guid administratie, Guid id, DateOnly maand)
    {
        ArgumentNullException.ThrowIfNull(wie);
        await using var db = await toegang.Open(wie, administratie, Recht.Boekhouden);
        if (await db.Activa.FirstOrDefaultAsync(a => a.Id == id) is not { } a || a.HerzieningLijst().FirstOrDefault(h => h.Maand == maand) is not { } herziening)
        {
            return Uitkomst.Mislukt("Deze wijziging bestaat niet (meer).");
        }

        if (await db.Afschrijvingen.AnyAsync(x => x.ActivumId == id && x.Maand >= maand))
        {
            return Uitkomst.Mislukt("Vanaf deze maand is al afgeschreven; de wijziging blijft staan.");
        }

        a.ZetHerzieningen(a.HerzieningLijst().Where(h => h.Maand != maand));
        audit.Voeg(db, wie, AuditActies.ActivumHerzieningVerwijderd, $"{a.Nummer} {a.Omschrijving}", $"vanaf {maand:MM-yyyy} {Tekst(herziening)}", administratie);
        await db.SaveChangesAsync();
        return Uitkomst.Gelukt;
    }

    /// <summary>Aanschafwaarde, cumulatieve afschrijving en restwaarde nu: na de geboekte afschrijvingen en desinvesteringen.</summary>
    private static (decimal Aanschaf, decimal Afgeschreven, decimal Restwaarde) Stand(ActivumEntiteit a, IReadOnlyDictionary<DateOnly, decimal> geboekt, IReadOnlyList<Desinvesteringsstap> stappen) =>
        (a.Aanschafwaarde - stappen.Sum(d => d.Aanschaf), a.AfgeschrevenVoorBegin + geboekt.Values.Sum() - stappen.Sum(d => d.Afschrijving), a.Restwaarde - stappen.Sum(d => d.Restwaarde));

    /// <summary>Per actief de desinvesteringen die gelden (niet teruggedraaid).</summary>
    private static async Task<Dictionary<Guid, List<Desinvesteringsstap>>> Stappen(AdministratieDbContext db) =>
        (await db.Desinvesteringen.AsNoTracking().Where(d => d.Tegenboeking == null).OrderBy(d => d.Datum).ToListAsync())
            .GroupBy(d => d.ActivumId).ToDictionary(g => g.Key, g => g.Select(d => d.NaarStap()).ToList());

    private static ActivumInvoer Invoer(ActivumEntiteit a) =>
        new(a.Omschrijving, a.Aanschafdatum, a.Aanschafwaarde, a.Restwaarde, a.BeginAfschrijving, a.Looptijd, a.Methode, a.Activarekening, a.Afschrijvingsrekening,
            a.Kostenrekening, a.AfgeschrevenVoorBegin, a.Bron, a.Notitie, a.Privegebruik, a.Cataloguswaarde);

    /// <summary>Per actief de extra afschrijvingen die gelden (niet teruggedraaid).</summary>
    private static async Task<Dictionary<Guid, List<Extraafschrijving>>> Extras(AdministratieDbContext db) =>
        (await db.ExtraAfschrijvingen.AsNoTracking().Where(x => x.Tegenboeking == null).OrderBy(x => x.Datum).ToListAsync())
            .GroupBy(x => x.ActivumId).ToDictionary(g => g.Key, g => g.Select(x => x.NaarDomein()).ToList());

    /// <summary>
    /// De geboekte afschrijvingen per maand met de extra afschrijvingen erbij opgeteld: voor de stand en de activastaat,
    /// die alleen optellen (het plan houdt ze apart).
    /// </summary>
    private static Dictionary<DateOnly, decimal> Samen(IReadOnlyDictionary<DateOnly, decimal> geboekt, IReadOnlyList<Extraafschrijving> extra)
    {
        var samen = geboekt.ToDictionary(g => g.Key, g => g.Value);
        foreach (var x in extra)
        {
            samen[x.Maand] = samen.GetValueOrDefault(x.Maand) + x.Bedrag;
        }

        return samen;
    }

    /// <summary>Per actief de geboekte afschrijvingen per maand.</summary>
    private static async Task<Dictionary<Guid, Dictionary<DateOnly, decimal>>> Geboekt(AdministratieDbContext db) =>
        (await db.Afschrijvingen.AsNoTracking().Select(x => new { x.ActivumId, x.Maand, x.Bedrag }).ToListAsync())
            .GroupBy(x => x.ActivumId).ToDictionary(g => g.Key, g => g.ToDictionary(x => x.Maand, x => x.Bedrag));

    /// <summary>
    /// Nieuw of gewijzigd. Zijn er al afschrijvingen geboekt, dan liggen aanschaf, begin, methode en rekeningen vast;
    /// omschrijving, restwaarde, looptijd en notitie kunnen nog (wat er nog af moet, gaat over de resterende maanden).
    /// </summary>
    public async Task<Uitkomst<Guid>> Bewaar(Uitvoerder wie, Guid administratie, Guid? id, ActivumInvoer invoer)
    {
        ArgumentNullException.ThrowIfNull(wie);
        ArgumentNullException.ThrowIfNull(invoer);
        await using var db = await toegang.Open(wie, administratie, Recht.Boekhouden);
        var (schema, _) = await GrootboekDienst.Inrichting(db);
        var domein = invoer.NaarDomein();
        var fouten = domein.Controleer(schema).ToList();
        if (fouten.Count > 0)
        {
            return Uitkomst<Guid>.Mislukt([.. fouten]);
        }

        ActivumEntiteit? a = null;
        if (id is { } bestaand)
        {
            if (await db.Activa.FirstOrDefaultAsync(x => x.Id == bestaand) is not { } gevonden)
            {
                return Uitkomst<Guid>.Mislukt("Dit actief bestaat niet (meer).");
            }

            a = gevonden;
            var geboekt = Samen(await db.Afschrijvingen.AsNoTracking().Where(x => x.ActivumId == bestaand).ToDictionaryAsync(x => x.Maand, x => x.Bedrag),
                (await Extras(db)).GetValueOrDefault(bestaand) ?? []);
            var stappen = (await Stappen(db)).GetValueOrDefault(bestaand) ?? [];
            var oud = a.NaarDomein();
            if (geboekt.Count > 0 || stappen.Count > 0 || a.BuitenGebruikOp is not null)
            {
                if (oud with { Omschrijving = domein.Omschrijving, Restwaarde = domein.Restwaarde, Looptijd = domein.Looptijd, Herzieningen = domein.Herzieningen } != domein)
                {
                    return Uitkomst<Guid>.Mislukt("Er zijn al afschrijvingen geboekt: aanschaf, begin, methode en rekeningen liggen vast. Omschrijving, restwaarde en looptijd kunnen nog.");
                }

                if (a.BuitenGebruikOp is not null && (domein.Restwaarde != oud.Restwaarde || domein.Looptijd != oud.Looptijd))
                {
                    return Uitkomst<Guid>.Mislukt("Dit actief is buiten gebruik; alleen de omschrijving en de notitie kunnen nog.");
                }

                if (domein.Afschrijfbaar - domein.AfgeschrevenVoorBegin - geboekt.Values.Sum() - stappen.Sum(d => d.Aanschaf - d.Afschrijving - d.Restwaarde) < 0)
                {
                    return Uitkomst<Guid>.Mislukt("Er is al meer afgeschreven dan de aanschafwaarde min deze restwaarde.");
                }
            }
        }

        if (a is null)
        {
            var nummer = (await db.Activa.Select(x => (int?)x.Nummer).MaxAsync() ?? 0) + 1;
            a = new ActivumEntiteit { Id = Guid.NewGuid(), AdministratieId = administratie, Nummer = nummer, AangemaaktOp = tijd.GetUtcNow(), AangemaaktDoor = wie.Naam };
            db.Activa.Add(a);
        }

        (a.Omschrijving, a.Aanschafdatum, a.Aanschafwaarde, a.Restwaarde, a.BeginAfschrijving, a.Looptijd, a.Methode) =
            (domein.Omschrijving, domein.Aanschafdatum, domein.Aanschafwaarde, domein.Restwaarde, domein.EersteMaand, domein.Methode == Afschrijvingsmethode.Geen ? 0 : domein.Looptijd, domein.Methode);
        (a.Activarekening, a.Afschrijvingsrekening, a.Kostenrekening, a.AfgeschrevenVoorBegin) =
            (domein.Activarekening, domein.Afschrijvingsrekening, domein.Kostenrekening, domein.AfgeschrevenVoorBegin);
        (a.Bron, a.Notitie) = (Leeg(invoer.Bron, 100), Leeg(invoer.Notitie, 1000));
        (a.Privegebruik, a.Cataloguswaarde) = (invoer.Privegebruik, invoer.Cataloguswaarde is > 0 ? invoer.Cataloguswaarde : null);
        audit.Voeg(db, wie, id is null ? AuditActies.ActivumToegevoegd : AuditActies.ActivumGewijzigd, $"{a.Nummer} {a.Omschrijving}",
            $"{a.Aanschafwaarde:0.00}, {a.Looptijd} maanden, rest {a.Restwaarde:0.00}", administratie);
        await db.SaveChangesAsync();
        return Uitkomst<Guid>.Met(a.Id);
    }

    /// <summary>
    /// Bij een vervoermiddel vastleggen of er privégebruik is en hoe dat is onderbouwd (ook als het actief al vastligt).
    /// Alleen het kantoor.
    /// </summary>
    public async Task<Uitkomst> ZetPrivegebruik(Uitvoerder wie, Guid administratie, Guid id, Privegebruik privegebruik)
    {
        await using var db = await toegang.Open(wie, administratie, Recht.Boekhouden);
        if (await db.Activa.FirstOrDefaultAsync(x => x.Id == id) is not { } a)
        {
            return Uitkomst.Mislukt("Dit actief bestaat niet (meer).");
        }

        if (a.Privegebruik == privegebruik)
        {
            return Uitkomst.Gelukt;
        }

        var oud = a.Privegebruik;
        a.Privegebruik = privegebruik;
        audit.Voeg(db, wie, AuditActies.ActivumGewijzigd, $"{a.Nummer} {a.Omschrijving}",
            $"privégebruik: {Privegebruikcontrole.Naam(oud)} → {Privegebruikcontrole.Naam(privegebruik)}", administratie);
        await db.SaveChangesAsync();
        return Uitkomst.Gelukt;
    }

    /// <summary>De vervoermiddelen onder de vaste activa, voor de controle op de btw privégebruik.</summary>
    internal static async Task<IReadOnlyList<Vervoermiddel>> Vervoermiddelen(AdministratieDbContext db, Rekeningschema schema) =>
        [.. (await db.Activa.AsNoTracking().OrderBy(a => a.Nummer).ToListAsync())
            .Where(a => Privegebruikcontrole.IsVervoermiddel(schema.Zoek(a.Activarekening), a.Omschrijving))
            .Select(a => new Vervoermiddel(a.Id, a.Nummer, a.Omschrijving, a.Aanschafdatum, Privegebruikcontrole.InGebruik(a.Aanschafdatum, a.BeginAfschrijving), a.BuitenGebruikOp, a.Privegebruik, a.Cataloguswaarde))];

    /// <summary>Verwijdert een actief; alleen als er nog niets voor geboekt is.</summary>
    public async Task<Uitkomst> Verwijder(Uitvoerder wie, Guid administratie, Guid id)
    {
        ArgumentNullException.ThrowIfNull(wie);
        await using var db = await toegang.Open(wie, administratie, Recht.Boekhouden);
        if (await db.Activa.FirstOrDefaultAsync(x => x.Id == id) is not { } a)
        {
            return Uitkomst.Mislukt("Dit actief bestaat niet (meer).");
        }

        if (a.BuitenGebruikOp is not null || await db.Afschrijvingen.AnyAsync(x => x.ActivumId == id) || await db.Desinvesteringen.AnyAsync(x => x.ActivumId == id)
            || await db.ExtraAfschrijvingen.AnyAsync(x => x.ActivumId == id))
        {
            return Uitkomst.Mislukt("Voor dit actief is al geboekt; verwijderen kan niet meer.");
        }

        db.Activa.Remove(a);
        audit.Voeg(db, wie, AuditActies.ActivumVerwijderd, $"{a.Nummer} {a.Omschrijving}", null, administratie);
        await db.SaveChangesAsync();
        return Uitkomst.Gelukt;
    }

    /// <summary>
    /// Welke afschrijvingsboekingen <see cref="Afschrijven"/> zou maken: alle maanden tot en met <paramref name="tot"/>
    /// die nog niet geboekt zijn, per hele periode (maand, kwartaal of jaar) waarvan het eind niet na de maand van
    /// <paramref name="tot"/> ligt.
    /// </summary>
    /// <param name="alleen">Alleen dit actief (de knop op de activakaart); leeg = alle activa.</param>
    public async Task<IReadOnlyList<Afschrijvingsvoorstel>> TeAfschrijven(Uitvoerder wie, Guid administratie, DateOnly tot, Afschrijvingsfrequentie frequentie, Guid? alleen = null)
    {
        await using var db = await toegang.Open(wie, administratie, Recht.Lezen);
        return [.. (await Perioden(db, tot, frequentie, alleen)).Select(Voorstel)];
    }

    private static Afschrijvingsvoorstel Voorstel(Afschrijvingsperiode p) =>
        new(p.Datum, p.Omschrijving, p.Maanden.Select(m => m.Activum.Id).Distinct().Count(), p.Maanden.Sum(m => m.Bedrag));

    private sealed record Teboeken(ActivumEntiteit Activum, DateOnly Maand, decimal Bedrag);

    private sealed record Afschrijvingsperiode(DateOnly Datum, string Omschrijving, IReadOnlyList<Teboeken> Maanden);

    private static async Task<IReadOnlyList<Afschrijvingsperiode>> Perioden(AdministratieDbContext db, DateOnly tot, Afschrijvingsfrequentie frequentie, Guid? alleen = null)
    {
        var eind = Afsluiting.Maandeinde(tot);
        var activa = await db.Activa.Where(a => a.BuitenGebruikOp == null && a.Methode != Afschrijvingsmethode.Geen && (alleen == null || a.Id == alleen))
            .OrderBy(a => a.Nummer).ToListAsync();
        var geboekt = await Geboekt(db);
        var stappen = await Stappen(db);
        var extras = await Extras(db);
        var maanden = activa.SelectMany(a => Afschrijvingsplan.Maak(a.NaarDomein(), geboekt.GetValueOrDefault(a.Id) ?? [], stappen.GetValueOrDefault(a.Id), extras.GetValueOrDefault(a.Id))
                .Where(m => !m.Geboekt && m.Bedrag != 0 && Afschrijvingsplan.Periodeeinde(m.Maand, frequentie) <= eind)
                .Select(m => new Teboeken(a, m.Maand, m.Bedrag)))
            .ToList();
        return [.. maanden.GroupBy(m => Afschrijvingsplan.Periodeeinde(m.Maand, frequentie)).OrderBy(g => g.Key)
            .Select(g => new Afschrijvingsperiode(g.Key, $"Afschrijvingen {Periode(g.Key, frequentie)}", [.. g]))];
    }

    private static string Periode(DateOnly einde, Afschrijvingsfrequentie frequentie) => frequentie switch
    {
        Afschrijvingsfrequentie.Kwartaal => $"{(einde.Month + 2) / 3}e kwartaal {einde.Year}",
        Afschrijvingsfrequentie.Jaar => einde.Year.ToString(CultureInfo.InvariantCulture),
        _ => einde.ToString("MMMM yyyy", Nederlands),
    };

    /// <summary>
    /// Boekt de afschrijvingen tot en met <paramref name="tot"/> in het memoriaal: per periode één boeking op de laatste
    /// dag, met per actief de kosten (debet) tegen de cumulatieve afschrijving (credit). Niet in een afgesloten periode.
    /// Geeft het aantal boekingen.
    /// </summary>
    public async Task<Uitkomst<int>> Afschrijven(Uitvoerder wie, Guid administratie, DateOnly tot, Afschrijvingsfrequentie frequentie, Guid? alleen = null)
    {
        ArgumentNullException.ThrowIfNull(wie);
        await using var db = await toegang.Open(wie, administratie, Recht.Boekhouden);
        var (schema, dagboeken) = await GrootboekDienst.Inrichting(db);
        if (Memoriaal(dagboeken) is not { } memoriaal)
        {
            return Uitkomst<int>.Mislukt("Deze administratie heeft geen memoriaal.");
        }

        await using var transactie = await db.Database.BeginTransactionAsync();
        await db.Vergrendel(administratie);
        var perioden = await Perioden(db, tot, frequentie, alleen);
        if (perioden.Count == 0)
        {
            return Uitkomst<int>.Mislukt($"Er is tot en met {Weergave.Datum(Afsluiting.Maandeinde(tot))} niets meer af te schrijven.");
        }

        if (await BoekAfschrijvingen(db, administratie, memoriaal, schema, dagboeken, perioden, wie) is { Count: > 0 } fouten)
        {
            return Uitkomst<int>.Mislukt([.. fouten]);
        }

        var boekingen = perioden.Sum(p => (p.Maanden.Select(m => m.Activum.Id).Distinct().Count() + ActivaPerBoeking - 1) / ActivaPerBoeking);
        audit.Voeg(db, wie, AuditActies.AfschrijvingenGeboekt, $"t/m {Weergave.Datum(perioden[^1].Datum)}",
            $"{boekingen} {(boekingen == 1 ? "boeking" : "boekingen")}; {perioden.Sum(p => p.Maanden.Sum(m => m.Bedrag)):0.00}", administratie);
        await db.SaveChangesAsync();
        await transactie.CommitAsync();
        return Uitkomst<int>.Met(boekingen);
    }

    /// <summary>Hoeveel activa hoogstens in één afschrijvingsboeking staan (twee regels per actief).</summary>
    internal const int ActivaPerBoeking = 200;

    private static Dagboek? Memoriaal(IReadOnlyList<Dagboek> dagboeken) =>
        dagboeken.Where(d => d.Soort == Dagboeksoort.Memoriaal).OrderBy(d => d.Code != "MEM").FirstOrDefault();

    /// <summary>Boekt de perioden in het memoriaal (binnen de transactie van de aanroeper); geeft de fouten, leeg = gelukt.</summary>
    private async Task<IReadOnlyList<string>> BoekAfschrijvingen(
        AdministratieDbContext db, Guid administratie, Dagboek memoriaal, Rekeningschema schema, IReadOnlyList<Dagboek> dagboeken, IReadOnlyList<Afschrijvingsperiode> perioden, Uitvoerder wie)
    {
        if (await GrootboekDienst.Afgesloten(db, administratie, [.. perioden.Select(p => p.Datum)]) is { } afgesloten)
        {
            return [afgesloten];
        }

        foreach (var periode in perioden)
        {
            // Per actief twee regels; meer dan ActivaPerBoeking activa gaan in meer boekingen (een boeking heeft een maximum aan regels).
            var delen = periode.Maanden.GroupBy(m => m.Activum).Chunk(ActivaPerBoeking).ToList();
            for (var d = 0; d < delen.Count; d++)
            {
                var boekstuk = await GrootboekDienst.VolgendBoekstuk(db, memoriaal.Code, periode.Datum.Year);
                var regels = delen[d].SelectMany(g =>
                {
                    var bedrag = g.Sum(m => m.Bedrag);
                    var omschrijving = Kort($"Afschrijving {g.Key.Nummer} {g.Key.Omschrijving}");
                    return new[] { new Journaalregel(g.Key.Kostenrekening, bedrag, omschrijving), new Journaalregel(g.Key.Afschrijvingsrekening, -bedrag, omschrijving) };
                });
                var omschrijvingBoeking = delen.Count == 1 ? periode.Omschrijving : $"{periode.Omschrijving} ({d + 1}/{delen.Count})";
                var post = new Journaalpost(memoriaal.Code, boekstuk, periode.Datum, omschrijvingBoeking, [.. regels]);
                if (Journaalcontrole.Controleer(post, schema, dagboeken) is { Count: > 0 } fouten)
                {
                    return fouten;
                }

                await grootboek.VoegToeAanKeten(db, administratie, post, wie);
                foreach (var m in delen[d].SelectMany(g => g))
                {
                    db.Afschrijvingen.Add(new Afschrijving { AdministratieId = administratie, ActivumId = m.Activum.Id, Maand = m.Maand, Bedrag = m.Bedrag, Boekstuk = $"{memoriaal.Code} {boekstuk}" });
                }

                await db.SaveChangesAsync();
            }
        }

        return [];
    }

    /// <summary>
    /// Wat een desinvestering zou boeken: eerst de afschrijvingen die nog open staan tot en met de maand (per maand),
    /// dan de bedragen (naar rato bij een deel) en de memoriaalboeking. Wijzigt niets; met de fouten als het nog niet kan.
    /// </summary>
    public async Task<Desinvesteringsvoorstel> VoorstelDesinvestering(Uitvoerder wie, Guid administratie, Guid id, Desinvesteringsinvoer invoer)
    {
        ArgumentNullException.ThrowIfNull(invoer);
        await using var db = await toegang.Open(wie, administratie, Recht.Lezen);
        return (await Desinvestering(db, administratie, id, invoer)).Voorstel;
    }

    private sealed record Desinvesteringsplan(Desinvesteringsvoorstel Voorstel, ActivumEntiteit? Activum, IReadOnlyList<Afschrijvingsperiode> Eerst, Dagboek? Memoriaal);

    private static async Task<Desinvesteringsplan> Desinvestering(AdministratieDbContext db, Guid administratie, Guid id, Desinvesteringsinvoer invoer)
    {
        var (schema, dagboeken) = await GrootboekDienst.Inrichting(db);
        var fouten = new List<string>();
        if (await db.Activa.FirstOrDefaultAsync(x => x.Id == id) is not { } a)
        {
            return new(new([], null, "", [], ["Dit actief bestaat niet (meer)."]), null, [], null);
        }

        var memoriaal = Memoriaal(dagboeken);
        if (memoriaal is null)
        {
            fouten.Add("Deze administratie heeft geen memoriaal.");
        }

        if (a.BuitenGebruikOp is not null)
        {
            fouten.Add("Dit actief is al helemaal gedesinvesteerd.");
        }

        if (invoer.Datum < a.Aanschafdatum)
        {
            fouten.Add("Desinvesteren kan niet vóór de aanschaf.");
        }

        if (invoer.Deel is <= 0 or > 100)
        {
            fouten.Add("Vul een deel tussen 0 en 100% in.");
        }

        var opbrengst = invoer.Soort == Desinvesteringssoort.Sloop ? 0m : invoer.Opbrengst;
        if (opbrengst < 0)
        {
            fouten.Add("De opbrengst kan niet negatief zijn.");
        }

        var resultaatrekening = schema.Zoek(invoer.Resultaatrekening?.Trim());
        if (resultaatrekening is not { IsBalans: false, Functie: Rekeningfunctie.Geen })
        {
            fouten.Add("Kies voor het boekresultaat een rekening in de winst-en-verliesrekening.");
        }

        var opbrengstrekening = opbrengst == 0 ? null : schema.Zoek(invoer.Opbrengstrekening?.Trim());
        if (opbrengst != 0 && opbrengstrekening is not { Functie: Rekeningfunctie.Geen })
        {
            fouten.Add(invoer.Soort == Desinvesteringssoort.Inruil
                ? "Kies de rekening waarop de inruilwaarde nu staat (geen bank, debiteuren, crediteuren of btw)."
                : "Kies de rekening waarop de opbrengst nu staat (geen bank, debiteuren, crediteuren of btw).");
        }

        // Eerst de afschrijvingen tot en met de maand van de desinvestering.
        var geboekt = await db.Afschrijvingen.AsNoTracking().Where(x => x.ActivumId == id).ToDictionaryAsync(x => x.Maand, x => x.Bedrag);
        var stappen = (await Stappen(db)).GetValueOrDefault(id) ?? [];
        var maand = new DateOnly(invoer.Datum.Year, invoer.Datum.Month, 1);
        var eerst = a.BuitenGebruikOp is null ? await Perioden(db, invoer.Datum, Afschrijvingsfrequentie.Maand, id) : [];
        if (eerst.Count > 0 && !invoer.EerstAfschrijven)
        {
            fouten.Add($"Boek eerst de afschrijvingen tot en met {maand.ToString("MMMM yyyy", Nederlands)}.");
        }

        var (aanschaf, afgeschreven, rest) = Stand(a, Samen(geboekt, (await Extras(db)).GetValueOrDefault(id) ?? []), stappen);
        afgeschreven += eerst.Sum(p => p.Maanden.Sum(m => m.Bedrag));
        if (await GrootboekDienst.Afgesloten(db, administratie, invoer.Datum) is { } afgesloten)
        {
            fouten.Add(afgesloten);
        }

        if (fouten.Count > 0 && (aanschaf <= 0 || invoer.Deel is <= 0 or > 100))
        {
            return new(new([.. eerst.Select(Voorstel)], null, "", [], fouten), a, eerst, memoriaal);
        }

        var bedragen = Boekhouding.Activa.Desinvestering.Bereken(aanschaf, afgeschreven, rest, invoer.Deel / 100m, opbrengst);
        var omschrijving = Kort(Boekhouding.Activa.Desinvestering.Omschrijving(invoer.Soort, invoer.Deel / 100m, a.Nummer, a.Omschrijving));
        IReadOnlyList<Voorstelregel> boeking = [];
        if (resultaatrekening is not null && (opbrengst == 0 || opbrengstrekening is not null))
        {
            boeking = [.. Boekhouding.Activa.Desinvestering.Regels(a.NaarDomein(), bedragen, opbrengstrekening?.Nummer, resultaatrekening.Nummer, omschrijving)
                .Select(r => new Voorstelregel(r.Rekeningnummer, schema.Zoek(r.Rekeningnummer)?.Naam ?? r.Rekeningnummer, r.Omschrijving, r.Bedrag))];
        }

        return new(new([.. eerst.Select(Voorstel)], bedragen, omschrijving, boeking, fouten), a, eerst, memoriaal);
    }

    /// <summary>
    /// Desinvesteert een actief (geheel of een deel): verkoop, inruil of sloop. Boekt zo nodig eerst de afschrijvingen
    /// tot en met die maand (per maand), dan één memoriaalboeking op de datum die het deel van de aanschafwaarde en de
    /// cumulatieve afschrijving van de balans haalt, de opbrengst van zijn rekening haalt en het boekresultaat boekt.
    /// Bij een deel gaat het plan verder met de rest.
    /// </summary>
    public async Task<Uitkomst> Desinvesteer(Uitvoerder wie, Guid administratie, Guid id, Desinvesteringsinvoer invoer)
    {
        ArgumentNullException.ThrowIfNull(wie);
        ArgumentNullException.ThrowIfNull(invoer);
        await using var db = await toegang.Open(wie, administratie, Recht.Boekhouden);
        await using var transactie = await db.Database.BeginTransactionAsync();
        await db.Vergrendel(administratie);
        var plan = await Desinvestering(db, administratie, id, invoer);
        if (plan.Voorstel.Fouten.Count > 0 || plan.Voorstel.Bedragen is not { } bedragen || plan.Activum is not { } a || plan.Memoriaal is not { } memoriaal)
        {
            return Uitkomst.Mislukt([.. plan.Voorstel.Fouten.DefaultIfEmpty("Deze desinvestering kan niet worden geboekt.")]);
        }

        var (schema, dagboeken) = await GrootboekDienst.Inrichting(db);
        if (plan.Eerst.Count > 0 && await BoekAfschrijvingen(db, administratie, memoriaal, schema, dagboeken, plan.Eerst, wie) is { Count: > 0 } afschrijffouten)
        {
            return Uitkomst.Mislukt([.. afschrijffouten]);
        }

        var boekstuk = await GrootboekDienst.VolgendBoekstuk(db, memoriaal.Code, invoer.Datum.Year);
        var post = new Journaalpost(memoriaal.Code, boekstuk, invoer.Datum, plan.Voorstel.Omschrijving,
            [.. plan.Voorstel.Boeking.Select(r => new Journaalregel(r.Rekening, r.Bedrag, r.Omschrijving))]);
        if (Journaalcontrole.Controleer(post, schema, dagboeken) is { Count: > 0 } controle)
        {
            return Uitkomst.Mislukt([.. controle]);
        }

        await grootboek.VoegToeAanKeten(db, administratie, post, wie);
        var opbrengst = invoer.Soort == Desinvesteringssoort.Sloop ? null : invoer.Opbrengstrekening?.Trim();
        db.Desinvesteringen.Add(new ActivumDesinvestering
        {
            AdministratieId = administratie,
            ActivumId = a.Id,
            Datum = invoer.Datum,
            Soort = invoer.Soort,
            Deel = invoer.Deel,
            Aanschaf = bedragen.Aanschaf,
            Afschrijving = bedragen.Afschrijving,
            Restwaarde = bedragen.Restwaarde,
            Opbrengst = bedragen.Opbrengst,
            Opbrengstrekening = bedragen.Opbrengst == 0 ? null : opbrengst,
            Resultaatrekening = invoer.Resultaatrekening!.Trim(),
            Boekstuk = $"{memoriaal.Code} {boekstuk}",
            GeboektOp = tijd.GetUtcNow(),
            GeboektDoor = wie.Naam,
        });
        if (invoer.Deel == 100)
        {
            a.BuitenGebruikOp = invoer.Datum;
        }

        audit.Voeg(db, wie, AuditActies.ActivumGedesinvesteerd, $"{a.Nummer} {a.Omschrijving}",
            $"{post.Omschrijving}; {Weergave.Datum(invoer.Datum)}; boekwaarde {bedragen.Boekwaarde:0.00}, opbrengst {bedragen.Opbrengst:0.00}, resultaat {bedragen.Resultaat:0.00}; {memoriaal.Code} {boekstuk}"
            + (plan.Eerst.Count > 0 ? $"; eerst {plan.Eerst.Count} afschrijvingsboeking(en)" : ""), administratie);
        await db.SaveChangesAsync();
        await transactie.CommitAsync();
        return Uitkomst.Gelukt;
    }

    /// <summary>
    /// Draait de laatste desinvestering van een actief terug: een tegenboeking op dezelfde datum; het actief staat weer
    /// zoals ervoor (de afschrijvingen die eerst zijn geboekt, blijven staan).
    /// </summary>
    public async Task<Uitkomst> TerugdraaienDesinvestering(Uitvoerder wie, Guid administratie, long desinvestering)
    {
        ArgumentNullException.ThrowIfNull(wie);
        await using var db = await toegang.Open(wie, administratie, Recht.Boekhouden);
        await using var transactie = await db.Database.BeginTransactionAsync();
        await db.Vergrendel(administratie);
        if (await db.Desinvesteringen.FirstOrDefaultAsync(d => d.Id == desinvestering && d.Tegenboeking == null) is not { } d)
        {
            return Uitkomst.Mislukt("Deze desinvestering bestaat niet (meer) of is al teruggedraaid.");
        }

        if (await db.Desinvesteringen.AnyAsync(x => x.ActivumId == d.ActivumId && x.Tegenboeking == null && (x.Datum > d.Datum || (x.Datum == d.Datum && x.Id > d.Id))))
        {
            return Uitkomst.Mislukt("Draai eerst de latere desinvestering van dit actief terug.");
        }

        if (await db.Afschrijvingen.AnyAsync(x => x.ActivumId == d.ActivumId && x.Maand > d.Datum))
        {
            return Uitkomst.Mislukt("Na deze desinvestering is er al afgeschreven. Draai die afschrijvingen eerst terug.");
        }

        if (await GrootboekDienst.GeldendeBoeking(db, d.Boekstuk) is not { Regels.Count: > 0 } boeking)
        {
            return Uitkomst.Mislukt($"Boeking {d.Boekstuk} bestaat niet meer.");
        }

        if (await GrootboekDienst.Afgesloten(db, administratie, boeking.Datum) is { } afgesloten)
        {
            return Uitkomst.Mislukt(afgesloten);
        }

        var boekstuk = await GrootboekDienst.VolgendBoekstuk(db, boeking.Dagboek, boeking.Datum.Year);
        var tegen = boeking.NaarDomein().Tegenboeking(boekstuk, boeking.Datum, Kort($"Terugdraaien {d.Boekstuk}: {boeking.Omschrijving}"));
        (await grootboek.VoegToeAanKeten(db, administratie, tegen, wie)).Herstelt = boeking.Id;
        d.Tegenboeking = $"{boeking.Dagboek} {boekstuk}";
        var a = await db.Activa.SingleAsync(x => x.Id == d.ActivumId);
        a.BuitenGebruikOp = null;
        audit.Voeg(db, wie, AuditActies.DesinvesteringTeruggedraaid, $"{a.Nummer} {a.Omschrijving}", $"{d.Boekstuk}; tegenboeking {d.Tegenboeking}", administratie);
        await db.SaveChangesAsync();
        await transactie.CommitAsync();
        return Uitkomst.Gelukt;
    }

    /// <summary>De rekeningen van de vorige desinvestering in deze administratie, als voorstel (opbrengst, resultaat).</summary>
    public async Task<(string? Opbrengst, string? Resultaat)> VorigeDesinvesteringsrekeningen(Uitvoerder wie, Guid administratie)
    {
        await using var db = await toegang.Open(wie, administratie, Recht.Lezen);
        var vorige = await db.Desinvesteringen.AsNoTracking().OrderByDescending(d => d.Id).Select(d => new { d.Opbrengstrekening, d.Resultaatrekening }).FirstOrDefaultAsync();
        return (vorige?.Opbrengstrekening, vorige?.Resultaatrekening);
    }

    /// <summary>
    /// De activastaat van een jaar per activarekening: begin, investeringen, afschrijvingen, desinvesteringen en eind,
    /// uit de geboekte afschrijvingen, met het saldo in het grootboek op 31 december ter controle.
    /// </summary>
    public async Task<IReadOnlyList<Activastaatgroep>> Activastaat(Uitvoerder wie, Guid administratie, int jaar)
    {
        await using var db = await toegang.Open(wie, administratie, Recht.Lezen);
        var (schema, _) = await GrootboekDienst.Inrichting(db);
        var activa = await db.Activa.AsNoTracking().OrderBy(a => a.Nummer).ToListAsync();
        var geboekt = await Geboekt(db);
        var stappen = await Stappen(db);
        var extras = await Extras(db);
        var eind = new DateOnly(jaar, 12, 31);
        var groepen = new List<Activastaatgroep>();
        foreach (var groep in activa.GroupBy(a => (a.Activarekening, a.Afschrijvingsrekening)).OrderBy(g => g.Key.Activarekening, Rekeningnummers.Volgorde))
        {
            var posten = groep.Select(a => (a, Regel: Boekhouding.Activa.Activastaat.Regel(a.NaarDomein(), Samen(geboekt.GetValueOrDefault(a.Id) ?? [], extras.GetValueOrDefault(a.Id) ?? []), stappen.GetValueOrDefault(a.Id) ?? [], jaar)))
                .Where(p => p.Regel is not null).Select(p => new Activastaatpost(p.a.Id, p.a.Nummer, p.a.Omschrijving, p.Regel!,
                    Privegebruikcontrole.IsVervoermiddel(schema.Zoek(p.a.Activarekening), p.a.Omschrijving), p.a.Privegebruik)).ToList();
            if (posten.Count == 0)
            {
                continue;
            }

            var (aanschaf, afschrijving) = groep.Key;
            groepen.Add(new Activastaatgroep(aanschaf, schema.Zoek(aanschaf)?.Naam ?? aanschaf, afschrijving, posten,
                posten.Aggregate(Activastaatregel.Nul, (som, p) => som + p.Regel),
                await Saldo(db, aanschaf, eind), -await Saldo(db, afschrijving, eind)));
        }

        // Een rekening die bij meer groepen hoort (bijv. één afschrijvingsrekening voor twee activarekeningen): het saldo
        // in het grootboek is van alle groepen samen. Elke groep krijgt dan zijn eigen deel, de laatste het restant, zodat
        // een verschil maar één keer zichtbaar is.
        foreach (var gedeeld in groepen.GroupBy(g => g.Afschrijvingsrekening).Where(g => g.Count() > 1))
        {
            var lijst = gedeeld.ToList();
            var rest = lijst[0].GrootboekAfschrijving - lijst.Take(lijst.Count - 1).Sum(g => g.Totaal.AfschrijvingEind);
            for (var i = 0; i < lijst.Count; i++)
            {
                groepen[groepen.IndexOf(lijst[i])] = lijst[i] with { GrootboekAfschrijving = i < lijst.Count - 1 ? lijst[i].Totaal.AfschrijvingEind : rest };
            }
        }

        foreach (var gedeeld in groepen.GroupBy(g => g.Activarekening).Where(g => g.Count() > 1))
        {
            var lijst = gedeeld.ToList();
            var rest = lijst[0].GrootboekAanschaf - lijst.Take(lijst.Count - 1).Sum(g => g.Totaal.AanschafEind);
            for (var i = 0; i < lijst.Count; i++)
            {
                groepen[groepen.IndexOf(lijst[i])] = lijst[i] with { GrootboekAanschaf = i < lijst.Count - 1 ? lijst[i].Totaal.AanschafEind : rest };
            }
        }

        return groepen;
    }

    private static async Task<decimal> Saldo(AdministratieDbContext db, string rekening, DateOnly tot) =>
        (await db.GeldendeRegels.AsNoTracking().Where(r => r.Rekeningnummer == rekening && db.Boekingen.Any(b => b.Id == r.BoekingId && b.Datum <= tot))
            .Select(r => r.Bedrag).ToListAsync()).Sum();

    /// <summary>
    /// Aanschaffingen die al op een activarekening staan (debet, bijv. via de inkoopfactuur of de beginbalans) en nog
    /// niet als actief zijn opgenomen, met een voorstel: omschrijving, datum, bedrag en de rekeningen die erbij horen.
    /// Een activarekening is een balansrekening met een RGS-code voor de aanschafwaarde van vaste activa (eindigt op
    /// <c>Vvp</c>), of een rekening die al bij een actief in gebruik is.
    /// </summary>
    public async Task<IReadOnlyList<Activakandidaat>> Kandidaten(Uitvoerder wie, Guid administratie)
    {
        await using var db = await toegang.Open(wie, administratie, Recht.Lezen);
        var (schema, _) = await GrootboekDienst.Inrichting(db);
        var activa = await db.Activa.AsNoTracking().ToListAsync();
        var rekeningen = schema.Alle.Where(r => IsActivarekening(r) || activa.Any(a => a.Activarekening == r.Nummer)).Select(r => r.Nummer).ToList();
        if (rekeningen.Count == 0)
        {
            return [];
        }

        var desinvesteringen = await db.Desinvesteringen.AsNoTracking().Select(d => new { d.Boekstuk, d.Tegenboeking }).ToListAsync();
        var bronnen = activa.Select(a => a.Bron).Concat(desinvesteringen.Select(d => d.Boekstuk)).Concat(desinvesteringen.Select(d => d.Tegenboeking)).OfType<string>().ToHashSet();
        var regels = await db.GeldendeRegels.AsNoTracking().Where(r => rekeningen.Contains(r.Rekeningnummer) && r.Bedrag > 0)
            .Join(db.Boekingen.AsNoTracking(), r => r.BoekingId, b => b.Id, (r, b) => new { b.Dagboek, b.Boekstuk, b.Datum, b.Omschrijving, Regel = r.Omschrijving, r.Rekeningnummer, r.Bedrag, b.Herstelt })
            .ToListAsync();
        return [.. regels.Where(r => r.Herstelt is null && !bronnen.Contains($"{r.Dagboek} {r.Boekstuk}"))
            .OrderByDescending(r => r.Datum)
            .Select(r =>
            {
                var omschrijving = Kort(string.IsNullOrWhiteSpace(r.Regel) ? r.Omschrijving : r.Regel);
                var (afschrijving, kosten, looptijd) = Rekeningen(schema, activa, r.Rekeningnummer);
                var voorstel = new ActivumInvoer(omschrijving, r.Datum, r.Bedrag, 0m, new DateOnly(r.Datum.Year, r.Datum.Month, 1), looptijd, Afschrijvingsmethode.Lineair,
                    r.Rekeningnummer, afschrijving ?? "", kosten ?? "", 0m, $"{r.Dagboek} {r.Boekstuk}");
                return new Activakandidaat($"{r.Dagboek} {r.Boekstuk}", r.Datum, omschrijving, r.Rekeningnummer, r.Bedrag, voorstel);
            })];
    }

    /// <summary>
    /// De activarekeningen van de administratie (inventaris, gebouwen, vervoer- en transportmiddelen, immateriële vaste
    /// activa: RGS <c>BMva…Vvp</c> of <c>BIva…Vvp</c>, plus rekeningen die al bij een actief horen): bij een regel daarop
    /// biedt het pakket aan om direct te activeren.
    /// </summary>
    public async Task<IReadOnlySet<string>> Activarekeningen(Uitvoerder wie, Guid administratie)
    {
        await using var db = await toegang.Open(wie, administratie, Recht.Lezen);
        var (schema, _) = await GrootboekDienst.Inrichting(db);
        var gebruikt = await db.Activa.AsNoTracking().Select(a => a.Activarekening).Distinct().ToListAsync();
        return schema.Alle.Where(r => IsActivarekening(r) || gebruikt.Contains(r.Nummer)).Select(r => r.Nummer).ToHashSet();
    }

    /// <summary>De boekingen (dagboek en boekstuk) met een aanschaf op een activarekening die nog geen actief is.</summary>
    public async Task<IReadOnlySet<string>> TeActiveren(Uitvoerder wie, Guid administratie) =>
        (await Kandidaten(wie, administratie)).Select(k => k.Boekstuk).ToHashSet();

    /// <summary>De activa die uit deze boeking (bijv. "INK 2026-0012") zijn gemaakt.</summary>
    public async Task<IReadOnlyList<(Guid Id, int Nummer, string Omschrijving)>> UitBoeking(Uitvoerder wie, Guid administratie, string boekstuk)
    {
        await using var db = await toegang.Open(wie, administratie, Recht.Lezen);
        return [.. (await db.Activa.AsNoTracking().Where(a => a.Bron == boekstuk).OrderBy(a => a.Nummer).Select(a => new { a.Id, a.Nummer, a.Omschrijving }).ToListAsync())
            .Select(a => (a.Id, a.Nummer, a.Omschrijving))];
    }

    /// <summary>
    /// Direct activeren: van elke aanschaf op een activarekening in deze boeking een actief met het voorstel (rekeningen
    /// uit RGS of het vorige actief op die rekening, looptijd idem, afschrijven vanaf de maand van aanschaf). Looptijd en
    /// restwaarde zijn daarna op de kaart aan te passen zolang er nog niet is afgeschreven.
    /// </summary>
    public async Task<Uitkomst<IReadOnlyList<Guid>>> Activeer(Uitvoerder wie, Guid administratie, string boekstuk)
    {
        ArgumentNullException.ThrowIfNull(wie);
        var kandidaten = (await Kandidaten(wie, administratie)).Where(k => k.Boekstuk == boekstuk).ToList();
        if (kandidaten.Count == 0)
        {
            return Uitkomst<IReadOnlyList<Guid>>.Mislukt($"In {boekstuk} staat geen aanschaf die nog als actief kan worden vastgelegd.");
        }

        var ids = new List<Guid>();
        foreach (var k in kandidaten)
        {
            var uitkomst = await Bewaar(wie, administratie, null, k.Voorstel);
            if (!uitkomst.IsGelukt)
            {
                return Uitkomst<IReadOnlyList<Guid>>.Mislukt([$"{k.Omschrijving} ({k.Rekening}): {string.Join(" ", uitkomst.Fouten)}"]);
            }

            ids.Add(uitkomst.Waarde);
        }

        return Uitkomst<IReadOnlyList<Guid>>.Met(ids);
    }

    /// <summary>De afschrijvings- en kostenrekening en looptijd die bij een activarekening passen (voor het formulier).</summary>
    public async Task<(string? Afschrijving, string? Kosten, int Looptijd)> Rekeningvoorstel(Uitvoerder wie, Guid administratie, string activarekening)
    {
        await using var db = await toegang.Open(wie, administratie, Recht.Lezen);
        var (schema, _) = await GrootboekDienst.Inrichting(db);
        return Rekeningen(schema, await db.Activa.AsNoTracking().ToListAsync(), activarekening.Trim());
    }

    /// <summary>Een rekening voor de aanschafwaarde van vaste activa (RGS: <c>BMva…Vvp</c> of <c>BIva…Vvp</c>).</summary>
    private static bool IsActivarekening(Rekening r) =>
        r.IsBalans && r.RgsCode is { Length: > 4 } rgs && (rgs.StartsWith("BMva", StringComparison.Ordinal) || rgs.StartsWith("BIva", StringComparison.Ordinal)) && rgs.EndsWith("Vvp", StringComparison.Ordinal);

    /// <summary>
    /// De afschrijvings- en kostenrekening en de looptijd die bij een activarekening horen: zoals bij het laatste actief
    /// op die rekening, anders uit RGS (<c>BMvaBeiVvp</c> → <c>BMvaBeiCae</c> en <c>WAfsAmvBei</c>), met 60 maanden
    /// (bedrijfsgebouwen 360).
    /// </summary>
    internal static (string? Afschrijving, string? Kosten, int Looptijd) Rekeningen(Rekeningschema schema, IReadOnlyList<ActivumEntiteit> activa, string activarekening)
    {
        if (activa.Where(a => a.Activarekening == activarekening).OrderByDescending(a => a.Nummer).FirstOrDefault() is { } eerder)
        {
            // De looptijd van een nieuw gekocht actief; een overgenomen actief (al deels afgeschreven) heeft alleen nog
            // zijn resterende looptijd en zegt daar niets over.
            var looptijd = activa.Where(a => a.Activarekening == activarekening && a.AfgeschrevenVoorBegin == 0 && a.Looptijd > 0)
                .OrderByDescending(a => a.Nummer).Select(a => a.Looptijd).FirstOrDefault();
            return (eerder.Afschrijvingsrekening, eerder.Kostenrekening, looptijd > 0 ? looptijd : 60);
        }

        if (schema.Zoek(activarekening)?.RgsCode is not { Length: > 7 } rgs || !rgs.EndsWith("Vvp", StringComparison.Ordinal))
        {
            return (null, null, 60);
        }

        var stam = rgs[..^3];
        var soort = rgs[4..7];
        var hoofdpost = rgs.StartsWith("BIva", StringComparison.Ordinal) ? "WAfsAiv" : "WAfsAmv";
        // De kostenrekening met de code van deze soort, anders de enige op de hoofdpost (zoals 4820 in het standaardschema).
        var kosten = schema.Alle.FirstOrDefault(r => r.RgsCode == hoofdpost + soort)
            ?? (schema.Alle.Where(r => r.RgsCode == hoofdpost).Take(2).ToList() is [var enige] ? enige : null);
        // Gebouwen gaan langer mee: 30 jaar.
        return (schema.Alle.FirstOrDefault(r => r.RgsCode == stam + "Cae")?.Nummer, kosten?.Nummer, soort == "Beg" ? 360 : 60);
    }

    /// <summary>Eén regel van de activa-aansluiting: een rekening met het bedrag volgens de activa (tekenconventie van het grootboek).</summary>
    internal sealed record Aansluitregel(string Onderwerp, string Rekening, decimal Bron, string? Toelichting);

    /// <summary>
    /// De activa tegenover het grootboek, zoals het nu staat: per activarekening de aanschafwaarde (debet) en per
    /// afschrijvingsrekening de cumulatieve afschrijving (credit), na alle geboekte afschrijvingen en desinvesteringen.
    /// Ook activarekeningen zonder activa (een aanschaf die nog niet geactiveerd is). Voor <see cref="AansluitingDienst"/>.
    /// </summary>
    /// <param name="tot">Peildatum (bijv. het eind van de periode in de kolommenbalans): alleen aanschaffingen, afschrijvingen
    /// en desinvesteringen tot en met die datum; leeg = alles.</param>
    internal static async Task<IReadOnlyList<Aansluitregel>> Aansluiting(AdministratieDbContext db, Rekeningschema schema, DateOnly? tot = null)
    {
        var peil = tot ?? DateOnly.MaxValue;
        var activa = (await db.Activa.AsNoTracking().ToListAsync()).Where(a => a.Aanschafdatum <= peil).ToList();
        var geboekt = (await Geboekt(db)).ToDictionary(g => g.Key, g => g.Value.Where(m => m.Key <= peil).ToDictionary(m => m.Key, m => m.Value));
        var stappen = (await Stappen(db)).ToDictionary(g => g.Key, g => g.Value.Where(d => d.Datum <= peil).ToList());
        var extras = (await Extras(db)).ToDictionary(g => g.Key, g => g.Value.Where(x => x.Datum <= peil).ToList());
        var stand = activa.Select(a => (a, Stand: Stand(a, Samen(geboekt.GetValueOrDefault(a.Id) ?? [], extras.GetValueOrDefault(a.Id) ?? []), stappen.GetValueOrDefault(a.Id) ?? []))).ToList();
        var regels = new List<Aansluitregel>();
        var activarekeningen = schema.Alle.Where(IsActivarekening).Select(r => r.Nummer).Union(activa.Select(a => a.Activarekening)).Distinct().ToList();
        // Aanschaffingen (debet) op de activarekeningen; die zonder actief zijn nog niet geactiveerd.
        var bronnen = activa.Select(a => a.Bron).OfType<string>().ToHashSet();
        var aanschaffingen = await db.GeldendeRegels.AsNoTracking().Where(r => activarekeningen.Contains(r.Rekeningnummer) && r.Bedrag > 0)
            .Join(db.Boekingen.AsNoTracking().Where(b => b.Herstelt == null && b.Datum <= peil), r => r.BoekingId, b => b.Id, (r, b) => new { r.Rekeningnummer, Stuk = b.Dagboek + " " + b.Boekstuk })
            .ToListAsync();
        foreach (var nummer in activarekeningen.Where(n => aanschaffingen.Any(x => x.Rekeningnummer == n) || activa.Any(a => a.Activarekening == n)).Order(Rekeningnummers.Volgorde))
        {
            var hier = stand.Where(x => x.a.Activarekening == nummer).ToList();
            var aantal = hier.Count(x => x.a.BuitenGebruikOp is null);
            var open = aanschaffingen.Count(x => x.Rekeningnummer == nummer && !bronnen.Contains(x.Stuk));
            regels.Add(new Aansluitregel(schema.Zoek(nummer)?.Naam ?? nummer, nummer, hier.Sum(x => x.Stand.Aanschaf),
                $"{aantal} {(aantal == 1 ? "actief" : "activa")}" + (open > 0 ? $", {open} {(open == 1 ? "aanschaf" : "aanschaffingen")} nog niet geactiveerd" : "")));
        }

        foreach (var groep in stand.GroupBy(x => x.a.Afschrijvingsrekening).OrderBy(g => g.Key, Rekeningnummers.Volgorde))
        {
            var achter = groep.Count(x => x.a.BuitenGebruikOp is null && x.a.Methode != Afschrijvingsmethode.Geen
                && Afschrijvingsplan.Maak(x.a.NaarDomein(), geboekt.GetValueOrDefault(x.a.Id) ?? [], stappen.GetValueOrDefault(x.a.Id), extras.GetValueOrDefault(x.a.Id)).Any(m => !m.Geboekt && m.Bedrag != 0 && m.Maand < new DateOnly(DateTime.Today.Year, DateTime.Today.Month, 1)));
            regels.Add(new Aansluitregel(schema.Zoek(groep.Key)?.Naam ?? groep.Key, groep.Key, -groep.Sum(x => x.Stand.Afgeschreven),
                achter > 0 ? $"bij {achter} {(achter == 1 ? "actief" : "activa")} nog afschrijvingen te boeken" : "cumulatieve afschrijving"));
        }

        return regels;
    }

    /// <summary>
    /// Wat de vaste activa per rekening zeggen op een peildatum (tekenconventie van het grootboek: aanschaf debet,
    /// cumulatieve afschrijving credit), om de kolommenbalans en de activastaat op aan te sluiten.
    /// </summary>
    public async Task<IReadOnlyDictionary<string, decimal>> Stand(Uitvoerder wie, Guid administratie, DateOnly tot)
    {
        await using var db = await toegang.Open(wie, administratie, Recht.Lezen);
        var (schema, _) = await GrootboekDienst.Inrichting(db);
        return (await Aansluiting(db, schema, tot)).ToDictionary(r => r.Rekening, r => r.Bron);
    }

    /// <summary>Hoeveel activa afschrijvingen hebben tot en met <paramref name="tot"/> die nog niet geboekt zijn (voor het afsluiten van een periode).</summary>
    internal static async Task<int> Achterstallig(AdministratieDbContext db, DateOnly tot)
    {
        var maand = new DateOnly(tot.Year, tot.Month, 1);
        var activa = await db.Activa.AsNoTracking().Where(a => a.BuitenGebruikOp == null && a.Methode != Afschrijvingsmethode.Geen).ToListAsync();
        var geboekt = await Geboekt(db);
        var stappen = await Stappen(db);
        var extras = await Extras(db);
        return activa.Count(a => Afschrijvingsplan.Maak(a.NaarDomein(), geboekt.GetValueOrDefault(a.Id) ?? [], stappen.GetValueOrDefault(a.Id), extras.GetValueOrDefault(a.Id)).Any(m => !m.Geboekt && m.Bedrag != 0 && m.Maand <= maand));
    }

    private static string Kort(string tekst) => tekst.Length > 200 ? tekst[..200] : tekst;

    private static string? Leeg(string? tekst, int lengte) =>
        string.IsNullOrWhiteSpace(tekst) ? null : tekst.Trim() is var t && t.Length > lengte ? t[..lengte] : tekst.Trim();
}
