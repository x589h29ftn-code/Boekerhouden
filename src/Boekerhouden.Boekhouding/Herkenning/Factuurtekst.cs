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
    private static readonly string[] Rechtsvormen = ["B.V.", "BV", "V.O.F.", "VOF", "N.V.", "C.V.", "Holding", "GmbH", "Ltd"];

    public static HerkendeFactuur Analyseer(
        string tekst,
        Herkenningsbron bron = Herkenningsbron.Tekst,
        IEnumerable<string>? eigenIbans = null,
        IEnumerable<string>? eigenBtwNummers = null,
        IEnumerable<string>? eigenNamen = null)
    {
        ArgumentNullException.ThrowIfNull(tekst);
        // De tekstherkenning leest BTW vaak als "BIW" of "B1W": dat is geen woord, dus altijd BTW.
        tekst = BtwLeesfout().Replace(tekst, m => char.IsLower(m.Value[^1]) ? "Btw" : "BTW");
        if (bron == Herkenningsbron.Ocr)
        {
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
        }

        var regels = tekst.Replace("\r", string.Empty, StringComparison.Ordinal).Split('\n').Select(r => r.Trim()).Where(r => r.Length > 0).ToList();
        var eigenIban = (eigenIbans ?? []).Select(Iban.Normaliseer).ToHashSet(StringComparer.Ordinal);
        var eigenBtw = (eigenBtwNummers ?? []).Select(BtwNummer.Normaliseer).ToHashSet(StringComparer.Ordinal);

        var factuurdatum = DatumNaLabel(regels, FactuurdatumLabel()) ?? regels.SelectMany(r => Datums(r)).Cast<DateOnly?>().FirstOrDefault();
        var vervaldatum = DatumNaLabel(regels, VervaldatumLabel());
        if (vervaldatum is null && factuurdatum is { } d && Betaaltermijn(regels) is { } dagen)
        {
            vervaldatum = d.AddDays(dagen);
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

        var hoofdletters = tekst.ToUpperInvariant();
        var namen = eigenNamen?.Where(n => Relaties.Namen.Normaliseer(n).Length > 0).ToList() ?? [];
        return new HerkendeFactuur(
            bron,
            Naam: Naam(regels, namen),
            BtwNummer: BtwNummers(hoofdletters).FirstOrDefault(x => !eigenBtw.Contains(x)),
            KvkNummer: Kvk().Match(tekst) is { Success: true } kvk ? kvk.Groups[1].Value : null,
            Iban: IbanPatroon().Matches(hoofdletters).Select(m => Iban.Normaliseer(m.Value)).FirstOrDefault(x => Iban.IsGeldig(x) && !eigenIban.Contains(x)),
            Factuurnummer: Factuurnummer(regels),
            Factuurdatum: factuurdatum,
            Vervaldatum: vervaldatum,
            TotaalExclusief: exclusief,
            TotaalInclusief: inclusief,
            Btw: btw,
            Betalingskenmerk: Kenmerk().Match(tekst) is { Success: true } kenmerk ? string.Concat(kenmerk.Groups[1].Value.Where(char.IsAsciiDigit)) : null,
            Omschrijving: Omschrijving(regels),
            OpEigenNaam: namen.Count > 0 ? regels.Any(r => namen.Any(n => Namen.LijktOp(n, r))) : null,
            Postcodes: Postcode.Zoek(tekst),
            Verlegd: VerlegdPatroon().IsMatch(tekst),
            Periode: Periode(regels),
            Herinnering: regels.Take(12).Any(r => HerinneringPatroon().IsMatch(r)) || AanmaningPatroon().IsMatch(tekst),
            Valuta: Valuta(regels));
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

        if (kop < 0)
        {
            // Zonder kopregel: na de regels met factuurnummer en datum, de eerste regel met tekst en een bedrag.
            kop = regels.FindLastIndex(r => FactuurnummerLabel().IsMatch(r) || FactuurdatumLabel().IsMatch(r) || VervaldatumLabel().IsMatch(r));
            if (kop < 0)
            {
                return null;
            }
        }

        var factuurregels = regels.Skip(kop + 1)
            .TakeWhile(r => !ExclusiefLabel().IsMatch(r) && !InclusiefLabel().IsMatch(r) && !BtwRegel().IsMatch(r) && !(BtwTabelKop().IsMatch(r) && Bedragen(r).Count == 0))
            .Where(r => BedragPatroon().IsMatch(r) && !KlantLabel().IsMatch(r) && Datums(r).Count == 0)
            .ToList();
        if (factuurregels.Count == 0)
        {
            return null;
        }

        var eerste = factuurregels[0];
        var tekst = eerste[..BedragPatroon().Match(eerste).Index];
        tekst = AantalAchteraan().Replace(tekst, string.Empty).Trim();
        if (AantalVoorop().IsMatch(regels[kop]))
        {
            // De kolom met het aantal staat voor de omschrijving.
            tekst = AantalVooraan().Replace(tekst, string.Empty);
        }

        if (tekst.Count(char.IsLetter) < 2)
        {
            return null;
        }

        return factuurregels.Count > 1 ? $"{tekst} e.a." : tekst;
    }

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
        "feb" => 2,
        "maa" or "mrt" or "mar" => 3,
        "apr" => 4,
        "mei" or "may" => 5,
        "jun" => 6,
        "jul" => 7,
        "aug" => 8,
        "sep" => 9,
        "okt" or "oct" => 10,
        "nov" => 11,
        "dec" => 12,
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

                var waarde = rest.Split([' ', '\t'], StringSplitOptions.RemoveEmptyEntries).FirstOrDefault()?.TrimEnd('.', ',', ';');
                if (waarde is { Length: > 0 } && waarde.Any(char.IsDigit))
                {
                    return waarde;
                }
            }
        }

        // Alleen "Factuur" als label ("Faktuur   2026-10-01"), in de bovenste helft van de factuur.
        foreach (var regel in regels.Take(Math.Max(20, regels.Count / 2)))
        {
            if (KaalFactuurLabel().Match(regel) is { Success: true } m
                && regel[(m.Index + m.Length)..].Split([' ', '\t'], StringSplitOptions.RemoveEmptyEntries).FirstOrDefault()?.TrimEnd('.', ',', ';') is { Length: > 0 and <= 30 } waarde
                && waarde.Any(char.IsDigit))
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

    /// <summary>Het eerste woord van een regel dat een factuurnummer kan zijn: met een cijfer, en geen postcode, datum of bedrag.</summary>
    private static string? NummerOpRegel(string regel)
    {
        var woorden = regel.Split([' ', '\t'], StringSplitOptions.RemoveEmptyEntries);
        for (var w = 0; w < woorden.Length; w++)
        {
            var woord = woorden[w].TrimEnd('.', ',', ';', ':');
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
    /// De naam van de leverancier. Elke regel wordt in kolommen gesplitst (en op "·" of "|", zoals in een voettekst); de
    /// eigen naam van de administratie (de klant op de factuur), het klantblok ("Klant:", "Bill to", "t.a.v.") en
    /// adressen tellen niet. Dan de eerste kolom met een rechtsvorm, eerst bovenaan en anders in de rest van de factuur
    /// (een leverancier die alleen in de voettekst staat); anders de eerste kolom met letters bovenaan.
    /// </summary>
    private static string? Naam(List<string> regels, IReadOnlyList<string> eigenNamen)
    {
        // Een regel direct boven "t.a.v." is de geadresseerde (de klant), niet de leverancier.
        bool BovenTav(int i) => i + 1 < regels.Count && TerAttentieVan().IsMatch(regels[i + 1]);
        var stukken = regels.Select((r, i) => (Regel: i, Delen: Kolommen().Split(r).Select(d => d.Trim()).Where(d => d.Length > 0).ToList()))
            .Where(x => !(x.Delen.Count == 1 && BovenTav(x.Regel)))
            .SelectMany(x => x.Delen.Select(d => (x.Regel, Tekst: d)))
            .Where(x => !IsEigen(x.Tekst, eigenNamen) && !KlantLabel().IsMatch(x.Tekst) && (!IsAdres(x.Tekst) || NaamBovenAdres(x.Regel)) && !FactuurnummerLabel().IsMatch(x.Tekst)
                        && !ContactLabel().IsMatch(x.Tekst) && !Ruis(x.Tekst))
            .ToList();
        // De allereerste regel lijkt op een adres ("Kiosk Perron 1") maar direct onder staat de straat: een naam. Staat er
        // de postcode onder, dan is de eerste regel zelf de straat (het logo met de naam was niet te lezen).
        bool NaamBovenAdres(int i) => i == 0 && regels.Count > 1 && Postcode.Zoek(regels[0].ToUpperInvariant()).Count == 0
            && (Straat().IsMatch(regels[1]) || Postbus().IsMatch(regels[1])) && Postcode.Zoek(regels[1].ToUpperInvariant()).Count == 0;

        // Op een bon staat de naam direct boven het adres; wat daarboven staat is vaak een logo of streepjescode die als
        // onzin is gelezen.
        string? BovenAdres()
        {
            var adres = regels.FindIndex(r => (Straat().IsMatch(r) || StraatMetPlaats().IsMatch(r) || Postcode.Zoek(r.ToUpperInvariant()).Count > 0) && !NaamBovenAdres(regels.IndexOf(r)));
            return adres is > 0 and < 15 && stukken.Where(x => x.Regel == adres - 1).Select(x => x.Tekst).LastOrDefault() is { } t && !IsAdres(t) && !IsLabel(t)
                   && t.Count(char.IsLetter) >= 5 && t.Any(char.IsLower) && Datums(t).Count == 0 && Bedragen(t).Count == 0
                ? t
                : null;
        }

        // Wat onder de kop van de regels staat (Omschrijving, Artikel) is een artikel, geen naam.
        int Kopregel() => regels.FindIndex(r => KopregelOmschrijving().IsMatch(r)) is var k and >= 0 ? k : int.MaxValue;

        // Een flard van de tekstherkenning (een rand of schaduw gelezen als "nnen" of "mm"): geen naam.
        static bool Ruis(string t) => t.Length <= 5 && !t.Any(char.IsUpper) && !t.Any(char.IsDigit) && !t.Contains(' ', StringComparison.Ordinal);
        bool MetRechtsvorm(string t) => Rechtsvormen.Any(v => Regex.IsMatch(t, $@"(^|\s){Regex.Escape(v)}($|\s|,)", RegexOptions.IgnoreCase, TimeSpan.FromSeconds(1)));

        // Een kop van een tabel ("Datum/Tijd  Station  Product  Volume") of een regel daarvan: geen naam.
        bool InTabel(int i) => Kolommen().Split(regels[i]).Count(d => d.Trim().Length > 0) >= 4;
        var naam = stukken.Where(x => x.Regel < 15).Select(x => x.Tekst).FirstOrDefault(MetRechtsvorm)
               ?? stukken.Select(x => x.Tekst).FirstOrDefault(MetRechtsvorm)
               ?? NaamUitDomein(regels, stukken.Select(x => x.Tekst), eigenNamen)
               ?? BovenAdres()
               ?? stukken.Where(x => x.Regel < Math.Min(15, Kopregel()) && !InTabel(x.Regel)).Select(x => x.Tekst).FirstOrDefault(t => t.Count(char.IsLetter) >= 3
                   && t.Length <= 50 && !IsLabel(t) && Datums(t).Count == 0 && Bedragen(t).Count == 0);
        return naam is null ? null : ZonderLabelErachter(naam);
    }

    /// <summary>
    /// Een woord dat een label of kop is, geen naam: "Factuur", "Factuurdatum", "Invoice", "Debiteurnummer", "Blad",
    /// "Omschrijving", "Datum/Tijd".
    /// </summary>
    private static bool IsLabel(string tekst) =>
        Regex.IsMatch(tekst, @"^(?:fa[ck]tuur\p{L}*|invoice\p{L}*|nota|creditnota|credit note|debiteur\p{L}*|klant\p{L}*|blad|pagina|page|omschrijving|artikel|aantal|bedrag|prijs|kassa|datum\p{L}*|kopie)\b",
            RegexOptions.IgnoreCase, TimeSpan.FromSeconds(1));

    /// <summary>Wat in dezelfde kolom achter de naam staat en een label is ("… B.V. BTW", "… KvK"), weg.</summary>
    private static string ZonderLabelErachter(string naam)
    {
        var schoon = naam;
        while (Regex.Match(schoon, @"\s+(?:btw(?:[- ]?nr\.?)?|vat|kvk|k\.v\.k\.?|iban|bic|tel\.?|telefoon|fax|e-?mail|www)\s*:?\s*$", RegexOptions.IgnoreCase, TimeSpan.FromSeconds(1)) is { Success: true } m)
        {
            schoon = schoon[..m.Index];
        }

        return schoon.Length > 0 ? schoon : naam;
    }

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
    private static string? NaamUitDomein(List<string> regels, IEnumerable<string> stukken, IReadOnlyList<string> eigenNamen)
    {
        var eigen = eigenNamen.Select(Compact).Where(n => n.Length >= 3).ToList();
        var domeinen = regels.SelectMany(r => Domein().Matches(r))
            .Select(m => (Afzender: m.Groups[1].Value.ToLowerInvariant(), Naam: m.Groups[2].Value.ToLowerInvariant()))
            .Where(d => d.Naam.Length >= 2 && !Maildiensten.Contains(d.Naam) && !eigen.Any(e => e.Contains(Compact(d.Naam), StringComparison.Ordinal) || Compact(d.Naam).Contains(e, StringComparison.Ordinal)))
            .ToList();
        if (domeinen.Count == 0)
        {
            return null;
        }

        var domein = (domeinen.FirstOrDefault(d => AlgemeneAfzenders.Contains(d.Afzender)) is { Naam: not null } algemeen ? algemeen : domeinen[0]).Naam;
        var kern = Compact(domein);
        if (stukken.FirstOrDefault(t => t.Length <= 60 && Compact(t).StartsWith(kern, StringComparison.Ordinal) && Compact(t).Length <= kern.Length + 12
                                        && !t.Contains('@', StringComparison.Ordinal) && !t.Contains("www", StringComparison.OrdinalIgnoreCase)) is { } tekst)
        {
            // Een woord dat de tekstherkenning in stukken las ("KRU ID" bij kruid.nl): weer één woord.
            var gelezen = tekst.Trim(' ', ',', '.', '-', '–', '|');
            var delen = gelezen.Split(' ', StringSplitOptions.RemoveEmptyEntries);
            return delen.Length > 1 && Compact(gelezen) == kern && delen.Any(d => d.Length <= 2 && d.All(char.IsLetter)) ? string.Concat(delen) : gelezen;
        }

        // Het logo is maar voor een deel gelezen ("Puur Posth" bij puurposthuma.nl): de gelezen tekst geeft de woorden en
        // de hoofdletters, het domein de rest.
        if (stukken.FirstOrDefault(t => t.Length <= 60 && Compact(t) is { Length: >= 5 } begin && begin.Length < kern.Length && kern.StartsWith(begin, StringComparison.Ordinal)
                                        && t.All(c => char.IsLetter(c) || c == ' ')) is { } deel)
        {
            return deel.Trim() + kern[Compact(deel).Length..];
        }

        return string.Join(' ', domein.Split('-', StringSplitOptions.RemoveEmptyEntries).Select(d => char.ToUpperInvariant(d[0]) + d[1..]));
    }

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
            .Concat(BuitenlandsBtw().Matches(hoofdletters).Select(m => BtwNummer.Normaliseer(m.Groups[1].Value)))
            .Where(BtwNummer.IsGeldig)
            .Where(n => n.StartsWith("NL", StringComparison.Ordinal) || (BtwNummer.IsEuLand(n[..2]) && n.Count(char.IsAsciiDigit) >= 5));

    [GeneratedRegex(@"\b[A-Z]{2}[0-9]{2}(?:\s?[A-Z0-9]{4}){2,7}(?:\s?[A-Z0-9]{1,3})?\b")]
    private static partial Regex IbanPatroon();

    [GeneratedRegex(@"\b[A-Z]{2}\s?[0-9](?:[.\s]?[0-9]){8}[.\s]?B\s?[0-9]{2}\b")]
    private static partial Regex BtwPatroon();

    [GeneratedRegex(@"\b(?:VAT|BTW|TVA|IVA|UST-?IDNR\.?|USTID|MWST|VAT\s*(?:NO|NUMBER|REG\.?\s*NO)\.?)\s*(?:NR\.?|NUMMER|ID)?\s*:?\s*([A-Z]{2}\s?[0-9A-Z][0-9A-Z ]{6,13}[0-9A-Z])\b")]
    private static partial Regex BuitenlandsBtw();

    [GeneratedRegex(@"vrijgesteld\s+van\s+(?:de\s+)?(?:btw|omzetbelasting)|btw[- ]?vrijgesteld|geen\s+btw\s+(?:in\s+rekening|berekend)|kleine\s?ondernemersregeling|\bKOR\b|vat\s+exempt|exempt\s+from\s+vat", RegexOptions.IgnoreCase)]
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

    [GeneratedRegex(@"btw\s*verlegd|verlegd\s*naar|verleggingsregeling|reverse[\s-]*charge|vat\s*reverse|art(?:icle|ikel)?\.?\s*196|autoliquidation|steuerschuldnerschaft", RegexOptions.IgnoreCase)]
    private static partial Regex VerlegdPatroon();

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

    [GeneratedRegex(@"(?:kvk|k\.v\.k\.|kamer van koophandel|coc|handelsregister)[^0-9\n]{0,20}([0-9]{8})\b", RegexOptions.IgnoreCase)]
    private static partial Regex Kvk();

    [GeneratedRegex(@"(?:betalingskenmerk|betaalkenmerk|betalingskenm\.)[^0-9\n]{0,5}([0-9][0-9 ]{14,22}[0-9])", RegexOptions.IgnoreCase)]
    private static partial Regex Kenmerk();

    [GeneratedRegex(@"(?:betalingstermijn|betaaltermijn|binnen|payment terms?)\D{0,15}([0-9]{1,3})\s*dagen", RegexOptions.IgnoreCase)]
    private static partial Regex Termijn();

    /// <summary>Ruilen, terugbrengen, garantie: een termijn die niet over betalen gaat.</summary>
    [GeneratedRegex(@"ruil|retour|garantie|bedenktijd|terug|\breturns?\b", RegexOptions.IgnoreCase)]
    private static partial Regex Ruiltermijn();

    [GeneratedRegex(@"beta[al]|voldoen|voldaan|overma|payment", RegexOptions.IgnoreCase)]
    private static partial Regex Betaalwoord();

    [GeneratedRegex(@"(?:fa[ck]tuurnummer|fa[ck]tuurnr\.?|fa[ck]tuur\s*nr\.?|fa[ck]tuur\s*#|notanummer|nota\s*nr\.?|invoice\s*(?:number|no\.?|nr\.?|#)|creditnotanummer|(?<![\p{L}-])nummer\s*:)", RegexOptions.IgnoreCase)]
    private static partial Regex FactuurnummerLabel();

    /// <summary>Alleen "Factuur" als label vooraan een regel, met erachter een waarde met cijfers ("Factuur: 2026-117").</summary>
    [GeneratedRegex(@"^(?:fa[ck]tuur|invoice)\s*:?\s+(?=\S*[0-9])", RegexOptions.IgnoreCase)]
    private static partial Regex KaalFactuurLabel();

    [GeneratedRegex(@"\b(?:fa[ck]tuurdatum|datum\s*fa[ck]tuur|notadatum|invoice\s*date|datum)\b\s*:?", RegexOptions.IgnoreCase)]
    private static partial Regex FactuurdatumLabel();

    [GeneratedRegex(@"(?:vervaldatum|uiterste\s*betaaldatum|te\s*betalen\s*v[oó]{2}r|betalen\s*v[oó]{2}r|due\s*date)\s*:?", RegexOptions.IgnoreCase)]
    private static partial Regex VervaldatumLabel();

    [GeneratedRegex(@"(?:totaal\s*\(?\s*(?:excl\.?|exclusief|ex\.?)\s*(?:btw)?\)?|subtotaal|sub\s*total|total\s*\(?\s*excl\.?\s*vat\)?|netto\s*bedrag)", RegexOptions.IgnoreCase)]
    private static partial Regex ExclusiefLabel();

    [GeneratedRegex(@"\b(?:totaal\s*\(?\s*(?:incl\.?|inclusief)\s*(?:btw)?\)?|te\s*betalen|totaalbedrag|fa[ck]tuurbedrag|total\s*\(?\s*(?:amount|due|incl\.?\s*vat)?\)?|totaal(?!\s*(?:volume|aantal|liters?|ltr|uren|stuks|gewicht|kg|km|kilometers?)\b)|pinnen|pinbetaling|pin\s+betaald|betaald\s+met\s+pin|pin(?=\s+(?:EUR|€)?\s*[0-9])|(?<![\p{L}-])bedrag(?=\s*:?\s*(?:EUR|€)?\s*[0-9]))(?!\s*\(?\s*(?:excl|exclusief|ex\b|btw\b|v[oó]{2}r|a\p{L}{0,2}ger[aeo]\p{L}{1,2}\b))(?<!(?:btw|vat)\s*totaal)", RegexOptions.IgnoreCase)]
    private static partial Regex InclusiefLabel();

    [GeneratedRegex(@"(?:(?:btw|omzetbelasting|vat|b\.t\.w\.)\s*(?:hoog|laag)?\s*\(?\s*([0-9]{1,2}(?:[.,][0-9]+)?)\s*[%""”]\)?|([0-9]{1,2}(?:[.,][0-9]+)?)\s*%\s*(?:btw|vat|omzetbelasting)|(?<![\p{L}])btw\s+(?:hoog\s+|laag\s+)?(9|21)(?=\s+(?:€\s*)?[0-9]+[.,][0-9]{2}\s*$))", RegexOptions.IgnoreCase)]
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

    [GeneratedRegex(@"^\s*(?:aanta\p{L}|qty|quantity)\s", RegexOptions.IgnoreCase)]
    private static partial Regex AantalVoorop();

    [GeneratedRegex(@"^\s*[0-9]{1,4}(?:[.,][0-9]{1,2})?\s*(?:x|st\.?|stuks?|uur|uren)?\s+(?=\p{L})", RegexOptions.IgnoreCase)]
    private static partial Regex AantalVooraan();

    [GeneratedRegex(@"(?:\s+(?:€|eur)|\s{2,}[0-9]+(?:[.,][0-9]+)?\s*(?:x|st\.?|stuks?)?)+\s*$", RegexOptions.IgnoreCase)]
    private static partial Regex AantalAchteraan();

    [GeneratedRegex(@"(?<![0-9])([0-9]{4})-([0-9]{2})-([0-9]{2})(?![0-9])")]
    private static partial Regex IsoDatum();

    [GeneratedRegex(@"(?<![0-9])([0-9]{1,2})\s+(januari|februari|maart|april|mei|juni|juli|augustus|september|oktober|november|december|january|february|march|may|june|july|august|october|jan|feb|mrt|mar|apr|jun|jul|aug|sept?|okt|oct|nov|dec)\.?\s+([0-9]{4})", RegexOptions.IgnoreCase)]
    private static partial Regex DatumMetMaand();

    [GeneratedRegex(@"\b(january|february|march|april|may|june|july|august|september|october|november|december|jan|feb|mar|apr|jun|jul|aug|sept?|oct|nov|dec)\.?\s+([0-9]{1,2}),?\s+([0-9]{4})", RegexOptions.IgnoreCase)]
    private static partial Regex MaandEerst();
}
