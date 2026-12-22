namespace Boekerhouden.Documenten.Tests;

/// <summary>
/// Een foto van een bonnetje wordt een scan (grijs, belichting vlak, contrast omhoog) vóór de tekstherkenning: met de
/// verzonnen foto van Bouwmarkt De Hamer, waarop een schaduw over het totaal valt.
/// </summary>
public sealed class FotoverbeteringTests
{
    internal static byte[] Bon() => File.ReadAllBytes(Path.Combine(AppContext.BaseDirectory, "Fictief", "administratie", "foto-bon-bouwmarkt.jpg"));

    [Fact]
    public void Een_foto_wordt_een_jpeg_in_grijstinten_met_wit_papier_en_zwarte_inkt()
    {
        var beter = Fotoverbetering.Verbeter(Bon())!;

        Assert.Equal("jpeg", OcrLezer.Afbeeldingssoort(beter));
        using var beeld = SkiaSharp.SKBitmap.Decode(beter);
        Assert.Equal((1000, 1750), (beeld.Width, beeld.Height));

        // Midden op het papier in de schaduw (onderaan) is het nu wit; een letter van TOTAAL is donker.
        var papier = beeld.GetPixel(500, 1480);
        Assert.True(papier.Red > 235 && papier.Red == papier.Green && papier.Green == papier.Blue, $"papier in de schaduw: {papier}");
        var donkerste = Enumerable.Range(150, 300).Min(x => Enumerable.Range(830, 60).Min(y => beeld.GetPixel(x, y).Red));
        Assert.True(donkerste < 40, $"inkt van het totaal: {donkerste}");
    }

    [Fact]
    public void Geen_afbeelding_blijft_zoals_het_is()
    {
        Assert.Null(Fotoverbetering.Verbeter("geen foto"u8.ToArray()));
        Assert.Null(Fotoverbetering.Verbeter([0xFF, 0xD8, 0xFF, 0xE0, 1, 2, 3]));
    }

    [OcrFact]
    public async Task Met_de_verbetering_leest_de_tekstherkenning_ook_het_totaal_in_de_schaduw()
    {
        var motor = OcrFactAttribute.Tesseract;
        static string Tekst(OcrUitkomst ocr) => string.Join(' ', ocr.Woorden.Where(w => w.Zekerheid > 0).Select(w => w.Tekst));

        var ruw = Tekst(await motor.LeesAsync(Bon()));
        var beter = Tekst(await motor.LeesAsync(Fotoverbetering.Verbeter(Bon())!));

        Assert.DoesNotContain("TOTAAL", ruw, StringComparison.Ordinal);
        Assert.Contains("TOTAAL", beter, StringComparison.Ordinal);
        Assert.Contains("80,15", beter, StringComparison.Ordinal);
        Assert.Contains("13,91", beter, StringComparison.Ordinal);
    }
    [PaddleFact]
    public async Task De_neurale_tekstherkenning_leest_de_bon_ook_in_de_schaduw()
    {
        var motor = PaddleFactAttribute.Paddle;
        var (_, zacht) = Fotoverbetering.VerbeterMetZacht(Bon())!.Value;

        var tekst = string.Join(' ', (await motor.LeesAsync(zacht)).Woorden.Select(w => w.Tekst));

        Assert.Contains("TOTAAL", tekst, StringComparison.Ordinal);
        Assert.Contains("80,15", tekst, StringComparison.Ordinal);
        Assert.Contains("13,91", tekst, StringComparison.Ordinal);
    }

    [PaddleFact]
    public async Task Een_foto_door_de_lezer_bewaart_de_scan_met_de_woorden_van_de_zachte_versie()
    {
        var laag = await new OcrLezer(PaddleFactAttribute.Paddle).LeesAsync(Bon());

        Assert.NotNull(laag);
        Assert.Contains(laag.Woorden, w => w.Tekst == "TOTAAL");
        Assert.NotNull(laag.Pdf);
    }

    [Fact]
    public void De_zachte_versie_heeft_dezelfde_maat_als_de_scan()
    {
        var (scan, zacht) = Fotoverbetering.VerbeterMetZacht(Bon())!.Value;
        using var a = SkiaSharp.SKBitmap.Decode(scan);
        using var b = SkiaSharp.SKBitmap.Decode(zacht);

        Assert.Equal((a.Width, a.Height), (b.Width, b.Height));

        // Zacht: het papier licht maar de grijstinten blijven (geen hard zwart-wit).
        Assert.True(Enumerable.Range(0, 200).Count(i => b.GetPixel(100 + i, 860).Red is > 60 and < 200) > Enumerable.Range(0, 200).Count(i => a.GetPixel(100 + i, 860).Red is > 60 and < 200));
    }

