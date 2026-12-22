using System.Runtime.CompilerServices;
using Boekerhouden.Boekhouding.Activa;

namespace Boekerhouden.Documenten;

/// <summary>
/// Leest documenten in het eigen proces. Bedoeld voor het aparte leesproces (<c>Boekerhouden.Lezer</c>), de opdrachtregel
/// en de tests, niet voor de app: een kwaadaardig bestand kan een proces laten vallen of het geheugen vullen.
/// </summary>
/// <param name="motor">De tekstherkenning voor scans en foto's; leeg als die er niet is.</param>
public sealed class DirecteLezer(IOcrMotor? motor = null) : IDocumentlezer
{
    private readonly OcrLezer? ocr = motor is null ? null : new OcrLezer(motor);

    public bool KanOcr => ocr is not null;

    public Task<PdfInhoud> Lees(byte[] pdf, CancellationToken annulering = default) => Doe(() => PdfTekst.Lees(pdf));

    public Task<IReadOnlyList<Tekstwoord>> Woorden(byte[] pdf, CancellationToken annulering = default) => Doe(() => PdfTekst.Woorden(pdf));

    public Task<IReadOnlyList<Stapelpaginatekst>> Stapelpaginas(byte[] pdf, CancellationToken annulering = default) => Doe(() => PdfStapel.Paginas(pdf));

    public Task<IReadOnlyList<byte[]>> Splits(byte[] pdf, IReadOnlyList<IReadOnlyList<int>> groepen, CancellationToken annulering = default) =>
        Doe(() => PdfStapel.Splits(pdf, groepen));

    public Task<Ingelezenstaat> Excelstaat(byte[] xlsx, CancellationToken annulering = default) =>
        Doe(() => ExcelActivastaat.Lees(xlsx));

    public async Task<Ocrlaag?> Ocr(byte[] inhoud, CancellationToken annulering = default)
    {
        try
        {
            return await (ocr ?? throw GeenMotor()).LeesAsync(inhoud, annulering).ConfigureAwait(false);
        }
        catch (TimeoutException fout)
        {
            throw new DocumentException(fout.Message, fout);
        }
    }

    public async IAsyncEnumerable<Stapelscan> OcrPaginas(byte[] pdf, IReadOnlyList<int> paginas, [EnumeratorCancellation] CancellationToken annulering = default)
    {
        await foreach (var scan in (ocr ?? throw GeenMotor()).LeesPaginasAsync(pdf, paginas, annulering).ConfigureAwait(false))
        {
            yield return scan;
        }
    }

    private static DocumentException GeenMotor() => new("Tekstherkenning (OCR) is hier niet beschikbaar.");

    /// <summary>Een fout komt in de taak terecht, zoals bij het aparte proces.</summary>
    private static Task<T> Doe<T>(Func<T> lees)
    {
        try
        {
            return Task.FromResult(lees());
        }
        catch (DocumentException fout)
        {
            return Task.FromException<T>(fout);
        }
    }
}
