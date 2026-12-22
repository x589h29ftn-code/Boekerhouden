using System.Globalization;
using System.Text.RegularExpressions;
using Boekerhouden.Boekhouding.Relaties;
using Boekerhouden.Domain;

namespace Boekerhouden.Boekhouding.Herkenning;

/// <summary>
/// Haalt de gegevens uit de tekst van een factuur (uit de tekstlaag van een PDF of uit OCR): factuurnummer, datums,
/// IBAN, btw- en KvK-nummer, totalen, btw per tarief en betalingskenmerk. Werkt met Nederlandse en Engelse
/// labels. De eigen IBAN's en btw-nummers van de administratie (die ook op de factuur kunnen staan, bij de
/// klantgegevens) worden overgeslagen.
/// </summary>
public static partial class Factuurtekst
{
    private static readonly string[] Rechtsvormen = ["B.V.", "V.O.F.", "N.V.", "C.V."];

    /// <param name="briefhoofd">
    /// Wat er in de afbeeldingen van een PDF staat (logo, briefpapier): daaruit komen alleen de gegevens van de leverancier.
    /// </param>
    public static HerkendeFactuur Analyseer(
        string tekst,
        Herkenningsbron bron = Herkenningsbron.Tekst,
        IEnumerable<string>? eigenIbans = null,
        IEnumerable<string>? eigenBtwNummers = null,
        IEnumerable<string>? eigenNamen = null,
        Briefhoofd? briefhoofd = null)
    {
        ArgumentNullException.ThrowIfNull(tekst);
        tekst = Schoon(tekst, bron);
        var regels = Regels(tekst);
        var eigenIban = (eigenIbans ?? []).Select(Iban.Normaliseer).ToHashSet(StringComparer.Ordinal);
        var eigenBtw = (eigenBtwNummers ?? []).Select(BtwNummer.Normaliseer).ToHashSet(StringComparer.Ordinal);

        var factuurdatum = DatumNaLabel(regels, FactuurdatumLabel()) ?? regels.SelectMany(r => Datums(r)).Cast<DateOnly?>().FirstOrDefault();
        var vervaldatum = DatumNaLabel(regels, VervaldatumLabel());
        if (vervaldatum is null && factuurdatum is { } d)
        {
            vervaldatum = Betaaltermijn(regels) is { } dagen ? d.AddDays(dagen) : Incassodatum(regels, d);
        }

        var btw = Btwregels(regels);
        var (exclusief, inclusief) = Totalen(regels, btw);

        // Geen btw-regel herkend (een onbekend label), maar wel drie bedragen die als exclusief, btw en totaal sluiten.
        if (btw.Count == 0 && !GeenBtwPatroon().IsMatch(tekst) && !VerlegdPatroon().IsMatch(tekst) && BtwUitDrietal(regels) is { } drietal
            && (inclusief is null || inclusief == drietal.Exclusief + drietal.Btw.Btw))
        {
            btw = [drietal.Btw];
            (exclusief, inclusief) = (drietal.Exclusief, drietal.Exclusief + drietal.Btw.Btw);
        }

        // Een jaarnota of eindafrekening: van het totaal gaan de voorschotten af die al eerder in rekening zijn gebracht. De
        // factuur is dan het verschil ("Te betalen"), met de btw daarvan.
        if (btw is [{ Percentage: > 0 } enige] && inclusief is { } nota && NaVoorschotten(regels, nota) is { } verschil)
        {
            var grondslag = Math.Round(verschil / (1 + (enige.Percentage / 100m)), 2, MidpointRounding.AwayFromZero);
            btw = [new Btwregel(enige.Percentage, grondslag, verschil - grondslag)];
            (exclusief, inclusief) = (grondslag, verschil);
        }

        // Geen btw op de factuur (vrijgesteld, kleineondernemersregeling): 0% over het hele bedrag.
        if (btw.Count == 0 && GeenBtwPatroon().IsMatch(tekst) && (inclusief ?? exclusief) is { } zonderBtw)
        {
            btw = [new Btwregel(0m, zonderBtw, 0m)];
            (exclusief, inclusief) = (zonderBtw, zonderBtw);
        }
        var totaalBtw = btw.Sum(b => b.Btw);
        if (inclusief is null && exclusief is { } e)
        {
            inclusief = e + totaalBtw;
        }
        else if (exclusief is null && inclusief is { } i && btw.Count > 0)
        {
            exclusief = i - totaalBtw;
        }

        // Op een herinnering staat het bedrag vaak alleen als openstaand.
        var herinnering = regels.Take(12).Any(r => HerinneringPatroon().IsMatch(r)) || AanmaningPatroon().IsMatch(tekst);
        if (herinnering && inclusief is null && BedragenNaLabel(regels, OpenstaandLabel()) is [var openstaand, ..])
        {
            inclusief = openstaand;
        }

        // Een creditnota waarop de bedragen zonder minteken staan ("Creditfactuur", "Te ontvangen € 96,80"): toch negatief,
        // anders wordt hij als gewone factuur geboekt.
        if (IsCredit(regels) && (inclusief ?? exclusief) > 0)
        {
            (exclusief, inclusief) = (-exclusief, -inclusief);
            btw = [.. btw.Select(b => new Btwregel(b.Percentage, -b.Grondslag, -b.Btw))];
        }

        var hoofdletters = tekst.ToUpperInvariant();
        var namen = EigenNamen(eigenNamen);

        // Het briefpapier is van de leverancier: een btw- of KvK-nummer daarop gaat voor een nummer in de tekst (dat kan van
        // de klant zijn). Bij het IBAN gaat de tekst voor (daar staat waar je naar overmaakt), behalve bij een incasso.
        var brief = briefhoofd is null ? [] : Regels(Schoon(string.Join('\n', briefhoofd.Regels), Herkenningsbron.Ocr));
        var briefletters = string.Join('\n', brief).ToUpperInvariant();
        string? Btwnummer(string van) => BtwNummers(van).FirstOrDefault(x => !eigenBtw.Contains(x));
        string? KvkUit(string van) => Kvk().Match(van) is { Success: true } kvk ? kvk.Groups[1].Value : null;
        string? IbanUit(string van) => Ibans(van).Where(x => !eigenIban.Contains(x.Iban) && !RekeningVanKlant(van, x.Plek) && !IsGRekening(van, x.Plek)).Select(x => x.Iban).FirstOrDefault();
        var (ibanTekst, ibanBrief) = (IbanUit(hoofdletters), IbanUit(briefletters));
        return new HerkendeFactuur(
            bron,
            Naam: Naam(regels, namen, brief, briefhoofd ?? Briefhoofd.Leeg),
            BtwNummer: Btwnummer(briefletters) ?? Btwnummer(hoofdletters),
            KvkNummer: KvkUit(briefletters) ?? KvkUit(tekst),
            Iban: ibanBrief is not null && Afschrijving().IsMatch(hoofdletters) ? ibanBrief : ibanTekst ?? ibanBrief,
            Factuurnummer: Factuurnummer(regels),
            Factuurdatum: factuurdatum,
            Vervaldatum: vervaldatum,
            TotaalExclusief: exclusief,
            TotaalInclusief: inclusief,
            Btw: btw,
            Betalingskenmerk: Betalingskenmerk(tekst),
            Omschrijving: Omschrijving(regels),
            OpEigenNaam: namen.Count > 0 ? regels.Any(r => namen.Any(n => Namen.LijktOp(n, r))) : null,
            Postcodes: Postcode.Zoek(tekst),
            Verlegd: VerlegdPatroon().IsMatch(tekst),
            Periode: Periode(regels),
            Herinnering: herinnering,
            Valuta: Valuta(regels));
    }

    /// <summary>
    /// Is de naam van de leverancier uit de getypte tekst te halen? Zo niet, dan is de herkende naam een gok: de eerste
    /// regel, een webadres, of een naam met alleen een adres eronder (dat is meestal de klant). Dan loont het om de
    /// afbeeldingen (logo, briefpapier) te lezen.
    /// </summary>
    public static bool NaamZeker(string tekst, IEnumerable<string>? eigenNamen = null)
    {
        ArgumentNullException.ThrowIfNull(tekst);
        return NaamUitTekst(Regels(tekst), EigenNamen(eigenNamen), []).Hoe == Naamzekerheid.Zeker;
    }

    private static List<string> Regels(string tekst) =>
        tekst.Replace("\r", string.Empty, StringComparison.Ordinal).Split('\n').Select(r => r.Trim()).Where(r => r.Length > 0).ToList();

    private static List<string> EigenNamen(IEnumerable<string>? namen) => namen?.Where(n => Relaties.Namen.Normaliseer(n).Length > 0).ToList() ?? [];

    /// <summary>De leesfouten van de tekstherkenning die altijd hetzelfde zijn, hersteld.</summary>
    private static string Schoon(string tekst, Herkenningsbron bron)
    {
        // De tekstherkenning leest BTW vaak als "BIW" of "B1W": dat is geen woord, dus altijd BTW.
        tekst = BtwLeesfout().Replace(tekst, m => char.IsLower(m.Value[^1]) ? "Btw" : "BTW");

        // Hele euro's: "€ 350,-", en ook "€ 1.250" aan het eind van een kolom. Dat laatste bij OCR alleen als er nergens centen
        // staan (daar kan de komma gemist zijn).
        tekst = HeleEuro().Replace(tekst, ",00");
        if (bron != Herkenningsbron.Ocr || !BedragPatroon().IsMatch(tekst))
        {
            tekst = EuroZonderCenten().Replace(tekst, "$0,00");
        }

        if (bron != Herkenningsbron.Ocr)
        {
            return tekst;
        }

        tekst = Bedrijf().Replace(tekst, m => m.Value is "IF" ? "IJF" : "ijf");

        // Een spatie die de tekstherkenning in een bedrag zet ("24, 39", "7 , 45"): weg. Een euroteken dat als C of
        // E is gelezen, vast aan het bedrag ("C7,45"), is een euroteken; een woord dat in tweeën is gelezen ("T otaal")
        // weer één woord.
        tekst = BedragMetSpatie().Replace(tekst, m => m.Groups[1].Success ? $"{m.Groups[1].Value},{m.Groups[2].Value}" : $"{m.Groups[3].Value},{m.Groups[4].Value}");
        tekst = EuroAlsLetter().Replace(tekst, "€$1");
        tekst = GesplitstTotaal().Replace(tekst, "$1$2");
        tekst = DomeinNl().Replace(tekst, ".nl");

        // De komma van een bedrag niet gelezen ("€ 47 48" achteraan een regel, "Totaal 47 48"), de tijd aan de datum vast,
        // de voorste nul van een datum als letter en een huisnummer aan de straat vast ("Rijksweg33").
        tekst = BedragZonderKomma().Replace(tekst, "$1$2,$3");
        tekst = DatumMetTijd().Replace(tekst, "$1 ");
        tekst = DatumMetLetter().Replace(tekst, "0");
        tekst = HuisnummerVast().Replace(tekst, "$1 $2");

        // De voorste nul van een KvK-nummer en de nul achter de B van een btw-nummer als letter ("O1234567", "B.O1").
        tekst = NulAlsLetter().Replace(tekst, "0");
        return NederlandsIban().Replace(tekst, m => HersteldIban(m.Value));
    }

    /// <summary>
    /// Een Nederlands IBAN met een letter als cijfer gelezen of andersom ("RAB0" en "O1"): de plek zegt wat het moet zijn.
    /// Alleen als het dan een geldig IBAN is (en dat eerst niet was).
    /// </summary>
    private static string HersteldIban(string gelezen)
    {
        var iban = Iban.Normaliseer(gelezen);
        if (Iban.IsGeldig(iban))
        {
            return gelezen;
        }

        static char Letter(char c) => c switch { '0' => 'O', '1' => 'I', '5' => 'S', '6' => 'G', '8' => 'B', _ => c };
        static char Cijfer(char c) => c switch { 'O' or 'Q' or 'D' => '0', 'I' or 'L' => '1', 'S' => '5', 'G' => '6', 'B' => '8', 'Z' => '2', _ => c };
        var hersteld = "NL" + string.Concat(iban[2..].Select((c, i) => i is >= 2 and < 6 ? Letter(c) : Cijfer(c)));
        return Iban.IsGeldig(hersteld) ? hersteld : gelezen;
    }

    /// <summary>
    /// De periode van de factuur: twee datums op één regel met "t/m", "tot en met", "tot", "until", "to" of een
    /// streepje ertussen ("Periode 01-09-2026 t/m 31-08-2027", "1 september 2026 - 31 augustus 2027"). Een regel met
    /// "periode" of "looptijd" gaat voor. De tweede datum ligt na de eerste en hoogstens vijf jaar later.
    /// </summary>
    private static Factuurperiode? Periode(List<string> regels)
    {
        Factuurperiode? Lees(string regel)
        {
            foreach (Match m in PeriodeScheiding().Matches(regel))
            {
                if (Datums(regel[..m.Index]) is [.., var van] && Datums(regel[(m.Index + m.Length)..]) is [var tot, ..]
                    && tot > van && tot <= van.AddYears(5))
                {
                    return new Factuurperiode(van, tot);
                }
            }

            return null;
        }

        return regels.Where(r => PeriodeLabel().IsMatch(r)).Select(Lees).FirstOrDefault(p => p is not null)
               ?? regels.Select(Lees).FirstOrDefault(p => p is not null);
    }

