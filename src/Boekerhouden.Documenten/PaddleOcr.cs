using RapidOcrNet;
using SkiaSharp;

namespace Boekerhouden.Documenten;

/// <summary>
/// Tekstherkenning met de modellen van PaddleOCR (PP-OCRv5, Latijns schrift; Apache-2.0) via RapidOcrNet (Apache-2.0)
/// en ONNX Runtime (MIT), in het eigen proces. Een neuraal netwerk dat eerst de regels zoekt en ze dan als geheel leest:
/// veel beter dan Tesseract op foto's van kassabonnen, letters van een matrixprinter (losse stipjes), kreukels en een
/// beetje scheve regels. De modellen staan naast de app in <c>models/v5</c>; zonder modellen is er geen motor.
/// </summary>
public sealed class PaddleOcr : IOcrMotor, IDisposable
{
    private static readonly string[] Bestanden =
        ["ch_PP-OCRv5_mobile_det.onnx", "ch_PP-LCNet_x0_25_textline_ori_cls_mobile.onnx", "latin_PP-OCRv5_rec_mobile_infer.onnx", "ppocrv5_latin_dict.txt"];

    /// <summary>Woorden apart (met hun plek), niet alleen de regels.</summary>
    private static readonly RapidOcrOptions Opties = RapidOcrOptions.Default with { ReturnWordBox = true };

    /// <summary>
    /// De lange zijde waarop de tekst gezocht wordt: gewoonlijk 1024, en groter als de regels daarop lager dan
    /// <see cref="Regeldoel"/> pixels worden (kleine letters op een lange bon), want die vindt hij anders niet allemaal.
    /// </summary>
    private const int KleinsteZoekmaat = 1024;
    private const int GrootsteZoekmaat = 1984;
    private const double Regeldoel = 30;

    /// <summary>Eén herkenning tegelijk per motor: het rekenen gebeurt al met meerdere kernen tegelijk.</summary>
    private readonly SemaphoreSlim tegelijk = new(1);

    private const float MinsteZekerheid = 0.6f;

    private readonly RapidOcr ocr;

    private int opgeruimd;

    private PaddleOcr(RapidOcr ocr) => this.ocr = ocr;

    public bool LeestZacht => true;

    /// <summary>Staan de modellen er (standaard in <c>models/v5</c> naast de app)? Zonder ze te laden.</summary>
    public static bool ModellenAanwezig(string? map = null) => Paden(map).All(File.Exists);

    private static string[] Paden(string? map)
    {
        map ??= Path.Combine(AppContext.BaseDirectory, "models", "v5");
        return [.. Bestanden.Select(b => Path.Combine(map, b))];
    }

    /// <summary>De motor als de modellen er zijn (standaard in <c>models/v5</c> naast de app), anders leeg.</summary>
    public static PaddleOcr? Zoek(string? map = null)
    {
        var paden = Paden(map);
        if (!paden.All(File.Exists))
        {
            return null;
        }

        var ocr = new RapidOcr();
        try
        {
            ocr.InitModels(paden[0], paden[1], paden[2], paden[3], Math.Clamp(Environment.ProcessorCount, 1, 4));
            return new PaddleOcr(ocr);
        }
        catch (Exception fout) when (fout is not OutOfMemoryException)
        {
            // Een kapot model of een ontbrekende ONNX Runtime voor dit platform: dan geen motor.
            ocr.Dispose();
            return null;
        }
    }

    public Task<OcrUitkomst> LeesAsync(byte[] afbeelding, CancellationToken annulering = default) => LeesAsync(afbeelding, 0, annulering);

    public async Task<OcrUitkomst> LeesAsync(byte[] afbeelding, double regelhoogte, CancellationToken annulering)
    {
        ArgumentNullException.ThrowIfNull(afbeelding);
        using var beeld = Decodeer(afbeelding) ?? throw new DocumentException("De tekstherkenning (OCR) kon deze afbeelding niet lezen.");
        var maat = regelhoogte <= 0 ? KleinsteZoekmaat : (int)Math.Clamp(Math.Max(beeld.Width, beeld.Height) * Regeldoel / regelhoogte, KleinsteZoekmaat, GrootsteZoekmaat);
        await tegelijk.WaitAsync(annulering).ConfigureAwait(false);
        OcrResult resultaat;
        try
        {
            resultaat = await ocr.DetectAsync(beeld, Opties with { ImgResize = maat }, annulering).ConfigureAwait(false);
        }
        finally
        {
            tegelijk.Release();
        }

        // Onder de 60% zekerheid is het meestal geen tekst (een streepjescode, een patroon op de achtergrond).
        var woorden = new List<OcrWoord>();
        foreach (var regel in resultaat.TextBlocks ?? [])
        {
            if (regel.WordResults is { Length: > 0 } losse)
            {
                woorden.AddRange(Aaneen([.. losse.Select(w => (w.Text, w.BoxPoints, w.Score))], regel.Text).Where(w => !string.IsNullOrWhiteSpace(w.Text) && w.Score >= MinsteZekerheid).Select(w => Woord(w.Text, w.BoxPoints, w.Score)));
            }
            else if (!string.IsNullOrWhiteSpace(regel.Text) && (regel.CharScores is not { Length: > 0 } c || c.Average() >= MinsteZekerheid))
            {
                woorden.Add(Woord(regel.Text, regel.BoxPoints, regel.CharScores is { Length: > 0 } s ? s.Average() : 0f));
            }
        }

        // Op zijn kop: de meeste langere regels zijn omgedraaid gelezen (bij korte vergist hij zich).
        var regels = (resultaat.TextBlocks ?? []).Where(r => r.Text is { Length: >= 5 }).ToList();
        var ondersteboven = regels.Where(r => r.AngleIndex == 1).Sum(r => r.Text.Length) > regels.Sum(r => r.Text.Length) * 0.6;
        return new OcrUitkomst(beeld.Width, beeld.Height, woorden, ondersteboven);
    }

