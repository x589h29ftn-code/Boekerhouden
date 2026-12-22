using System.Diagnostics;
using System.Globalization;
using System.Runtime.CompilerServices;
using UglyToad.PdfPig;
using UglyToad.PdfPig.Core;
using UglyToad.PdfPig.Writer;

namespace Boekerhouden.Documenten;

/// <summary>Een woord dat de OCR vond, in pixels van de afbeelding (oorsprong linksboven), met de zekerheid (0–100).</summary>
public sealed record OcrWoord(string Tekst, int Links, int Boven, int Breedte, int Hoogte, double Zekerheid);

/// <summary>Wat de OCR in een afbeelding vond: de maat van de afbeelding en de woorden.</summary>
public sealed record OcrUitkomst(int Breedte, int Hoogte, IReadOnlyList<OcrWoord> Woorden);

/// <summary>Tekstherkenning van een afbeelding (een scan of foto).</summary>
public interface IOcrMotor
{
    Task<OcrUitkomst> LeesAsync(byte[] afbeelding, CancellationToken annulering = default);

    /// <summary>
    /// Leest liever de foto met alleen de belichting vlakgetrokken dan de scan met hard contrast (een herkenner die op
    /// foto's is getraind); de woorden staan in beide op dezelfde plek.
    /// </summary>
    bool LeestZacht => false;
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

    /// <summary>
    /// Het volledige pad van Tesseract als het geïnstalleerd is, zonder het te starten; anders leeg. Een instelling die
    /// nergens naar verwijst, telt niet.
    /// </summary>
    public static string? Pad(string? ingesteld = null)
    {
        var zoekpad = (Environment.GetEnvironmentVariable("PATH") ?? "").Split(Path.PathSeparator, StringSplitOptions.RemoveEmptyEntries);
        foreach (var kandidaat in Kandidaten(ingesteld))
        {
            var naam = OperatingSystem.IsWindows() && !Path.HasExtension(kandidaat) ? kandidaat + ".exe" : kandidaat;
            var paden = Path.IsPathRooted(naam) ? [naam] : zoekpad.Select(m => Path.Combine(m, naam));
            if (paden.FirstOrDefault(File.Exists) is { } pad)
            {
                // Het echte bestand, niet een verwijzing: de afscherming staat precies dat ene programma toe.
                return File.ResolveLinkTarget(pad, returnFinalTarget: true)?.FullName ?? Path.GetFullPath(pad);
            }
        }

        return null;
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

    /// <summary>
    /// De scans van deze pagina's van een PDF een voor een, met eigen grenzen (een stapel mag groter zijn dan een factuur).
    /// Een pagina zonder beeld, of een die niet te lezen is, komt terug zonder woorden.
    /// </summary>
    public async IAsyncEnumerable<Stapelscan> LeesPaginasAsync(byte[] pdf, IReadOnlyList<int> paginas, [EnumeratorCancellation] CancellationToken annulering = default)
    {
        ArgumentNullException.ThrowIfNull(pdf);
        ArgumentNullException.ThrowIfNull(paginas);
        using var document = Open(pdf, PdfStapel.MaximumBytes);
        foreach (var pagina in paginas)
        {
            annulering.ThrowIfCancellationRequested();
            IReadOnlyList<Tekstwoord> woorden = [];
            try
            {
                if (Beeld(document, pagina) is var (afbeelding, plek))
                {
                    woorden = [.. NaarPunten(pagina, await motor.LeesAsync(Scan(afbeelding), annulering).ConfigureAwait(false), plek)];
                }
            }
            catch (Exception fout) when (fout is TimeoutException or DocumentException && motor is not UitgesteldeOcr { ZonderMotor: true })
            {
                // Een pagina die niet te lezen is, blijft zonder tekst.
            }

            yield return new Stapelscan(pagina, woorden);
        }
    }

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
            var teLezen = inhoud;
            if (Fotoverbetering.VerbeterMetZacht(inhoud) is var (scan, zacht))
            {
                (inhoud, soort, teLezen) = (scan, "jpeg", motor.LeestZacht ? zacht : scan);
            }

            var ocr = await motor.LeesAsync(teLezen, annulering).ConfigureAwait(false);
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
    public static IReadOnlyList<(int Pagina, byte[] Afbeelding, PdfPlek Plek)> Afbeeldingen(byte[] pdf)
    {
        ArgumentNullException.ThrowIfNull(pdf);
        try
        {
            using var document = Open(pdf, PdfTekst.MaximumBytes);
            var lijst = new List<(int, byte[], PdfPlek)>();
            for (var pagina = 1; pagina <= Math.Min(document.NumberOfPages, PdfTekst.MaximumPaginas); pagina++)
            {
                if (Beeld(document, pagina) is var (afbeelding, plek))
                {
                    lijst.Add((pagina, afbeelding, plek));
                }
            }

            return lijst;
        }
        catch (DocumentException)
        {
            // Beschadigd of onbekend: dan geen OCR.
            return [];
        }
    }

    private static PdfDocument Open(byte[] pdf, long maximumBytes)
    {
        if (pdf.Length > maximumBytes || pdf.AsSpan(0, Math.Min(pdf.Length, 1024)).IndexOf("%PDF-"u8) < 0)
        {
            throw new DocumentException("Het bestand is geen PDF of is te groot.");
        }

        try
        {
            return PdfDocument.Open(pdf, new ParsingOptions { UseLenientParsing = true, SkipMissingFonts = true });
        }
        catch (Exception fout) when (fout is not OutOfMemoryException)
        {
            throw new DocumentException("De PDF is niet te lezen (beschadigd of beveiligd met een wachtwoord).", fout);
        }
    }

    /// <summary>De grootste afbeelding van een pagina met zijn plek; leeg zonder afbeelding.</summary>
    private static (byte[] Afbeelding, PdfPlek Plek)? Beeld(PdfDocument document, int nummer)
    {
        try
        {
            var pagina = document.GetPage(nummer);
            if (pagina.GetImages().MaxBy(i => i.BoundingBox.Width * i.BoundingBox.Height) is not { } beeld)
            {
                return null;
            }

            var b = beeld.BoundingBox;
            var plek = new PdfPlek(nummer, b.Left, b.Bottom, b.Right, b.Top);
            var ruw = beeld.RawBytes.ToArray();
            return Afbeeldingssoort(ruw) == "jpeg" ? (ruw, plek) : beeld.TryGetPng(out var png) ? (png, plek) : null;
        }
        catch (Exception fout) when (fout is not OutOfMemoryException)
        {
            throw new DocumentException($"Pagina {nummer} is niet te lezen.", fout);
        }
    }
}