    [GeneratedRegex(@"\s(?:t/m|t\.m\.|tot\s+en\s+met|tot|until|to|[-–])\s", RegexOptions.IgnoreCase)]
    private static partial Regex PeriodeScheiding();

    [GeneratedRegex(@"periode|looptijd|abonnementsperiode|contractperiode|period\b", RegexOptions.IgnoreCase)]
    private static partial Regex PeriodeLabel();

    /// <summary>
    /// De omschrijving van de eerste factuurregel: onder de kopregel met "Omschrijving" (of "Artikel", "Description")
    /// de eerste regel met een bedrag, zonder de bedragen en aantallen erachter. Bij meer regels met een bedrag komt
    /// er "e.a." achter.
    /// </summary>
    private static string? Omschrijving(List<string> regels)
    {
        var kop = regels.FindIndex(r => KopregelOmschrijving().IsMatch(r));
        if (!regels.Any(r => FactuurnummerLabel().IsMatch(r)) && Bonregels.IsBon(regels))
        {
            // Zonder kopregel beginnen de artikelen onder het adres en de contactgegevens van de winkel.
            var adres = regels.Take(10).TakeWhile(r => Bedragen(r).Count == 0).ToList()
                .FindLastIndex(r => Postcode.Zoek(r.ToUpperInvariant()).Count > 0 || ContactLabel().IsMatch(r) || (IsAdres(r) && regels.IndexOf(r) < 4));
            return Bonregels.Omschrijving(regels, (kop < 0 ? adres : kop) + 1,
                r => ExclusiefLabel().IsMatch(r) || InclusiefLabel().IsMatch(r) || BtwRegel().IsMatch(r) || (BtwTabelKop().IsMatch(r) && Bedragen(r).Count == 0),
                r => KlantLabel().IsMatch(r) || ContactLabel().IsMatch(r) || IsLabel(r) || Datums(r).Count > 0);
        }

        // De regels staan boven het totaal. Een kopregel onder het totaal hoort bij een specificatie op een volgende pagina:
        // die alleen als er boven het totaal niets staat.
        var totaal = regels.FindIndex(r => (ExclusiefLabel().IsMatch(r) || InclusiefLabel().IsMatch(r)) && Bedragen(r).Count > 0);
        totaal = totaal < 0 ? regels.Count : totaal;
        var kandidaten = new List<int> { kop >= 0 && kop < totaal ? kop : -1, regels.FindIndex(0, totaal, IsTabelkop) };

        // Zonder kopregel: na de regels met factuurnummer en datum, de eerste regel met tekst en een bedrag.
        kandidaten.Add(regels.FindLastIndex(Math.Max(0, totaal - 1), totaal, r => FactuurnummerLabel().IsMatch(r) || KaalFactuurLabel().IsMatch(r) || FactuurdatumLabel().IsMatch(r) || VervaldatumLabel().IsMatch(r)));
        kandidaten.Add(kop);
        return kandidaten.Where(k => k >= 0).Distinct().Select(k => OmschrijvingOnder(regels, k)).FirstOrDefault(o => o is not null);
    }

    /// <summary>De omschrijving van de eerste factuurregel onder een kopregel, uit de kolom met de omschrijving.</summary>
    private static string? OmschrijvingOnder(List<string> regels, int kop)
    {
        var koppen = Kolommen().Split(regels[kop]).Select(d => d.Trim()).ToList();
        var kolom = koppen.Count > 1 ? koppen.FindIndex(d => KolomOmschrijving().IsMatch(d)) : -1;
        string? Cel(string regel) => kolom > 0 && Kolommen().Split(regel) is var cellen && cellen.Length > kolom && cellen[kolom].Count(char.IsLetter) >= 2 ? cellen[kolom].Trim() : null;

        // Een datum in de regel mag als de omschrijving in haar kolom staat ("Premie 01-01-2027 t/m 31-12-2027", een datum
        // vooraan); anders is het eerder een regel met factuurgegevens of een regel die niet netjes in kolommen staat.
        var factuurregels = regels.Skip(kop + 1)
            .TakeWhile(r => !ExclusiefLabel().IsMatch(r) && !InclusiefLabel().IsMatch(r) && !BtwRegel().IsMatch(r) && !(BtwTabelKop().IsMatch(r) && Bedragen(r).Count == 0))
            .Where(r => BedragPatroon().IsMatch(r) && !KlantLabel().IsMatch(r) && !Pasregel().IsMatch(r) && (Datums(r).Count == 0 || kolom == 0 || Cel(r) is not null))
            .ToList();
        if (factuurregels.Count == 0)
        {
            return null;
        }

        var eerste = factuurregels[0];
        if (Cel(eerste) is not { } tekst)
        {
            eerste = VolumeVooraan().Replace(eerste, string.Empty);
            tekst = eerste[..BedragPatroon().Match(eerste).Index];
            tekst = AantalAchteraan().Replace(tekst, string.Empty).Trim();
            if (AantalVoorop().IsMatch(regels[kop]))
            {
                // De kolom met het aantal staat voor de omschrijving.
                tekst = AantalVooraan().Replace(tekst, string.Empty);
            }
        }

        if (tekst.Count(char.IsLetter) < 2)
        {
            return null;
        }

        return factuurregels.Count > 1 ? $"{tekst} e.a." : tekst;
    }

    /// <summary>
    /// De kop van de factuurregels: een kolom met de omschrijving ("Art.nr  Omschrijving  Aantal", "Werkzaamheden  Uren
    /// Bedrag", "Bezeichnung  Menge  Betrag"), of een laatste kolom met het bedrag ("Medewerker  Uren  Bedrag"). Niet de kop
    /// van een btw-tabel of van de totalen.
    /// </summary>
    private static bool IsTabelkop(string regel) =>
        !regel.Any(char.IsDigit) && Kolommen().Split(regel).Select(d => d.Trim()).Where(d => d.Length > 0).ToList() is { Count: >= 2 } kolommen
        && (kolommen.Any(d => KolomOmschrijving().IsMatch(d))
            || (KolomBedrag().IsMatch(kolommen[^1]) && !BtwTabelKop().IsMatch(regel) && !InclusiefLabel().IsMatch(kolommen[0]) && !FactuurnummerLabel().IsMatch(regel)));

    /// <summary>Alle bedragen met twee decimalen in een regel, in volgorde (geen percentages).</summary>
    public static IReadOnlyList<decimal> Bedragen(string regel) =>
        BedragPatroon().Matches(regel)
            .Select(m => BedragParser.TryParse(m.Value, out var b) ? b : (decimal?)null)
            .Where(b => b is not null).Select(b => b!.Value).ToList();

    /// <summary>Alle datums in een regel: 12-03-2026, 12/3/26, 2026-03-12, 12 maart 2026, 12 mrt. 2026.</summary>
    public static IReadOnlyList<DateOnly> Datums(string regel)
    {
        var datums = new List<(int Positie, DateOnly Datum)>();
        foreach (Match m in NumeriekeDatum().Matches(regel))
        {
            var jaar = int.Parse(m.Groups[3].Value, CultureInfo.InvariantCulture);
            Voegtoe(datums, m.Index, jaar < 100 ? 2000 + jaar : jaar, m.Groups[2].Value, m.Groups[1].Value);
        }

        foreach (Match m in IsoDatum().Matches(regel))
        {
            Voegtoe(datums, m.Index, int.Parse(m.Groups[1].Value, CultureInfo.InvariantCulture), m.Groups[2].Value, m.Groups[3].Value);
        }

        foreach (Match m in DatumMetMaand().Matches(regel))
        {
            var maand = Maand(m.Groups[2].Value);
            if (maand > 0)
            {
                Voegtoe(datums, m.Index, int.Parse(m.Groups[3].Value, CultureInfo.InvariantCulture), maand.ToString(CultureInfo.InvariantCulture), m.Groups[1].Value);
            }
        }

        // Engelse volgorde: "May 1, 2026".
        foreach (Match m in MaandEerst().Matches(regel))
        {
            var maand = Maand(m.Groups[1].Value);
            if (maand > 0)
            {
                Voegtoe(datums, m.Index, int.Parse(m.Groups[3].Value, CultureInfo.InvariantCulture), maand.ToString(CultureInfo.InvariantCulture), m.Groups[2].Value);
            }
        }

        return datums.OrderBy(d => d.Positie).Select(d => d.Datum).ToList();
    }

    private static void Voegtoe(List<(int, DateOnly)> datums, int positie, int jaar, string maand, string dag)
    {
        if (jaar is >= 1990 and <= 2100
            && int.TryParse(maand, CultureInfo.InvariantCulture, out var m) && m is >= 1 and <= 12
            && int.TryParse(dag, CultureInfo.InvariantCulture, out var d) && d >= 1 && d <= DateTime.DaysInMonth(jaar, m))
        {
            datums.Add((positie, new DateOnly(jaar, m, d)));
        }
    }

    private static int Maand(string naam) => naam.ToLowerInvariant().TrimEnd('.')[..3] switch
    {
        "jan" => 1,
        "feb" or "fév" => 2,
        "maa" or "mrt" or "mar" or "mär" => 3,
        "apr" or "avr" => 4,
        "mei" or "may" or "mai" => 5,
        "jun" => 6,
        "jui" => naam.StartsWith("juil", StringComparison.OrdinalIgnoreCase) ? 7 : 6,
        "jul" => 7,
        "aug" or "aoû" => 8,
        "sep" => 9,
        "okt" or "oct" => 10,
        "nov" => 11,
        "dec" or "dez" or "déc" => 12,
        _ => 0,
    };

    /// <summary>
    /// De betaaltermijn in dagen ("binnen 14 dagen"). Op een kassabon staat zo ook hoelang je kunt ruilen of terugbrengen
    /// ("Ruilen of retourneren? Dit kan binnen 14 dagen"): dat is geen betaaltermijn, tenzij het vlak ervoor over betalen gaat.
    /// </summary>
    private static int? Betaaltermijn(List<string> regels)
    {
        var tekst = string.Join('\n', regels);
        foreach (Match m in Termijn().Matches(tekst))
        {
            var begin = m.Index == 0 ? 0 : tekst.LastIndexOf('\n', m.Index - 1) + 1;
            if (begin == m.Index && begin > 1)
            {
                // De regel begint met "binnen": waar het over gaat, staat op de regel erboven.
                begin = tekst.LastIndexOf('\n', begin - 2) + 1;
            }

            var einde = tekst.IndexOf('\n', m.Index + m.Length);
            var ervoor = tekst[begin..m.Index];
            var ruilen = Ruiltermijn().Matches(ervoor).LastOrDefault()?.Index ?? -1;
            var betalen = Betaalwoord().Matches(ervoor + m.Value).LastOrDefault()?.Index ?? -1;
            if (betalen > ruilen || (ruilen < 0 && !Ruiltermijn().IsMatch(tekst[(m.Index + m.Length)..(einde < 0 ? tekst.Length : einde)])))
            {
                return int.Parse(m.Groups[1].Value, CultureInfo.InvariantCulture);
            }
        }

        return null;
    }

    /// <summary>
    /// Bij automatische incasso staat er geen vervaldatum maar wanneer het wordt afgeschreven ("schrijven wij omstreeks 17
    /// november 2026 af"): een datum op die regel of de volgende, na de factuurdatum en hoogstens drie maanden later.
    /// </summary>
    private static DateOnly? Incassodatum(List<string> regels, DateOnly factuurdatum) =>
        regels.Select((r, i) => i + 1 < regels.Count ? $"{r} {regels[i + 1]}" : r).Where(r => Incassozin().IsMatch(r))
            .SelectMany(Datums).Where(d => d > factuurdatum && d <= factuurdatum.AddMonths(3)).Cast<DateOnly?>().FirstOrDefault();

    /// <summary>
    /// De labels staan naast elkaar in een kopregel en de waarden eronder ("Factuurnummer  Factuurdatum  Vervaldatum" met
    /// "26-4471  03-12-2026  02-01-2027"): de waarde in dezelfde kolom. Alleen onder een regel met uitsluitend labels, en
    /// niet onder de kop van de factuurregels.
    /// </summary>
    private static string? OnderKop(List<string> regels, int i, int plek)
    {
        if (i + 1 >= regels.Count || regels[i].Any(char.IsDigit) || KolomOmschrijving().IsMatch(regels[i]) || Kolommen().Split(regels[i]) is not { Length: >= 2 } koppen
            || koppen.Any(k => KolomOmschrijving().IsMatch(k.Trim())))
        {
            return null;
        }

        var kolom = Kolommen().Matches(regels[i]).Count(m => m.Index < plek);
        var waarden = Kolommen().Split(regels[i + 1]);
        return waarden.Length == koppen.Length ? waarden[kolom].Trim() : null;
    }