    /// <summary>
    /// De losse woorden zijn geknipt op de ruimte tussen de letters. Staan die ver uit elkaar (een logo als "B O U W"), dan
    /// raakt een woord in stukken; de regel als geheel is dan wel goed gelezen. Stukken van één woord gaan weer bij elkaar.
    /// </summary>
    private static List<(string Text, SKPointI[] BoxPoints, float Score)> Aaneen(List<(string Text, SKPointI[] BoxPoints, float Score)> stukken, string? regel)
    {
        var heel = (regel ?? string.Empty).Split(' ', StringSplitOptions.RemoveEmptyEntries);
        if (stukken.Count <= heel.Length || string.Concat(stukken.Select(s => s.Text)) != string.Concat(heel))
        {
            return stukken;
        }

        var uit = new List<(string Text, SKPointI[] BoxPoints, float Score)>();
        var i = 0;
        foreach (var woord in heel)
        {
            var deel = new List<(string Text, SKPointI[] BoxPoints, float Score)>();
            for (var lengte = 0; lengte < woord.Length && i < stukken.Count; lengte += stukken[i++].Text.Length)
            {
                deel.Add(stukken[i]);
            }

            if (string.Concat(deel.Select(d => d.Text)) != woord)
            {
                return stukken;
            }

            uit.Add((woord, [.. deel.SelectMany(d => d.BoxPoints)], deel.Sum(d => d.Score * d.Text.Length) / woord.Length));
        }

        return uit;
    }

    /// <summary>De tekst alleen zoeken, niet lezen, op de maat van het voorbeeld: dat kost een halve seconde.</summary>
    public async Task<Tekstligging?> LiggingAsync(byte[] foto, CancellationToken annulering = default)
    {
        ArgumentNullException.ThrowIfNull(foto);
        using var beeld = Decodeer(foto);
        if (beeld is null)
        {
            return null;
        }

        await tegelijk.WaitAsync(annulering).ConfigureAwait(false);
        try
        {
            var vakken = await ocr.DetectBoxesAsync(beeld, Opties with { ImgResize = Math.Max(beeld.Width, beeld.Height) }, annulering).ConfigureAwait(false);
            return Tekstligging.Uit([.. vakken.Select(v => v.BoxPoints.Select(p => ((double)p.X, (double)p.Y)).ToList())], beeld.Width, beeld.Height);
        }
        finally
        {
            tegelijk.Release();
        }
    }

    /// <summary>De afbeelding, of leeg als het geen (hele) afbeelding is; SkiaSharp gooit dan soms een uitzondering.</summary>
    private static SKBitmap? Decodeer(byte[] afbeelding)
    {
        try
        {
            using var gegevens = SKData.CreateCopy(afbeelding);
            using var codec = SKCodec.Create(gegevens);
            return codec is null || !Afbeeldingsgrens.Past(codec.Info) ? null : SKBitmap.Decode(codec);
        }
        catch (ArgumentException)
        {
            return null;
        }
    }

    /// <summary>Een woord met de rechthoek om zijn vier hoeken; de zekerheid van 0 tot 100, zoals bij Tesseract.</summary>
    private static OcrWoord Woord(string tekst, SKPointI[] hoeken, float score)
    {
        var (links, boven) = (hoeken.Min(p => p.X), hoeken.Min(p => p.Y));
        return new OcrWoord(tekst.Trim(), links, boven, Math.Max(1, hoeken.Max(p => p.X) - links), Math.Max(1, hoeken.Max(p => p.Y) - boven), Math.Round(score * 100d, 1));
    }

    /// <summary>
    /// Een herkenning die nog loopt, mag eerst afmaken: het netwerk opruimen terwijl het rekent, laat het hele proces
    /// vallen. Duurt dat te lang (bij het afsluiten), dan blijft het netwerk staan tot het proces stopt.
    /// </summary>
    public void Dispose()
    {
        if (Interlocked.Exchange(ref opgeruimd, 1) == 1)
        {
            return;
        }

        if (tegelijk.Wait(TimeSpan.FromSeconds(10)))
        {
            ocr.Dispose();
        }

        tegelijk.Dispose();
    }
}
