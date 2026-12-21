using SkiaSharp;

namespace Boekerhouden.Documenten.Tests;

/// <summary>
/// Een foto van een bon die op zijn kant, ondersteboven, scheef of van veraf is genomen: de ligging van de tekst wordt
/// gemeten, en daarmee wordt de foto rechtgezet en bijgesneden. Met de verzonnen foto van Bouwmarkt De Hamer.
/// </summary>
public sealed class TekstliggingTests
{
    /// <summary>Regels tekst als vakken (vier hoekpunten), het geheel gedraaid om het midden van een foto van 1000 x 1400.</summary>
    private static List<IReadOnlyList<(double X, double Y)>> Vakken(double graden, int aantal = 12, int lengte = 400)
    {
        var (sin, cos) = Math.SinCos(graden * Math.PI / 180);
        (double, double) Draai(double x, double y) => (500 + ((x - 500) * cos) - ((y - 700) * sin), 700 + ((x - 500) * sin) + ((y - 700) * cos));
        return [.. Enumerable.Range(0, aantal).Select(n =>
        {
            var (x, y, l) = (300.0, 400.0 + (n * 50), lengte - (n % 3 * 60));
            return (IReadOnlyList<(double X, double Y)>)[Draai(x, y), Draai(x + l, y), Draai(x + l, y + 30), Draai(x, y + 30)];
        })];
    }

    [Theory]
    [InlineData(0)]
    [InlineData(-3)]
    [InlineData(25)]
    [InlineData(-40)]
    [InlineData(88)]
    public void De_hoek_is_de_richting_van_de_regels(double graden)
    {
        var ligging = Tekstligging.Uit(Vakken(graden), 1000, 1400)!;

        Assert.Equal(graden, ligging.Hoek, 1);
        Assert.Equal(30.0 / 1400, ligging.Regelhoogte, 4);
    }

    [Fact]
    public void Losse_stukjes_zoals_bedragen_tellen_niet_mee_voor_de_richting()
    {
        // Naast de regels een kolom met korte vakken die hoger dan breed zijn.
        var vakken = Vakken(12);
        vakken.AddRange(Enumerable.Range(0, 20).Select(n => (IReadOnlyList<(double X, double Y)>)[(800, 100 + (n * 50)), (825, 100 + (n * 50)), (825, 130 + (n * 50)), (800, 130 + (n * 50))]));

        Assert.Equal(12, Tekstligging.Uit(vakken, 1000, 1400)!.Hoek, 1);
    }

    [Fact]
    public void Te_weinig_regels_of_alle_kanten_op_geeft_geen_ligging()
    {
        Assert.Null(Tekstligging.Uit(Vakken(20, aantal: 2), 1000, 1400));
        Assert.Null(Tekstligging.Uit([.. Vakken(0), .. Vakken(90)], 1000, 1400));
        Assert.Null(Tekstligging.Uit([], 1000, 1400));
    }

    [Fact]
    public void Omgekeerd_is_een_halve_slag_verder()
    {
        Assert.Equal(-91, new Tekstligging(89, [], 0.02).Omgekeerd.Hoek);
        Assert.Equal(178, new Tekstligging(-2, [], 0.02).Omgekeerd.Hoek);
    }

    private static byte[] Foto(int breedte, int hoogte, Action<SKCanvas> teken)
    {
        using var beeld = new SKBitmap(breedte, hoogte);
        using (var canvas = new SKCanvas(beeld))
        {
            teken(canvas);
        }

        using var jpeg = SKImage.FromBitmap(beeld).Encode(SKEncodedImageFormat.Jpeg, 92);
        return jpeg.ToArray();
    }

    /// <summary>De verzonnen bon, een deel van de maat, in een grotere foto op een tafel, zoveel graden gedraaid.</summary>
    private static byte[] BonOpTafel(int breedte, int hoogte, float graden, float schaal)
    {
        using var bon = SKBitmap.Decode(FotoverbeteringTests.Bon());
        return Foto(breedte, hoogte, canvas =>
        {
            canvas.Clear(new SKColor(120, 98, 76));
            canvas.Translate(breedte / 2f, hoogte / 2f);
            canvas.RotateDegrees(graden);
            canvas.Scale(schaal);
            using var beeld = SKImage.FromBitmap(bon);
            canvas.DrawImage(beeld, -bon.Width / 2f, -bon.Height / 2f, new SKSamplingOptions(SKFilterMode.Linear, SKMipmapMode.Linear));
        });
    }