    private static DateOnly? DatumNaLabel(List<string> regels, Regex label)
    {
        for (var i = 0; i < regels.Count; i++)
        {
            if (label.Match(regels[i]) is { Success: true } m)
            {
                var rest = regels[i][(m.Index + m.Length)..];
                var datums = Datums(rest);
                if (datums.Count == 0 && i + 1 < regels.Count && rest.Trim().Trim(':').Length == 0)
                {
                    datums = Datums(regels[i + 1]);
                }
                else if (datums.Count == 0 && OnderKop(regels, i, m.Index) is { } eronder)
                {
                    datums = Datums(eronder);
                }

                if (datums.Count > 0)
                {
                    return datums[0];
                }
            }
        }

        return null;
    }

    /// <summary>
    /// Het totaal exclusief en inclusief btw, met de btw als controle. Een factuur kan meer "totalen" hebben (bijv. een
    /// specificatie met een kolom "Totaal" op een volgende pagina); daarom in deze volgorde:
    /// <list type="number">
    /// <item>een exclusief en inclusief bedrag na een label die sluiten (exclusief plus btw is inclusief);</item>
    /// <item>een totaal dat bij de btw-tabel past (grondslagen plus btw);</item>
    /// <item>een exclusief bedrag na een label waarvan exclusief plus btw ergens op de factuur staat (dat is het totaal),
    /// of een totaal na een label waarvan totaal min btw ergens op de factuur staat;</item>
    /// <item>zonder bruikbaar label: twee bedragen op de factuur die met de btw sluiten (het grootste totaal);</item>
    /// <item>anders het onderste bedrag na een label (een bedrag op dezelfde regel als het label gaat voor).</item>
    /// </list>
    /// Bij één tarief moet de btw ook dat percentage van het exclusieve bedrag zijn.
    /// </summary>
    private static (decimal? Exclusief, decimal? Inclusief) Totalen(List<string> regels, List<Btwregel> btw)
    {
        var exclusief = BedragenNaLabel(regels, ExclusiefLabel());
        var inclusief = BedragenNaLabel(regels, InclusiefLabel());
        if (btw.Count > 0)
        {
            var totaalBtw = btw.Sum(b => b.Btw);
            var marge = 0.01m * btw.Count;
            bool Past(decimal e) => btw is not [var enige] || Btw.BtwBerekening.Klopt(e, enige.Btw, enige.Percentage, 2);
            bool Sluit(decimal e, decimal i) => Math.Abs(e + totaalBtw - i) <= marge && Past(e);
            foreach (var i in inclusief)
            {
                if (exclusief.Where(e => Sluit(e, i)).Select(e => (decimal?)e).FirstOrDefault() is { } e)
                {
                    return (e, i);
                }
            }

            // Alleen het totaal past bij de btw-tabel (grondslagen plus btw).
            if (btw.All(b => b.Grondslag is not null) && btw.Sum(b => b.Grondslag!.Value) + totaalBtw is var somTabel
                && inclusief.Where(i => Math.Abs(i - somTabel) <= marge).Select(i => (decimal?)i).FirstOrDefault() is { } passend)
            {
                return (exclusief.Where(e => Sluit(e, passend)).Select(e => (decimal?)e).FirstOrDefault(), passend);
            }

            // Een label klopt, het andere bedrag staat (zonder herkend label) ergens op de factuur.
            var alle = AlleBedragen(regels);
            if (exclusief.Where(e => Past(e) && alle.Contains(e + totaalBtw)).Select(e => (decimal?)e).FirstOrDefault() is { } bevestigd)
            {
                return (bevestigd, bevestigd + totaalBtw);
            }

            if (inclusief.Where(i => Past(i - totaalBtw) && alle.Contains(i - totaalBtw)).Select(i => (decimal?)i).FirstOrDefault() is { } totaal)
            {
                return (totaal - totaalBtw, totaal);
            }

            // Geen label klopt: twee bedragen op de factuur die met de btw sluiten, het grootste totaal.
            if (alle.Where(i => i != totaalBtw && alle.Contains(i - totaalBtw) && Past(i - totaalBtw)).OrderByDescending(Math.Abs).Select(i => (decimal?)i).FirstOrDefault() is { } gevonden)
            {
                return (gevonden - totaalBtw, gevonden);
            }
        }

        return (exclusief.Count > 0 ? exclusief[0] : null, inclusief.Count > 0 ? inclusief[0] : null);
    }

    /// <summary>
    /// Het totaal min de eerder in rekening gebrachte voorschotten, als dat verschil ook op de factuur staat (te betalen,
    /// of te ontvangen: dan negatief).
    /// </summary>
    private static decimal? NaVoorschotten(List<string> regels, decimal totaal)
    {
        var alle = AlleBedragen(regels);
        return regels.Where(r => Voorschotregel().IsMatch(r)).Select(r => Bedragen(r) is [.., var laatste] ? laatste : 0m).Where(b => b != 0)
            .Select(b => (decimal?)(totaal - Math.Abs(b))).FirstOrDefault(v => v != 0 && (alle.Contains(v!.Value) || alle.Contains(-v.Value)));
    }

    [GeneratedRegex(@"\bvoorschot(?:ten|bedrag\p{L}*|nota\p{L}*)?\b|\bin\s+rekening\s+gebracht|\btermijnbedragen\b", RegexOptions.IgnoreCase)]
    private static partial Regex Voorschotregel();

    /// <summary>
    /// Zonder herkende btw-regel: staat er een drietal op de factuur dat sluit, met het grootste bedrag als totaal? Het
    /// totaal min een ander bedrag is een derde bedrag op de factuur, en dat is 21% of 9% van het andere (bijv. 200,00,
    /// 42,00 en 242,00). Drie bedragen die zo bij elkaar passen, zijn zelden toeval.
    /// </summary>
    private static (decimal Exclusief, Btwregel Btw)? BtwUitDrietal(List<string> regels)
    {
        var alle = AlleBedragen(regels);
        if (alle.Count < 3)
        {
            return null;
        }

        // Het totaal is meestal het grootste bedrag; bij een scan kan dat verkeerd gelezen zijn (25,99 voor 25,95), dus
        // ook de twee bedragen daaronder proberen.
        foreach (var totaal in alle.Distinct().OrderByDescending(Math.Abs).Take(3).Where(t => t != 0))
        {
            foreach (var e in alle.Where(e => e != totaal && Math.Sign(e) == Math.Sign(totaal) && Math.Abs(e) < Math.Abs(totaal)).OrderByDescending(Math.Abs))
            {
                var btw = totaal - e;
                if (btw != e && alle.Contains(btw) && Tarieven.Where(p => Btw.BtwBerekening.Klopt(e, btw, p)).Select(p => (decimal?)p).FirstOrDefault() is { } percentage)
                {
                    return (e, new Btwregel(percentage, e, btw));
                }
            }
        }

        return null;
    }

    private static readonly decimal[] Tarieven = [21m, 9m];

    private static HashSet<decimal> AlleBedragen(List<string> regels) => [.. regels.SelectMany(Bedragen)];

    /// <summary>
    /// De bedragen na een label, van onder naar boven (totalen staan onderaan): eerst die op dezelfde regel als het
    /// label, daarna die op de regel eronder (als het label achteraan de regel staat).
    /// </summary>
    private static List<decimal> BedragenNaLabel(List<string> regels, Regex label)
    {
        var zelfdeRegel = new List<decimal>();
        var regelEronder = new List<decimal>();
        for (var i = regels.Count - 1; i >= 0; i--)
        {
            if (label.Match(regels[i]) is not { Success: true } m)
            {
                continue;
            }

            var rest = regels[i][(m.Index + m.Length)..];
            if (Bedragen(rest) is [.., var bedrag])
            {
                zelfdeRegel.Add(bedrag);
            }
            else if (i + 1 < regels.Count && rest.Trim(' ', ':', '€', '\t', ')', '(').Length == 0 && Bedragen(regels[i + 1]) is [.., var onder])
            {
                regelEronder.Add(onder);
            }
            else if (OnderKop(regels, i, m.Index) is { } cel && Bedragen(cel) is [.., var inKolom] && regels[i + 1].Count(char.IsLetter) <= 8)
            {
                // Een kop met de totalen naast elkaar ("Totaal excl.  Btw  Totaal incl.") en de bedragen eronder.
                regelEronder.Add(inKolom);
            }
        }

        return [.. zelfdeRegel, .. regelEronder];
    }

    /// <summary>
    /// Regels als "Btw 21% over € 20,65: € 4,34" of "21% btw 4,34": het percentage met de bedragen erachter. Twee
    /// bedragen = grondslag en btw; één bedrag = de btw. Per tarief de laatste regel (de totalen staan onderaan).
    /// </summary>
    /// <summary>De tarieven die op een bon uit de bedragen worden afgeleid.</summary>
    private static readonly decimal[] Bontarieven = [9m, 21m];

    private static List<Btwregel> Btwregels(List<string> regels)
    {
        var perTarief = new Dictionary<decimal, Btwregel>();
        var tabelTot = -1;
        for (var i = 0; i < regels.Count; i++)
        {
            var regel = regels[i];

            // Een btw-tabel: onder een kop als "Btw-percentage  Grondslag  Btw" regels als "21%  1.035,00  217,35".
            if (BtwTabelKop().IsMatch(regel) && Bedragen(regel).Count == 0)
            {
                tabelTot = i + 6;
                continue;
            }

            if (i <= tabelTot && TabelRegel().Match(regel) is { Success: true } rij
                && Bedragen(regel[(rij.Index + rij.Length)..]) is [.., var grondslag, var tabelBtw]
                && decimal.Parse(rij.Groups[1].Value.Replace(',', '.'), CultureInfo.InvariantCulture) is var tabelPercentage
                && Btw.BtwBerekening.Klopt(grondslag, tabelBtw, tabelPercentage, 5))
            {
                perTarief[tabelPercentage] = new Btwregel(tabelPercentage, grondslag, tabelBtw);
                continue;
            }

            // Een rij die met een tarief begint en waarvan de bedragen kloppen, ook zonder herkende kop (een kassabon:
            // "9,0% € 23,80 € 2,15", of met het totaal erachter: "21% 66,24 13,91 80,15").
            if (TabelRegel().Match(regel) is { Success: true } los
                && decimal.Parse(los.Groups[1].Value.Replace(',', '.'), CultureInfo.InvariantCulture) is var losPercentage and (21m or 9m)
                && Bedragen(regel[(los.Index + los.Length)..]) is { Count: >= 2 } losBedragen)
            {
                // Grondslag en btw naast elkaar, of (als de grondslag verkeerd is gelezen) btw en totaal: dan is de
                // grondslag het verschil.
                var paar = new[] { (losBedragen[^2], losBedragen[^1]), (losBedragen[0], losBedragen[1]), (losBedragen[^1] - losBedragen[^2], losBedragen[^2]) }
                    .Where(x => x.Item1 > 0 && Btw.BtwBerekening.Klopt(x.Item1, x.Item2, losPercentage)).Select(x => ((decimal, decimal)?)x).FirstOrDefault();
                if (paar is var (losGrondslag, losBtw))
                {
                    perTarief[losPercentage] = new Btwregel(losPercentage, losGrondslag, losBtw);
                    continue;
                }
            }

            // In een btw-tabel een rij waarvan het tarief zelf niet is gelezen ("%  12,80  1,15"): grondslag en btw
            // kloppen bij precies één tarief.
            if (i <= tabelTot && !TabelRegel().IsMatch(regel) && !TotaalVooraan().IsMatch(regel) && Bedragen(regel) is [var zonderGrondslag, var zonderBtw] && zonderGrondslag > 0
                && Bontarieven.Where(p => Btw.BtwBerekening.Klopt(zonderGrondslag, zonderBtw, p)).ToList() is [var afgeleid] && !perTarief.ContainsKey(afgeleid))
            {
                perTarief[afgeleid] = new Btwregel(afgeleid, zonderGrondslag, zonderBtw);
                continue;
            }

            // In een btw-tabel een rij met het tarief en nog maar één leesbaar bedrag ("21%  2,3)  0,28"): dat is de btw.
            if (i <= tabelTot && TabelRegel().Match(regel) is { Success: true } enkel
                && decimal.Parse(enkel.Groups[1].Value.Replace(',', '.'), CultureInfo.InvariantCulture) is var enkelPercentage and (21m or 9m)
                && Bedragen(regel[(enkel.Index + enkel.Length)..]) is [var alleenBtw] && alleenBtw > 0)
            {
                perTarief[enkelPercentage] = new Btwregel(enkelPercentage, null, alleenBtw);
                continue;
            }

            var m = BtwRegel().Match(regel);
            if (!m.Success)
            {
                continue;
            }

            var percentage = decimal.Parse((m.Groups[1].Success ? m.Groups[1] : m.Groups[2].Success ? m.Groups[2] : m.Groups[3]).Value.Replace(',', '.'), CultureInfo.InvariantCulture);
            var bedragen = Bedragen(regel[(m.Index + m.Length)..]);
            if (percentage is not (21m or 9m or 0m or 6m or 19m or 20m) || bedragen.Count == 0)
            {
                continue;
            }

            var regelBtw = bedragen.Count >= 2 ? new Btwregel(percentage, bedragen[^2], bedragen[^1]) : new Btwregel(percentage, null, bedragen[0]);

            // "BTW Hoog 21% 1,29 7,45": de btw en het totaal inclusief; de grondslag is het verschil.
            if (bedragen.Count >= 2 && bedragen[^2] is var eerste and > 0 && bedragen[^1] > eerste
                && Btw.BtwBerekening.Klopt(bedragen[^1] - eerste, eerste, percentage, 5) && !Btw.BtwBerekening.Klopt(eerste, bedragen[^1], percentage, 5))
            {
                regelBtw = new Btwregel(percentage, bedragen[^1] - eerste, eerste);
            }

            // "21% over 20,65 = 4,34": als de twee bedragen niet kloppen, is de laatste toch de btw.
            if (regelBtw.Grondslag is { } g && !Btw.BtwBerekening.Klopt(g, regelBtw.Btw, percentage, 5))
            {
                regelBtw = regelBtw with { Grondslag = null };
            }

            perTarief[percentage] = regelBtw;
        }

        return perTarief.Values.Where(b => b.Btw != 0 || b.Percentage == 0).OrderByDescending(b => b.Percentage).ToList();
    }

