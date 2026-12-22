using Boekerhouden.Boekhouding.Activa;

namespace Boekerhouden.Documenten;

/// <summary>De gelezen tekst van één gescande pagina van een stapel; geen woorden als de pagina niet te lezen is.</summary>
public sealed record Stapelscan(int Pagina, IReadOnlyList<Tekstwoord> Woorden);

/// <summary>
/// Alles waarvoor een bestand van buiten echt geopend wordt: PDF, scan, foto en Excel. De app zelf opent zo'n bestand
/// nooit; <see cref="Leesproces"/> doet dat in een apart, afgeschermd proces en geeft alleen de uitkomst terug (woorden
/// met hun plek, losse PDF's). <see cref="DirecteLezer"/> leest in het eigen proces: zo werkt het in dat aparte proces,
/// op de opdrachtregel en in de tests.
/// </summary>
/// <remarks>Een bestand dat niet te lezen is, geeft altijd een <see cref="DocumentException"/> met een melding.</remarks>
public interface IDocumentlezer
{
    /// <summary>Is er tekstherkenning (OCR) voor scans en foto's?</summary>
    bool KanOcr { get; }

    /// <summary>Zie <see cref="PdfTekst.Lees(byte[])"/>.</summary>
    Task<PdfInhoud> Lees(byte[] pdf, CancellationToken annulering = default);

    /// <summary>Zie <see cref="PdfTekst.Woorden(byte[])"/>.</summary>
    Task<IReadOnlyList<Tekstwoord>> Woorden(byte[] pdf, CancellationToken annulering = default);

    /// <summary>Zie <see cref="PdfStapel.Paginas"/>.</summary>
    Task<IReadOnlyList<Stapelpaginatekst>> Stapelpaginas(byte[] pdf, CancellationToken annulering = default);

    /// <summary>Zie <see cref="PdfStapel.Splits"/>.</summary>
    Task<IReadOnlyList<byte[]>> Splits(byte[] pdf, IReadOnlyList<IReadOnlyList<int>> groepen, CancellationToken annulering = default);

    /// <summary>Een scan of foto lezen met tekstherkenning, zie <see cref="OcrLezer.LeesAsync"/>.</summary>
    Task<Ocrlaag?> Ocr(byte[] inhoud, CancellationToken annulering = default);

    /// <summary>De gescande pagina's van een stapel een voor een, in de gevraagde volgorde. Een pagina die niet te lezen is, komt terug zonder woorden.</summary>
    IAsyncEnumerable<Stapelscan> OcrPaginas(byte[] pdf, IReadOnlyList<int> paginas, CancellationToken annulering = default);

    /// <summary>Zie <see cref="ExcelActivastaat.Lees"/>.</summary>
    Task<Ingelezenstaat> Excelstaat(byte[] xlsx, CancellationToken annulering = default);
}