    /// <summary>Een wit vel met regels "tekst" (donkere balkjes) van de gegeven kolommen, om de rij zo veel verschoven.</summary>
    private static void Regels(byte[] vlak, int breedte, int van, int tot, int verschuiving, int elke = 1, int regelafstand = 34)
    {
        for (var (y, n) = (200 + verschuiving, 0); y < 1400; y += regelafstand, n++)
        {
            if (n % elke != 0)
            {
                continue;
            }

            // Woorden: balkjes met een spatie ertussen, de regel niet steeds even lang.
            var eind = tot - ((n * 37) % Math.Max(1, (tot - van) / 3));
            for (var x = van; x < eind; x++)
            {
                if ((x - van) % 50 < 42)
                {
                    for (var r = 0; r < 12; r++)
                    {
                        vlak[((y + r) * breedte) + x] = 30;
                    }
                }
            }
        }
    }

    [Fact]
    public void Een_bon_in_een_ordner_wordt_uitgesneden_met_zijn_bedragen_en_zonder_het_vel_ernaast()
    {
        const int Breedte = 1200, Hoogte = 1600;
        var vlak = Enumerable.Repeat((byte)255, Breedte * Hoogte).ToArray();
        Regels(vlak, Breedte, 300, 640, 0);
        Regels(vlak, Breedte, 760, 830, 0, elke: 2);

        // De rand van de bon, een fractie scheef, en het vel ernaast met eigen regels.
        for (var y = 150; y < 1450; y++)
        {
            var x = 880 + ((y - 150) / 200);
            vlak[(y * Breedte) + x] = vlak[(y * Breedte) + x + 1] = 120;
        }

        Regels(vlak, Breedte, 960, 1180, 17);

        var (van, tot) = Fotoverbetering.Uitsnede(vlak, Breedte, Hoogte);

        Assert.InRange(van, 240, 300);
        Assert.InRange(tot, 830, 960);
    }

    [Fact]
    public void De_kolom_met_bedragen_blijft_ook_als_de_foto_nog_een_fractie_scheef_staat()
    {
        // Links de artikelen, ver rechts de bedragen, vijf pixels hoger (een halve graad over de hele breedte).
        const int Breedte = 1200, Hoogte = 1600;
        var vlak = Enumerable.Repeat((byte)255, Breedte * Hoogte).ToArray();
        Regels(vlak, Breedte, 100, 460, 0);
        Regels(vlak, Breedte, 1040, 1120, -5);

        Assert.Equal((0, Breedte), Fotoverbetering.Uitsnede(vlak, Breedte, Hoogte));
    }

    [Fact]
    public void Een_volle_pagina_wordt_niet_uitgesneden()
    {
        const int Breedte = 1200, Hoogte = 1600;
        var vlak = Enumerable.Repeat((byte)255, Breedte * Hoogte).ToArray();
        Regels(vlak, Breedte, 100, 1100, 0);

        Assert.Equal((0, Breedte), Fotoverbetering.Uitsnede(vlak, Breedte, Hoogte));
    }

    [Fact]
    public void De_totalen_rechts_op_eigen_hoogte_horen_bij_de_factuur_maar_een_vel_ernaast_niet()
    {
        // Links zestien regels, rechts onder die regels de totalen: vrij of op dezelfde hoogte. Geen rand ertussen.
        const int Breedte = 1200, Hoogte = 1600;
        var factuur = Enumerable.Repeat((byte)255, Breedte * Hoogte).ToArray();
        Regels(factuur, Breedte, 100, 460, 0, elke: 3);
        Regels(factuur, Breedte, 900, 1100, 68, elke: 3);
        Assert.Equal((0, Breedte), Fotoverbetering.Uitsnede(factuur, Breedte, Hoogte));

        // Een ander vel heeft een eigen regelafstand: zijn regels lopen door die van de bon heen.
        var ernaast = Enumerable.Repeat((byte)255, Breedte * Hoogte).ToArray();
        Regels(ernaast, Breedte, 200, 700, 0);
        Regels(ernaast, Breedte, 900, 1100, 9, regelafstand: 23);
        Assert.InRange(Fotoverbetering.Uitsnede(ernaast, Breedte, Hoogte).Tot, 700, 900);
    }