    private static string? Factuurnummer(List<string> regels)
    {
        for (var i = 0; i < regels.Count; i++)
        {
            if (FactuurnummerLabel().Match(regels[i]) is { Success: true } m)
            {
                var rest = regels[i][(m.Index + m.Length)..].TrimStart(' ', ':', '#', '.', '\t');
                if (rest.Length == 0)
                {
                    // Het label staat alleen op zijn regel, het nummer eronder. In twee kolommen kan daar eerst een regel
                    // van de andere kolom staan (het adres van de klant): de eerste van de volgende drie regels met iets
                    // wat een nummer is, geen postcode, datum of bedrag.
                    if (regels.Skip(i + 1).Take(3).Select(NummerOpRegel).FirstOrDefault(n => n is not null) is { } eronder)
                    {
                        return eronder;
                    }

                    continue;
                }

                if (Nummer(rest) is { } waarde)
                {
                    return waarde;
                }

                if (OnderKop(regels, i, m.Index) is { } cel && Nummer(cel) is { } inKolom)
                {
                    return inKolom;
                }
            }
        }

        // Alleen "Factuur" als label ("Faktuur   2026-10-01"), in de bovenste helft van de factuur.
        foreach (var regel in regels.Take(Math.Max(20, regels.Count / 2)))
        {
            if (KaalFactuurLabel().Match(regel) is { Success: true } m && Nummer(regel[(m.Index + m.Length)..]) is { Length: <= 30 } waarde)
            {
                return waarde;
            }
        }

        // Een kassabon heeft geen factuurnummer: dan het bonnummer, en anders het transactienummer van de pinbetaling.
        foreach (var label in new[] { Bonnummer(), Rekeningnummer(), Transactienummer() })
        {
            foreach (var regel in regels)
            {
                if (label.Match(regel) is { Success: true } m)
                {
                    return m.Groups[1].Value;
                }
            }
        }

        return null;
    }

    /// <summary>
    /// Het nummer achter een label: het eerste woord als daar een cijfer in staat, met de rest erbij als het in groepjes is
    /// geschreven ("9014 2281 7755") of letters ervoor heeft ("T 26-0933").
    /// </summary>
    private static string? Nummer(string rest)
    {
        var woorden = Kolommen().Split(rest)[0].Split([' ', '\t'], StringSplitOptions.RemoveEmptyEntries);
        if (woorden.Length == 0)
        {
            return null;
        }

        var groepen = woorden.TakeWhile(w => w.Length is >= 2 and <= 4 && w.All(char.IsAsciiDigit)).ToList();
        if (groepen.Count >= 3)
        {
            return string.Join(' ', groepen);
        }

        if (woorden.Length > 1 && woorden[0].Length <= 4 && woorden[0].All(char.IsAsciiLetterUpper) && woorden[1].TrimEnd('.', ',', ';') is var nummer
            && nummer.Any(char.IsAsciiDigit) && Datums(nummer).Count == 0 && Bedragen(nummer).Count == 0 && !Jaartal().IsMatch(nummer))
        {
            return $"{woorden[0]} {nummer}";
        }

        return woorden[0].TrimEnd('.', ',', ';') is { Length: > 0 } waarde && waarde.Any(char.IsDigit) ? waarde : null;
    }

    /// <summary>
    /// Een creditnota: het woord als kop of label bovenaan ("CREDITNOTA", "Creditfactuurnummer: …"), niet midden in een zin.
    /// </summary>
    private static bool IsCredit(List<string> regels) =>
        regels.Take(Math.Max(20, regels.Count / 2)).SelectMany(r => Kolommen().Split(r)).Any(d => d.Length <= 50 && CreditKop().IsMatch(d.Trim()));

    /// <summary>Het eerste woord van een regel dat een factuurnummer kan zijn: met een cijfer, en geen postcode, datum of bedrag.</summary>
    private static string? NummerOpRegel(string regel)
    {
        var woorden = regel.Split([' ', '\t'], StringSplitOptions.RemoveEmptyEntries);
        for (var w = 0; w < woorden.Length; w++)
        {
            var woord = woorden[w].TrimEnd('.', ',', ';', ':');
            var groepen = woorden.Skip(w).TakeWhile(g => g.Length is >= 2 and <= 4 && g.All(char.IsAsciiDigit)).ToList();
            if (groepen.Count >= 3)
            {
                return string.Join(' ', groepen);
            }

            var postcode = woord.Length == 4 && woord.All(char.IsAsciiDigit) && w + 1 < woorden.Length && woorden[w + 1].Length == 2 && woorden[w + 1].All(char.IsAsciiLetterUpper);
            if (woord.Length >= 3 && woord.Any(char.IsDigit) && !postcode && Datums(woord).Count == 0 && Bedragen(woord).Count == 0)
            {
                return woord;
            }
        }

        return null;
    }

    [GeneratedRegex(@"(?<![\p{L}-])(?:kassabon|bonnum\p{L}{0,5}|bonnr\.?|bon|ticket(?:nummer|nr\.?)?)\s*[:#]?\s*([A-Z0-9][A-Z0-9/-]*[0-9][A-Z0-9/-]{2,})(?![\p{L}])", RegexOptions.IgnoreCase)]
    private static partial Regex Bonnummer();

    /// <summary>"Rekening 68531" vooraan een regel (horeca): een kort nummer, geen bankrekening.</summary>
    [GeneratedRegex(@"^(?:rekening|nota|kassabon)\s*(?:nr\.?|nummer)?\s*[:#]?\s*([0-9]{3,9})(?![0-9A-Za-z.])", RegexOptions.IgnoreCase)]
    private static partial Regex Rekeningnummer();

    [GeneratedRegex(@"(?<![\p{L}-])transactie(?:nummer|nr\.?)?\s*[:#]?\s*([A-Z0-9][A-Z0-9/-]*[0-9][A-Z0-9/-]{2,})(?![\p{L}])", RegexOptions.IgnoreCase)]
    private static partial Regex Transactienummer();

    /// <summary>
    /// De naam van de leverancier: uit de tekst als die zeker is, en anders uit het briefhoofd (de tekst in de
    /// afbeeldingen). Op volgorde: een naam met rechtsvorm op het briefpapier, de naam uit het webadres (in de woorden van
    /// het logo of de titel van het bestand), en de grootste letters bovenaan (het logo zelf).
    /// </summary>
    private static string? Naam(List<string> regels, IReadOnlyList<string> eigenNamen, List<string> brief, Briefhoofd briefhoofd)
    {
        var titels = (briefhoofd.Titels ?? []).SelectMany(x => Titeldelen().Split(x)).Select(x => x.Trim()).Where(x => x.Length > 0).ToList();
        var (naam, hoe) = NaamUitTekst(regels, eigenNamen, titels);
        if (hoe == Naamzekerheid.Zeker || brief.Count == 0)
        {
            return naam;
        }

        var stukken = brief.SelectMany(r => Kolommen().Split(r)).Select(d => d.Trim())
            .Where(d => d.Length > 0 && !IsEigen(d, eigenNamen) && !KlantLabel().IsMatch(d) && !IsAdres(d) && !ContactLabel().IsMatch(d)).ToList();

        // Staat de naam uit de tekst ook in het logo, dan is het toch de leverancier.
        if (naam is not null && (hoe == Naamzekerheid.Waarschijnlijk || MetRechtsvorm(naam)) && stukken.Any(s => Namen.LijktOp(naam, s)))
        {
            return naam;
        }

        var opBriefpapier = stukken.Where(s => s.Length <= 60 && s.Count(c => c == ' ') <= 6 && MetRechtsvorm(s)).Select(ZonderLabelErachter).FirstOrDefault();
        var logo = Logo(briefhoofd.Delen ?? [], eigenNamen);

        // Een echt briefpapier (met een e-mailadres, IBAN, KvK- of btw-nummer) gaat voor; staat er alleen een logo in de
        // afbeelding, dan het webadres uit de tekst eerst (in een afbeelding kan ook een keurmerk staan).
        var letters = string.Join('\n', brief);
        var echt = letters.Contains('@', StringComparison.Ordinal) || Kvk().IsMatch(letters) || BtwNummers(letters.ToUpperInvariant()).Any() || IbanPatroon().IsMatch(letters.ToUpperInvariant());
        var (uitDomein, inLogo) = NaamUitDomein(echt ? [.. brief, .. regels] : [.. regels, .. brief], regels.SelectMany(r => Kolommen().Split(r)), eigenNamen, [.. stukken, .. titels]);

        // Een naam uit de tekst die waarschijnlijk klopt, wijkt niet voor losse letters in een afbeelding: dat kan ook een
        // keurmerk, een merk of een foto zijn.
        return opBriefpapier ?? (inLogo ? uitDomein : null) ?? (hoe == Naamzekerheid.Waarschijnlijk ? naam : null) ?? uitDomein ?? logo ?? naam;
    }

    /// <summary>
    /// Het logo: de grootste letters in het bovenste deel van de pagina, met de regel er direct boven of onder erbij als
    /// die bijna zo groot is ("JANSEN" boven "BOUWBEDRIJF").
    /// </summary>
    private static string? Logo(IReadOnlyList<Briefdeel> delen, IReadOnlyList<string> eigenNamen)
    {
        bool Bruikbaar(Briefdeel d) => d.Y0 < 0.4 && d.Tekst.Count(char.IsLetter) >= 3 && d.Tekst.Count(char.IsLetter) >= d.Tekst.Count(c => c != ' ') * 0.6 && d.Tekst.Length <= 40
            && !IsLabel(d.Tekst) && !IsAdres(d.Tekst) && !ContactLabel().IsMatch(d.Tekst) && !KlantLabel().IsMatch(d.Tekst) && !Domein().IsMatch(d.Tekst)
            && !IsEigen(d.Tekst, eigenNamen) && !Keurmerk().IsMatch(d.Tekst) && Datums(d.Tekst).Count == 0;
        var bruikbaar = delen.Where(Bruikbaar).ToList();
        if (bruikbaar.MaxBy(d => d.Hoogte) is not { } grootste)
        {
            return null;
        }

        bool Aansluitend(Briefdeel d) => d != grootste && d.Hoogte >= grootste.Hoogte * 0.4 && d.X0 < grootste.X1 && d.X1 > grootste.X0
            && (d.Y0 >= grootste.Y1 ? d.Y0 - grootste.Y1 : grootste.Y0 - d.Y1) < grootste.Hoogte;
        var delenVanLogo = bruikbaar.Where(Aansluitend).OrderBy(d => Math.Abs(d.Y0 - grootste.Y0)).Take(1).Append(grootste).OrderBy(d => d.Y0);
        return Samen([.. delenVanLogo.Select(d => Aaneen(d.Tekst))]);
    }

    /// <summary>De regels van een logo als één naam; staat er één in hoofdletters en de ander niet, dan gewone letters.</summary>
    private static string Samen(params string[] delen)
    {
        static bool Hoofdletters(string t) => t.Any(char.IsLetter) && !t.Any(char.IsLower);
        return delen.Any(Hoofdletters) && !delen.All(Hoofdletters)
            ? string.Join(' ', delen.Select(d => Hoofdletters(d) ? string.Join(' ', d.Split(' ').Select(w => w.Length > 3 ? w[..1] + w[1..].ToLowerInvariant() : w)) : d))
            : string.Join(' ', delen);
    }

    /// <summary>De tekst in hoofdletters als het voorbeeld dat ook is.</summary>
    private static string Kapitalen(string tekst, string voorbeeld) => voorbeeld.Any(char.IsLetter) && !voorbeeld.Any(char.IsLower) ? tekst.ToUpperInvariant() : tekst;

    /// <summary>Letters die in een logo ver uit elkaar staan ("B O U W"), weer als woord.</summary>
    private static string Aaneen(string tekst) =>
        tekst.Split(' ', StringSplitOptions.RemoveEmptyEntries) is { Length: >= 3 } delen && delen.All(d => d.Length == 1) ? string.Concat(delen) : tekst;

    private static bool MetRechtsvorm(string tekst) => Rechtsvorm().IsMatch(tekst);

