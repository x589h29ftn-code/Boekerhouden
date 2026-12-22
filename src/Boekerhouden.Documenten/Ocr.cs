using System.Diagnostics;
using System.Globalization;
using UglyToad.PdfPig;
using UglyToad.PdfPig.Core;
using UglyToad.PdfPig.Writer;

namespace Boekerhouden.Documenten;

/// <summary>Een woord dat de OCR vond, in pixels van de afbeelding (oorsprong linksboven), met de zekerheid (0–100).</summary>
public sealed record OcrWoord(string Tekst, int Links, int Boven, int Breedte, int Hoogte, double Zekerheid);

/// <summary>Wat de OCR in een afbeelding vond: de maat van de afbeelding en de woorden.</summary>
/// <param name="Ondersteboven">De regels staan op hun kop: de afbeelding kan beter een halve slag gedraaid nog eens gelezen worden.</param>
public sealed record OcrUitkomst(int Breedte, int Hoogte, IReadOnlyList<OcrWoord> Woorden, bool Ondersteboven = false);

/// <summary>Tekstherkenning van een afbeelding (een scan of foto).</summary>
public interface IOcrMotor
{
    Task<OcrUitkomst> LeesAsync(byte[] afbeelding, CancellationToken annulering = default);

    /// <summary>
    /// Leest liever de foto met alleen de belichting vlakgetrokken dan de scan met hard contrast (een herkenner die op
    /// foto's is getraind); de woorden staan in beide op dezelfde plek.
    /// </summary>
    bool LeestZacht => false;

    /// <summary>
    /// Leest een afbeelding waarvan bekend is hoe hoog een regel tekst ongeveer is (in pixels, 0 als dat niet zo is), zodat
    /// kleine letters op een grotere maat gelezen worden.
    /// </summary>
    Task<OcrUitkomst> LeesAsync(byte[] afbeelding, double regelhoogte, CancellationToken annulering) => LeesAsync(afbeelding, annulering);

    /// <summary>Waar de tekst in een foto staat en onder welke hoek; leeg als deze motor dat niet kan of niets vindt.</summary>
    Task<Tekstligging?> LiggingAsync(byte[] foto, CancellationToken annulering = default) => Task.FromResult<Tekstligging?>(null);
}

/// <summary>
/// Tesseract (Apache-2.0) als eigen proces: de afbeelding gaat via stdin erin, de woorden met hun plek komen als TSV
/// terug. Zonder shell, met een tijdslimiet, en het proces wordt bij overschrijding gestopt. Talen: Nederlands en
/// Engels, voor zover geïnstalleerd.
/// </summary>
public sealed partial class TesseractOcr : IOcrMotor
{
    public static readonly TimeSpan Tijdslimiet = TimeSpan.FromSeconds(90);

    private static readonly string[] Talen = ["nld", "eng"];

    /// <summary>Hoogstens zoveel OCR-processen tegelijk als er kernen zijn; de rest wacht even.</summary>
    private static readonly SemaphoreSlim Tegelijk = new(Math.Max(1, Environment.ProcessorCount));

    private readonly string programma;
    private readonly string? talen;

    private TesseractOcr(string programma, string? talen)
    {
        this.programma = programma;
        this.talen = talen;
    }

