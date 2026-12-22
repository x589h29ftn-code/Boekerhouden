using Boekerhouden.Boekhouding.Herkenning;

namespace Boekerhouden.Documenten;

/// <summary>
/// Gegevens van de eigen administratie. IBAN's en btw-nummers staan soms ook op de factuur, maar zijn niet van de
/// leverancier; met de namen wordt nagegaan of de factuur op naam van de onderneming staat.
/// </summary>
public sealed record EigenGegevens(IReadOnlyList<string> Ibans, IReadOnlyList<string> BtwNummers, IReadOnlyList<string>? Namen = null)
{
    public static EigenGegevens Geen { get; } = new([], []);
}

/// <summary>Een e-factuur (UBL) als los XML-bestand.</summary>
public sealed class UblHerkenner : IFactuurHerkenner
{
    public bool Kan(string bestandsnaam, string? inhoudstype) =>
        Path.GetExtension(bestandsnaam).Equals(".xml", StringComparison.OrdinalIgnoreCase) || inhoudstype is "application/xml" or "text/xml";

    public Task<HerkendeFactuur?> HerkenAsync(Stream inhoud, string bestandsnaam, CancellationToken annulering = default)
    {
        ArgumentNullException.ThrowIfNull(inhoud);
        return Task.FromResult(UblFactuurLezer.IsUbl(inhoud) ? UblFactuurLezer.Lees(inhoud) : null);
    }
}

/// <summary>
/// Een PDF: eerst een ingesloten e-factuur (UBL als bijlage in de PDF), anders de tekstlaag met de tekstanalyse.
/// Een PDF zonder tekst (een scan) levert niets op; die is voor de OCR-motor.
/// </summary>
/// <param name="lezer">Opent de PDF (in de app een apart proces).</param>
/// <param name="gelezen">De PDF als die al gelezen is (van precies dit bestand): dan niet nog eens.</param>
public sealed class PdfFactuurHerkenner(EigenGegevens eigen, IDocumentlezer lezer, PdfInhoud? gelezen = null) : IFactuurHerkenner
{
    public bool Kan(string bestandsnaam, string? inhoudstype) =>
        Path.GetExtension(bestandsnaam).Equals(".pdf", StringComparison.OrdinalIgnoreCase) || inhoudstype is "application/pdf";

    public async Task<HerkendeFactuur?> HerkenAsync(Stream inhoud, string bestandsnaam, CancellationToken annulering = default)
    {
        var pdf = gelezen ?? await lezer.Lees(PdfTekst.LeesBegrensd(inhoud), annulering).ConfigureAwait(false);
        foreach (var bijlage in pdf.Bijlagen.Where(b => b.Naam.EndsWith(".xml", StringComparison.OrdinalIgnoreCase)))
        {
            using var xml = new MemoryStream(bijlage.Inhoud);
            if (UblFactuurLezer.IsUbl(xml))
            {
                return UblFactuurLezer.Lees(xml);
            }
        }

        if (pdf.IsScan)
        {
            return null;
        }

        var herkend = Factuurtekst.Analyseer(pdf.Tekst, Herkenningsbron.Tekst, eigen.Ibans, eigen.BtwNummers, eigen.Namen);
        var zichtbaar = Factuurtekst.Ibans(pdf.Tekst).ToHashSet(StringComparer.Ordinal);
        List<string> verborgen = [.. Factuurtekst.Ibans(pdf.Verborgen, eigen.Ibans).Where(i => !zichtbaar.Contains(i))];
        return verborgen.Count > 0 ? herkend with { VerborgenIbans = verborgen } : herkend;
    }
}

/// <summary>Het resultaat van de herkenning: de factuur, of waarom er niets herkend is.</summary>
/// <param name="Geweigerd">De virusscan heeft iets gevonden: het bestand gaat in quarantaine en wordt niet verwerkt.</param>
/// <param name="Ocr">Bij een scan of foto: de woorden die de OCR vond (en bij een foto de PDF om te bewaren).</param>
public sealed record Herkenningsresultaat(HerkendeFactuur? Factuur, string? Melding, bool Geweigerd = false, Ocrlaag? Ocr = null);