    /// <summary>Een rechtsvorm als los woord. De buitenlandse afkortingen alleen in hoofdletters: "Sas" is ook een naam.</summary>
    [GeneratedRegex(@"(?:^|\s)(?:(?i:B\.V\.|BV|V\.O\.F\.|VOF|N\.V\.|NV|C\.V\.|Holding|GmbH|Ltd\.?|Inc\.?|BVBA)|Limited|SARL|SAS|SRL|LLC|AG|KG|S\.A\.|S\.?\s?[aà]\.?\s?r\.?\s?l\.?)(?=$|\s|,)")]
    private static partial Regex Rechtsvorm();

    /// <summary>De naam uit een voettekst op één regel ("Voorbeeld B.V. Kade 3 1234 AB Plaats KvK 12345678", "Voorbeeld Ltd, 1 High Street, London").</summary>
    private static string ZonderAdresErachter(string stuk) =>
        NaamVoorKomma().Match(stuk) is { Success: true } komma ? komma.Groups[1].Value : IsAdres(stuk) && NaamVoorAdres().Match(stuk) is { Success: true } m && m.Groups[1].Value.Count(char.IsLetter) >= 5 ? m.Groups[1].Value : stuk;

    [GeneratedRegex(@"^(\p{L}[^:,]{2,50}?\s(?:B\.?V\.?|V\.?O\.?F\.?|N\.?V\.?|Ltd\.?|Limited|GmbH|Inc\.?|LLC|SARL|SAS))\s*,\s+(?=\S)", RegexOptions.IgnoreCase)]
    private static partial Regex NaamVoorKomma();

    [GeneratedRegex(@"^(\p{L}[^0-9:]{2,50}?\s(?:B\.?V\.?|V\.?O\.?F\.?|N\.V\.))[\s,]+(?=\S)", RegexOptions.IgnoreCase)]
    private static partial Regex NaamVoorAdres();

    private enum Naamzekerheid
    {
        /// <summary>De eerste regel, een webadres of de geadresseerde.</summary>
        Gok,

        /// <summary>Een naam boven een adres die niet de klant lijkt te zijn.</summary>
        Waarschijnlijk,

        /// <summary>Een naam met rechtsvorm die niet de geadresseerde is, of een naam die bij het webadres past.</summary>
        Zeker,
    }

    /// <summary>
    /// De naam van de leverancier uit de getypte tekst, en hoe zeker die is. Elke regel wordt in kolommen gesplitst (en op
    /// "·" of "|", zoals in een voettekst); de eigen naam van de administratie (de klant op de factuur), het klantblok
    /// ("Klant:", "Bill to", "t.a.v.") en adressen tellen niet. Dan de eerste kolom met een rechtsvorm, eerst bovenaan en
    /// anders in de rest van de factuur (een leverancier die alleen in de voettekst staat); anders de eerste kolom met
    /// letters bovenaan.
    /// </summary>
    private static (string? Naam, Naamzekerheid Hoe) NaamUitTekst(List<string> regels, IReadOnlyList<string> eigenNamen, IReadOnlyList<string> titels)
    {
        // Een regel direct boven "t.a.v." is de geadresseerde (de klant), niet de leverancier.
        bool BovenTav(int i) => i + 1 < regels.Count && TerAttentieVan().IsMatch(regels[i + 1]);
        var stukken = regels.Select((r, i) => (Regel: i, Delen: Kolommen().Split(r).Select(d => d.Trim()).Where(d => d.Length > 0).ToList()))
            .Where(x => !(x.Delen.Count == 1 && BovenTav(x.Regel)))
            .SelectMany(x => x.Delen.Select(d => (x.Regel, Tekst: ZonderAdresErachter(d))))
            .Where(x => !IsEigen(x.Tekst, eigenNamen) && !KlantLabel().IsMatch(x.Tekst) && (!IsAdres(x.Tekst) || NaamBovenAdres(x.Regel)) && !FactuurnummerLabel().IsMatch(x.Tekst)
                        && !ContactLabel().IsMatch(x.Tekst) && !Ruis(x.Tekst))
            .ToList();
        // De allereerste regel lijkt op een adres ("Kiosk Perron 1") maar direct onder staat de straat: een naam. Staat er
        // de postcode onder, dan is de eerste regel zelf de straat (het logo met de naam was niet te lezen).
        bool NaamBovenAdres(int i) => i == 0 && regels.Count > 1 && Postcode.Zoek(regels[0].ToUpperInvariant()).Count == 0
            && (Straat().IsMatch(regels[1]) || Postbus().IsMatch(regels[1])) && Postcode.Zoek(regels[1].ToUpperInvariant()).Count == 0;

        // Op een bon staat de naam direct boven het adres; wat daarboven staat is vaak een logo of streepjescode die als
        // onzin is gelezen.
        // Staat er op deze regel of vlak eronder een KvK-nummer, btw-nummer of IBAN?
        bool MetNummer(int i) => string.Join('\n', regels.Skip(i).Take(3)) is var t
            && (Kvk().IsMatch(t) || BtwNummers(t.ToUpperInvariant()).Any() || IbanPatroon().Matches(t.ToUpperInvariant()).Any(m => Iban.IsGeldig(m.Value)));

        (string Naam, int Regel)? BovenAdres()
        {
            // Naam en adres op één regel met een teken ertussen ("Kantoor Voorbeeld · Kade 10 · 1234 AB Plaats").
            foreach (var (r, i) in regels.Take(15).Select((r, i) => (r, i)))
            {
                if (Adresregel().Split(r) is { Length: >= 2 } delen && delen[0].Length is >= 5 and <= 50 && IsAdres(delen[1].Trim()) && !IsAdres(delen[0].Trim()) && stukken.Any(x => x.Regel == i && x.Tekst == delen[0].Trim()))
                {
                    return (delen[0].Trim(), i);
                }
            }

            var adres = regels.FindIndex(r => (Straat().IsMatch(r) || StraatMetPlaats().IsMatch(r) || Postcode.Zoek(r.ToUpperInvariant()).Count > 0) && !NaamBovenAdres(regels.IndexOf(r)));
            // Een straat waarvan het huisnummer niet gelezen is ("Asweg"), hoort bij het adres.
            adres = adres > 1 && AlleenStraat().IsMatch(regels[adres - 1]) ? adres - 1 : adres;
            return adres is > 0 and < 15 && stukken.Where(x => x.Regel == adres - 1).Select(x => x.Tekst).LastOrDefault() is { } t && !IsAdres(t) && !IsLabel(t)
                   && t.Count(char.IsLetter) >= 5 && t.Any(char.IsLower) && Datums(t).Count == 0 && Bedragen(t).Count == 0
                ? (t, adres - 1)
                : null;
        }

        // Wat onder de kop van de regels staat (Omschrijving, Artikel) is een artikel, geen naam.
        int Kopregel() => regels.FindIndex(r => KopregelOmschrijving().IsMatch(r) || IsTabelkop(r)) is var k and >= 0 ? k : int.MaxValue;

        // Een flard van de tekstherkenning (een rand of schaduw gelezen als "nnen" of "mm"): geen naam.
        static bool Ruis(string t) => t.Length <= 5 && !t.Any(char.IsUpper) && !t.Any(char.IsDigit) && !t.Contains(' ', StringComparison.Ordinal);

        // Een kop van een tabel ("Datum/Tijd  Station  Product  Volume") of een regel daarvan: geen naam.
        bool InTabel(int i) => Kolommen().Split(regels[i]).Count(d => d.Trim().Length > 0) >= 4;
        // Is de eerste naam de geadresseerde, dan liever een andere met een nummer erbij (de voettekst: "Voorbeeld B.V. ·
        // KvK 12345678"); een naam in een artikelregel (met een bedrag erachter, "Statutenwijziging BV  € 950,00") telt niet.
        var metRechtsvorm = stukken.Where(x => MetRechtsvorm(x.Tekst) && Bedragen(regels[x.Regel]).Count == 0).ToList();
        if (metRechtsvorm.Count > 0)
        {
            if (!IsGeadresseerde(regels, metRechtsvorm[0].Regel))
            {
                return (ZonderLabelErachter(metRechtsvorm[0].Tekst), Naamzekerheid.Zeker);
            }

            return metRechtsvorm.Skip(1).FirstOrDefault(x => MetNummer(x.Regel)).Tekst is { } ander
                ? (ZonderLabelErachter(ander), Naamzekerheid.Zeker)
                : (ZonderLabelErachter(metRechtsvorm[0].Tekst), Naamzekerheid.Gok);
        }

        if (NaamUitDomein(regels, stukken.Select(x => x.Tekst), eigenNamen, titels) is { Naam: { } uitDomein, InTekst: var inTekst })
        {
            return (ZonderLabelErachter(uitDomein), inTekst ? Naamzekerheid.Zeker : Naamzekerheid.Gok);
        }

        if (BovenAdres() is var (bovenAdres, regel))
        {
            return (ZonderLabelErachter(bovenAdres), IsGeadresseerde(regels, regel) ? Naamzekerheid.Gok : Naamzekerheid.Waarschijnlijk);
        }

        var naam = stukken.Where(x => x.Regel < Math.Min(15, Kopregel()) && !InTabel(x.Regel)).Select(x => x.Tekst).FirstOrDefault(t => t.Count(char.IsLetter) >= 3
                   && t.Length <= 50 && !IsLabel(t) && Datums(t).Count == 0 && Bedragen(t).Count == 0);
        return (naam is null ? null : ZonderLabelErachter(naam), Naamzekerheid.Gok);
    }

    /// <summary>
    /// Is dit de klant? Een naam met direct eronder een adres, zonder telefoon, webadres, IBAN, KvK- of btw-nummer in de
    /// buurt, terwijl er maar één adres in de tekst staat: op elke factuur staat het adres van de klant, dus dan is het dat.
    /// </summary>
    private static bool IsGeadresseerde(List<string> regels, int regel)
    {
        bool Adres(string r) => Kolommen().Split(r).Any(d => IsAdres(d.Trim()));
        return regels.Skip(regel + 1).Take(3).Any(Adres)
               && !regels.Skip(regel).Take(6).Any(r => Kolommen().Split(r).Any(d => ContactLabel().IsMatch(d.Trim())))
               && regels.SelectMany(r => Postcode.Zoek(r.ToUpperInvariant())).Distinct().Count() <= 1;
    }

    /// <summary>
    /// Is het IBAN op deze plek van de klant? "Het bedrag wordt afgeschreven van rekeningnummer NL…", "wij incasseren van
    /// uw rekening NL…", "Uw IBAN: NL…": nooit de rekening van de leverancier.
    /// </summary>
    private static bool RekeningVanKlant(string hoofdletters, int plek) =>
        VanKlantrekening().IsMatch(hoofdletters[Math.Max(0, plek - 160)..plek]);

    /// <summary>
    /// Een G-rekening (geblokkeerde rekening voor loonheffing en btw, bij onderaanneming en uitzendwerk) is nooit de rekening
    /// waar het factuurbedrag heen gaat.
    /// </summary>
    private static bool IsGRekening(string hoofdletters, int plek) =>
        GRekeningErvoor().IsMatch(hoofdletters[Math.Max(0, plek - 45)..plek]) || GRekeningErachter().IsMatch(hoofdletters[plek..Math.Min(hoofdletters.Length, plek + 45)]);

    [GeneratedRegex(@"(?<![A-Z(])G[- ]?REK(?:ENING)?(?:NUMMER|NR)?\b[^;]{0,25}$")]
    private static partial Regex GRekeningErvoor();

    [GeneratedRegex(@"^[A-Z0-9 ]{15,34}\(\s*G[- ]?REK")]
    private static partial Regex GRekeningErachter();

    /// <summary>
    /// De geldige IBAN's in een tekst. Staat er een woord achter dat er ook bij zou kunnen horen ("BE68 5390 0754 7034 BIC"),
    /// dan zonder dat woord.
    /// </summary>
    private static IEnumerable<(string Iban, int Plek)> Ibans(string hoofdletters)
    {
        foreach (Match m in IbanPatroon().Matches(hoofdletters))
        {
            for (var stuk = m.Value; stuk.Length >= 15; stuk = stuk.LastIndexOfAny([' ', '\n']) is var spatie and > 0 ? stuk[..spatie] : string.Empty)
            {
                if (Iban.IsGeldig(stuk))
                {
                    yield return (Iban.Normaliseer(stuk), m.Index);
                    break;
                }
            }
        }
    }

    /// <summary>
    /// Vlak voor een IBAN: afgeschreven of geïncasseerd van, of "uw rekening", in dezelfde zin. Na een punt of op een
    /// nieuwe regel met een label ("IBAN: NL…") begint er iets anders, meestal de voettekst van de leverancier.
    /// </summary>
    [GeneratedRegex("""
        (?: \b(?:AF(?:GE)?SCHR\p{L}*|SCHRIJVEN|(?:GE)?[IÏ]NCASS\p{L}*|AF(?:GE)?BOEK\p{L}*)\b
            (?:(?!(?<!\b(?:NR|REK))\.\s|\b(?:NAAR|OVER\s?MAK|OVERGEMAAKT)\b)[^;]){0,90}? \b(?:VAN|UW)\b
            (?:(?!(?<!\b(?:NR|REK))\.\s|\b(?:NAAR|OP|KVK|BTW)\b)[^;\n]){0,50}
          | \bUW\s+(?:BANK)?(?:REK\p{L}*\.?[ ]?(?:NR)?|IBAN)\b (?:(?!(?<!\b(?:NR|REK))\.\s)[^;\n]){0,20}
        ) \n?$
        """, RegexOptions.IgnorePatternWhitespace)]
    private static partial Regex VanKlantrekening();

