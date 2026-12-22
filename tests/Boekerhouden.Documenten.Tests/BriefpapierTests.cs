using Boekerhouden.Boekhouding.Herkenning;
using Boekerhouden.Boekhouding.Relaties;
using SkiaSharp;
using UglyToad.PdfPig.Content;
using UglyToad.PdfPig.Core;
using UglyToad.PdfPig.Writer;

namespace Boekerhouden.Documenten.Tests;

/// <summary>
/// Een PDF met tekst waarvan de leverancier in een afbeelding staat (logo of briefpapier). De facturen zijn verzonnen en
/// gemaakt met <c>tests/Fictief/administratie/maak-briefpapier.py</c>.
/// </summary>
public sealed class BriefpapierTests
{
    private static readonly EigenGegevens Eigen = new([], [], ["Bakkerij Voorbeeld B.V."]);

    internal static byte[] Bestand(string naam) => File.ReadAllBytes(Path.Combine(AppContext.BaseDirectory, "Fictief", "administratie", naam));

    private static Func<Task<IReadOnlyList<Relatie>>> Relaties(params Relatie[] relaties) => () => Task.FromResult<IReadOnlyList<Relatie>>(relaties);

    private static Task<Herkenningsresultaat> Herken(byte[] pdf, IOcrMotor motor, Func<Task<IReadOnlyList<Relatie>>>? leveranciers) =>
        Factuurherkenning.Standaard(Eigen, ocr: new OcrLezer(motor), leveranciers: leveranciers).HerkenAsync(new MemoryStream(pdf), "factuur.pdf");

    [PaddleFact]
    public async Task De_leverancier_komt_van_het_briefpapier()
    {
        var pdf = Bestand("briefpapier-noordzicht.pdf");

        var resultaat = await Herken(pdf, PaddleFactAttribute.Paddle, Relaties());

        var factuur = resultaat.Factuur!;
        Assert.Equal(("NOORDZICHT BOUW", "NL20INGB0001234567", "NL800000006B01", "87654321"), (factuur.Naam, factuur.Iban, factuur.BtwNummer, factuur.KvkNummer));
        Assert.Equal(("2026-0415", 242m, true), (factuur.Factuurnummer, factuur.TotaalInclusief, factuur.OpEigenNaam));

        // De woorden van het briefpapier staan op hun plek op de pagina, om ze aan te wijzen en op te laten lichten.
        var laag = Assert.IsType<Ocrlaag>(resultaat.Ocr);
        Assert.Null(laag.Pdf);
        Assert.Contains("NL20INGB0001234567", string.Concat(PdfTekst.InGebied(laag.Woorden, 1, 320, 50, 595, 85)), StringComparison.Ordinal);
        Assert.Contains("NOORDZICHT", string.Concat(PdfTekst.InGebied(laag.Woorden, 1, 40, 760, 300, 810)), StringComparison.Ordinal);
        Assert.Equal(["Bakkerij Voorbeeld B.V."], PdfTekst.InGebied(laag.Woorden, 1, 50, 635, 300, 652));
    }

    [PaddleTheory]
    [InlineData("logo-poolster.pdf", "POOLSTER ZEILMAKERIJ")]
    [InlineData("logo-wit.pdf", "DIJKGRAAF AUTOS")]
    public async Task Een_logo_zonder_achtergrond_ook_wit_op_een_gekleurd_vlak(string bestand, string naam)
    {
        var factuur = (await Herken(Bestand(bestand), PaddleFactAttribute.Paddle, Relaties())).Factuur!;

        Assert.Equal((naam, "NL69INGB0123456789", "87654321"), (factuur.Naam, factuur.Iban, factuur.KvkNummer));
    }

    [Fact]
    public async Task Lezen_gebeurt_alleen_als_het_nodig_is()
    {
        var motor = new Tellermotor("Zeilmakerij Poolster B.V.");
        var bekend = new Relatie("POOLSTER", "Poolster", [], KvkNummer: "87654321");
        var logo = Bestand("logo-poolster.pdf");

        // Verkoop (geen leveranciers): het briefpapier is van de administratie zelf.
        Assert.Null((await Herken(logo, motor, null)).Ocr);
        // De leverancier is bekend aan zijn KvK-nummer.
        Assert.Null((await Herken(logo, motor, Relaties(bekend))).Ocr);
        // Geen afbeeldingen, en een factuur met naam en btw-nummer in de tekst.
        Assert.Null((await Herken(FictieveStapel.Pdf(), motor, Relaties())).Ocr);
        Assert.Equal(0, motor.Gelezen);

        Assert.Equal("Zeilmakerij Poolster B.V.", (await Herken(logo, motor, Relaties())).Factuur!.Naam);
        Assert.Equal(1, motor.Gelezen);
    }

