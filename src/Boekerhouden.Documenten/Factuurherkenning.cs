using Boekerhouden.Boekhouding.Herkenning;
using Boekerhouden.Boekhouding.Relaties;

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
/// <param name="gelezen">De PDF als die al gelezen is (van precies dit bestand): dan niet nog eens.</param>
public sealed class PdfFactuurHerkenner(EigenGegevens eigen, PdfInhoud? gelezen = null) : IFactuurHerkenner
{
    public bool Kan(string bestandsnaam, string? inhoudstype) =>
        Path.GetExtension(bestandsnaam).Equals(".pdf", StringComparison.OrdinalIgnoreCase) || inhoudstype is "application/pdf";

    public Task<HerkendeFactuur?> HerkenAsync(Stream inhoud, string bestandsnaam, CancellationToken annulering = default)
    {
        var pdf = gelezen ?? PdfTekst.Lees(inhoud);
        foreach (var bijlage in pdf.Bijlagen.Where(b => b.Naam.EndsWith(".xml", StringComparison.OrdinalIgnoreCase)))
        {
            using var xml = new MemoryStream(bijlage.Inhoud);
            if (UblFactuurLezer.IsUbl(xml))
            {
                return Task.FromResult<HerkendeFactuur?>(UblFactuurLezer.Lees(xml));
            }
        }

        return Task.FromResult(pdf.IsScan ? null : Factuurtekst.Analyseer(pdf.Tekst, Herkenningsbron.Tekst, eigen.Ibans, eigen.BtwNummers, eigen.Namen, new Briefhoofd([], null, pdf.Titels)));
    }
}

/// <summary>Het resultaat van de herkenning: de factuur, of waarom er niets herkend is.</summary>
/// <param name="Geweigerd">De virusscan heeft iets gevonden: het bestand gaat in quarantaine en wordt niet verwerkt.</param>
/// <param name="Ocr">
/// Bij een scan of foto: de woorden die de OCR vond (en bij een foto de PDF om te bewaren). Bij een PDF met tekst waarvan
/// de afbeeldingen zijn gelezen: de woorden van de tekst en de afbeeldingen samen.
/// </param>
public sealed record Herkenningsresultaat(HerkendeFactuur? Factuur, string? Melding, bool Geweigerd = false, Ocrlaag? Ocr = null);

