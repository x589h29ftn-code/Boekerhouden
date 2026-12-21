using Boekerhouden.Boekhouding.Herkenning;
using UglyToad.PdfPig.Content;
using UglyToad.PdfPig.Core;
using UglyToad.PdfPig.Writer;

namespace Boekerhouden.Documenten.Tests;

/// <summary>Tekstherkenning (OCR) van scans en foto's, met de verzonnen scan van Kantoorvakhandel Pen.</summary>
public sealed class OcrTests
{
    internal static byte[] Scan() => File.ReadAllBytes(Path.Combine(AppContext.BaseDirectory, "Fictief", "administratie", "scan-kantoorvakhandel.png"));

    /// <summary>Een "gescande" PDF: alleen de afbeelding, geen tekstlaag.</summary>
    internal static byte[] GescandePdf()
    {
        var builder = new PdfDocumentBuilder();
        var pagina = builder.AddPage(PageSize.A4);
        pagina.AddPng(Scan(), new PdfRectangle(0, 0, 595, 842));
        return builder.Build();
    }

    [Fact]
    public void Uitvoer_van_tesseract_lezen()
    {
        const string tsv = "level\tpage_num\tblock_num\tpar_num\tline_num\tword_num\tleft\ttop\twidth\theight\tconf\ttext\n"
            + "1\t1\t0\t0\t0\t0\t0\t0\t1240\t1754\t-1\t\n"
            + "5\t1\t1\t1\t1\t1\t90\t460\t220\t30\t96.5\tFactuurnummer:\n"
            + "5\t1\t1\t1\t1\t2\t330\t460\t200\t30\t91\tKV-2026-0815\n";

        var uitkomst = TesseractOcr.LeesTsv(tsv);

        Assert.Equal((1240, 1754), (uitkomst.Breedte, uitkomst.Hoogte));
        Assert.Equal(new OcrWoord("KV-2026-0815", 330, 460, 200, 30, 91), uitkomst.Woorden[1]);
    }

    [Fact]
    public void Van_twee_leesstanden_wint_die_met_de_meeste_bedragen()
    {
        static OcrWoord W(string tekst, double zekerheid = 90) => new(tekst, 0, 0, 10, 10, zekerheid);
        var zonderKolom = new OcrUitkomst(100, 100, [W("Kipfilet"), W("500g"), W("Tomaten"), W("tros"), W("TOTAAL"), W("Bedankt"), W("tot"), W("ziens")]);
        var metKolom = new OcrUitkomst(100, 100, [W("Kipfilet"), W("6,49"), W("Tomaten"), W("2,15"), W("TOTAAL"), W("1.021,44")]);

        Assert.True(TesseractOcr.Kwaliteit(metKolom) > TesseractOcr.Kwaliteit(zonderKolom));

        // Een bedrag waar de tekstherkenning niet zeker van is, telt niet.
        Assert.True(TesseractOcr.Kwaliteit(new OcrUitkomst(100, 100, [W("6,49", 10)])) < TesseractOcr.Kwaliteit(new OcrUitkomst(100, 100, [W("TOTAAL")])));
    }

    [Fact]
    public void Pixels_worden_pdf_punten_op_de_plek_van_de_afbeelding()
    {
        var ocr = new OcrUitkomst(1000, 2000, [new OcrWoord("Totaal", 100, 200, 300, 50, 90), new OcrWoord("ruis", 0, 0, 1, 1, -1)]);

        var woord = Assert.Single(OcrLezer.NaarPunten(2, ocr, new PdfPlek(2, 50, 100, 550, 1100)));

        // x: 50 + 100 × 0,5; y (van onder): 1100 − (200 + 50) × 0,5.
        Assert.Equal(new Tekstwoord(2, "Totaal", 100, 975, 250, 1000), woord);
    }

    [Theory]
    [InlineData(new byte[] { 0xFF, 0xD8, 0xFF, 0xE0 }, "jpeg")]
    [InlineData(new byte[] { 0x89, 0x50, 0x4E, 0x47, 0x0D }, "png")]
    [InlineData(new byte[] { 0x25, 0x50, 0x44, 0x46 }, null)]
    public void Afbeelding_op_inhoud_herkennen(byte[] inhoud, string? soort) => Assert.Equal(soort, OcrLezer.Afbeeldingssoort(inhoud));

