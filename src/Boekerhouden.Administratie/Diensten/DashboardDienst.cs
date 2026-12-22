using Boekerhouden.Administratie.Data;
using Boekerhouden.Boekhouding.Btw;
using Boekerhouden.Boekhouding.Facturen;
using Boekerhouden.Boekhouding.Grootboek;
using Microsoft.EntityFrameworkCore;

namespace Boekerhouden.Administratie.Diensten;

/// <summary>Wat er op het dashboard van een administratie kan staan.</summary>
public enum Widget
{
    /// <summary>Saldo per bank- en kasrekening volgens het grootboek, met het laatste afschrift.</summary>
    Liquide,

    /// <summary>Te betalen (of terug te vragen) btw: de btw-rekeningen tot en met de afgelopen maand of het afgelopen kwartaal.</summary>
    Btw,

    /// <summary>Inkoopfacturen die nog verwerkt moeten worden.</summary>
    Inkoop,

    /// <summary>Bankmutaties die nog verwerkt moeten worden.</summary>
    Bankmutaties,

    Debiteuren,

    Crediteuren,

    /// <summary>Omzet, inkoop (of alle kosten) en resultaat per maand van het jaar, als grafiek.</summary>
    Maandgrafiek,

    /// <summary>Omzet, kosten en resultaat van dit jaar tot vandaag, naast dezelfde periode vorig jaar.</summary>
    Kerncijfers,

    /// <summary>Conceptfacturen en terugkerende facturen die gemaakt moeten worden.</summary>
    Verkoop,

    /// <summary>De saldo-aansluitingen die niet sluiten.</summary>
    Aansluitingen,

    /// <summary>Het saldo van alle bank- en kasrekeningen samen aan het eind van elke maand, de laatste twaalf maanden.</summary>
    Liquiditeit,

    /// <summary>Omzet, inkoop en brutomarge per margegroep: tegen vorig jaar of per kwartaal.</summary>
    Marge,

    /// <summary>De verwachte vennootschapsbelasting over dit jaar (alleen een BV): de fiscale positie op het resultaat tot nu.</summary>
    Vennootschapsbelasting,
}

/// <summary>Een widget op het dashboard, met de keuze die erbij hoort (btw per maand of kwartaal; grafiek met inkoop of alle kosten).</summary>
/// <param name="Breedte">Hoeveel kolommen van het raster van vier (1 tot 4); leeg = de standaard van de widget.</param>
/// <param name="Hoogte">Hoeveel rijen (1 of 2); leeg = de standaard van de widget.</param>
public sealed record Widgetkeuze(Widget Soort, string? Optie = null, int? Breedte = null, int? Hoogte = null)
{
    public const int Kolommen = 4;

    /// <summary>De standaardbreedte: de grafieken en de marge twee kolommen, de rest één.</summary>
    public static int StandaardBreedte(Widget soort) => soort is Widget.Maandgrafiek or Widget.Liquiditeit or Widget.Marge ? 2 : 1;

    /// <summary>
    /// De standaardhoogte: een grafiek is zo hoog als twee kleine widgets onder elkaar, zodat die er precies naast passen
    /// en er geen lege vlakken ontstaan.
    /// </summary>
    public static int StandaardHoogte(Widget soort) => soort is Widget.Maandgrafiek or Widget.Liquiditeit ? 2 : 1;

    /// <summary>De breedte die geldt (1 tot 4).</summary>
    public int GeldigeBreedte => Breedte is >= 1 and <= Kolommen ? Breedte.Value : StandaardBreedte(Soort);

    /// <summary>De hoogte die geldt (1 of 2).</summary>
    public int GeldigeHoogte => Hoogte is 1 or 2 ? Hoogte.Value : StandaardHoogte(Soort);

    public const string Maand = "maand";
    public const string Kwartaal = "kwartaal";
    public const string Inkoop = "inkoop";
    public const string Kosten = "kosten";
    public const string VorigJaar = "vorigjaar";

    /// <summary>De keuzes per widget, de eerste is de standaard.</summary>
    public static IReadOnlyList<string> Opties(Widget soort) => soort switch
    {
        Widget.Btw => [Kwartaal, Maand],
        Widget.Maandgrafiek => [Inkoop, Kosten],
        Widget.Marge => [VorigJaar, Kwartaal],
        _ => [],
    };