    /// <summary>De plekken waar Tesseract meestal staat, na het pad uit de instellingen en het zoekpad.</summary>
    private static IEnumerable<string> Kandidaten(string? ingesteld)
    {
        if (!string.IsNullOrWhiteSpace(ingesteld))
        {
            yield return ingesteld;
        }

        yield return "tesseract";
        if (OperatingSystem.IsWindows())
        {
            yield return Path.Combine(AppContext.BaseDirectory, "tesseract", "tesseract.exe");
            yield return Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles), "Tesseract-OCR", "tesseract.exe");
            yield return Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "Programs", "Tesseract-OCR", "tesseract.exe");
        }
    }

    /// <summary>Tesseract als hij te starten is (met de beschikbare talen), anders leeg: dan is er geen OCR.</summary>
    public static TesseractOcr? Zoek(string? ingesteld = null)
    {
        foreach (var kandidaat in Kandidaten(ingesteld))
        {
            try
            {
                var (code, uitvoer) = Draai(kandidaat, ["--list-langs"], null, TimeSpan.FromSeconds(15), CancellationToken.None).GetAwaiter().GetResult();
                if (code != 0)
                {
                    continue;
                }

                var aanwezig = uitvoer.Split('\n', StringSplitOptions.TrimEntries | StringSplitOptions.RemoveEmptyEntries).ToHashSet(StringComparer.Ordinal);
                var talen = string.Join('+', Talen.Where(aanwezig.Contains));
                return new TesseractOcr(kandidaat, talen.Length > 0 ? talen : null);
            }
            catch (Exception fout) when (fout is System.ComponentModel.Win32Exception or InvalidOperationException or TimeoutException or IOException)
            {
                // Niet geïnstalleerd op deze plek: de volgende proberen.
            }
        }

        return null;
    }

    /// <summary>
    /// Leest de afbeelding in twee standen tegelijk en neemt de beste. De automatische indeling (psm 3) is goed voor een
    /// factuur met kolommen en blokken, maar slaat op een kassabon vaak de rechterkolom met bedragen over; als één
    /// kolom (psm 4) komen die wel mee. De beste is de stand met de meeste bedragen (bij gelijke stand de meeste woorden).
    /// </summary>
    public async Task<OcrUitkomst> LeesAsync(byte[] afbeelding, CancellationToken annulering = default)
    {
        ArgumentNullException.ThrowIfNull(afbeelding);
        var standen = await Task.WhenAll(Lees(afbeelding, 3, annulering), Lees(afbeelding, 4, annulering)).ConfigureAwait(false);
        return standen.MaxBy(Kwaliteit)!;
    }

    /// <summary>Hoe bruikbaar een leesresultaat is: vooral het aantal bedragen, daarna het aantal woorden dat zeker is.</summary>
    internal static int Kwaliteit(OcrUitkomst ocr)
    {
        ArgumentNullException.ThrowIfNull(ocr);
        var zeker = ocr.Woorden.Where(w => w.Zekerheid >= 40).ToList();
        return (zeker.Count(w => Bedrag().IsMatch(w.Tekst)) * 1000) + zeker.Count;
    }

    [System.Text.RegularExpressions.GeneratedRegex(@"^-?[0-9]{1,3}(?:\.[0-9]{3})*,[0-9]{2}$|^-?[0-9]+[.,][0-9]{2}$")]
    private static partial System.Text.RegularExpressions.Regex Bedrag();

    private async Task<OcrUitkomst> Lees(byte[] afbeelding, int stand, CancellationToken annulering)
    {
        List<string> argumenten = ["stdin", "stdout", "--psm", stand.ToString(CultureInfo.InvariantCulture)];
        if (talen is not null)
        {
            argumenten.InsertRange(2, ["-l", talen]);
        }

        argumenten.Add("tsv");
        await Tegelijk.WaitAsync(annulering).ConfigureAwait(false);
        (int Code, string Uitvoer) uitkomst;
        try
        {
            uitkomst = await Draai(programma, argumenten, afbeelding, Tijdslimiet, annulering).ConfigureAwait(false);
        }
        finally
        {
            Tegelijk.Release();
        }

        var (code, tsv) = uitkomst;
        if (code != 0)
        {
            throw new DocumentException("De tekstherkenning (OCR) kon deze afbeelding niet lezen.");
        }

        return LeesTsv(tsv);
    }

    /// <summary>De uitvoer van Tesseract (TSV): niveau 1 geeft de maat van de afbeelding, niveau 5 de woorden.</summary>
    public static OcrUitkomst LeesTsv(string tsv)
    {
        ArgumentNullException.ThrowIfNull(tsv);
        var (breedte, hoogte) = (0, 0);
        var woorden = new List<OcrWoord>();
        foreach (var regel in tsv.Split('\n').Skip(1))
        {
            var k = regel.TrimEnd('\r').Split('\t');
            if (k.Length < 12 || !int.TryParse(k[0], CultureInfo.InvariantCulture, out var niveau))
            {
                continue;
            }

            int Getal(int i) => int.TryParse(k[i], CultureInfo.InvariantCulture, out var g) ? g : 0;
            if (niveau == 1)
            {
                (breedte, hoogte) = (Math.Max(breedte, Getal(8)), Math.Max(hoogte, Getal(9)));
            }
            else if (niveau == 5 && k[11].Trim() is { Length: > 0 } tekst)
            {
                woorden.Add(new OcrWoord(tekst, Getal(6), Getal(7), Getal(8), Getal(9),
                    double.TryParse(k[10], CultureInfo.InvariantCulture, out var zeker) ? zeker : 0));
            }
        }

        return new OcrUitkomst(breedte, hoogte, woorden);
    }

    private static async Task<(int Code, string Uitvoer)> Draai(string programma, IEnumerable<string> argumenten, byte[]? invoer, TimeSpan limiet, CancellationToken annulering)
    {
        var start = new ProcessStartInfo(programma)
        {
            RedirectStandardInput = true,
            RedirectStandardOutput = true,
            RedirectStandardError = true,
            UseShellExecute = false,
            CreateNoWindow = true,
        };
        foreach (var argument in argumenten)
        {
            start.ArgumentList.Add(argument);
        }

        // Eén rekenthread per proces: Tesseract gebruikt standaard alle kernen (OpenMP), en met meer gebruikers of
        // facturen tegelijk wordt dat juist veel trager (tientallen seconden in plaats van één of twee).
        start.Environment["OMP_THREAD_LIMIT"] = "1";

        using var proces = Process.Start(start) ?? throw new InvalidOperationException($"{programma} start niet.");
        using var tijd = CancellationTokenSource.CreateLinkedTokenSource(annulering);
        tijd.CancelAfter(limiet);
        try
        {
            var uitvoer = proces.StandardOutput.ReadToEndAsync(tijd.Token);
            var fouten = proces.StandardError.ReadToEndAsync(tijd.Token);
            if (invoer is not null)
            {
                await proces.StandardInput.BaseStream.WriteAsync(invoer, tijd.Token).ConfigureAwait(false);
            }

            proces.StandardInput.Close();
            await proces.WaitForExitAsync(tijd.Token).ConfigureAwait(false);
            await fouten.ConfigureAwait(false);
            return (proces.ExitCode, await uitvoer.ConfigureAwait(false));
        }
        catch (OperationCanceledException) when (!annulering.IsCancellationRequested)
        {
            proces.Kill(entireProcessTree: true);
            throw new TimeoutException($"De tekstherkenning duurde langer dan {limiet.TotalSeconds:0} seconden.");
        }
    }
}