    [OcrFact]
    public async Task Foto_van_een_factuur_wordt_herkend_en_een_pdf()
    {
        var resultaat = await Factuurherkenning.Standaard(EigenGegevens.Geen, ocr: new OcrLezer(OcrFactAttribute.Tesseract))
            .HerkenAsync(new MemoryStream(Scan()), "bon.png", "image/png");

        var f = resultaat.Factuur!;
        Assert.Equal(Herkenningsbron.Ocr, f.Bron);
        Assert.Equal(("Kantoorvakhandel Pen B.V.", "KV-2026-0815", new DateOnly(2026, 5, 12)), (f.Naam, f.Factuurnummer, f.Factuurdatum));
        Assert.Equal((400m, 84m, 484m), (f.TotaalExclusief, f.TotaalBtw, f.TotaalInclusief));
        Assert.Equal(("NL20INGB0001234567", "NL800000006B01"), (f.Iban, f.BtwNummer));
        Assert.NotNull(resultaat.Ocr!.Pdf);
        Assert.Contains("Bureaustoel", string.Join(" ", PdfTekst.InGebied(resultaat.Ocr.Woorden, 1, 40, 0, 400, 842)), StringComparison.Ordinal);
    }

    [OcrFact]
    public async Task Gescande_pdf_zonder_tekst_gaat_door_de_ocr()
    {
        var resultaat = await Factuurherkenning.Standaard(EigenGegevens.Geen, ocr: new OcrLezer(OcrFactAttribute.Tesseract))
            .HerkenAsync(new MemoryStream(GescandePdf()), "scan.pdf", "application/pdf");

        Assert.Equal(("KV-2026-0815", 484m), (resultaat.Factuur!.Factuurnummer, resultaat.Factuur.TotaalInclusief));
        Assert.Null(resultaat.Ocr!.Pdf);
        var totaal = Assert.Single(PdfTekst.Zoek(resultaat.Ocr.Woorden, new Dictionary<string, IReadOnlyList<string>> { ["totaal"] = Tekstvormen.Bedrag(484m) })["totaal"]);
        Assert.InRange(totaal.X0, 400, 595);
    }

    [OcrFact]
    public async Task Vier_scans_tegelijk_blijven_snel()
    {
        var lezer = new OcrLezer(OcrFactAttribute.Tesseract);
        var klok = System.Diagnostics.Stopwatch.StartNew();

        var lagen = await Task.WhenAll(Enumerable.Range(0, 4).Select(_ => lezer.LeesAsync(Scan())));

        Assert.All(lagen, l => Assert.Contains(l!.Woorden, w => w.Tekst == "KV-2026-0815"));
        Assert.True(klok.Elapsed < TimeSpan.FromSeconds(60), $"Vier scans duurden {klok.Elapsed.TotalSeconds:0} seconden.");
    }

    [Fact]
    public async Task Zonder_ocr_blijft_een_foto_liggen_met_een_melding()
    {
        var resultaat = await Factuurherkenning.Standaard(EigenGegevens.Geen).HerkenAsync(new MemoryStream(Scan()), "bon.png", "image/png");

        Assert.Null(resultaat.Factuur);
        Assert.Contains("tekstherkenning (Tesseract)", resultaat.Melding, StringComparison.Ordinal);
    }

    [Fact]
    public async Task Een_uitgestelde_motor_laadt_pas_bij_de_eerste_scan_en_dan_een_keer()
    {
        var geladen = 0;
        var motor = new NepMotor(zacht: true);
        using var uitgesteld = new UitgesteldeOcr(() =>
        {
            Interlocked.Increment(ref geladen);
            Thread.Sleep(50);
            return motor;
        });
        Assert.False(uitgesteld.Geladen);

        // Tegelijk: toch één keer geladen.
        var uitkomsten = await Task.WhenAll(Enumerable.Range(0, 8).Select(_ => Task.Run(() => uitgesteld.LeesAsync([1, 2, 3]))));

        Assert.Equal((1, 8), (geladen, motor.Gelezen));
        Assert.All(uitkomsten, u => Assert.Equal(7, u.Breedte));
        Assert.True(uitgesteld.Geladen);
        Assert.True(uitgesteld.LeestZacht);
        Assert.Equal(1, geladen);
    }