    /// <summary>De keuze, of de standaard als er niets (geldigs) is gekozen.</summary>
    public string? Geldig => Opties(Soort) is { Count: > 0 } opties ? opties.Contains(Optie ?? "", StringComparer.Ordinal) ? Optie : opties[0] : null;

    /// <summary>Bijv. <c>btw:maand</c>, met de grootte erachter als die afwijkt: <c>maandgrafiek~4x2</c>.</summary>
    public override string ToString()
    {
        var tekst = Geldig is { } optie ? $"{Soort.ToString().ToLowerInvariant()}:{optie}" : Soort.ToString().ToLowerInvariant();
        return GeldigeBreedte != StandaardBreedte(Soort) || GeldigeHoogte != StandaardHoogte(Soort)
            ? $"{tekst}~{GeldigeBreedte.ToString(System.Globalization.CultureInfo.InvariantCulture)}x{GeldigeHoogte.ToString(System.Globalization.CultureInfo.InvariantCulture)}"
            : tekst;
    }

    /// <summary>
    /// Leest een opgeslagen indeling (<c>liquide,btw:maand</c>); onbekende widgets en dubbele vallen weg, zodat een
    /// widget die later verdwijnt geen fout geeft.
    /// </summary>
    public static IReadOnlyList<Widgetkeuze> Lees(string? tekst)
    {
        var keuzes = new List<Widgetkeuze>();
        foreach (var stuk in (tekst ?? "").Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries))
        {
            // De grootte staat achter een tilde: "btw:maand~2x1"; zonder tilde de standaard (oude indelingen).
            var (deel, grootte) = stuk.IndexOf('~', StringComparison.Ordinal) is var t and >= 0 ? (stuk[..t], stuk[(t + 1)..]) : (stuk, null);
            var (naam, optie) = deel.IndexOf(':', StringComparison.Ordinal) is var i and >= 0 ? (deel[..i], deel[(i + 1)..]) : (deel, null);
            if (Enum.TryParse<Widget>(naam, ignoreCase: true, out var soort) && Enum.IsDefined(soort) && keuzes.All(k => k.Soort != soort))
            {
                int? breedte = null, hoogte = null;
                if (grootte?.Split('x') is [var b, var h] && int.TryParse(b, System.Globalization.CultureInfo.InvariantCulture, out var bb) && int.TryParse(h, System.Globalization.CultureInfo.InvariantCulture, out var hh))
                {
                    (breedte, hoogte) = (bb, hh);
                }

                var keuze = new Widgetkeuze(soort, optie, breedte, hoogte);
                // De standaardgrootte blijft leeg, zodat een keuze zonder grootte gelijk is aan dezelfde keuze uit een oude indeling.
                keuzes.Add(keuze with
                {
                    Optie = keuze.Geldig,
                    Breedte = keuze.GeldigeBreedte == StandaardBreedte(soort) ? null : keuze.GeldigeBreedte,
                    Hoogte = keuze.GeldigeHoogte == StandaardHoogte(soort) ? null : keuze.GeldigeHoogte,
                });
            }
        }

        return keuzes;
    }

    public static string Schrijf(IEnumerable<Widgetkeuze> keuzes) => string.Join(',', keuzes.Select(k => k.ToString()));
}

/// <summary>Saldo van een bank- of kasrekening.</summary>
/// <param name="Afschrift">Datum en eindsaldo van het laatst ingelezen afschrift (alleen bij een bank met IBAN).</param>
public sealed record Liquiderekening(string Dagboek, string Naam, string Rekening, decimal Saldo, (DateOnly Datum, decimal Saldo)? Afschrift, int TeVerwerken = 0)
{
    /// <summary>
    /// Wat het dashboard toont: het grootboek, maar zolang er mutaties te verwerken zijn het laatste afschrift (het
    /// grootboek loopt dan nog achter, en een verschil zegt dan niets).
    /// </summary>
    public decimal Getoond => TeVerwerken > 0 && Afschrift is { } a ? a.Saldo : Saldo;
}

/// <summary>
/// De btw: het saldo van de btw-rekeningen tot en met de afgelopen periode (credit = te betalen) en wat er in de lopende
/// periode al bij komt.
/// </summary>
public sealed record Btwstand(Aangifteperiode Afgelopen, decimal Saldo, Aangifteperiode Lopend, decimal Lopende)
{
    /// <summary>Te betalen positief, terug te vragen negatief.</summary>
    public decimal TeBetalen => -Saldo;
}