/// <summary>Wat de OCR van een scan of foto opleverde: de woorden op hun plek, en bij een foto de PDF om te bewaren.</summary>
/// <param name="Pdf">Bij een foto (JPEG of PNG): een PDF met de foto als pagina, zodat de viewer en het aanwijzen werken.</param>
public sealed record Ocrlaag(IReadOnlyList<Tekstwoord> Woorden, byte[]? Pdf);

/// <summary>De woorden in de afbeeldingen (logo, briefpapier) van een PDF met tekst, met de maat van de pagina in punten.</summary>
public sealed record Briefpapierlaag(IReadOnlyList<Tekstwoord> Woorden, double Breedte, double Hoogte)
{
    /// <summary>Als invoer voor de tekstanalyse: de regels, en de losse stukken met hun plek voor het logo.</summary>
    public Boekhouding.Herkenning.Briefhoofd NaarBriefhoofd(IReadOnlyList<string>? titels) => new(
        PdfTekst.Regels(Woorden),
        [.. PdfTekst.Delen(Woorden).Select(d => new Boekhouding.Herkenning.Briefdeel(
            string.Join(' ', d.Select(w => w.Tekst)),
            d.Min(w => w.X0) / Breedte, 1 - (d.Max(w => w.Y1) / Hoogte), d.Max(w => w.X1) / Breedte, 1 - (d.Min(w => w.Y0) / Hoogte)))],
        titels);
}

/// <summary>
/// Scans en foto's lezen met OCR. Een foto wordt eerst verbeterd (<see cref="Fotoverbetering"/>) en dan een PDF van
/// één pagina (A4-breed, de foto erin); van een gescande PDF
/// gaat per pagina de grootste afbeelding door de OCR. De woorden komen in PDF-punten op de plek van de afbeelding, zodat
/// regels, aanwijzen en oplichten werken als bij een PDF met tekst.
/// </summary>
public sealed class OcrLezer(IOcrMotor motor)
{
    /// <summary>Breedte van A4 in PDF-punten.</summary>
    private const double A4Breedte = 595;

    /// <summary>JPEG of PNG, op de inhoud bepaald (niet op de naam); anders leeg.</summary>
    public static string? Afbeeldingssoort(ReadOnlySpan<byte> inhoud) =>
        inhoud.StartsWith((ReadOnlySpan<byte>)[0xFF, 0xD8, 0xFF]) ? "jpeg"
        : inhoud.StartsWith((ReadOnlySpan<byte>)[0x89, (byte)'P', (byte)'N', (byte)'G']) ? "png"
        : null;

