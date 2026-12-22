using UglyToad.PdfPig;
using UglyToad.PdfPig.Content;
using UglyToad.PdfPig.Core;

namespace Boekerhouden.Documenten;

/// <summary>Een bijlage in een PDF, bijv. de UBL-versie van de factuur.</summary>
public sealed record PdfBijlage(string Naam, byte[] Inhoud);

/// <summary>Een plek op een pagina, in PDF-punten (oorsprong linksonder), zoals pdf.js die kan tekenen.</summary>
public sealed record PdfPlek(int Pagina, double X0, double Y0, double X1, double Y1);

/// <summary>
/// Een woord op een pagina met zijn plek in PDF-punten (oorsprong linksonder): uit de tekstlaag van de PDF of uit de
/// OCR van een scan. Daarmee werken regels, aanwijzen en oplichten voor beide op dezelfde manier.
/// </summary>
public sealed record Tekstwoord(int Pagina, string Tekst, double X0, double Y0, double X1, double Y1)
{
    internal double Breedte => X1 - X0;

    internal double Hoogte => Y1 - Y0;

    internal double Midden => (Y0 + Y1) / 2;
}

/// <summary>De tekst van een PDF als regels (per pagina van boven naar beneden), en de ingesloten bestanden.</summary>
/// <param name="Woorden">Alle woorden met hun plek (zoals <see cref="PdfTekst.Woorden(byte[])"/>), waar de regels van komen.</param>
/// <param name="Verborgen">
/// Tekst die in de PDF staat maar niet te zien is (onzichtbaar, piepklein of buiten de pagina). Die telt niet mee voor
/// de herkenning: zo kan een factuur geen ander IBAN onder het zichtbare verstoppen (beveiliging §4.14). De
/// onzichtbare OCR-laag van een scan is wel gewone tekst (<see cref="PdfTekst.Splits"/>).
/// </param>
public sealed record PdfInhoud(int Paginas, IReadOnlyList<string> Regels, IReadOnlyList<PdfBijlage> Bijlagen, IReadOnlyList<Tekstwoord> Woorden, string Verborgen = "")
{
    public string Tekst => string.Join('\n', Regels);

    /// <summary>Geen tekstlaag: een scan of foto, alleen met OCR te lezen.</summary>
    public bool IsScan => Regels.Count == 0;
}

/// <summary>
/// Haalt de tekst uit een PDF met de woorden op hun plek: woorden op dezelfde hoogte vormen één regel, van links naar
/// rechts, met een grotere tussenruimte als er een kolom tussen zit. Zo blijft "Totaal ... € 24,99" één regel, zoals de
/// tekstanalyse dat verwacht. Grenzen tegen kwaadaardige of te grote bestanden: grootte, aantal pagina's en bijlagen.
/// </summary>
public static class PdfTekst
{
    public const long MaximumBytes = 20 * 1024 * 1024;
    public const int MaximumPaginas = 50;
    public const long MaximumBijlageBytes = 5 * 1024 * 1024;

    public static PdfInhoud Lees(Stream stream)
    {
        ArgumentNullException.ThrowIfNull(stream);
        return Lees(LeesBegrensd(stream));
    }

    /// <summary>
    /// Als <see cref="Lees(Stream)"/>, uit de inhoud zelf. Met de woorden erbij, zodat wie de PDF eenmaal gelezen heeft
    /// (bijv. om te zien wat het is) hem niet nog eens hoeft te lezen.
    /// </summary>
    public static PdfInhoud Lees(byte[] pdf)
    {
        ArgumentNullException.ThrowIfNull(pdf);
        if (pdf.Length > MaximumBytes)
        {
            throw new DocumentException($"Het bestand is groter dan {MaximumBytes / 1024 / 1024} MB.");
        }

        return Open(pdf, document =>
        {
            // De regels per pagina, op volgorde: Regels groepeert de woorden zelf per pagina. Verborgen tekst apart.
            var woorden = new List<Tekstwoord>();
            var verborgen = new List<Tekstwoord>();
            foreach (var pagina in document.GetPages())
            {
                var (zichtbaar, weg) = Splits(pagina);
                woorden.AddRange(zichtbaar);
                verborgen.AddRange(weg);
            }
            var bijlagen = new List<PdfBijlage>();
            if (document.Advanced.TryGetEmbeddedFiles(out var bestanden))
            {
                bijlagen.AddRange(bestanden
                    .Where(b => b.Memory.Length <= MaximumBijlageBytes)
                    .Select(b => new PdfBijlage(b.Name ?? b.FileSpecification ?? "bijlage", b.Memory.ToArray())));
            }

            return new PdfInhoud(document.NumberOfPages, Regels(woorden), bijlagen, woorden, string.Join('\n', Regels(verborgen)));
        });
    }