/// <summary>Een stap bij Aan de slag: wat, waarom (tooltip), of hij gedaan is, en waar je hem doet.</summary>
public sealed record Startstap(string Naam, string Toelichting, bool Klaar, string Pad, string Icoon);

/// <summary>Openstaande posten van debiteuren of crediteuren, als positieve bedragen.</summary>
public sealed record Openstaand(int Aantal, decimal Totaal, int AantalVervallen, decimal Vervallen);

/// <summary>Omzet, kosten en resultaat van 1 januari tot een datum.</summary>
public sealed record Periodecijfers(DateOnly Van, DateOnly Tot, decimal Omzet, decimal Kosten, decimal Resultaat);

/// <summary>
/// Het saldo van de bank- en kasrekeningen aan het eind van een maand (voor de lopende maand: vandaag), samen en per
/// rekening.
/// </summary>
public sealed record Liquiditeitsmaand(DateOnly Maand, DateOnly Tot, decimal Saldo, IReadOnlyList<(string Naam, decimal Saldo)> PerRekening);

/// <summary>De marge van een groep (of het totaal): dit jaar tot vandaag, dezelfde periode vorig jaar en per kwartaal.</summary>
/// <param name="Kwartalen">De kwartalen van dit jaar tot en met het lopende (dat tot vandaag).</param>
public sealed record Margegroepcijfers(string Groep, Marge Dit, Marge Vorig, IReadOnlyList<Marge> Kwartalen)
{
    /// <summary>Brutomarge dit jaar min vorig jaar.</summary>
    public decimal Afwijking => Dit.Brutomarge - Vorig.Brutomarge;
}

/// <summary>De brutomarge per margegroep en in totaal (alleen de rekeningen met een groep).</summary>
public sealed record Margestand(DateOnly Van, DateOnly Tot, DateOnly VorigVan, DateOnly VorigTot, IReadOnlyList<Margegroepcijfers> Groepen, Margegroepcijfers Totaal);

/// <summary>
/// Alles wat het dashboard laat zien, altijd vanaf vandaag gerekend (los van het jaar dat elders in het pakket open
/// staat); een onderdeel is leeg als de widget niet gekozen is.
/// </summary>
public sealed record Dashboard(
    DateOnly Vandaag,
    IReadOnlyList<Liquiderekening>? Liquide = null,
    Btwstand? Btw = null,
    (int Aantal, decimal Totaal)? Inkoop = null,
    (int Aantal, int MogelijkDubbel, DateOnly? Oudste)? Bankmutaties = null,
    Openstaand? Debiteuren = null,
    Openstaand? Crediteuren = null,
    (int Jaar, IReadOnlyList<Maandcijfer> Maanden)? Maandgrafiek = null,
    (Periodecijfers Dit, Periodecijfers Vorig)? Kerncijfers = null,
    (int Concepten, int Terugkerend)? Verkoop = null,
    (int Totaal, IReadOnlyList<string> SluitenNiet)? Aansluitingen = null,
    IReadOnlyList<Liquiditeitsmaand>? Liquiditeit = null,
    Margestand? Marge = null,
    Vpbstand? Vennootschapsbelasting = null);