    /// <summary>De woorden van één afbeelding uit een PDF (zie <see cref="Afbeeldingen(byte[], long, int)"/>), in PDF-punten.</summary>
    public async Task<IReadOnlyList<Tekstwoord>> LeesPaginaAsync(int pagina, byte[] afbeelding, PdfPlek plek, CancellationToken annulering = default) =>
        [.. NaarPunten(pagina, await motor.LeesAsync(Scan(afbeelding), annulering).ConfigureAwait(false), plek)];

    /// <summary>
    /// Een gescande pagina klaar voor de tekstherkenning: grijs met vloeiende randen op een werkbare maat en met het
    /// contrast omhoog (een scan in twee kleuren, zoals van een kopieerapparaat, leest zo veel beter). De pagina wordt
    /// niet gedraaid, zodat de woorden op hun plek blijven.
    /// </summary>
    private byte[] Scan(byte[] afbeelding) => Fotoverbetering.VerbeterMetZacht(afbeelding, rechtzetten: false) is var (scan, zacht)
        ? (motor.LeestZacht ? zacht : scan)
        : afbeelding;

    public async Task<Ocrlaag?> LeesAsync(byte[] inhoud, CancellationToken annulering = default)
    {
        ArgumentNullException.ThrowIfNull(inhoud);
        if (Afbeeldingssoort(inhoud) is { } soort)
        {
            // Een foto wordt eerst een scan (rechtop, grijs, belichting vlak, contrast omhoog): dat leest beter en is
            // wat er bewaard wordt. Lukt dat niet, dan de foto zoals hij is.
            var ligging = Fotoverbetering.Voorbeeld(inhoud) is { } klein ? await motor.LiggingAsync(klein, annulering).ConfigureAwait(false) : null;
            var (scan, ocr) = await LeesFotoAsync(inhoud, ligging, annulering).ConfigureAwait(false);
            if (ocr.Ondersteboven && ligging is not null)
            {
                (scan, ocr) = await LeesFotoAsync(inhoud, ligging.Omgekeerd, annulering).ConfigureAwait(false);
            }

            (inhoud, soort) = scan is null ? (inhoud, soort) : (scan.Beeld, "jpeg");
            if (ocr.Breedte <= 0 || ocr.Hoogte <= 0)
            {
                return null;
            }

            var plek = new PdfPlek(1, 0, 0, A4Breedte, A4Breedte * ocr.Hoogte / ocr.Breedte);
            return new Ocrlaag([.. NaarPunten(1, ocr, plek)], NaarPdf(inhoud, soort, plek));
        }

        var woorden = new List<Tekstwoord>();
        foreach (var (pagina, afbeelding, plek) in Afbeeldingen(inhoud))
        {
            woorden.AddRange(NaarPunten(pagina, await motor.LeesAsync(Scan(afbeelding), annulering).ConfigureAwait(false), plek));
        }

        return woorden.Count == 0 ? null : new Ocrlaag(woorden, null);
    }

    /// <summary>
    /// Wat er in de afbeeldingen op de eerste pagina van een PDF met tekst staat (het logo, het briefpapier), op zijn plek
    /// op de pagina. Woorden die ook als tekst in de PDF staan, tellen niet (een scan met een onzichtbare tekstlaag). Leeg
    /// als er geen afbeeldingen zijn.
    /// </summary>
    public async Task<Briefpapierlaag?> LeesBriefpapierAsync(byte[] pdf, IReadOnlyList<Tekstwoord> tekst, CancellationToken annulering = default)
    {
        ArgumentNullException.ThrowIfNull(tekst);
        if (Briefpapier.Beeld(pdf) is not { } beeld)
        {
            return null;
        }

        var opPagina = tekst.Where(w => w.Pagina == beeld.Plek.Pagina).ToList();
        var gelezen = await motor.LeesAsync(beeld.Afbeelding, Briefpapier.Regelhoogte, annulering).ConfigureAwait(false);
        return new Briefpapierlaag([.. NaarPunten(beeld.Plek.Pagina, gelezen, beeld.Plek)
            .Where(w => !opPagina.Any(t => (w.X0 + w.X1) / 2 >= t.X0 - 1 && (w.X0 + w.X1) / 2 <= t.X1 + 1 && w.Midden >= t.Y0 - 1 && w.Midden <= t.Y1 + 1))],
            beeld.Breedte, beeld.Hoogte);
    }