/// <summary>
/// Scant het bestand eerst op virussen (als er een scanner is) en probeert dan de motoren op volgorde; de eerste die
/// iets herkent, wint. Is de scanner niet bereikbaar, dan wordt het bestand niet geopend: liever later verwerken dan
/// een ongescand bestand lezen.
/// </summary>
/// <remarks>
/// Een scan of foto (een PDF zonder tekst, of een JPEG of PNG) gaat daarna door de OCR, als die er is; de tekst gaat door
/// dezelfde tekstanalyse als een PDF.
/// </remarks>
public sealed class Factuurherkenning(IEnumerable<IFactuurHerkenner> motoren, IDocumentlezer lezer, IVirusscanner? virusscanner = null, EigenGegevens? eigen = null)
{
    /// <param name="lezer">Opent PDF's, scans en foto's (in de app een apart proces).</param>
    /// <param name="gelezen">De PDF als die al gelezen is (van precies dit bestand): dan niet nog eens.</param>
    public static Factuurherkenning Standaard(EigenGegevens eigen, IDocumentlezer lezer, IVirusscanner? virusscanner = null, PdfInhoud? gelezen = null) =>
        new([new UblHerkenner(), new PdfFactuurHerkenner(eigen, lezer, gelezen)], lezer, virusscanner, eigen);

    public Task<Herkenningsresultaat> HerkenAsync(Stream inhoud, string bestandsnaam, string? inhoudstype = null, CancellationToken annulering = default) =>
        HerkenAsync(inhoud, bestandsnaam, inhoudstype, null, annulering);

    /// <param name="bekendeTekst">De woorden van een scan als die al gelezen zijn (bijv. bij het splitsen van een stapel): dan geen tweede keer OCR.</param>
    public async Task<Herkenningsresultaat> HerkenAsync(
        Stream inhoud, string bestandsnaam, string? inhoudstype, IReadOnlyList<Tekstwoord>? bekendeTekst, CancellationToken annulering = default)
    {
        ArgumentNullException.ThrowIfNull(inhoud);
        using var kopie = new MemoryStream();
        await inhoud.CopyToAsync(kopie, annulering).ConfigureAwait(false);
        var afbeelding = OcrLezer.Afbeeldingssoort(kopie.GetBuffer().AsSpan(0, (int)kopie.Length)) is not null;
        var geschikt = afbeelding ? [] : motoren.Where(m => m.Kan(bestandsnaam, inhoudstype)).ToList();
        if (geschikt.Count == 0 && !afbeelding)
        {
            return new(null, "Dit soort bestand kan Sifer (nog) niet lezen; gebruik een PDF, e-factuur (XML) of foto (JPEG, PNG).");
        }

        if (virusscanner is not null)
        {
            kopie.Position = 0;
            var scan = await virusscanner.ScanAsync(kopie, annulering).ConfigureAwait(false);
            switch (scan.Uitslag)
            {
                case Scanuitslag.Besmet:
                    return new(null, $"Het bestand bevat kwaadaardige inhoud ({scan.Toelichting}) en wordt niet verwerkt.", Geweigerd: true);
                case Scanuitslag.NietGescand:
                    return new(null, $"{scan.Toelichting} Het bestand is niet ingelezen; probeer het opnieuw als de virusscanner werkt.");
            }
        }

        foreach (var motor in geschikt)
        {
            kopie.Position = 0;
            try
            {
                if (await motor.HerkenAsync(kopie, bestandsnaam, annulering).ConfigureAwait(false) is { } factuur)
                {
                    return new(factuur, null);
                }
            }
            catch (Exception fout) when (fout is DocumentException or FormatException)
            {
                return new(null, fout.Message);
            }
        }

        if (bekendeTekst is { Count: > 0 })
        {
            var gelezen = string.Join('\n', PdfTekst.Regels(bekendeTekst));
            var bekend = eigen ?? EigenGegevens.Geen;
            return new(Factuurtekst.Analyseer(gelezen, Herkenningsbron.Ocr, bekend.Ibans, bekend.BtwNummers, bekend.Namen), null, Ocr: new Ocrlaag(bekendeTekst, null));
        }

        if (!lezer.KanOcr)
        {
            return new(null, "Geen tekst gevonden: dit lijkt een scan of foto. Daarvoor is tekstherkenning (Tesseract) nodig, en die is hier niet geïnstalleerd.");
        }

        Ocrlaag? laag;
        try
        {
            laag = await lezer.Ocr(kopie.ToArray(), annulering).ConfigureAwait(false);
        }
        catch (DocumentException fout)
        {
            return new(null, fout.Message);
        }

        if (laag is null || laag.Woorden.Count == 0)
        {
            return new(null, "Geen tekst gevonden, ook niet met tekstherkenning (OCR).");
        }

        var tekst = string.Join('\n', PdfTekst.Regels(laag.Woorden));
        var e = eigen ?? EigenGegevens.Geen;
        return new(Factuurtekst.Analyseer(tekst, Herkenningsbron.Ocr, e.Ibans, e.BtwNummers, e.Namen), null, Ocr: laag);
    }
}
