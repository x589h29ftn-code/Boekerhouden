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

        var herkend = await new PdfFactuurHerkenner(EigenGegevens.Geen).HerkenAsync(new MemoryStream(pdf), "factuur.pdf");
        Assert.Equal(Zichtbaar, herkend!.Iban);
        Assert.Null(herkend.AndereIbans);
        Assert.Equal([Verstopt], herkend.VerborgenIbans);
    }

    [Fact]
    public async Task Hetzelfde_iban_ook_verborgen_is_geen_signaal()
    {
        var pdf = Bouw(pagina => pagina.Regel(800, $"IBAN {Zichtbaar}").Verborgen(700, $"IBAN {Zichtbaar}"));

        var herkend = await new PdfFactuurHerkenner(EigenGegevens.Geen).HerkenAsync(new MemoryStream(pdf), "factuur.pdf");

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

        public Pagina Klein(double y, string tekst)
        {
            pagina.AddText(tekst, 0.5, new PdfPoint(40, y), font);
            return this;
        }
    }
}