    private async Task<(Fotoscan? Scan, OcrUitkomst Ocr)> LeesFotoAsync(byte[] foto, Tekstligging? ligging, CancellationToken annulering)
    {
        var scan = Fotoverbetering.Scan(foto, ligging);
        var teLezen = scan is null ? foto : motor.LeestZacht ? scan.Zacht : scan.Beeld;
        return (scan, await motor.LeesAsync(teLezen, scan?.Regelhoogte ?? 0, annulering).ConfigureAwait(false));
    }

    /// <summary>De OCR-woorden van een afbeelding in PDF-punten, op de plek waar de afbeelding op de pagina staat.</summary>
    public static IEnumerable<Tekstwoord> NaarPunten(int pagina, OcrUitkomst ocr, PdfPlek plek)
    {
        ArgumentNullException.ThrowIfNull(ocr);
        ArgumentNullException.ThrowIfNull(plek);
        if (ocr.Breedte <= 0 || ocr.Hoogte <= 0)
        {
            yield break;
        }

        var (sx, sy) = ((plek.X1 - plek.X0) / ocr.Breedte, (plek.Y1 - plek.Y0) / ocr.Hoogte);
        foreach (var w in ocr.Woorden.Where(w => w.Zekerheid > 0))
        {
            yield return new Tekstwoord(pagina, w.Tekst,
                plek.X0 + w.Links * sx, plek.Y1 - (w.Boven + w.Hoogte) * sy,
                plek.X0 + (w.Links + w.Breedte) * sx, plek.Y1 - w.Boven * sy);
        }
    }

    private static byte[] NaarPdf(byte[] afbeelding, string soort, PdfPlek plek)
    {
        var builder = new PdfDocumentBuilder();
        var pagina = builder.AddPage(plek.X1, plek.Y1);
        var vlak = new PdfRectangle(0, 0, plek.X1, plek.Y1);
        if (soort == "jpeg")
        {
            pagina.AddJpeg(afbeelding, vlak);
        }
        else
        {
            pagina.AddPng(afbeelding, vlak);
        }

        return builder.Build();
    }

    /// <summary>
    /// Per pagina van een PDF zonder tekst de grootste afbeelding (de scan) met zijn plek: JPEG zoals hij erin staat,
    /// andere soorten als PNG. Een afbeelding die niet te lezen is, slaat de OCR over.
    /// </summary>
    public static IReadOnlyList<(int Pagina, byte[] Afbeelding, PdfPlek Plek)> Afbeeldingen(byte[] pdf) => Afbeeldingen(pdf, PdfTekst.MaximumBytes, PdfTekst.MaximumPaginas);

    /// <summary>Als <see cref="Afbeeldingen(byte[])"/>, met eigen grenzen (een stapel mag groter zijn dan een factuur).</summary>
    public static IReadOnlyList<(int Pagina, byte[] Afbeelding, PdfPlek Plek)> Afbeeldingen(byte[] pdf, long maximumBytes, int maximumPaginas)
    {
        ArgumentNullException.ThrowIfNull(pdf);
        if (pdf.Length > maximumBytes || pdf.AsSpan(0, Math.Min(pdf.Length, 1024)).IndexOf("%PDF-"u8) < 0)
        {
            return [];
        }

        var lijst = new List<(int, byte[], PdfPlek)>();
        try
        {
            using var document = PdfDocument.Open(pdf, new ParsingOptions { UseLenientParsing = true, SkipMissingFonts = true });
            foreach (var pagina in document.GetPages().Take(maximumPaginas))
            {
                if (pagina.GetImages().MaxBy(i => i.BoundingBox.Width * i.BoundingBox.Height) is not { } beeld)
                {
                    continue;
                }

                var b = beeld.BoundingBox;
                var plek = new PdfPlek(pagina.Number, b.Left, b.Bottom, b.Right, b.Top);
                if (PdfAfbeelding.Bestand(beeld) is { } bestand)
                {
                    lijst.Add((pagina.Number, bestand, plek));
                }
            }
        }
        catch (Exception fout) when (fout is not OutOfMemoryException)
        {
            // Beschadigd of onbekend: dan geen OCR.
            return [];
        }

        return lijst;
    }
}