    [GeneratedRegex(@"\b(?:AF(?:GE)?SCHR(?:IJ|E)\p{L}*|(?:GE)?[IÏ]NCASSEE?R\p{L}*|AUTOMATISCHE\s+[IÏ]NCASSO)\b")]
    private static partial Regex Afschrijving();

    /// <summary>
    /// Een woord dat een label of kop is, geen naam: "Factuur", "Factuurdatum", "Invoice", "Debiteurnummer", "Blad",
    /// "Omschrijving", "Datum/Tijd".
    /// </summary>
    private static bool IsLabel(string tekst) =>
        Regex.IsMatch(tekst, @"^(?:\p{L}*fa[ck]tuur\p{L}*|(?:sales\s*)?invoice\p{L}*|tax\s*invoice|receipt|paid|betaald|voldaan|aanslagbiljet|rechnung\p{L}*|facture|gutschrift|declaratie\p{L}*|(?:credit|premie|termijn|jaar|eind)?nota\p{L}*|(?:betalings)?herinnering|aanmaning|verval\p{L}*|credit note|debiteur\p{L}*|klant\p{L}*|blad|pagina|page|omschrijving|artikel|aantal|bedrag|prijs|kassa|datum\p{L}*|kopie)\b",
            RegexOptions.IgnoreCase, TimeSpan.FromSeconds(1));

    /// <summary>Wat in dezelfde kolom achter de naam staat en een label is ("… B.V. BTW", "… KvK"), weg.</summary>
    /// <summary>"B.V" waar de laatste punt af is, weer als "B.V.".</summary>
    private static string MetSlotpunt(string naam) =>
        Rechtsvormen.Any(v => v.EndsWith('.') && naam.EndsWith(" " + v[..^1], StringComparison.OrdinalIgnoreCase)) ? naam + "." : naam;

    private static string ZonderLabelErachter(string naam)
    {
        var schoon = Verkoper().Replace(naam, string.Empty);
        while (Regex.Match(schoon, @"\s+(?:btw(?:[- ]?nr\.?)?|vat|kvk|k\.v\.k\.?|iban|bic|tel\.?|telefoon|fax|e-?mail|www)\s*:?\s*$", RegexOptions.IgnoreCase, TimeSpan.FromSeconds(1)) is { Success: true } m)
        {
            schoon = schoon[..m.Index];
        }

        return schoon.Length > 0 ? schoon : naam;
    }

    /// <summary>"Sold by Voorbeeld Ltd", "Leverancier: Voorbeeld B.V.": zonder het label.</summary>
    [GeneratedRegex(@"^(?:sold\s+by|verkocht\s+door|verkoper|leverancier|seller|supplier)\s*:?\s+(?=\p{L})", RegexOptions.IgnoreCase)]
    private static partial Regex Verkoper();

    private static readonly string[] Maildiensten =
    [
        "gmail", "googlemail", "hotmail", "outlook", "live", "msn", "icloud", "me", "yahoo", "ziggo", "kpnmail", "kpnplanet", "planet",
        "home", "xs4all", "hetnet", "chello", "quicknet", "telfort", "online", "upcmail", "tele2", "caiway", "zeelandnet", "proton", "protonmail",
    ];

    private static readonly string[] AlgemeneAfzenders =
        ["info", "sales", "administratie", "factuur", "facturen", "billing", "invoice", "invoices", "contact", "office", "kantoor", "finance", "debiteuren", "boekhouding", "noreply", "no-reply", "mail", "service", "support"];

    /// <summary>
    /// De naam uit het domein van de leverancier, voor facturen waarop de naam alleen in het logo (een plaatje) staat:
    /// het domein van een e-mailadres of website op de factuur (liefst van een algemeen adres als info@), niet van een
    /// maildienst en niet van de eigen administratie. Staat de naam ergens als tekst (bijv. in de voettekst), dan die
    /// tekst; anders de naam uit het domein zelf ("p2-projecten.nl" wordt "P2 Projecten").
    /// </summary>
    /// <param name="erbij">Tekst uit het logo en de titel van het bestand: telt alleen als die bij het domein past.</param>
    /// <returns>De naam, en of die als tekst op de factuur staat (en niet alleen uit het domein is afgeleid).</returns>
    private static (string? Naam, bool InTekst) NaamUitDomein(List<string> regels, IEnumerable<string> stukken, IReadOnlyList<string> eigenNamen, IReadOnlyList<string> erbij)
    {
        stukken = [.. stukken.Select(s => s.Trim()).Where(s => s.Length > 0)];
        var eigen = eigenNamen.Select(Compact).Where(n => n.Length >= 3).ToList();
        var domeinen = regels.SelectMany(r => Domein().Matches(r))
            .Select(m => (Afzender: m.Groups[1].Value.ToLowerInvariant(), Naam: m.Groups[2].Value.ToLowerInvariant()))
            .Where(d => d.Naam.Length >= 2 && !Maildiensten.Contains(d.Naam) && !eigen.Any(e => e.Contains(Compact(d.Naam), StringComparison.Ordinal) || Compact(d.Naam).Contains(e, StringComparison.Ordinal)))
            .ToList();
        if (domeinen.Count == 0)
        {
            return (null, false);
        }

        // Een domein waarvan het begin in het logo staat, gaat voor (op een factuur staan soms ook andere webadressen).
        var logowoorden = erbij.SelectMany(e => e.Split(' ', StringSplitOptions.RemoveEmptyEntries)).Select(Compact).Where(w => w.Length >= 4).ToList();
        var inLogo = domeinen.Where(d => logowoorden.Any(w => Compact(d.Naam).StartsWith(w, StringComparison.Ordinal))).ToList();
        domeinen = inLogo.Count > 0 ? inLogo : domeinen;
        var domein = (domeinen.FirstOrDefault(d => AlgemeneAfzenders.Contains(d.Afzender)) is { Naam: not null } algemeen ? algemeen : domeinen[0]).Naam;
        var kern = Compact(domein);
        bool Begint(string t) => Compact(t).StartsWith(kern, StringComparison.Ordinal) && Compact(t).Length <= kern.Length + 12;
        bool Past(string t) => t.Length <= 60 && (Begint(t) || Begint(t.Replace("&", "en", StringComparison.Ordinal)))
                               && !t.Contains('@', StringComparison.Ordinal) && !t.Contains("www", StringComparison.OrdinalIgnoreCase) && !Domein().IsMatch(t);
        if ((stukken.FirstOrDefault(Past) ?? erbij.FirstOrDefault(t => Past(t) && MetRechtsvorm(t)) ?? erbij.FirstOrDefault(Past)) is { } tekst)
        {
            // Een woord dat de tekstherkenning in stukken las ("KRU ID" bij kruid.nl): weer één woord.
            var gelezen = MetSlotpunt(tekst.Trim(' ', ',', '.', '-', '–', '|'));
            var delen = gelezen.Split(' ', StringSplitOptions.RemoveEmptyEntries);
            return (delen.Length > 1 && Compact(gelezen) == kern && delen.Any(d => d.Length <= 2 && d.All(char.IsLetter) && !KorteWoorden.Contains(d.ToLowerInvariant())) ? string.Concat(delen) : gelezen, true);
        }

        static string Alsnaam(string deel, string voorbeeld) => Kapitalen(char.ToUpperInvariant(deel[0]) + deel[1..], voorbeeld);

        // Het logo staat in twee regels ("JANSEN" boven "BOUW" bij jansenbouw.nl); een letter die aan het eind van een regel
        // niet gelezen is, komt uit het domein.
        var paar = from a in erbij
                   from b in erbij
                   let gat = kern.Length - Compact(a).Length - Compact(b).Length
                   where gat is >= 0 and <= 2 && Compact(a).Length >= 3 && Compact(b).Length >= 3
                         && kern.StartsWith(Compact(a), StringComparison.Ordinal) && kern.EndsWith(Compact(b), StringComparison.Ordinal)
                   select Samen(a.Trim() + Kapitalen(kern.Substring(Compact(a).Length, gat), a), Aaneen(b.Trim()));
        if (paar.FirstOrDefault() is { } samen)
        {
            return (samen, true);
        }

        // Of de tweede regel is maar half gelezen: dan de rest uit het domein.
        foreach (var woord in erbij.SelectMany(e => e.Split(' ', StringSplitOptions.RemoveEmptyEntries).Append(e)).Where(w => Compact(w).Length >= 3 && Compact(w).Length < kern.Length))
        {
            var begin = Compact(woord);
            var rest = kern[begin.Length..];
            if (kern.StartsWith(begin, StringComparison.Ordinal) && rest.Length >= 3
                && erbij.Select(Compact).Any(e => e.Length >= Math.Max(3, rest.Length * 0.6) && (rest.StartsWith(e, StringComparison.Ordinal) || e.StartsWith(rest, StringComparison.Ordinal))))
            {
                return ($"{woord.Trim()} {Alsnaam(rest, woord)}", true);
            }
        }

        // Alleen het begin of het eind van de naam staat in het logo ("POOLSTER" bij zeilmakerijpoolster.nl).
        foreach (var deel in erbij.Where(e => Compact(e) is { Length: >= 5 } c && kern.Length - c.Length >= 4 && e.All(x => char.IsLetter(x) || x == ' ')))
        {
            var c = Compact(deel);
            if (kern.StartsWith(c, StringComparison.Ordinal))
            {
                return ($"{deel.Trim()} {Alsnaam(kern[c.Length..], deel)}", true);
            }

            if (kern.EndsWith(c, StringComparison.Ordinal))
            {
                return ($"{Alsnaam(kern[..^c.Length], deel)} {deel.Trim()}", true);
            }
        }

        // De naam is maar voor een deel gelezen ("Puur Posth" bij puurposthuma.nl): de gelezen tekst geeft de woorden en
        // de hoofdletters, het domein de rest.
        if (stukken.Concat(erbij).FirstOrDefault(t => t.Length <= 60 && Compact(t) is { Length: >= 5 } begin && begin.Length < kern.Length && kern.StartsWith(begin, StringComparison.Ordinal)
                                        && t.All(c => char.IsLetter(c) || c == ' ')) is { } half)
        {
            return (half.Trim() + kern[Compact(half).Length..], false);
        }

        return (string.Join(' ', domein.Split('-', StringSplitOptions.RemoveEmptyEntries).Select(d => char.ToUpperInvariant(d[0]) + d[1..])), false);
    }

    /// <summary>Korte woorden die echt in een naam staan ("De Trapper", "Pannen en Zo"): geen stuk van een kapot gelezen woord.</summary>
    private static readonly HashSet<string> KorteWoorden = ["de", "en", "te", "in", "op", "of", "je", "la", "le", "it", "zo", "al", "us", "bv", "nv", "x"];

    private static string Compact(string tekst) => string.Concat(tekst.Where(char.IsLetterOrDigit)).ToLowerInvariant();

    /// <summary>Is dit de eigen naam van de administratie (eventueel met rechtsvorm of een label als "Aan:")?</summary>
    private static bool IsEigen(string tekst, IReadOnlyList<string> eigenNamen)
    {
        var zonderLabel = KlantLabel().Replace(tekst, string.Empty).Trim();
        var genormaliseerd = Namen.Normaliseer(zonderLabel);
        return eigenNamen.Any(n => Namen.Normaliseer(n) is { Length: > 0 } eigen
                                   && (genormaliseerd == eigen || (eigen.Contains(' ', StringComparison.Ordinal) && genormaliseerd.Contains(eigen, StringComparison.Ordinal))));
    }

    /// <summary>Een adresregel: postcode met plaats, straat met huisnummer, of een postbus.</summary>
    private static bool IsAdres(string tekst) => Postcode.Zoek(tekst.ToUpperInvariant()).Count > 0 || Straat().IsMatch(tekst) || StraatMetPlaats().IsMatch(tekst) || Postbus().IsMatch(tekst);

    /// <summary>Straat, huisnummer en plaats op één regel zonder komma ("Winkelcentrum 8  Dokkum"): aan het soort straat te zien.</summary>
    [GeneratedRegex(@"^[\p{L}][\p{L}'.\- ]*(?:straat|weg|laan|plein|singel|gracht|kade|dijk|steeg|dreef|centrum|boulevard|passage)\s[0-9]{1,4}\s?[a-zA-Z]?\s+\p{Lu}[\p{L}'\- ]+$", RegexOptions.IgnoreCase)]
    private static partial Regex StraatMetPlaats();

    [GeneratedRegex(@"^\p{Lu}[\p{L}-]*(?:straat|weg|laan|plein|singel|gracht|kade|dijk|steeg|dreef)$")]
    private static partial Regex AlleenStraat();