    [Theory]
    [InlineData(255, true)]
    [InlineData(120, false)]
    public void Een_nette_scan_wordt_nooit_uitgesneden(byte rand, bool heel)
    {
        // Twee blokken met een gedrukte lijn ertussen (briefpapier met een zijbalk): op een scan is dat één vel, op een foto
        // (donker langs de randen) kan het de rand van een ander vel zijn.
        const int Breedte = 1400, Hoogte = 1800;
        var vlak = Enumerable.Repeat((byte)255, Breedte * Hoogte).ToArray();
        Regels(vlak, Breedte, 200, 640, 0);
        Regels(vlak, Breedte, 1000, 1200, 15);
        for (var y = 0; y < Hoogte; y++)
        {
            for (var x = 0; x < Breedte; x++)
            {
                if (x is 840 or 841 && y is > 100 and < 1700)
                {
                    vlak[(y * Breedte) + x] = 100;
                }
                else if (x < 12 || x >= Breedte - 12 || y < 12 || y >= Hoogte - 12)
                {
                    vlak[(y * Breedte) + x] = rand;
                }
            }
        }

        using var beeld = new SkiaSharp.SKBitmap(new SkiaSharp.SKImageInfo(Breedte, Hoogte, SkiaSharp.SKColorType.Gray8, SkiaSharp.SKAlphaType.Opaque));
        System.Runtime.InteropServices.Marshal.Copy(vlak, 0, beeld.GetPixels(), vlak.Length);
        using var png = SkiaSharp.SKImage.FromBitmap(beeld).Encode(SkiaSharp.SKEncodedImageFormat.Png, 100);
        using var scan = SkiaSharp.SKBitmap.Decode(Fotoverbetering.Verbeter(png.ToArray()));

        Assert.Equal(heel, scan.Width == Breedte);
    }

    [Fact]
    public void Een_ring_van_de_ordner_verdwijnt_en_de_tekst_blijft()
    {
        const int Breedte = 1200, Hoogte = 1600;
        var vlak = Enumerable.Repeat((byte)255, Breedte * Hoogte).ToArray();
        Regels(vlak, Breedte, 500, 1000, 0);

        // Een halve ring van 18 pixels dik links van de tekst.
        for (var y = 0; y < Hoogte; y++)
        {
            for (var x = 0; x < 450; x++)
            {
                var afstand = Math.Sqrt(Math.Pow(x - 220, 2) + Math.Pow((y - 700) * 1.6, 2));
                if (y < 700 && afstand is > 180 and < 198)
                {
                    vlak[(y * Breedte) + x] = 25;
                }
            }
        }

        int Tekst() => Enumerable.Range(0, Hoogte).Sum(y => Enumerable.Range(500, 500).Count(x => vlak[(y * Breedte) + x] < 100));
        var tekst = Tekst();
        Fotoverbetering.WisDik(vlak, Breedte, Hoogte);

        Assert.DoesNotContain(Enumerable.Range(0, Hoogte).SelectMany(y => Enumerable.Range(0, 450).Select(x => vlak[(y * Breedte) + x])), p => p < 200);
        Assert.Equal(tekst, Tekst());
    }

    [Fact]
    public void Een_klein_bestand_met_een_enorm_beeld_wordt_niet_uitgepakt()
    {
        // Een PNG van 40.000 x 40.000 pixels (1,6 gigapixel) in een paar honderd bytes: alleen de kop wordt gelezen.
        var png = Png(40_000, 40_000);
        Assert.True(png.Length < 1_000);
        var voor = GC.GetTotalMemory(forceFullCollection: true);
        Assert.Null(Fotoverbetering.Verbeter(png));
        Assert.True(GC.GetTotalMemory(forceFullCollection: false) - voor < 100_000_000);
        Assert.False(Afbeeldingsgrens.Past(new SkiaSharp.SKImageInfo(40_000, 40_000)));
        Assert.True(Afbeeldingsgrens.Past(new SkiaSharp.SKImageInfo(8_000, 6_000)));
    }

    private static uint Crc32(byte[] gegevens)
    {
        var crc = 0xFFFFFFFFu;
        foreach (var b in gegevens)
        {
            crc ^= b;
            for (var k = 0; k < 8; k++)
            {
                crc = (crc & 1) != 0 ? (crc >> 1) ^ 0xEDB88320u : crc >> 1;
            }
        }

        return ~crc;
    }

    /// <summary>Een PNG met alleen een kop (IHDR) en een leeg gegevensblok.</summary>
    private static byte[] Png(int breedte, int hoogte)
    {
        static byte[] Blok(string soort, byte[] inhoud)
        {
            var type = System.Text.Encoding.ASCII.GetBytes(soort);
            var uit = new List<byte>();
            uit.AddRange(BitConverter.GetBytes(System.Buffers.Binary.BinaryPrimitives.ReverseEndianness(inhoud.Length)));
            uit.AddRange(type);
            uit.AddRange(inhoud);
            var crc = Crc32([.. type, .. inhoud]);
            uit.AddRange(BitConverter.GetBytes(System.Buffers.Binary.BinaryPrimitives.ReverseEndianness(crc)));
            return [.. uit];
        }

        var kop = new byte[13];
        System.Buffers.Binary.BinaryPrimitives.WriteInt32BigEndian(kop, breedte);
        System.Buffers.Binary.BinaryPrimitives.WriteInt32BigEndian(kop.AsSpan(4), hoogte);
        kop[8] = 8; // 8 bits per kanaal
        kop[9] = 2; // RGB
        return [137, 80, 78, 71, 13, 10, 26, 10, .. Blok("IHDR", kop), .. Blok("IDAT", [0x78, 0x9C, 0x03, 0x00, 0x00, 0x00, 0x00, 0x01]), .. Blok("IEND", [])];
    }
}