    [Fact]
    public void Een_foto_op_zijn_kant_wordt_een_kwartslag_gedraaid()
    {
        // Regels in de lengterichting van een liggende foto: van onder naar boven gelezen (-90 graden).
        var ligging = new Tekstligging(-90, [(0.1, 0.1), (0.9, 0.1), (0.9, 0.9), (0.1, 0.9)], 0.02);
        var scan = Fotoverbetering.Scan(BonOpTafel(1750, 1000, -90, 1), ligging)!;
        using var beeld = SKBitmap.Decode(scan.Beeld);

        Assert.Equal((1000, 1750), (beeld.Width, beeld.Height));
        Assert.Equal(35, scan.Regelhoogte, 1);
        var donkerste = Enumerable.Range(150, 300).Min(x => Enumerable.Range(830, 60).Min(y => beeld.GetPixel(x, y).Red));
        Assert.True(donkerste < 40, $"het totaal staat weer op zijn plek: {donkerste}");
    }

    [Fact]
    public void Een_bon_van_veraf_wordt_bijgesneden_en_een_bon_die_de_foto_vult_blijft_heel()
    {
        var veraf = Fotoverbetering.Scan(BonOpTafel(3000, 4000, 0, 0.8f), new Tekstligging(0, [(0.4, 0.35), (0.6, 0.65)], 0.01))!;
        using var klein = SKBitmap.Decode(veraf.Beeld);
        Assert.InRange(klein.Width, 700, 1000);
        Assert.InRange(klein.Height, 1390, 1500);

        var vol = Fotoverbetering.Scan(BonOpTafel(1000, 1750, 0, 1), new Tekstligging(0, [(0.1, 0.1), (0.9, 0.9)], 0.02))!;
        using var heel = SKBitmap.Decode(vol.Beeld);
        Assert.Equal((1000, 1750), (heel.Width, heel.Height));
    }

    [Fact]
    public void Het_voorbeeld_is_klein_en_geen_afbeelding_geeft_geen_voorbeeld()
    {
        using var beeld = SKBitmap.Decode(Fotoverbetering.Voorbeeld(BonOpTafel(3000, 4000, 0, 2)));
        Assert.Equal((720, 960), (beeld.Width, beeld.Height));
        Assert.Null(Fotoverbetering.Voorbeeld("geen foto"u8.ToArray()));
        Assert.Null(Fotoverbetering.Scan("geen foto"u8.ToArray(), null));
    }

    [PaddleTheory]
    [InlineData(90, 0.9)]
    [InlineData(-90, 0.9)]
    [InlineData(180, 0.9)]
    [InlineData(-32, 0.8)]
    [InlineData(4, 0.5)]
    public async Task Een_bon_wordt_in_elke_stand_gelezen(int graden, double schaal)
    {
        var laag = await new OcrLezer(PaddleFactAttribute.Paddle).LeesAsync(BonOpTafel(1800, 2100, graden, (float)schaal));

        var tekst = string.Join('\n', PdfTekst.Regels(laag!.Woorden));
        Assert.Contains("80,15", tekst, StringComparison.Ordinal);
        Assert.Contains("13,91", tekst, StringComparison.Ordinal);
        Assert.Contains("TOTAAL", tekst, StringComparison.Ordinal);
    }

    [Fact]
    public async Task Een_motor_die_ondersteboven_leest_krijgt_de_foto_omgekeerd()
    {
        var motor = new Kopstand();
        var laag = await new OcrLezer(motor).LeesAsync(BonOpTafel(1000, 1750, 0, 1));

        Assert.Equal(2, motor.Gelezen.Count);
        Assert.Equal("goed", Assert.Single(laag!.Woorden).Tekst);

        // De tweede keer staat hetzelfde beeld op zijn kop: de donkere kop van de bon zit nu onderaan.
        Assert.NotEqual(motor.Gelezen[0], motor.Gelezen[1]);
    }

    /// <summary>Leest de eerste keer op zijn kop en de tweede keer goed.</summary>
    private sealed class Kopstand : IOcrMotor
    {
        public List<byte[]> Gelezen { get; } = [];

        public Task<OcrUitkomst> LeesAsync(byte[] afbeelding, CancellationToken annulering = default)
        {
            Gelezen.Add(afbeelding);
            return Task.FromResult(new OcrUitkomst(1000, 1750, [new OcrWoord(Gelezen.Count == 1 ? "fout" : "goed", 10, 10, 100, 30, 99)], Ondersteboven: Gelezen.Count == 1));
        }

        public Task<Tekstligging?> LiggingAsync(byte[] foto, CancellationToken annulering = default) =>
            Task.FromResult<Tekstligging?>(new Tekstligging(0, [(0.1, 0.1), (0.9, 0.9)], 0.02));
    }
}