    [GeneratedRegex(@"^(?:postbus|p\.?\s?o\.?\s?box|antwoordnummer)\s*[0-9]+", RegexOptions.IgnoreCase)]
    private static partial Regex Postbus();

    [GeneratedRegex(@"^(?:t\.?\s?a\.?\s?v\.?|ter attentie van|attn\.?)\s", RegexOptions.IgnoreCase)]
    private static partial Regex TerAttentieVan();

    /// <summary>Contactgegevens met een label: "Telefoon 0612...", "Mail info@...", "KvK 1234...", "IBAN NL..."; geen naam.</summary>
    [GeneratedRegex(@"^(?:tel(?:efoon|\.)?|fax|mob(?:iel)?|gsm|e-?mail|mail|web(?:site)?|www\.|https?:|kvk|k\.v\.k|coc|iban|bic|swift|btw|vat|bank|rek(?:ening)?(?:nummer|nr)?)\b|@", RegexOptions.IgnoreCase)]
    private static partial Regex ContactLabel();

    /// <summary>Een e-mailadres (afzender en domein) of website (domein), bijv. info@p2-projecten.nl of www.p2-projecten.nl.</summary>
    [GeneratedRegex(@"(?:([a-z0-9._%+\-]+)@|www\.\s?|https?://)(?:[a-z0-9\-]+\.)*?([a-z0-9][a-z0-9\-]*[a-z0-9])\.(?:[a-z]{2,6})(?![a-z0-9\-])", RegexOptions.IgnoreCase)]
    private static partial Regex Domein();

    /// <summary>Btw-nummers: Nederlandse overal in de tekst, buitenlandse (EU) na een label als "VAT" of "BTW".</summary>
    private static IEnumerable<string> BtwNummers(string hoofdletters) =>
        BtwPatroon().Matches(hoofdletters).Select(m => BtwNummer.Normaliseer(m.Value))
            .Concat(BtwZonderLand().Matches(hoofdletters).Select(m => "NL" + BtwNummer.Normaliseer(m.Groups[1].Value)))
            .Concat(BuitenlandsBtw().Matches(hoofdletters).Select(m => BtwNummer.Normaliseer(m.Groups[1].Value)))
            .Concat(Ondernemingsnummer().Matches(hoofdletters).Select(m => BtwNummer.Normaliseer(m.Value))
                .Where(n => n.Length == 12 && int.Parse(n[10..], CultureInfo.InvariantCulture) == 97 - (int.Parse(n[2..10], CultureInfo.InvariantCulture) % 97)))
            .Where(BtwNummer.IsGeldig)
            .Where(n => n.StartsWith("NL", StringComparison.Ordinal) || (BtwNummer.IsEuLand(n[..2]) && n.Count(char.IsAsciiDigit) >= 5));

    [GeneratedRegex(@"\b[A-Z]{2}[0-9]{2}(?:\s?[A-Z0-9]{4}){2,7}(?:\s?[A-Z0-9]{1,3})?\b")]
    private static partial Regex IbanPatroon();

    /// <summary>Iets dat eruitziet als een Nederlands IBAN (18 tekens), ook met een leesfout erin.</summary>
    [GeneratedRegex(@"\bN[L1I][0-9OQDILSGBZ]{2}\s?[A-Z0-9]{4}\s?[0-9OQDILSGBZ]{4}\s?[0-9OQDILSGBZ]{4}\s?[0-9OQDILSGBZ]{2}\b")]
    private static partial Regex NederlandsIban();

    [GeneratedRegex(@"\b[A-Z]{2}\s?[0-9](?:[.\s]?[0-9]){8}[.\s]?B[.\s]?[0-9]{2}\b")]
    private static partial Regex BtwPatroon();

    /// <summary>Een Nederlands btw-nummer zonder NL ervoor, na een label: "BTW nr. 0012.34.567.B.01".</summary>
    [GeneratedRegex(@"\b(?:BTW|OB|VAT)\s*-?\s*(?:NR|NUMMER|ID|NO)?\.?\s*:?\s*([0-9](?:[.\s]?[0-9]){8}[.\s]?B[.\s]?[0-9]{2})\b")]
    private static partial Regex BtwZonderLand();

    [GeneratedRegex(@"\b(?:VAT\s*(?:NUMBER|NO\.?|REG\.?\s*NO\.?)|VAT|BTW|TVA|IVA|UST-?IDNR\.?|USTID|MWST)\s*(?:NR\.?|NUMMER|ID)?\s*:?\s*([A-Z]{2}\s?[0-9A-Z][0-9A-Z ]{6,13}[0-9A-Z])\b")]
    private static partial Regex BuitenlandsBtw();

    [GeneratedRegex(@"vrijgesteld\s+van\s+(?:de\s+)?(?:btw|omzetbelasting|ob\b)|btw[- ]?vrijgesteld|geen\s+btw\s+(?:in\s+rekening|berekend|verschuldigd|van\s+toepassing)|kleine\s?ondernemersregeling|\bKOR\b|vat\s+exempt|exempt\s+from\s+vat", RegexOptions.IgnoreCase)]
    private static partial Regex GeenBtwPatroon();

    [GeneratedRegex(@"(?:btw|vat)[- ]?(?:%|perc|tarief|rate)?.*(?:grondslag|over|basis|excl|net)|(?:grondslag|basis).*(?:btw|vat)", RegexOptions.IgnoreCase)]
    private static partial Regex BtwTabelKop();

    [GeneratedRegex(@"^\s*([0-9]{1,2}(?:[.,][0-9]+)?)\s*%")]
    private static partial Regex TabelRegel();

    [GeneratedRegex(@"\s{3,}|\s+[·|]\s+")]
    private static partial Regex Kolommen();

    [GeneratedRegex(@"^(?:klant(?:nummer|nr\.?)?|debiteur(?:nummer)?|aan|t\.?\s?a\.?\s?v\.?|ter attentie van|factuuradres|afleveradres|leveradres|bill(?:ed)?\s*to|invoice\s*to|ship\s*to|sold\s*to|customer(?:\s*(?:no|number|id))?|deliver(?:ed)?\s*to)\b\s*:?", RegexOptions.IgnoreCase)]
    private static partial Regex KlantLabel();

    [GeneratedRegex(@"^[\p{L}][\p{L}'.\- ]{2,}\s[0-9]{1,5}\s?[a-zA-Z]?(?:[-/][0-9a-zA-Z]+)?(?:\s+(?:unit|bus|box|bis|hs|app\.?|apt\.?|suite)\s*[0-9a-zA-Z]{1,5})?(?:,|$)", RegexOptions.IgnoreCase)]
    private static partial Regex Straat();

    [GeneratedRegex(@"btw\s*verlegd|verlegd\s*naar|verleggingsregeling|reverse[\s-]*charge|vat\s*reverse|art(?:icle|ikel)?\.?\s*196|autoliquidation|steuerschuldnerschaft|intra-?\s?communautaire\s*(?:levering|dienst)|intra-?\s?community\s*suppl|innergemeinschaftliche\s*(?:lieferung|leistung)|livraison\s*intra-?\s?communautaire", RegexOptions.IgnoreCase)]
    private static partial Regex VerlegdPatroon();

    /// <summary>Een Belgisch ondernemingsnummer (ook het btw-nummer): "BE 0403.019.261", met een controlegetal.</summary>
    [GeneratedRegex(@"\bBE\s?[01][0-9]{3}[.\s]?[0-9]{3}[.\s]?[0-9]{3}\b")]
    private static partial Regex Ondernemingsnummer();

    /// <summary>Het betalingskenmerk (16 cijfers), ook als het over twee regels loopt.</summary>
    private static string? Betalingskenmerk(string tekst) =>
        (KenmerkOverRegels().Match(tekst) is { Success: true } gesplitst ? gesplitst : Kenmerk().Match(tekst)) is { Success: true } m
            ? string.Concat(m.Groups[1].Value.Where(char.IsAsciiDigit))
            : null;

    [GeneratedRegex(@"(?:betalingskenmerk|betaalkenmerk|betalingskenm\.)[^0-9]{0,5}([0-9]{4}(?:\s{1,2}[0-9]{4}){3})(?![0-9]|\s[0-9])", RegexOptions.IgnoreCase)]
    private static partial Regex KenmerkOverRegels();

    /// <summary>
    /// Een andere valuta dan de euro: een valutacode of -teken bij een totaalbedrag ("Totaal incl. BTW  USD 500,00",
    /// "Total $ 500.00"). Leeg bij euro's of als er niets staat.
    /// </summary>
    private static string? Valuta(List<string> regels)
    {
        foreach (var regel in regels.Where(r => InclusiefLabel().IsMatch(r) || ExclusiefLabel().IsMatch(r)))
        {
            if (ValutaPatroon().Match(regel) is { Success: true } m)
            {
                var code = m.Groups[1].Value.ToUpperInvariant() switch { "$" or "US$" => "USD", "£" => "GBP", var c => c };
                return code == "EUR" ? null : code;
            }
        }

        return null;
    }

    [GeneratedRegex(@"(?<![A-Za-z])(EUR|USD|US\$|GBP|CHF|SEK|NOK|DKK|PLN|CZK|HUF|JPY|CNY|CAD|AUD|\$|£)\s?-?[0-9]", RegexOptions.IgnoreCase)]
    private static partial Regex ValutaPatroon();

    /// <summary>Een kop als HERINNERING of AANMANING bovenaan de factuur.</summary>
    [GeneratedRegex(@"\b(?:herinnering|betalingsherinnering|aanmaning|reminder|payment\s+reminder|mahnung)\b", RegexOptions.IgnoreCase)]
    private static partial Regex HerinneringPatroon();

    [GeneratedRegex(@"\b(?:[0-9]e|tweede|derde|laatste)\s+(?:aanmaning|herinnering)\b|nog\s+niet\s+(?:voldaan|betaald|ontvangen)", RegexOptions.IgnoreCase)]
    private static partial Regex AanmaningPatroon();

    [GeneratedRegex(@"(?:kvk|k\.v\.k\.|kamer van koophandel|chamber of commerce|coc|handelsregister)[^0-9\n]{0,20}([0-9]{8})\b", RegexOptions.IgnoreCase)]
    private static partial Regex Kvk();

    [GeneratedRegex(@"(?:betalingskenmerk|betaalkenmerk|betalingskenm\.)[^0-9\n]{0,5}([0-9][0-9 ]{14,22}[0-9])", RegexOptions.IgnoreCase)]
    private static partial Regex Kenmerk();

    [GeneratedRegex(@"(?:betalingstermijn|betaaltermijn|binnen|payment terms?|within|innerhalb(?:\s+von)?)\D{0,15}(?<1>[0-9]{1,3})\s*(?:dagen|dgn|days|tagen?)\b|(?<![0-9])(?<1>[0-9]{1,3})\s*dagen\s+(?:netto|na\s+(?:fa[ck]tuur|dagtekening))", RegexOptions.IgnoreCase)]
    private static partial Regex Termijn();

    /// <summary>De pas of het kenteken op een verzamelfactuur van een tankstation: geen artikel.</summary>
    [GeneratedRegex(@"^(?:tank)?(?:kaart|pas)\s*(?:(?:nr|nummer)\b|[:*\s]*[0-9*]{4,})|^kenteken\b", RegexOptions.IgnoreCase)]
    private static partial Regex Pasregel();

    /// <summary>"Totaal volume  Euro 95  78,89": het gaat om de brandstof erachter.</summary>
    [GeneratedRegex(@"^totaal\s+volume\s+(?=\p{L})", RegexOptions.IgnoreCase)]
    private static partial Regex VolumeVooraan();

    /// <summary>Logo's van een keurmerk, branchevereniging of betaalmethode: niet van de leverancier.</summary>
    [GeneratedRegex(@"\b(?:ideal|keurmerk|gecertificeerd|certified|iso\s?[0-9]{4,5}|vca|bovag|techniek nederland|thuiswinkel|erkend|lid van|sinds\s+[0-9]{4}|betaald|voldaan|paid|kopie)\b", RegexOptions.IgnoreCase)]
    private static partial Regex Keurmerk();

    [GeneratedRegex(@"\s*[/|–]\s*|\s+-\s+")]
    private static partial Regex Titeldelen();

    /// <summary>Ruilen, terugbrengen, garantie: een termijn die niet over betalen gaat.</summary>
    [GeneratedRegex(@"ruil|retour|garantie|bedenktijd|terug|\breturns?\b", RegexOptions.IgnoreCase)]
    private static partial Regex Ruiltermijn();

    [GeneratedRegex(@"beta[al]|voldoen|voldaan|overma|payment", RegexOptions.IgnoreCase)]
    private static partial Regex Betaalwoord();