    /// <summary>Alle woorden van een PDF met hun plek (uit de tekstlaag); leeg bij een scan.</summary>
    public static IReadOnlyList<Tekstwoord> Woorden(byte[] pdf)
    {
        ArgumentNullException.ThrowIfNull(pdf);
        if (pdf.Length > MaximumBytes)
        {
            throw new DocumentException($"Het bestand is groter dan {MaximumBytes / 1024 / 1024} MB.");
        }

        return Open(pdf, document => (IReadOnlyList<Tekstwoord>)[.. document.GetPages().SelectMany(p => Splits(p).Zichtbaar)]);
    }

    /// <summary>
    /// De tekst in een gebied van een pagina, als regels van boven naar beneden; zo neemt de gebruiker een omschrijving,
    /// bedrag of nummer over door het op de factuur aan te wijzen. Het gebied is in PDF-punten (oorsprong linksonder,
    /// zoals pdf.js het doorgeeft). Een woord telt mee als zijn midden in het gebied ligt; een klik (een heel klein
    /// gebied) pakt het woord waarop geklikt is.
    /// </summary>
    public static IReadOnlyList<string> InGebied(byte[] pdf, int pagina, double x0, double y0, double x1, double y1)
    {
        ArgumentNullException.ThrowIfNull(pdf);
        if (pdf.Length > MaximumBytes)
        {
            throw new DocumentException($"Het bestand is groter dan {MaximumBytes / 1024 / 1024} MB.");
        }

        return Open(pdf, document =>
        {
            if (pagina < 1 || pagina > document.NumberOfPages)
            {
                throw new DocumentException($"Pagina {pagina} bestaat niet.");
            }

            return InGebied(Woorden(document.GetPage(pagina)), pagina, x0, y0, x1, y1);
        });
    }

    /// <summary>De tekst in een gebied, uit losse woorden (bijv. de OCR van een scan); zie de andere overload.</summary>
    public static IReadOnlyList<string> InGebied(IEnumerable<Tekstwoord> woorden, int pagina, double x0, double y0, double x1, double y1)
    {
        ArgumentNullException.ThrowIfNull(woorden);
        var (links, rechts, onder, boven) = (Math.Min(x0, x1), Math.Max(x0, x1), Math.Min(y0, y1), Math.Max(y0, y1));
        var klik = rechts - links < 4 && boven - onder < 4;
        var (mx, my) = ((links + rechts) / 2, (onder + boven) / 2);
        return [.. Regels(woorden.Where(w => w.Pagina == pagina && (klik
            ? mx >= w.X0 - 1 && mx <= w.X1 + 1 && my >= w.Y0 - 1 && my <= w.Y1 + 1
            : (w.X0 + w.X1) / 2 >= links && (w.X0 + w.X1) / 2 <= rechts && w.Midden >= onder && w.Midden <= boven)))];
    }

    /// <summary>
    /// Waar de waarden van de velden op de factuur staan: per veld de plekken (hoogstens <paramref name="maximum"/>) waar
    /// een van de vormen staat, als één of enkele opeenvolgende woorden op een regel. Vergelijken zonder spaties,
    /// hoofdletters en leestekens aan de randen (<see cref="Boekhouding.Herkenning.Tekstvormen.Compact"/>).
    /// </summary>
    public static IReadOnlyDictionary<string, IReadOnlyList<PdfPlek>> Zoek(byte[] pdf, IReadOnlyDictionary<string, IReadOnlyList<string>> velden, int maximum = 3)
    {
        ArgumentNullException.ThrowIfNull(pdf);
        ArgumentNullException.ThrowIfNull(velden);
        if (pdf.Length > MaximumBytes)
        {
            throw new DocumentException($"Het bestand is groter dan {MaximumBytes / 1024 / 1024} MB.");
        }

        return Zoek(Open(pdf, document => Enumerable.Range(1, document.NumberOfPages).SelectMany(n => Woorden(document.GetPage(n))).ToList()), velden, maximum);
    }

