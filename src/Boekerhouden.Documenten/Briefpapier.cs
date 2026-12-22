using SkiaSharp;
using UglyToad.PdfPig;
using UglyToad.PdfPig.Content;

namespace Boekerhouden.Documenten;

/// <summary>De afbeeldingen van een pagina samen, met hun plek op de pagina en de maat van de pagina (in punten).</summary>
public sealed record Briefpapierbeeld(byte[] Afbeelding, PdfPlek Plek, double Breedte, double Hoogte);

/// <summary>
/// De afbeeldingen op de eerste pagina van een PDF met tekst: het logo, of het hele briefpapier (met adres, IBAN, KvK- en
/// btw-nummer) als één plaatje onder de getypte tekst. Ze worden samen op één wit vel getekend, op hun plek op de
/// pagina: zo klopt ook een logo dat in stroken is geknipt of dat doorzichtig is, en is één keer lezen genoeg.
/// </summary>
public static class Briefpapier
{
    /// <summary>Pixels per PDF-punt (200 dpi): ook de kleine letters onderaan zijn dan te lezen.</summary>
    private const double Schaal = 200 / 72d;

    /// <summary>
    /// De regelhoogte (in pixels) waar de tekstherkenning haar zoekmaat op kiest. Ruimer dan de kleine letters zelf: die
    /// vindt ze zo ook nog, en een heel vel briefpapier kost een derde minder tijd.
    /// </summary>
    internal const double Regelhoogte = 16 * Schaal;

    /// <summary>Kleiner dan dit (in punten) is een lijntje, een stip of een icoon: geen naam.</summary>
    private const double KleinsteBreedte = 24;
    private const double KleinsteHoogte = 7;

    /// <summary>Hoogstens zoveel afbeeldingen (de grootste): een tekening uit duizenden stukjes is geen briefpapier.</summary>
    private const int MaximumAfbeeldingen = 60;

    /// <summary>
    /// De afbeeldingen van de eerste pagina als één afbeelding met haar plek op de pagina; leeg als er geen zijn (of
    /// als de PDF niet te lezen is).
    /// </summary>
    public static Briefpapierbeeld? Beeld(byte[] pdf)
    {
        ArgumentNullException.ThrowIfNull(pdf);
        if (pdf.Length > PdfTekst.MaximumBytes || pdf.AsSpan(0, Math.Min(pdf.Length, 1024)).IndexOf("%PDF-"u8) < 0)
        {
            return null;
        }

        try
        {
            using var document = PdfDocument.Open(pdf, new ParsingOptions { UseLenientParsing = true, SkipMissingFonts = true });
            return Teken(document.GetPage(1));
        }
        catch (Exception fout) when (fout is not OutOfMemoryException)
        {
            // Beschadigd of een constructie die de lezer niet kent: dan alleen de tekst, zoals zonder afbeeldingen.
            return null;
        }
    }

    private static Briefpapierbeeld? Teken(Page pagina)
    {
        var (breed, hoog) = (pagina.Width, pagina.Height);
        var alle = pagina.GetImages().ToList();
        var gekozen = alle.Select((beeld, volgorde) => (Beeld: beeld, Volgorde: volgorde, Vlak: beeld.BoundingBox))
            .Select(x => (x.Beeld, x.Volgorde, x.Vlak,
                X0: Math.Max(0, Math.Min(Math.Min(x.Vlak.TopLeft.X, x.Vlak.TopRight.X), Math.Min(x.Vlak.BottomLeft.X, x.Vlak.BottomRight.X))),
                X1: Math.Min(breed, Math.Max(Math.Max(x.Vlak.TopLeft.X, x.Vlak.TopRight.X), Math.Max(x.Vlak.BottomLeft.X, x.Vlak.BottomRight.X))),
                Y0: Math.Max(0, Math.Min(Math.Min(x.Vlak.TopLeft.Y, x.Vlak.TopRight.Y), Math.Min(x.Vlak.BottomLeft.Y, x.Vlak.BottomRight.Y))),
                Y1: Math.Min(hoog, Math.Max(Math.Max(x.Vlak.TopLeft.Y, x.Vlak.TopRight.Y), Math.Max(x.Vlak.BottomLeft.Y, x.Vlak.BottomRight.Y)))))
            .Where(x => x.X1 - x.X0 > 0.5 && x.Y1 - x.Y0 > 0.5)
            .OrderByDescending(x => (x.X1 - x.X0) * (x.Y1 - x.Y0)).Take(MaximumAfbeeldingen)
            .OrderBy(x => x.Volgorde).ToList();
        if (gekozen.Count == 0)
        {
            return null;
        }

        var (links, rechts, onder, boven) = (gekozen.Min(x => x.X0), gekozen.Max(x => x.X1), gekozen.Min(x => x.Y0), gekozen.Max(x => x.Y1));
        if (rechts - links < KleinsteBreedte || boven - onder < KleinsteHoogte)
        {
            return null;
        }

        var (w, h) = ((int)Math.Ceiling((rechts - links) * Schaal), (int)Math.Ceiling((boven - onder) * Schaal));
        var info = new SKImageInfo(w, h, SKColorType.Rgba8888, SKAlphaType.Premul);
        if (!Afbeeldingsgrens.Past(info))
        {
            return null;
        }

        using var vel = SKSurface.Create(info);
        if (vel is null)
        {
            return null;
        }

        vel.Canvas.Clear(SKColors.White);
        var getekend = 0;
        foreach (var x in gekozen)
        {
            using var beeld = Decodeer(x.Beeld);
            if (beeld is null)
            {
                continue;
            }

            // De hoeken van de afbeelding op het vel: ook een gedraaide of gespiegelde afbeelding komt zo goed te staan.
            SKPoint Punt(UglyToad.PdfPig.Core.PdfPoint p) => new((float)((p.X - links) * Schaal), (float)((boven - p.Y) * Schaal));
            var (lb, rb, lo) = (Punt(x.Vlak.TopLeft), Punt(x.Vlak.TopRight), Punt(x.Vlak.BottomLeft));
            var naar = new SKMatrix(
                (rb.X - lb.X) / beeld.Width, (lo.X - lb.X) / beeld.Height, lb.X,
                (rb.Y - lb.Y) / beeld.Width, (lo.Y - lb.Y) / beeld.Height, lb.Y,
                0, 0, 1);
            vel.Canvas.Save();
            vel.Canvas.Concat(in naar);
            if (WitOpDoorzichtig(beeld))
            {
                // Witte letters zonder achtergrond: op de pagina ligt er een gekleurd vlak onder, hier een donker vlak.
                using var vlak = new SKPaint { Color = new SKColor(40, 40, 40) };
                vel.Canvas.DrawRect(0, 0, beeld.Width, beeld.Height, vlak);
            }

            using var afbeelding = SKImage.FromBitmap(beeld);
            vel.Canvas.DrawImage(afbeelding, 0, 0, new SKSamplingOptions(SKFilterMode.Linear, SKMipmapMode.Linear));
            vel.Canvas.Restore();
            getekend++;
        }

        if (getekend == 0)
        {
            return null;
        }

        using var klaar = vel.Snapshot();
        using var jpeg = klaar.Encode(SKEncodedImageFormat.Jpeg, 92);
        return new(jpeg.ToArray(), new PdfPlek(pagina.Number, links, boven - (h / Schaal), links + (w / Schaal), boven), breed, hoog);
    }