/// <summary>
/// Scant het bestand eerst op virussen (als er een scanner is) en probeert dan de motoren op volgorde; de eerste die
/// iets herkent, wint. Is de scanner niet bereikbaar, dan wordt het bestand niet geopend: liever later verwerken dan
/// een ongescand bestand lezen.
/// </summary>
/// <remarks>
/// Een scan of foto (een PDF zonder tekst, of een JPEG of PNG) gaat daarna door de OCR, als die er is; de tekst gaat door
/// dezelfde tekstanalyse als een PDF. Bij een PDF met tekst staan de gegevens van de leverancier soms alleen in een
/// afbeelding (het logo of het hele briefpapier): die wordt dan ook gelezen, zie <paramref name="leveranciers"/>.
/// </remarks>
/// <param name="leveranciers">
/// Bij een inkoopfactuur: de bekende relaties (pas opgehaald als het nodig is). Is de leverancier niet zeker uit de tekst
/// te halen en ook niet bekend, dan worden de afbeeldingen op de eerste pagina gelezen (een paar seconden). Leeg (null):
/// nooit; op een verkoopfactuur is het briefpapier van de administratie zelf.
/// </param>
/// <param name="gelezen">De PDF als die al gelezen is (van precies dit bestand): dan niet nog eens.</param>
public sealed class Factuurherkenning(
    IEnumerable<IFactuurHerkenner> motoren, IVirusscanner? virusscanner = null, OcrLezer? ocr = null, EigenGegevens? eigen = null,
    Func<Task<IReadOnlyList<Relatie>>>? leveranciers = null, PdfInhoud? gelezen = null)
{
    /// <param name="gelezen">De PDF als die al gelezen is (van precies dit bestand): dan niet nog eens.</param>
    /// <param name="leveranciers">Bij een inkoopfactuur de bekende relaties: dan ook het briefpapier lezen als dat nodig is.</param>
    public static Factuurherkenning Standaard(
        EigenGegevens eigen, IVirusscanner? virusscanner = null, OcrLezer? ocr = null, PdfInhoud? gelezen = null,
        Func<Task<IReadOnlyList<Relatie>>>? leveranciers = null) =>
        new([new UblHerkenner(), new PdfFactuurHerkenner(eigen, gelezen)], virusscanner, ocr, eigen, leveranciers, gelezen);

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
                    return factuur.Bron == Herkenningsbron.Tekst && motor is PdfFactuurHerkenner
                        ? await MetBriefpapier(factuur, kopie.ToArray(), annulering).ConfigureAwait(false)
                        : new(factuur, null);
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

        if (ocr is null)
        {
            return new(null, "Geen tekst gevonden: dit lijkt een scan of foto. Daarvoor is tekstherkenning (Tesseract) nodig, en die is hier niet geïnstalleerd.");
        }

        Ocrlaag? laag;
        try
        {
            laag = await ocr.LeesAsync(kopie.ToArray(), annulering).ConfigureAwait(false);
        }
        catch (Exception fout) when (fout is DocumentException or TimeoutException)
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

    /// <summary>
    /// Vult een factuur uit de tekst van een PDF aan met wat er in de afbeeldingen staat, als de leverancier niet zeker is.
    /// Lukt het lezen niet, dan blijft de factuur zoals hij was: de tekst zelf is goed gelezen.
    /// </summary>
    private async Task<Herkenningsresultaat> MetBriefpapier(HerkendeFactuur factuur, byte[] inhoud, CancellationToken annulering)
    {
        if (ocr is null || leveranciers is null)
        {
            return new(factuur, null);
        }

        var pdf = gelezen ?? PdfTekst.Lees(inhoud);
        var e = eigen ?? EigenGegevens.Geen;
        var zeker = Factuurtekst.NaamZeker(pdf.Tekst, e.Namen);
        if (zeker && (factuur.BtwNummer ?? factuur.KvkNummer) is not null)
        {
            return new(factuur, null);
        }

        // Al bekend (aan het IBAN of een nummer, of aan een naam die zeker is): dan is het lezen niet nodig.
        if (Leverancierherkenning.Zoek(factuur, await leveranciers().ConfigureAwait(false)) is { } bekend && (zeker || bekend.Op != "naam"))
        {
            return new(factuur, null);
        }

        Briefpapierlaag? laag;
        try
        {
            laag = await ocr.LeesBriefpapierAsync(inhoud, pdf.Woorden, annulering).ConfigureAwait(false);
        }
        catch (Exception fout) when (fout is DocumentException or TimeoutException)
        {
            return new(factuur, null);
        }

        if (laag is null)
        {
            return new(factuur, null);
        }

        // Ook zonder leesbare tekst in de afbeelding: de woorden gaan mee, dan hoeft het later niet nog eens.
        List<Tekstwoord> woorden = [.. pdf.Woorden, .. laag.Woorden];
        if (laag.Woorden.Count == 0)
        {
            return new(factuur, null, Ocr: new Ocrlaag(woorden, null));
        }

        var aangevuld = factuur.Factuurnummer is null && factuur.TotaalInclusief is null
            // De factuur zelf is een afbeelding, met alleen een stempel of kopje als tekst: dan alles samen, als een scan.
            ? Factuurtekst.Analyseer(string.Join('\n', PdfTekst.Regels(woorden)), Herkenningsbron.Ocr, e.Ibans, e.BtwNummers, e.Namen)
            : Factuurtekst.Analyseer(pdf.Tekst, Herkenningsbron.Tekst, e.Ibans, e.BtwNummers, e.Namen, laag.NaarBriefhoofd(pdf.Titels));
        return new(aangevuld, null, Ocr: new Ocrlaag(woorden, null));
    }
}
