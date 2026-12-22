using Boekerhouden.Boekhouding.Herkenning;
using UglyToad.PdfPig.Content;
using UglyToad.PdfPig.Core;
using UglyToad.PdfPig.Fonts.Standard14Fonts;
using UglyToad.PdfPig.Writer;

namespace Boekerhouden.Documenten.Tests;

/// <summary>
/// Verborgen tekst in een PDF (beveiliging §4.14): een factuur kan onder het zichtbare IBAN een ander verstoppen
/// (onzichtbaar, piepklein of buiten de pagina). Dat telt niet mee voor de herkenning en valt op; een scan met alleen
/// een onzichtbare OCR-laag leest gewoon.
/// </summary>
public sealed class VerborgenTekstTests
{
    private const string Zichtbaar = "NL20INGB0001234567";
    private const string Verstopt = "NL44RABO0123456789";

    public enum Verstopping
    {
        Onzichtbaar,
        Piepklein,
        BuitenDePagina,
    }

    [Theory]
    [InlineData(Verstopping.Onzichtbaar)]
    [InlineData(Verstopping.Piepklein)]
    [InlineData(Verstopping.BuitenDePagina)]
    public async Task Een_verstopt_iban_telt_niet_mee_en_valt_op(Verstopping hoe)
    {
        var pdf = Factuur(hoe);

        var gelezen = PdfTekst.Lees(pdf);
        Assert.Contains(Zichtbaar, gelezen.Tekst, StringComparison.Ordinal);
        Assert.DoesNotContain(Verstopt, gelezen.Tekst, StringComparison.Ordinal);
        Assert.Contains(Verstopt, gelezen.Verborgen, StringComparison.Ordinal);
        Assert.DoesNotContain(PdfTekst.Woorden(pdf), w => w.Tekst.Contains("RABO", StringComparison.Ordinal));

        var herkend = await new PdfFactuurHerkenner(EigenGegevens.Geen, new DirecteLezer()).HerkenAsync(new MemoryStream(pdf), "factuur.pdf");
        Assert.Equal(Zichtbaar, herkend!.Iban);
        Assert.Null(herkend.AndereIbans);
        Assert.Equal([Verstopt], herkend.VerborgenIbans);
    }

    [Fact]
    public async Task Hetzelfde_iban_ook_verborgen_is_geen_signaal()
    {
        var pdf = Bouw(pagina => pagina.Regel(800, $"IBAN {Zichtbaar}").Verborgen(700, $"IBAN {Zichtbaar}"));

        var herkend = await new PdfFactuurHerkenner(EigenGegevens.Geen, new DirecteLezer()).HerkenAsync(new MemoryStream(pdf), "factuur.pdf");

        Assert.Equal(Zichtbaar, herkend!.Iban);
        Assert.Null(herkend.VerborgenIbans);
    }

    [Fact]
    public void Een_scan_met_alleen_een_onzichtbare_ocr_laag_leest_gewoon()
    {
        var pdf = Bouw(pagina => pagina.Verborgen(800, "Belnet B.V.").Verborgen(786, $"IBAN {Zichtbaar}"));

        var gelezen = PdfTekst.Lees(pdf);

        Assert.False(gelezen.IsScan);
        Assert.Contains(Zichtbaar, gelezen.Tekst, StringComparison.Ordinal);
        Assert.Equal("", gelezen.Verborgen);
    }

    [Fact]
    public void Een_scan_met_een_ocr_laag_en_een_zichtbaar_stempel_verliest_zijn_tekst_niet()
    {
        var pdf = Bouw(pagina => pagina.Beeld().Regel(20, "Gescand door kantoor")
            .Verborgen(800, "Belnet B.V. Laan 1 1234 AB Voorbeeld").Verborgen(786, $"IBAN {Zichtbaar}").Verborgen(772, "Totaal inclusief btw EUR 24,99"));

        var gelezen = PdfTekst.Lees(pdf);

        Assert.Contains(Zichtbaar, gelezen.Tekst, StringComparison.Ordinal);
        Assert.Contains("24,99", gelezen.Tekst, StringComparison.Ordinal);
        Assert.Equal("", gelezen.Verborgen);
    }