    /// <summary>De afbeelding met haar doorzichtigheid; leeg als ze niet te lezen is (die telt dan niet mee).</summary>
    private static SKBitmap? Decodeer(IPdfImage beeld)
    {
        if (PdfAfbeelding.Bestand(beeld) is not { } bestand || Bitmap(bestand) is not { } foto)
        {
            return null;
        }

        // Een PNG heeft zijn doorzichtigheid al; een JPEG kan dat niet, daar staat ze in een tweede afbeelding.
        return OcrLezer.Afbeeldingssoort(bestand) == "jpeg" && beeld.MaskImage is { } masker ? MetMasker(foto, masker) : foto;
    }

    private static SKBitmap? Bitmap(byte[] inhoud)
    {
        try
        {
            using var gegevens = SKData.CreateCopy(inhoud);
            using var codec = SKCodec.Create(gegevens);
            return codec is null || !Afbeeldingsgrens.Past(codec.Info)
                ? null
                : SKBitmap.Decode(codec, new SKImageInfo(codec.Info.Width, codec.Info.Height, SKColorType.Rgba8888, SKAlphaType.Unpremul));
        }
        catch (ArgumentException)
        {
            return null;
        }
    }

    /// <summary>De doorzichtigheid van een JPEG uit het masker: grijs, wit is zichtbaar.</summary>
    private static SKBitmap MetMasker(SKBitmap foto, IPdfImage masker)
    {
        using var gelezen = PdfAfbeelding.Bestand(masker) is { } bestand ? Bitmap(bestand) : null;
        if (gelezen is null)
        {
            return foto;
        }

        using var passend = gelezen.Width == foto.Width && gelezen.Height == foto.Height
            ? null
            : gelezen.Resize(new SKImageInfo(foto.Width, foto.Height, SKColorType.Rgba8888, SKAlphaType.Unpremul), new SKSamplingOptions(SKFilterMode.Linear));
        var grijs = passend ?? gelezen;
        var pixels = foto.GetPixelSpan().ToArray();
        var dekking = grijs.GetPixelSpan();
        for (var y = 0; y < foto.Height; y++)
        {
            for (var x = 0; x < foto.Width; x++)
            {
                pixels[(y * foto.RowBytes) + (x * 4) + 3] = dekking[(y * grijs.RowBytes) + (x * 4)];
            }
        }

        var uit = new SKBitmap(new SKImageInfo(foto.Width, foto.Height, SKColorType.Rgba8888, SKAlphaType.Unpremul));
        System.Runtime.InteropServices.Marshal.Copy(pixels, 0, uit.GetPixels(), Math.Min(pixels.Length, uit.ByteCount));
        foto.Dispose();
        return uit;
    }

    /// <summary>Is wat er te zien is (bijna) wit, met de rest doorzichtig? Op een wit vel zou er niets van overblijven.</summary>
    private static bool WitOpDoorzichtig(SKBitmap beeld)
    {
        var pixels = beeld.GetPixelSpan();
        long zichtbaar = 0, wit = 0, bekeken = 0;
        var stap = Math.Max(1, (int)Math.Sqrt((long)beeld.Width * beeld.Height / 20000d));
        for (var y = 0; y < beeld.Height; y += stap)
        {
            for (var x = 0; x < beeld.Width; x += stap)
            {
                var p = (y * beeld.RowBytes) + (x * 4);
                bekeken++;
                if (pixels[p + 3] >= 128)
                {
                    zichtbaar++;
                    wit += Math.Min(pixels[p], Math.Min(pixels[p + 1], pixels[p + 2])) >= 225 ? 1 : 0;
                }
            }
        }

        return zichtbaar > 0 && zichtbaar < bekeken * 0.85 && wit > zichtbaar * 0.9;
    }
}