/// <summary>
/// Het dashboard van een administratie: per gebruiker een eigen keuze en volgorde van widgets, en de cijfers daarvoor.
/// Alles alleen-lezen (recht <see cref="Recht.Lezen"/>); de indeling is van de gebruiker zelf.
/// </summary>
public sealed class DashboardDienst(
    Toegang toegang,
    GrootboekDienst grootboek,
    BankDienst bank,
    InkoopDienst inkoop,
    AbonnementDienst abonnementen,
    AansluitingDienst aansluitingen,
    AuditDienst audit,
    TimeProvider tijd,
    VpbDienst vpb)
{
    /// <summary>De indeling voor wie nog niets heeft gekozen.</summary>
    public static IReadOnlyList<Widgetkeuze> Standaard { get; } =
    [
        new(Widget.Liquide),
        new(Widget.Bankmutaties),
        new(Widget.Inkoop),
        new(Widget.Btw, Widgetkeuze.Kwartaal),
        new(Widget.Maandgrafiek, Widgetkeuze.Inkoop),
        new(Widget.Liquiditeit),
        new(Widget.Debiteuren),
        new(Widget.Crediteuren),
        new(Widget.Kerncijfers),
    ];

    private DateOnly Vandaag => DateOnly.FromDateTime(tijd.GetLocalNow().DateTime);

    public async Task<IReadOnlyList<Widgetkeuze>> Indeling(Uitvoerder wie, Guid administratie)
    {
        await using var db = await toegang.Open(wie, administratie, Recht.Lezen);
        var opgeslagen = wie.Id is { } gebruiker
            ? await db.Dashboardindelingen.AsNoTracking().Where(d => d.GebruikerId == gebruiker).Select(d => d.Widgets).FirstOrDefaultAsync()
            : null;
        if (opgeslagen is not null)
        {
            return Widgetkeuze.Lees(opgeslagen);
        }

        // Bij een BV standaard ook de verwachte vennootschapsbelasting.
        var bv = await db.Administraties.AnyAsync(a => a.Id == administratie && a.Ondernemingsvorm == Boekhouding.Grootboek.Ondernemingsvorm.BV);
        return bv ? [.. Standaard, new(Widget.Vennootschapsbelasting)] : Standaard;
    }

    /// <summary>Bewaart de indeling van de gebruiker zelf; een lege lijst mag (dan staat er niets).</summary>
    public async Task<Uitkomst> BewaarIndeling(Uitvoerder wie, Guid administratie, IReadOnlyList<Widgetkeuze> keuzes)
    {
        ArgumentNullException.ThrowIfNull(keuzes);
        if (wie.Id is not { } gebruiker)
        {
            return Uitkomst.Mislukt("Log in om het dashboard in te delen.");
        }

        if (keuzes.Any(k => !Enum.IsDefined(k.Soort)) || keuzes.DistinctBy(k => k.Soort).Count() != keuzes.Count)
        {
            return Uitkomst.Mislukt("Een widget kan maar één keer op het dashboard staan.");
        }

        if (keuzes.Any(k => k.Breedte is < 1 or > Widgetkeuze.Kolommen || k.Hoogte is < 1 or > 2))
        {
            return Uitkomst.Mislukt($"Een widget is 1 tot {Widgetkeuze.Kolommen} kolommen breed en 1 of 2 rijen hoog.");
        }

        await using var db = await toegang.Open(wie, administratie, Recht.Lezen);
        var tekst = Widgetkeuze.Schrijf(keuzes);
        var indeling = await db.Dashboardindelingen.FirstOrDefaultAsync(d => d.GebruikerId == gebruiker);
        if (indeling is null)
        {
            db.Dashboardindelingen.Add(indeling = new Dashboardindeling { AdministratieId = administratie, GebruikerId = gebruiker });
        }

        indeling.Widgets = tekst;
        indeling.GewijzigdOp = tijd.GetUtcNow();
        await db.SaveChangesAsync();
        await audit.Log(wie, AuditActies.DashboardGewijzigd, details: tekst, administratie: administratie);
        return Uitkomst.Gelukt;
    }

    /// <summary>De cijfers voor de gekozen widgets.</summary>
    /// <summary>
    /// Aan de slag: de eerste stappen in een nieuwe administratie (gegevens, bankrekening, beginbalans, eerste afschrift,
    /// eerste factuur), elk met of hij al gedaan is. Leeg zodra alles gedaan is, of als de administratie al in gebruik is
    /// (vanaf 25 boekingen): dan is de lijst niet meer nodig.
    /// </summary>
    public async Task<IReadOnlyList<Startstap>> Startstappen(Uitvoerder wie, Guid administratie)
    {
        await using var db = await toegang.Open(wie, administratie, Recht.Lezen);
        if (await db.Boekingen.CountAsync() >= 25)
        {
            return [];
        }

        var a = await db.Administraties.AsNoTracking().SingleAsync(x => x.Id == administratie);
        var bankIban = await db.Dagboeken.AnyAsync(d => d.Iban != null && d.Iban != "");
        var stappen = new List<Startstap>
        {
            new("Gegevens van de onderneming", "adres, KvK- en btw-nummer, voor op de facturen en de herkenning",
                !string.IsNullOrWhiteSpace(a.Straat) && (!string.IsNullOrWhiteSpace(a.KvkNummer) || !string.IsNullOrWhiteSpace(a.BtwNummer)), "/instellingen", "gear-six"),
            new("Eigen bankrekening", "het IBAN, zodat afschriften en betalingen herkend worden", a.Ibans.Count > 0 || bankIban, "/instellingen", "bank"),
            new("Beginbalans", "uit de jaarrekening van vorig jaar of met de hand",
                await db.Boekingen.AnyAsync(b => b.Omschrijving.StartsWith("Beginbalans")), "/beginbalans", "scales"),
            new("Eerste bankafschrift", "MT940, CAMT.053 of PDF van de bank", await db.Afschriften.AnyAsync(), "/bank", "bank"),
            new("Eerste factuur", "een inkoopfactuur inlezen of een verkoopfactuur maken",
                await db.Documenten.AnyAsync() || await db.Verkoopdocumenten.AnyAsync(), "/inkoop", "shopping-cart-simple"),
        };
        return stappen.All(s => s.Klaar) ? [] : stappen;
    }

    public async Task<Dashboard> Laad(Uitvoerder wie, Guid administratie, IReadOnlyList<Widgetkeuze> keuzes)
    {
        ArgumentNullException.ThrowIfNull(keuzes);
        var vandaag = Vandaag;
        var dashboard = new Dashboard(vandaag);
        await using var db = await toegang.Open(wie, administratie, Recht.Lezen);
        var (schema, dagboeken) = await GrootboekDienst.Inrichting(db);

        // Grafiek, kerncijfers en marge vragen deels dezelfde perioden op: elke periode één keer.
        var overzichten = new Dictionary<(DateOnly, DateOnly), Task<Maandoverzicht>>();
        Task<Maandoverzicht> Overzicht(DateOnly van, DateOnly tot) =>
            overzichten.TryGetValue((van, tot), out var bekend) ? bekend : overzichten[(van, tot)] = grootboek.Maandoverzicht(wie, administratie, van, tot);
        foreach (var keuze in keuzes)
        {
            dashboard = keuze.Soort switch
            {
                Widget.Liquide => dashboard with { Liquide = await Liquide(wie, administratie, db, schema, dagboeken, vandaag) },
                Widget.Liquiditeit => dashboard with { Liquiditeit = await Liquiditeit(db, schema, dagboeken, vandaag) },
                Widget.Btw => dashboard with { Btw = await Btw(db, schema, keuze.Geldig == Widgetkeuze.Maand ? Aangiftefrequentie.Maand : Aangiftefrequentie.Kwartaal, vandaag) },
                Widget.Inkoop => dashboard with { Inkoop = await TeVerwerkenInkoop(wie, administratie) },
                Widget.Bankmutaties => dashboard with { Bankmutaties = await TeVerwerkenBank(db) },
                Widget.Debiteuren => dashboard with { Debiteuren = await Open(db, Factuursoort.Verkoop, vandaag) },
                Widget.Crediteuren => dashboard with { Crediteuren = await Open(db, Factuursoort.Inkoop, vandaag) },
                Widget.Maandgrafiek => dashboard with { Maandgrafiek = await Maandgrafiek(Overzicht, vandaag.Year) },
                Widget.Kerncijfers => dashboard with { Kerncijfers = await Kerncijfers(Overzicht, vandaag) },
                Widget.Marge => dashboard with { Marge = await Marge(Overzicht, vandaag) },
                Widget.Verkoop => dashboard with
                {
                    Verkoop = (await db.Verkoopdocumenten.CountAsync(v => v.Status == Verkoopstatus.Concept), await abonnementen.TeMaken(wie, administratie, vandaag)),
                },
                Widget.Aansluitingen => dashboard with { Aansluitingen = await Aansluitingen(wie, administratie) },
                Widget.Vennootschapsbelasting => dashboard with { Vennootschapsbelasting = await vpb.Positie(wie, administratie, vandaag.Year, vandaag) },
                _ => dashboard,
            };
        }

        return dashboard;
    }

    /// <summary>
    /// Het saldo per rekening tot en met <paramref name="tot"/>, of over de periode vanaf <paramref name="van"/>, alleen
    /// van rekeningen waarop geboekt is. De database telt op.
    /// </summary>
    private static async Task<Dictionary<string, decimal>> Saldi(AdministratieDbContext db, IReadOnlyCollection<string> rekeningen, DateOnly? van, DateOnly tot) =>
        await (from r in van is null ? db.GeldendeRegelsVan(b => b.Datum <= tot) : db.GeldendeRegelsInPeriode(van, tot)
               where rekeningen.Contains(r.Rekeningnummer)
               group r.Bedrag by r.Rekeningnummer into g
               select new { Rekening = g.Key, Saldo = g.Sum() }).ToDictionaryAsync(g => g.Rekening, g => g.Saldo, StringComparer.Ordinal);

    /// <summary>De bank- en kasdagboeken met hun rekening.</summary>
    private static List<Dagboek> Liquidedagboeken(IReadOnlyList<Dagboek> dagboeken) =>
        [.. dagboeken.Where(d => d.Soort is Dagboeksoort.Bank or Dagboeksoort.Kas && d.Rekeningnummer is not null)];

    /// <summary>
    /// Bank en kas: de rekeningen van de bank- en kasdagboeken, en daarnaast de rekeningen met de functie bank of kas
    /// zonder dagboek (bijv. na het inlezen van een auditfile) — dezelfde rekeningen als de grafiek liquiditeit, zodat
    /// die twee elkaar niet tegenspreken.
    /// </summary>
    private async Task<IReadOnlyList<Liquiderekening>> Liquide(Uitvoerder wie, Guid administratie, AdministratieDbContext db, Rekeningschema schema, IReadOnlyList<Dagboek> dagboeken, DateOnly vandaag)
    {
        var liquide = Liquidedagboeken(dagboeken);
        var metDagboek = liquide.Select(d => d.Rekeningnummer!).ToHashSet(StringComparer.Ordinal);
        var losse = schema.Alle.Where(r => r.Functie is Rekeningfunctie.Bank or Rekeningfunctie.Kas && !metDagboek.Contains(r.Nummer)).ToList();
        var saldi = await Saldi(db, [.. metDagboek, .. losse.Select(r => r.Nummer)], null, vandaag);
        var standen = (await bank.Stand(wie, administratie)).ToDictionary(s => s.Dagboek, StringComparer.Ordinal);

        // Een kas zonder boekingen laten we weg; een bank altijd (ook als er nog niets is ingelezen). Een rekening zonder
        // dagboek alleen als er op geboekt is.
        return
        [
            .. liquide
                .Where(d => d.Soort == Dagboeksoort.Bank || saldi.ContainsKey(d.Rekeningnummer!))
                .Select(d => new Liquiderekening(d.Code, d.Naam, d.Rekeningnummer!, saldi.GetValueOrDefault(d.Rekeningnummer!),
                    standen.GetValueOrDefault(d.Code) is { Tot: { } datum, Saldo: { } saldo } ? (datum, saldo) : null,
                    standen.GetValueOrDefault(d.Code)?.TeVerwerken ?? 0)),
            .. losse.Where(r => saldi.ContainsKey(r.Nummer)).Select(r => new Liquiderekening("", r.Naam, r.Nummer, saldi[r.Nummer], null)),
        ];
    }

    private static async Task<Btwstand> Btw(AdministratieDbContext db, Rekeningschema schema, Aangiftefrequentie frequentie, DateOnly vandaag)
    {
        var rekeningen = schema.Alle.Where(r => r.Functie is Rekeningfunctie.Voorbelasting or Rekeningfunctie.AfTeDragenBtw).Select(r => r.Nummer).ToList();
        var afgelopen = Aangifteperiode.Afgelopen(vandaag, frequentie);
        var lopend = afgelopen.Volgende;
        var saldo = (await Saldi(db, rekeningen, null, afgelopen.Tot)).Values.Sum();
        var erbij = (await Saldi(db, rekeningen, lopend.Van, lopend.Tot)).Values.Sum();
        return new Btwstand(afgelopen, saldo, lopend, -erbij);
    }

    private async Task<(int, decimal)> TeVerwerkenInkoop(Uitvoerder wie, Guid administratie)
    {
        var lijst = await inkoop.Lijst(wie, administratie, Documentstatus.TeVerwerken);
        return (lijst.Count, lijst.Sum(d => d.Totaal ?? 0m));
    }

    private static async Task<(int, int, DateOnly?)> TeVerwerkenBank(AdministratieDbContext db)
    {
        var open = await db.Banktransacties.AsNoTracking().Where(t => t.Status == Banktransactiestatus.TeVerwerken)
            .Select(t => new { t.Datum, t.MogelijkDubbel }).ToListAsync();
        return (open.Count, open.Count(t => t.MogelijkDubbel), open.Count == 0 ? null : open.Min(t => t.Datum));
    }

    private static async Task<Openstaand> Open(AdministratieDbContext db, Factuursoort soort, DateOnly vandaag)
    {
        var posten = await db.OpenstaandePosten.AsNoTracking().Where(p => p.Soort == soort && p.Openstaand != 0)
            .Select(p => new { p.Openstaand, p.Vervaldatum }).ToListAsync();
        var vervallen = posten.Where(p => p.Vervaldatum < vandaag).ToList();
        // Te ontvangen of te betalen positief; een tegoed (bijv. een creditfactuur op een betaalde factuur) negatief, niet
        // als bedrag dat nog open staat.
        var teken = soort == Factuursoort.Verkoop ? 1 : -1;
        return new Openstaand(posten.Count, teken * posten.Sum(p => p.Openstaand), vervallen.Count, teken * vervallen.Sum(p => p.Openstaand));
    }

    /// <summary>
    /// De saldi van alle bank- en kasrekeningen (de rekeningen van de bank- en kasdagboeken en die met de functie bank
    /// of kas) aan het eind van elk van de laatste twaalf maanden, de lopende maand tot en met vandaag.
    /// </summary>
    private static async Task<IReadOnlyList<Liquiditeitsmaand>> Liquiditeit(AdministratieDbContext db, Rekeningschema schema, IReadOnlyList<Dagboek> dagboeken, DateOnly vandaag)
    {
        var rekeningen = Liquidedagboeken(dagboeken).Select(d => d.Rekeningnummer!)
            .Concat(schema.Alle.Where(r => r.Functie is Rekeningfunctie.Bank or Rekeningfunctie.Kas).Select(r => r.Nummer))
            .Distinct(StringComparer.Ordinal).ToList();
        // De database telt op: per rekening alles vóór de eerste maand, en per rekening en maand de twaalf maanden zelf
        // (tot en met vandaag). De standen aan het eind van elke maand lopen daaruit op. De maanden zoals in het
        // maandoverzicht: vanuit de boekingen van de periode, voor alle rekeningen (een filter op één rekening laat SQLite
        // anders bij elke boeking alle regels van die rekening doorlopen, zie GeldendeRegelsVan).
        var eerste = new DateOnly(vandaag.Year, vandaag.Month, 1).AddMonths(-11);
        var stand = await Saldi(db, rekeningen, null, eerste.AddDays(-1));
        var liquide = rekeningen.ToHashSet(StringComparer.Ordinal);
        var perMaand = (await (from r in db.GeldendeRegels
                               join b in db.Boekingen on r.BoekingId equals b.Id
                               where b.Datum >= eerste && b.Datum <= vandaag
                               group r.Bedrag by new { r.Rekeningnummer, b.Datum.Year, b.Datum.Month } into g
                               select new { g.Key.Rekeningnummer, g.Key.Year, g.Key.Month, Saldo = g.Sum() }).ToListAsync())
            .Where(m => liquide.Contains(m.Rekeningnummer))
            .ToLookup(m => new DateOnly(m.Year, m.Month, 1));
        var namen = rekeningen.ToDictionary(r => r, r => schema.Zoek(r)?.Naam ?? r, StringComparer.Ordinal);
        var maanden = new List<Liquiditeitsmaand>();
        for (var i = 0; i < 12; i++)
        {
            var maand = eerste.AddMonths(i);
            foreach (var m in perMaand[maand])
            {
                stand[m.Rekeningnummer] = stand.GetValueOrDefault(m.Rekeningnummer) + m.Saldo;
            }

            // Een rekening telt mee zodra er tot en met deze maand op geboekt is (ook als het saldo 0 is).
            var per = rekeningen.Where(stand.ContainsKey).Select(r => (Naam: namen[r], Saldo: stand[r])).ToList();
            maanden.Add(new Liquiditeitsmaand(maand, i == 11 ? vandaag : maand.AddMonths(1).AddDays(-1), per.Sum(r => r.Saldo), per));
        }

        return maanden;
    }

    /// <summary>
    /// De maandgrafiek van dit jaar; staat er in dit jaar nog niets in de resultatenrekening (begin januari, of een
    /// administratie die tot vorig jaar loopt), dan die van vorig jaar in plaats van een lege grafiek.
    /// </summary>
    private static async Task<(int, IReadOnlyList<Maandcijfer>)> Maandgrafiek(Func<DateOnly, DateOnly, Task<Maandoverzicht>> overzicht, int jaar)
    {
        static bool Leeg(IReadOnlyList<Maandcijfer> maanden) => maanden.All(m => m.Omzet == 0 && m.Inkoop == 0 && m.OverigeKosten == 0);
        var dit = Maandcijfers.Uit(await overzicht(new DateOnly(jaar, 1, 1), new DateOnly(jaar, 12, 31)));
        if (Leeg(dit))
        {
            var vorig = Maandcijfers.Uit(await overzicht(new DateOnly(jaar - 1, 1, 1), new DateOnly(jaar - 1, 12, 31)));
            if (!Leeg(vorig))
            {
                return (jaar - 1, vorig);
            }
        }

        return (jaar, dit);
    }

    /// <summary>
    /// De brutomarge per margegroep van 1 januari tot en met vandaag, dezelfde periode vorig jaar en per kwartaal van dit
    /// jaar (het lopende kwartaal tot vandaag).
    /// </summary>
    private static async Task<Margestand> Marge(Func<DateOnly, DateOnly, Task<Maandoverzicht>> overzicht, DateOnly vandaag)
    {
        var (van, vorigVan, vorigTot) = (new DateOnly(vandaag.Year, 1, 1), new DateOnly(vandaag.Year - 1, 1, 1), VorigJaar(vandaag));
        var dit = await overzicht(van, vandaag);
        var vorig = Marges.PerGroep(await overzicht(vorigVan, vorigTot), 0, vorigTot.Month - 1);
        var jaar = Marges.PerGroep(dit, 0, dit.Maanden.Count - 1);
        var kwartalen = Enumerable.Range(0, ((vandaag.Month - 1) / 3) + 1)
            .Select(k => Marges.PerGroep(dit, k * 3, Math.Min((k * 3) + 2, dit.Maanden.Count - 1))).ToList();
        var namen = dit.Regels.Select(r => r.Rekening.Margegroep).OfType<string>().Where(g => g.Length > 0)
            .Distinct(StringComparer.CurrentCultureIgnoreCase).Order(StringComparer.CurrentCultureIgnoreCase).ToList();
        var groepen = namen.Select(g => new Margegroepcijfers(g, jaar.GetValueOrDefault(g, Boekhouding.Grootboek.Marge.Nul), vorig.GetValueOrDefault(g, Boekhouding.Grootboek.Marge.Nul),
            [.. kwartalen.Select(k => k.GetValueOrDefault(g, Boekhouding.Grootboek.Marge.Nul))])).ToList();
        var totaal = new Margegroepcijfers("Totaal",
            groepen.Aggregate(Boekhouding.Grootboek.Marge.Nul, (s, g) => s + g.Dit),
            groepen.Aggregate(Boekhouding.Grootboek.Marge.Nul, (s, g) => s + g.Vorig),
            [.. Enumerable.Range(0, kwartalen.Count).Select(k => groepen.Aggregate(Boekhouding.Grootboek.Marge.Nul, (s, g) => s + g.Kwartalen[k]))]);
        return new Margestand(van, vandaag, vorigVan, vorigTot, groepen, totaal);
    }

    /// <summary>Dezelfde dag vorig jaar (29 februari wordt 28 februari).</summary>
    private static DateOnly VorigJaar(DateOnly dag) => dag.Month == 2 && dag.Day == 29 ? new DateOnly(dag.Year - 1, 2, 28) : dag.AddYears(-1);

    /// <summary>Van 1 januari tot en met vandaag, naast dezelfde periode vorig jaar.</summary>
    private static async Task<(Periodecijfers, Periodecijfers)> Kerncijfers(Func<DateOnly, DateOnly, Task<Maandoverzicht>> overzicht, DateOnly vandaag)
    {
        var vorigTot = VorigJaar(vandaag);
        return (await Periode(overzicht, new DateOnly(vandaag.Year, 1, 1), vandaag),
            await Periode(overzicht, new DateOnly(vandaag.Year - 1, 1, 1), vorigTot));
    }

    private static async Task<Periodecijfers> Periode(Func<DateOnly, DateOnly, Task<Maandoverzicht>> overzicht, DateOnly van, DateOnly tot)
    {
        var maanden = Maandcijfers.Uit(await overzicht(van, tot));
        return new Periodecijfers(van, tot, maanden.Sum(m => m.Omzet), maanden.Sum(m => m.Kosten), maanden.Sum(m => m.Resultaat));
    }

    private async Task<(int, IReadOnlyList<string>)> Aansluitingen(Uitvoerder wie, Guid administratie)
    {
        var lijst = await aansluitingen.Aansluitingen(wie, administratie);
        return (lijst.Count, [.. lijst.Where(a => !a.Sluit).Select(a => a.Onderwerp)]);
    }
}