    /// <summary>
    /// Een liggende pagina (Rotate 90) en een bijgesneden pagina (CropBox niet op 0,0): de plek van een woord telt vanaf de
    /// pagina zoals je hem ziet. Tekst rechts of onderaan mag niet als "buiten de pagina" wegvallen.
    /// </summary>
    [Theory]
    [InlineData("/MediaBox [0 0 595 842] /Rotate 90", "BT /F1 10 Tf 0 1 -1 0 100 50 Tm (Links) Tj ET BT /F1 10 Tf 0 1 -1 0 100 750 Tm (Rechts) Tj ET")]
    [InlineData("/MediaBox [0 0 595 842] /Rotate 270", "BT /F1 10 Tf 0 -1 1 0 100 800 Tm (Links) Tj ET BT /F1 10 Tf 0 -1 1 0 100 60 Tm (Rechts) Tj ET")]
    [InlineData("/MediaBox [0 0 1000 1200] /CropBox [300 300 895 1142]", "BT /F1 10 Tf 320 320 Td (Links) Tj ET BT /F1 10 Tf 800 1100 Td (Rechts) Tj ET BT /F1 10 Tf 50 50 Td (Buiten) Tj ET")]
    public void Op_een_gedraaide_of_bijgesneden_pagina_blijft_alle_zichtbare_tekst(string pagina, string inhoud)
    {
        var gelezen = PdfTekst.Lees(Rauw(pagina, inhoud));

        Assert.Contains("Links", gelezen.Tekst, StringComparison.Ordinal);
        Assert.Contains("Rechts", gelezen.Tekst, StringComparison.Ordinal);
        Assert.DoesNotContain("Buiten", gelezen.Tekst, StringComparison.Ordinal);
    }

    /// <summary>Een PDF met de hand, voor paginavormen die de bouwer niet kan maken.</summary>
    private static byte[] Rauw(string pagina, string inhoud)
    {
        string[] objecten =
        [
            "<< /Type /Catalog /Pages 2 0 R >>",
            "<< /Type /Pages /Kids [3 0 R] /Count 1 >>",
            $"<< /Type /Page /Parent 2 0 R {pagina} /Contents 4 0 R /Resources << /Font << /F1 5 0 R >> >> >>",
            $"<< /Length {inhoud.Length} >>\nstream\n{inhoud}\nendstream",
            "<< /Type /Font /Subtype /Type1 /BaseFont /Helvetica >>",
        ];
        var pdf = new System.Text.StringBuilder("%PDF-1.4\n");
        var plekken = new List<int>();
        for (var i = 0; i < objecten.Length; i++)
        {
            plekken.Add(pdf.Length);
            pdf.Append(System.Globalization.CultureInfo.InvariantCulture, $"{i + 1} 0 obj\n{objecten[i]}\nendobj\n");
        }

        var tabel = pdf.Length;
        pdf.Append(System.Globalization.CultureInfo.InvariantCulture, $"xref\n0 {objecten.Length + 1}\n0000000000 65535 f \n");
        plekken.ForEach(plek => pdf.Append(System.Globalization.CultureInfo.InvariantCulture, $"{plek:0000000000} 00000 n \n"));
        pdf.Append(System.Globalization.CultureInfo.InvariantCulture, $"trailer << /Size {objecten.Length + 1} /Root 1 0 R >>\nstartxref\n{tabel}\n%%EOF");
        return System.Text.Encoding.Latin1.GetBytes(pdf.ToString());
    }

    private static byte[] Factuur(Verstopping hoe) => Bouw(pagina =>
    {
        pagina.Regel(800, "Belnet B.V.").Regel(786, $"IBAN {Zichtbaar}").Regel(772, "Factuurnummer: B-1").Regel(758, "Totaal: EUR 24,99");
        _ = hoe switch
        {
            Verstopping.Onzichtbaar => pagina.Verborgen(700, $"IBAN {Verstopt}"),
            Verstopping.Piepklein => pagina.Klein(700, $"IBAN {Verstopt}"),
            _ => pagina.Regel(700, $"IBAN {Verstopt}", x: 700),
        };
    });

    private static byte[] Bouw(Action<Pagina> vul)
    {
        var builder = new PdfDocumentBuilder();
        var pagina = new Pagina(builder.AddPage(PageSize.A4), builder.AddStandard14Font(Standard14Font.Helvetica));
        vul(pagina);
        return builder.Build();
    }

    private sealed class Pagina(PdfPageBuilder pagina, PdfDocumentBuilder.AddedFont font)
    {
        public Pagina Regel(double y, string tekst, double x = 40)
        {
            pagina.AddText(tekst, 10, new PdfPoint(x, y), font);
            return this;
        }

        public Pagina Verborgen(double y, string tekst)
        {
            pagina.SetTextRenderingMode(TextRenderingMode.Neither);
            pagina.AddText(tekst, 10, new PdfPoint(40, y), font);
            pagina.SetTextRenderingMode(TextRenderingMode.Fill);
            return this;
        }

        /// <summary>Een beeld over de hele pagina, zoals een scan.</summary>
        public Pagina Beeld()
        {
            pagina.AddPng(Convert.FromBase64String("iVBORw0KGgoAAAANSUhEUgAAAAEAAAABCAYAAAAfFcSJAAAADUlEQVR42mP8z8BQDwAEhQGAhKmMIQAAAABJRU5ErkJggg=="), new PdfRectangle(0, 0, 595, 842));
            return this;
        }

        public Pagina Klein(double y, string tekst)
        {
            pagina.AddText(tekst, 0.5, new PdfPoint(40, y), font);
            return this;
        }
    }
}
