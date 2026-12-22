using System.Diagnostics;
using System.Net;
using System.Net.Sockets;
using Boekerhouden.Documenten;
using SkiaSharp;
using UglyToad.PdfPig.Content;
using UglyToad.PdfPig.Core;
using UglyToad.PdfPig.Fonts.Standard14Fonts;
using UglyToad.PdfPig.Writer;

namespace Boekerhouden.Administratie.Lokaal;

/// <summary>
/// Proef van het leesproces op het systeem waar de app echt draait (<c>--proef</c>, in de CI op Windows): leest het een
/// PDF, een foto en Excel zoals het hoort, en wat kan het daarbij niet meer? Alleen verzonnen gegevens.
/// </summary>
public static class Leesproef
{
    /// <returns>Het verslag en wat er mis is.</returns>
    public static async Task<(IReadOnlyList<string> Verslag, IReadOnlyList<string> Fouten)> Doe(IDocumentlezer lezer)
    {
        ArgumentNullException.ThrowIfNull(lezer);
        var (verslag, fouten) = (new List<string>(), new List<string>());
        async Task Stap(string wat, Func<Task<bool>> doe)
        {
            var klok = Stopwatch.StartNew();
            try
            {
                if (!await doe())
                {
                    fouten.Add($"Leesproces: {wat} geeft niet de verwachte uitkomst.");
                }
            }
            catch (DocumentException fout)
            {
                fouten.Add($"Leesproces: {wat}: {fout.Message} {fout.InnerException}");
            }

            verslag.Add($"  {wat,-40} {klok.ElapsedMilliseconds,7} ms");
        }

        var pdf = Pdf();
        await Stap("PDF lezen", async () => (await lezer.Lees(pdf)).Tekst.Contains("Totaal 121,00", StringComparison.Ordinal));
        await Stap("volgende PDF", async () => (await lezer.Stapelpaginas(pdf)).Count == 1);
        await Stap("Excel lezen", async () => (await lezer.Excelstaat(ExcelActivastaat.Sjabloon(2025, [("0200", "Inventaris", "Inventaris")]))).Jaar is not null);
        if (lezer.KanOcr)
        {
            await Stap("foto lezen", async () => (await lezer.Ocr(Foto()))?.Woorden.Any(w => w.Tekst.Contains("TOTAAL", StringComparison.OrdinalIgnoreCase)) == true);
        }

        if (lezer is Leesproces proces)
        {
            // Een bestand van de gebruiker, een luisterende poort en de app zelf: daar mag het leesproces niet bij.
            var bestand = Path.GetTempFileName();
            using var luisteraar = new TcpListener(IPAddress.Loopback, 0);
            try
            {
                luisteraar.Start();
                var regels = await proces.Proef(new Proefdoel(bestand, ((IPEndPoint)luisteraar.LocalEndpoint).Port, Environment.ProcessId));
                verslag.AddRange(regels.Select(r => $"  {(r.Dicht ? "dicht" : "open ")}  {r.Wat}"));

                // Windows schermt lezen en verbinden niet af (beveiliging §4.15); de rest moet overal dicht zijn.
                var mag = OperatingSystem.IsWindows() ? [Proefsoort.BestandLezen, Proefsoort.MapBekijken, Proefsoort.Verbinden] : Array.Empty<Proefsoort>();
                fouten.AddRange(regels.Where(r => !r.Dicht && !mag.Contains(r.Soort)).Select(r => $"Leesproces: niet dicht: {r.Wat}."));
            }
            catch (DocumentException fout)
            {
                fouten.Add($"Leesproces: de proef liep vast: {fout.Message} {fout.InnerException}");
            }
            finally
            {
                File.Delete(bestand);
            }
        }

        return (verslag, fouten);
    }

    private static byte[] Pdf()
    {
        using var bouwer = new PdfDocumentBuilder();
        bouwer.AddPage(PageSize.A4).AddText("Factuur 2025-001 Totaal 121,00", 12, new PdfPoint(50, 700), bouwer.AddStandard14Font(Standard14Font.Helvetica));
        return bouwer.Build();
    }

    /// <summary>Een foto met "TOTAAL 100". De letters zijn lijnen en ovalen, want niet elk systeem heeft lettertypen.</summary>
    private static byte[] Foto()
    {
        using var beeld = new SKBitmap(1200, 700);
        using (var doek = new SKCanvas(beeld))
        using (var pen = new SKPaint { Color = SKColors.Black, IsAntialias = true, IsStroke = true, StrokeWidth = 9 })
        {
            doek.Clear(SKColors.White);
            var x = 120f;
            foreach (var letter in "TOTAAL 100")
            {
                foreach (var (x0, y0, x1, y1) in Lijnen(letter))
                {
                    doek.DrawLine(x + (x0 * 50), 300 + (y0 * 75), x + (x1 * 50), 300 + (y1 * 75), pen);
                }

                if (letter is 'O' or '0')
                {
                    doek.DrawOval(x + 25, 337.5f, letter == 'O' ? 29 : 23, 37.5f, pen);
                }

                x += 75;
            }
        }

        using var png = beeld.Encode(SKEncodedImageFormat.Png, 100);
        return png.ToArray();
    }

    private static (float X0, float Y0, float X1, float Y1)[] Lijnen(char letter) => letter switch
    {
        'T' => [(0, 0, 1, 0), (0.5f, 0, 0.5f, 1)],
        'A' => [(0, 1, 0.5f, 0), (0.5f, 0, 1, 1), (0.2f, 0.65f, 0.8f, 0.65f)],
        'L' => [(0.1f, 0, 0.1f, 1), (0.1f, 1, 0.9f, 1)],
        '1' => [(0.55f, 0, 0.55f, 1), (0.55f, 0, 0.25f, 0.2f)],
        _ => [],
    };
}