    /// <summary>Waar de waarden van de velden staan, in losse woorden (bijv. de OCR van een scan); zie de andere overload.</summary>
    public static IReadOnlyDictionary<string, IReadOnlyList<PdfPlek>> Zoek(IEnumerable<Tekstwoord> alleWoorden, IReadOnlyDictionary<string, IReadOnlyList<string>> velden, int maximum = 3)
    {
        ArgumentNullException.ThrowIfNull(alleWoorden);
        ArgumentNullException.ThrowIfNull(velden);
        var gezocht = velden.ToDictionary(v => v.Key, v => v.Value.Select(Boekhouding.Herkenning.Tekstvormen.Compact).Where(c => c.Length > 0).ToHashSet(StringComparer.Ordinal));
        var langste = gezocht.Values.SelectMany(v => v).Select(v => v.Length).DefaultIfEmpty(0).Max();
        var gevonden = velden.Keys.ToDictionary(k => k, _ => new List<PdfPlek>());
        if (langste == 0)
        {
            return gevonden.ToDictionary(v => v.Key, v => (IReadOnlyList<PdfPlek>)v.Value);
        }

        foreach (var perPagina in alleWoorden.GroupBy(w => w.Pagina).OrderBy(g => g.Key))
        {
            foreach (var regel in RegelsMetWoorden(perPagina))
            {
                for (var i = 0; i < regel.Count; i++)
                {
                    var tekst = string.Empty;
                    for (var j = i; j < regel.Count && j < i + 10; j++)
                    {
                        tekst += regel[j].Tekst;
                        var compact = Boekhouding.Herkenning.Tekstvormen.Compact(tekst);
                        if (compact.Length > langste + 2)
                        {
                            break;
                        }

                        foreach (var (veld, vormen) in gezocht)
                        {
                            if (gevonden[veld].Count < maximum && vormen.Contains(compact))
                            {
                                var woorden = regel.Skip(i).Take(j - i + 1).ToList();
                                gevonden[veld].Add(new PdfPlek(perPagina.Key, woorden.Min(w => w.X0), woorden.Min(w => w.Y0), woorden.Max(w => w.X1), woorden.Max(w => w.Y1)));
                            }
                        }
                    }
                }
            }
        }

        return gevonden.ToDictionary(v => v.Key, v => (IReadOnlyList<PdfPlek>)v.Value);
    }

    private static T Open<T>(byte[] bytes, Func<PdfDocument, T> lees)
    {
        if (bytes.AsSpan(0, Math.Min(bytes.Length, 1024)).IndexOf("%PDF-"u8) < 0)
        {
            throw new DocumentException("Het bestand is geen PDF.");
        }

        try
        {
            using var document = PdfDocument.Open(bytes, new ParsingOptions { UseLenientParsing = true, SkipMissingFonts = true });
            if (document.NumberOfPages > MaximumPaginas)
            {
                throw new DocumentException($"De PDF heeft {document.NumberOfPages} pagina's; een factuur mag er hoogstens {MaximumPaginas} hebben.");
            }

            return lees(document);
        }
        catch (DocumentException)
        {
            throw;
        }
        catch (Exception fout) when (fout is not OutOfMemoryException)
        {
            // Versleuteld, beschadigd of een constructie die de lezer niet kent: nooit de app laten vallen.
            throw new DocumentException("De PDF is niet te lezen (beschadigd of beveiligd met een wachtwoord).", fout);
        }
    }

    /// <summary>De woorden van een pagina uit de tekstlaag (alleen horizontale tekst).</summary>
    internal static IEnumerable<Tekstwoord> Woorden(Page pagina) => Splits(pagina).Zichtbaar;

    /// <summary>
    /// De woorden van een pagina, zichtbaar en verborgen. Verborgen is een woord dat niet getekend wordt (tekenmodus
    /// "geen"), kleiner dan <see cref="Leesbaar"/> punt, of buiten de pagina.
    /// <para>
    /// Een scan is de uitzondering: daar is de tekst juist niet getekend, want de OCR-laag ligt onzichtbaar over het
    /// beeld. Dat is een pagina zonder getekende tekst, of een pagina die grotendeels uit beeld bestaat en meer
    /// onzichtbare dan getekende tekst heeft (de scanner zet er vaak zelf een regel of stempel bij). Dan is die laag de
    /// tekst van de pagina.
    /// </para>
    /// <para>
    /// Niet te zien zonder de pagina te tekenen, en dus niet opgemerkt: witte tekst (kan op een donkere balk staan),
    /// tekst onder een afbeelding of vlak, en een OCR-laag die iets anders zegt dan het beeld van de scan.
    /// </para>
    /// </summary>
    internal static (List<Tekstwoord> Zichtbaar, List<Tekstwoord> Verborgen) Splits(Page pagina)
    {
        var zichtbaar = new List<Tekstwoord>();
        var ongetekend = new List<Tekstwoord>();
        var verborgen = new List<Tekstwoord>();
        foreach (var w in pagina.GetWords().Where(w => !string.IsNullOrWhiteSpace(w.Text) && w.TextOrientation == TextOrientation.Horizontal))
        {
            var vak = w.BoundingBox;
            var woord = new Tekstwoord(pagina.Number, w.Text, vak.Left, vak.Bottom, vak.Right, vak.Top);

            // De plek van een woord telt vanaf de linkeronderhoek van de pagina zoals je hem ziet (gedraaid en
            // bijgesneden); de CropBox zelf niet, dus vergelijken met breedte en hoogte. Te klein: ook het woord zelf,
            // want bij sommige lettertypen zegt de lettergrootte alleen niets.
            var buiten = vak.Right < 0 || vak.Left > pagina.Width || vak.Top < 0 || vak.Bottom > pagina.Height;
            var klein = vak.Height < Leesbaar && w.Letters.All(l => l.PointSize < Leesbaar);
            var nietGetekend = w.Letters.All(l => l.RenderingMode is TextRenderingMode.Neither or TextRenderingMode.NeitherClip);
            (buiten || klein ? verborgen : nietGetekend ? ongetekend : zichtbaar).Add(woord);
        }

        if (ongetekend.Count > 0 && (zichtbaar.Count == 0 || (Tekens(ongetekend) > Tekens(zichtbaar) && IsVooralBeeld(pagina))))
        {
            zichtbaar.AddRange(ongetekend);
        }
        else
        {
            verborgen.AddRange(ongetekend);
        }

        // Alles klein of buiten de pagina: liever die tekst dan niets.
        return zichtbaar.Count == 0 ? (verborgen, []) : (zichtbaar, verborgen);

        static int Tekens(List<Tekstwoord> woorden) => woorden.Sum(w => w.Tekst.Length);
    }