    [Fact]
    public async Task Lukt_het_lezen_van_de_afbeelding_niet_dan_blijft_de_tekst_over()
    {
        var logo = Bestand("logo-poolster.pdf");

        var kapot = await Herken(logo, new Tellermotor(null), Relaties());
        Assert.Equal("PS-88", kapot.Factuur!.Factuurnummer);
        Assert.Null(kapot.Ocr);

        // Staat er niets leesbaars in, dan gaan de woorden van de tekst mee: het hoeft geen tweede keer.
        var leeg = await Herken(logo, new Tellermotor(""), Relaties());
        Assert.Equal("PS-88", leeg.Factuur!.Factuurnummer);
        Assert.Equal(PdfTekst.Woorden(logo), leeg.Ocr!.Woorden);
    }

    [Fact]
    public void Losse_stroken_komen_samen_op_hun_plek_en_kleine_beelden_tellen_niet()
    {
        var builder = new PdfDocumentBuilder();
        var pagina = builder.AddPage(PageSize.A4);
        pagina.AddPng(Vlak(SKColors.Red), new PdfRectangle(50, 700, 250, 750));
        pagina.AddPng(Vlak(SKColors.Blue), new PdfRectangle(50, 650, 250, 700));

        var beeld = Briefpapier.Beeld(builder.Build())!;

        Assert.Equal((50, 250, 750), (Math.Round(beeld.Plek.X0), Math.Round(beeld.Plek.X1), Math.Round(beeld.Plek.Y1)));
        Assert.Equal((595, 842), (Math.Round(beeld.Breedte), Math.Round(beeld.Hoogte)));
        using var bitmap = SKBitmap.Decode(beeld.Afbeelding);
        Assert.True(bitmap.GetPixel(bitmap.Width / 2, bitmap.Height / 4) is { Red: > 200, Blue: < 60 });
        Assert.True(bitmap.GetPixel(bitmap.Width / 2, bitmap.Height * 3 / 4) is { Red: < 60, Blue: > 200 });

        var klein = new PdfDocumentBuilder();
        klein.AddPage(PageSize.A4).AddPng(Vlak(SKColors.Red), new PdfRectangle(50, 700, 60, 710));
        Assert.Null(Briefpapier.Beeld(klein.Build()));
        Assert.Null(Briefpapier.Beeld("geen pdf"u8.ToArray()));
        Assert.Null(Briefpapier.Beeld("%PDF-1.7 kapot"u8.ToArray()));
        Assert.Null(Briefpapier.Beeld(FictieveStapel.Pdf()));
    }

    [Fact]
    public void Een_nog_eens_ingepakte_jpeg_is_te_lezen()
    {
        // Het briefpapier zit als tekst (ASCII85) om de JPEG heen in de PDF, zoals sommige pakketten doen.
        var (_, afbeelding, plek) = Assert.Single(OcrLezer.Afbeeldingen(Bestand("briefpapier-noordzicht.pdf")));

        Assert.Equal("jpeg", OcrLezer.Afbeeldingssoort(afbeelding));
        Assert.Equal((0, 0, 595, 842), (plek.X0, plek.Y0, plek.X1, plek.Y1));
    }

    private static byte[] Vlak(SKColor kleur)
    {
        using var bitmap = new SKBitmap(200, 50);
        bitmap.Erase(kleur);
        using var beeld = SKImage.FromBitmap(bitmap);
        return beeld.Encode(SKEncodedImageFormat.Png, 100).ToArray();
    }

    /// <summary>Een motor die telt en altijd deze tekst vindt; zonder tekst mislukt het lezen.</summary>
    private sealed class Tellermotor(string? tekst) : IOcrMotor
    {
        public int Gelezen { get; private set; }

        public Task<OcrUitkomst> LeesAsync(byte[] afbeelding, CancellationToken annulering = default)
        {
            Gelezen++;
            if (tekst is null)
            {
                throw new DocumentException("Niet te lezen.");
            }

            var woorden = tekst.Split(' ', StringSplitOptions.RemoveEmptyEntries).Select((w, i) => new OcrWoord(w, 20 + (i * 130), 20, 120, 30, 95)).ToList();
            return Task.FromResult(new OcrUitkomst(640, 217, woorden));
        }
    }
}