    [GeneratedRegex(@"(?:fa[ck]tuurnummer|fa[ck]tuurnr\.?|fa[ck]tuur\s*nr\.?|fa[ck]tuur\s*#|notanummer|nota\s*nr\.?|(?:declaratie|aanslag)\s*(?:nummer|nr\.?)|rechnungs?[- ]*(?:nummer|nr\.?)|facture\s*(?:n[°ºo]\.?|num[ée]ro)|invoice\s*(?:number|no\.?|nr\.?|#)|credit\s*(?:nota|note|fa[ck]tuur)?\s*(?:nummer|number|nr\.?|no\.|#)|(?<![\p{L}-])nummer\s*:|(?<=^|\s{2,})nr\.?\s*:)", RegexOptions.IgnoreCase)]
    private static partial Regex FactuurnummerLabel();

    /// <summary>Alleen "Factuur" als label vooraan een regel, met erachter een waarde met cijfers ("Factuur: 2026-117").</summary>
    [GeneratedRegex(@"(?:^|\s{3,})(?:\p{L}*fa[ck]tuur|invoice|rechnung|facture|declaratie|credit\s*(?:nota|note))\s*:?\s+(?=\S*[0-9]|(?-i:[A-Z]{1,4}\s\S*[0-9]))", RegexOptions.IgnoreCase)]
    private static partial Regex KaalFactuurLabel();

    [GeneratedRegex(@"(?<!\bverv\.?\s?|\bverval\s?)\b(?:fa[ck]tuurdat(?:um)?|datum\s*fa[ck]tuur|notadat(?:um)?|dagtekening|rechnungsdatum|date\s*de\s*facturation|invoice\s*date|date\s*(?:of\s*issue|issued|paid)|issue\s*date|datum)\b\.?\s*:?", RegexOptions.IgnoreCase)]
    private static partial Regex FactuurdatumLabel();

    [GeneratedRegex(@"(?:verval(?:datum|dag)|\bverv\.?\s*dat(?:um|\.)|vervalt\s*op|uiterste\s*betaaldatum|te\s*betalen\s*v[oó]{2}r|betalen\s*v[oó]{2}r|(?:betalen|voldoen)\s*uiterlijk|uiterlijk\s*(?:te\s*)?(?:betalen|voldoen)|due\s*date|date\s*due|\bdue(?=\s+(?:on\s+|by\s+)?\p{L}{3,9}\.?\s+[0-9])|f[äa]llig(?:keitsdatum|\s*am)|zahlbar\s*bis|date\s*d['’][ée]ch[ée]ance)\s*:?", RegexOptions.IgnoreCase)]
    private static partial Regex VervaldatumLabel();

    [GeneratedRegex(@"(?:(?:totaal|bedrag)\s*\(?\s*(?:excl\.?|exclusief|ex\.?)\s*(?:btw)?\)?|subtotaal|sub\s*total|total\s*(?:EUR|€)?\s*\(?\s*excl\.?\s*vat\)?|netto\s*bedrag|maatstaf\s*van\s*heffing|nettobetrag|zwischensumme|sous[- ]total|(?:total|montant)\s*HT\b)", RegexOptions.IgnoreCase)]
    private static partial Regex ExclusiefLabel();

    [GeneratedRegex(@"\b(?:totaal\s*\(?\s*(?:incl\.?|inclusief)\s*(?:btw)?\)?|te\s*betalen|totaalbedrag|fa[ck]tuurbedrag|fa[ck]tuurtotaal|gesamt(?:betrag|summe)|rechnungsbetrag|bruttobetrag|endbetrag|zu\s*zahlen|amount\s*(?:due|paid)|net\s*[àa]\s*payer|te\s*(?:voldoen|ontvangen)(?=\s*:?\s*(?:EUR|€)?\s*-?[0-9])|total\s*\(?\s*(?:amount|due|incl\.?\s*vat|TTC)?\)?|totaal(?!\s*(?:volume|aantal|liters?|ltr|uren|stuks|gewicht|kg|km|kilometers?)\b)|pinnen|pinbetaling|pin\s+betaald|betaald\s+met\s+pin|pin(?=\s+(?:EUR|€)?\s*[0-9])|(?<![\p{L}-])bedrag(?=\s*:?\s*(?:EUR|€)?\s*[0-9]))(?!\s*(?:EUR|€)?\s*\(?\s*(?:excl|exclusief|ex\b|HT\b|btw\b|v[oó]{2}r|a\p{L}{0,2}ger[aeo]\p{L}{1,2}\b))(?<!(?:btw|vat)\s*totaal)", RegexOptions.IgnoreCase)]
    private static partial Regex InclusiefLabel();

    [GeneratedRegex(@"(?:(?:btw(?:[- ]bedrag)?|omzetbelasting|vat|b\.t\.w\.|(?<!\p{L})(?:mwst\.?|ust\.?|umsatzsteuer|mehrwertsteuer|tva))\s*(?:hoog|laag)?\s*\(?\s*([0-9]{1,2}(?:[.,][0-9]+)?)\s*[%""”]\)?|([0-9]{1,2}(?:[.,][0-9]+)?)\s*%\s*(?:btw|vat|omzetbelasting|mwst|ust\b|umsatzsteuer|tva)|(?<![\p{L}])btw\s+(?:hoog\s+|laag\s+)?(9|21)(?=\s+(?:€\s*)?[0-9]+[.,][0-9]{2}\s*$))", RegexOptions.IgnoreCase)]
    private static partial Regex BtwRegel();

    [GeneratedRegex(@"^\s*(?:sub)?tota+l", RegexOptions.IgnoreCase)]
    private static partial Regex TotaalVooraan();

    [GeneratedRegex(@"(?<![0-9.,])([0-9]{1,6}) ?, ([0-9]{2})(?![0-9.,])|(?<![0-9.,])([0-9]{1,6}) ,([0-9]{2})(?![0-9.,])")]
    private static partial Regex BedragMetSpatie();

    [GeneratedRegex(@"(?<![\p{L}0-9])[CE]([0-9]{1,6}[.,][0-9]{2})(?![0-9])")]
    private static partial Regex EuroAlsLetter();

    [GeneratedRegex(@"\.n[1I](?![\p{L}0-9])")]
    private static partial Regex DomeinNl();

    [GeneratedRegex(@"(€[ \t]*|\btotaal[^0-9\n]*)(?<![0-9])([0-9]{1,5}) ([0-9]{2})(?=[ \t\r]*$)", RegexOptions.IgnoreCase | RegexOptions.Multiline)]
    private static partial Regex BedragZonderKomma();

    [GeneratedRegex(@"(?<![0-9])([0-9]{1,2}[-/.][0-9]{1,2}[-/.]20[0-9]{2})(?=[0-9]{1,2}:[0-9]{2})")]
    private static partial Regex DatumMetTijd();

    [GeneratedRegex(@"(?<![\p{L}0-9])[CO€](?=[1-9][-/.][0-9]{1,2}[-/.]20[0-9]{2}(?![0-9]))")]
    private static partial Regex DatumMetLetter();

    [GeneratedRegex(@"^([\p{L}][\p{L}'.\- ]*(?:straat|weg|laan|plein|singel|gracht|kade|dijk|steeg|dreef|centrum|boulevard))([0-9]{1,4}[ \t]?[a-zA-Z]?)(?=[ \t\r,]|$)", RegexOptions.IgnoreCase | RegexOptions.Multiline)]
    private static partial Regex HuisnummerVast();

    [GeneratedRegex(@"(?<![\p{L}0-9])O(?=[0-9]{7}(?![0-9]))|(?<=[0-9][.\s]?B[.\s]?)O(?=[0-9](?![0-9]))")]
    private static partial Regex NulAlsLetter();

    [GeneratedRegex(@"(?<![\p{L}])([Tt]) (ota+l)\b")]
    private static partial Regex GesplitstTotaal();

    [GeneratedRegex(@"(?<![\p{L}0-9])[Bb][I1l|][Ww](?![\p{L}0-9])")]
    private static partial Regex BtwLeesfout();

    [GeneratedRegex(@"(?<![0-9.,])-?(?:[0-9]{1,3}(?:[.,][0-9]{3})+|[0-9]+)[.,][0-9]{2}(?![0-9]|[.,][0-9]|\s?%)")]
    private static partial Regex BedragPatroon();

    [GeneratedRegex(@"(?<![0-9])([0-9]{1,2})[-/.]([0-9]{1,2})[-/.]([0-9]{4}|[0-9]{2})(?![0-9])")]
    private static partial Regex NumeriekeDatum();

    /// <summary>De kop boven de regels; een kolom met het aantal mag ervoor staan ("Aantal Artikel  Stuksprijs  Prijs").</summary>
    [GeneratedRegex(@"^\s*(?:(?:aanta\p{L}|qty|quantity)\s+)?(?:omschrijving|artikel|product|description|item)\b", RegexOptions.IgnoreCase)]
    private static partial Regex KopregelOmschrijving();

    /// <summary>De kop van de kolom met de omschrijving.</summary>
    [GeneratedRegex(@"^(?:(?:artikel)?omschrijving|artikel(?!\s*(?:nr|nummer|code))|product(?!\s*(?:nr|nummer|code))|description|item|werkzaamheden|dienst(?:en)?|bezeichnung|(?:artikel)?beschreibung|d[ée]signation|libell[ée])\b", RegexOptions.IgnoreCase)]
    private static partial Regex KolomOmschrijving();

    /// <summary>De kop van de laatste kolom van de factuurregels.</summary>
    [GeneratedRegex(@"^(?:bedrag|totaal|totaalprijs|subtotaal|prijs|premie|amount|total|betrag|gesamt|montant)\b", RegexOptions.IgnoreCase)]
    private static partial Regex KolomBedrag();

    [GeneratedRegex(@"^credit\s*(?:nota|fa[ck]tuur|note|invoice|memo)|^credit(?:nummer|nr)|^gutschrift\b|^avoir\b", RegexOptions.IgnoreCase)]
    private static partial Regex CreditKop();

    [GeneratedRegex(@"\bopenstaand\s*(?:bedrag|saldo)?|\bnog\s*te\s*(?:betalen|voldoen)", RegexOptions.IgnoreCase)]
    private static partial Regex OpenstaandLabel();

    [GeneratedRegex(@"\baf(?:ge)?schr\p{L}+|\bschrijven\b.*\baf\b|(?:ge)?[iï]ncass", RegexOptions.IgnoreCase)]
    private static partial Regex Incassozin();

    [GeneratedRegex(@"\s+[·|]\s+")]
    private static partial Regex Adresregel();

    [GeneratedRegex(@"^20[0-9]{2}$")]
    private static partial Regex Jaartal();

    /// <summary>De centen als streepje: "350,-", "350,--".</summary>
    [GeneratedRegex(@"(?<=[0-9]),\s?[-–—]{1,2}(?![0-9\p{L}])")]
    private static partial Regex HeleEuro();

    /// <summary>Een bedrag zonder centen achter een euroteken, aan het eind van een kolom of regel: "€ 1.250".</summary>
    [GeneratedRegex(@"€[ ]?-?(?:[0-9]{1,3}(?:\.[0-9]{3})+|[0-9]{1,6})(?=[ ]{2,}|[ \r]*$)", RegexOptions.Multiline)]
    private static partial Regex EuroZonderCenten();

    /// <summary>"bedrif": de tekstherkenning leest de "ij" vaak als één letter.</summary>
    [GeneratedRegex(@"(?<=[Bb]edr)if(?!\p{L})|(?<=BEDR)IF(?!\p{L})")]
    private static partial Regex Bedrijf();

    [GeneratedRegex(@"^\s*(?:aanta\p{L}|qty|quantity)\s", RegexOptions.IgnoreCase)]
    private static partial Regex AantalVoorop();

    [GeneratedRegex(@"^\s*[0-9]{1,4}(?:[.,][0-9]{1,2})?\s*(?:x|st\.?|stuks?|uur|uren)?\s+(?=\p{L})", RegexOptions.IgnoreCase)]
    private static partial Regex AantalVooraan();

    [GeneratedRegex(@"(?:\s+(?:€|eur)|\s{2,}[0-9]+(?:[.,][0-9]+)?\s*(?:x|st\.?|stuks?)?)+\s*$", RegexOptions.IgnoreCase)]
    private static partial Regex AantalAchteraan();

    [GeneratedRegex(@"(?<![0-9])([0-9]{4})-([0-9]{2})-([0-9]{2})(?![0-9])")]
    private static partial Regex IsoDatum();

    [GeneratedRegex(@"(?<![0-9])([0-9]{1,2})\.?[\s-]+(januari|februari|maart|april|mei|juni|juli|augustus|september|oktober|november|december|january|february|march|may|june|july|august|october|januar|februar|märz|mai|dezember|janvier|f[ée]vrier|mars|avril|juin|juillet|août|septembre|octobre|novembre|d[ée]cembre|jan|feb|mrt|mar|apr|jun|jul|aug|sept?|okt|oct|nov|dec|dez)\.?[\s-]+([0-9]{4})(?![0-9])", RegexOptions.IgnoreCase)]
    private static partial Regex DatumMetMaand();

    [GeneratedRegex(@"\b(january|february|march|april|may|june|july|august|september|october|november|december|jan|feb|mar|apr|jun|jul|aug|sept?|oct|nov|dec)\.?\s+([0-9]{1,2}),?\s+([0-9]{4})", RegexOptions.IgnoreCase)]
    private static partial Regex MaandEerst();
}