    [Fact]
    public async Task Een_uitgestelde_motor_neemt_de_eerste_die_er_is_en_ruimt_hem_op()
    {
        var tweede = new NepMotor(zacht: false);
        var derde = 0;
        var uitgesteld = new UitgesteldeOcr(() => null, () => tweede, () =>
        {
            derde++;
            return new NepMotor(zacht: true);
        });

        // Welke motor het wordt, bepaalt of hij de zachte foto wil: dus die laadt al bij die vraag.
        Assert.False(uitgesteld.LeestZacht);
        await uitgesteld.LeesAsync([1]);
        Assert.Equal((1, 0), (tweede.Gelezen, derde));

        uitgesteld.Dispose();
        uitgesteld.Dispose();
        Assert.True(tweede.Opgeruimd);
        await Assert.ThrowsAsync<ObjectDisposedException>(() => uitgesteld.LeesAsync([1]));
    }

    [Fact]
    public async Task Een_uitgestelde_motor_geeft_ook_de_ligging_en_de_regelhoogte_door()
    {
        // Zonder doorgeven zou de standaard uit de interface gelden: geen ligging, en een foto op zijn kant blijft onleesbaar.
        var motor = new NepMotor(true);
        using var uitgesteld = new UitgesteldeOcr(() => motor);

        Assert.Equal(12, (await uitgesteld.LiggingAsync([1]))!.Hoek);
        await uitgesteld.LeesAsync([1], 31, CancellationToken.None);
        Assert.Equal(31, motor.Regelhoogte);
    }

    [Fact]
    public async Task Zonder_motor_geeft_een_uitgestelde_motor_een_melding()
    {
        using var uitgesteld = new UitgesteldeOcr(() => null);

        var fout = await Assert.ThrowsAsync<DocumentException>(() => uitgesteld.LeesAsync([1]));
        Assert.Equal("De tekstherkenning (OCR) kon niet starten.", fout.Message);

        // Als bij een scan die de motor niet kan lezen: de herkenning geeft de melding, de factuur blijft liggen.
        var resultaat = await Factuurherkenning.Standaard(EigenGegevens.Geen, ocr: new OcrLezer(uitgesteld)).HerkenAsync(new MemoryStream(Scan()), "bon.png", "image/png");
        Assert.Equal((null, fout.Message), (resultaat.Factuur, resultaat.Melding));
    }

    [Fact]
    public void Modellen_van_paddleocr_zoeken_zonder_ze_te_laden()
    {
        var leeg = Directory.CreateTempSubdirectory("geen-modellen").FullName;
        try
        {
            Assert.False(PaddleOcr.ModellenAanwezig(leeg));
            Assert.Null(PaddleOcr.Zoek(leeg));
        }
        finally
        {
            Directory.Delete(leeg);
        }
    }

    private sealed class NepMotor(bool zacht) : IOcrMotor, IDisposable
    {
        private int gelezen;

        public int Gelezen => gelezen;

        public bool Opgeruimd { get; private set; }

        public bool LeestZacht => zacht;

        public Task<OcrUitkomst> LeesAsync(byte[] afbeelding, CancellationToken annulering = default)
        {
            Interlocked.Increment(ref gelezen);
            return Task.FromResult(new OcrUitkomst(7, 7, []));
        }

        public double Regelhoogte { get; private set; }

        public Task<OcrUitkomst> LeesAsync(byte[] afbeelding, double regelhoogte, CancellationToken annulering)
        {
            Regelhoogte = regelhoogte;
            return LeesAsync(afbeelding, annulering);
        }

        public Task<Tekstligging?> LiggingAsync(byte[] foto, CancellationToken annulering = default) => Task.FromResult<Tekstligging?>(new(12, [], 0.02));

        public void Dispose() => Opgeruimd = true;
    }
}