    /// <summary>Tekst kleiner dan dit aantal punten is niet te lezen (en dus niet bedoeld om te lezen).</summary>
    private const double Leesbaar = 1.5;

    /// <summary>Beslaat het beeld (een scan, soms in stroken) minstens de helft van de pagina?</summary>
    private static bool IsVooralBeeld(Page pagina) =>
        pagina.GetImages().Sum(b => b.BoundingBox.Area) >= pagina.Width * pagina.Height / 2;

    /// <summary>
    /// De woorden als regels: per pagina van boven naar beneden, en binnen een regel met een grotere tussenruimte als er
    /// een kolom tussen zit (zoals de tekstanalyse dat verwacht).
    /// </summary>
    public static IReadOnlyList<string> Regels(IEnumerable<Tekstwoord> alleWoorden)
    {
        ArgumentNullException.ThrowIfNull(alleWoorden);
        var regels = new List<string>();
        foreach (var perPagina in alleWoorden.GroupBy(w => w.Pagina).OrderBy(g => g.Key))
        {
            foreach (var gesorteerd in RegelsMetWoorden(perPagina))
            {
                var tekst = new System.Text.StringBuilder(gesorteerd[0].Tekst);
                for (var i = 1; i < gesorteerd.Count; i++)
                {
                    var vorige = gesorteerd[i - 1];
                    var tekenbreedte = vorige.Breedte / Math.Max(1, vorige.Tekst.Length);
                    var ruimte = gesorteerd[i].X0 - vorige.X1;
                    tekst.Append(ruimte > 3 * tekenbreedte ? "    " : " ").Append(gesorteerd[i].Tekst);
                }

                regels.Add(tekst.ToString());
            }
        }

        return regels;
    }

    /// <summary>De woorden van één pagina gegroepeerd tot regels (van boven naar beneden), elke regel van links naar rechts.</summary>
    private static IEnumerable<List<Tekstwoord>> RegelsMetWoorden(IEnumerable<Tekstwoord> alleWoorden)
    {
        var woorden = alleWoorden.Where(w => !string.IsNullOrWhiteSpace(w.Tekst)).OrderByDescending(w => w.Y0).ToList();
        var regels = new List<List<Tekstwoord>>();
        foreach (var woord in woorden)
        {
            var hoogte = Math.Max(1, woord.Hoogte);
            var regel = regels.FirstOrDefault(r => Math.Abs(r[0].Midden - woord.Midden) < 0.5 * Math.Max(hoogte, r[0].Hoogte));
            if (regel is null)
            {
                regels.Add([woord]);
            }
            else
            {
                regel.Add(woord);
            }
        }

        foreach (var regel in regels.OrderByDescending(r => r.Average(w => w.Midden)))
        {
            yield return regel.OrderBy(w => w.X0).ToList();
        }
    }

    internal static byte[] LeesBegrensd(Stream stream)
    {
        using var kopie = new MemoryStream();
        var buffer = new byte[81920];
        int gelezen;
        while ((gelezen = stream.Read(buffer, 0, buffer.Length)) > 0)
        {
            if (kopie.Length + gelezen > MaximumBytes)
            {
                throw new DocumentException($"Het bestand is groter dan {MaximumBytes / 1024 / 1024} MB.");
            }

            kopie.Write(buffer, 0, gelezen);
        }

        return kopie.ToArray();
    }
}

/// <summary>Een document dat niet gelezen kan of mag worden, met een melding voor de gebruiker.</summary>
public sealed class DocumentException : Exception
{
    public DocumentException()
        : base("Het document is niet te lezen.")
    {
    }

    public DocumentException(string melding)
        : base(melding)
    {
    }

    public DocumentException(string melding, Exception binnen)
        : base(melding, binnen)
    {
    }
}
