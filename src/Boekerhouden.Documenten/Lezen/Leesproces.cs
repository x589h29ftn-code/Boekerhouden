using System.Runtime.CompilerServices;
using System.Security.Cryptography;
using Boekerhouden.Boekhouding.Activa;

namespace Boekerhouden.Documenten;

/// <summary>De tekstherkenning in het leesproces.</summary>
public enum Ocrsoort
{
    /// <summary>De modellen van PaddleOCR naast de app, in het leesproces zelf.</summary>
    Paddle,

    /// <summary>Tesseract, als los programma onder het leesproces (met dezelfde afscherming).</summary>
    Tesseract,
}

/// <summary>Hoe lang het lezen mag duren en hoeveel geheugen (bytes) het mag gebruiken.</summary>
public sealed record Leesgrens(TimeSpan Tijd, long Geheugen);

/// <param name="Programma">Het volledige pad van het leesproces.</param>
/// <param name="Ocr">De tekstherkenning, op volgorde: start de eerste niet, dan de volgende. Leeg: geen tekstherkenning.</param>
/// <param name="Tesseract">Het volledige pad van Tesseract, als dat in <paramref name="Ocr"/> staat.</param>
public sealed record Leesprocesopties(string Programma, IReadOnlyList<Ocrsoort> Ocr, string? Tesseract = null)
{
    private const long Mb = 1024 * 1024;

    /// <summary>Zoveel processen staan er warm klaar voor het volgende document.</summary>
    public int Voorraad { get; init; } = Math.Clamp(Environment.ProcessorCount / 2, 1, 3);

    /// <summary>Hoogstens zoveel documenten tegelijk; de rest wacht even.</summary>
    public int Tegelijk { get; init; } = Math.Clamp(Environment.ProcessorCount, 2, 4);

    /// <summary>Een factuur, afschrift of ander los document met tekst.</summary>
    public Leesgrens Grens { get; init; } = new(TimeSpan.FromSeconds(60), 1024 * Mb);

    /// <summary>Een scan of foto (hoogstens 50 pagina's) met tekstherkenning.</summary>
    public Leesgrens Ocrgrens { get; init; } = new(TimeSpan.FromMinutes(10), 2048 * Mb);

    /// <summary>Een stapel (tot 300 MB); bij tekstherkenning geldt de tijd per pagina.</summary>
    public Leesgrens Stapelgrens { get; init; } = new(TimeSpan.FromMinutes(5), 4096 * Mb);

    /// <summary>Waar het leesproces staat: naast de app.</summary>
    public static string Naastdeapp => Path.Combine(AppContext.BaseDirectory, OperatingSystem.IsWindows() ? "Sifer.Lezer.exe" : "Sifer.Lezer");
}

/// <summary>
/// Leest documenten van buiten in een apart proces (<c>Boekerhouden.Lezer</c>), zodat een kwaadaardig bestand de app niet
/// raakt (beveiliging §4.15). Elk document krijgt een eigen proces, dat daarna stopt: het ene document kan het andere dus
/// niet zien of veranderen. Het proces krijgt niets mee (geen instellingen, geen databaseverbinding), heeft een grens
/// aan tijd en geheugen, en sluit zichzelf af van bestanden, netwerk en andere programma's voordat het document komt.
/// Er staat steeds een proces warm klaar, zodat het openen van een factuur vlot blijft.
/// </summary>
public sealed class Leesproces : IDocumentlezer, IDisposable
{
    /// <summary>Hoe groot het antwoord (zonder losse PDF's) mag zijn; ruim genoeg voor de woorden van een stapel van 500 pagina's.</summary>
    internal const long MaximumAntwoord = 256 * 1024 * 1024;

    /// <summary>Na zoveel mislukte pagina's achter elkaar houdt het lezen van een stapel op.</summary>
    private const int MaximumMislukt = 3;

    private const string Startniet = "Het lezen van documenten start niet. Het bestand is niet geopend; probeer het opnieuw of herstel de installatie.";
    private const string Vastgelopen = "Het bestand is niet te lezen (beschadigd, of het vraagt te veel geheugen).";
    private const string Zondermotor = "De tekstherkenning (OCR) kon niet starten.";

    private readonly Leesprocesopties opties;
    private readonly Action<string> waarschuw;
    private readonly SemaphoreSlim tegelijk;
    private readonly SemaphoreSlim ocrTegelijk;
    private readonly SemaphoreSlim stapelTegelijk = new(2);
    private readonly Woordgeheugen geheugen = new();
    private readonly Lock slot = new();
    private readonly Queue<Task<Lezerproces>> voorraad = new();
    private int motor;
    private bool gemeld;
    private bool opgeruimd;

    /// <param name="waarschuw">Voor het log: het proces start niet, valt om, of kan zich op dit systeem niet helemaal afschermen.</param>
    public Leesproces(Leesprocesopties opties, Action<string>? waarschuw = null)
    {
        ArgumentNullException.ThrowIfNull(opties);
        this.opties = opties;
        this.waarschuw = waarschuw ?? (_ => { });
        tegelijk = new SemaphoreSlim(opties.Tegelijk);

        // De tekstherkenning rekent zelf al met meer kernen.
        ocrTegelijk = new SemaphoreSlim(Math.Max(1, opties.Tegelijk / 2));
    }

    public bool KanOcr => opties.Ocr.Count > 0;

    /// <summary>De afscherming van het laatst gestarte proces; leeg zolang er nog geen gestart is.</summary>
    public Afscherming? Afscherming { get; private set; }

    public async Task<PdfInhoud> Lees(byte[] pdf, CancellationToken annulering = default)
    {
        ArgumentNullException.ThrowIfNull(pdf);
        Begrens(pdf, PdfTekst.MaximumBytes);
        var inhoud = await Vraag<PdfInhoud>(new(Leesvraag.Lees, opties.Grens.Geheugen), pdf, opties.Grens, tegelijk, annulering).ConfigureAwait(false);
        geheugen.Bewaar(pdf, inhoud.Woorden);
        return inhoud;
    }

    public async Task<IReadOnlyList<Tekstwoord>> Woorden(byte[] pdf, CancellationToken annulering = default)
    {
        ArgumentNullException.ThrowIfNull(pdf);
        Begrens(pdf, PdfTekst.MaximumBytes);
        if (geheugen.Zoek(pdf) is { } bekend)
        {
            return bekend;
        }

        var woorden = await Vraag<List<Tekstwoord>>(new(Leesvraag.Woorden, opties.Grens.Geheugen), pdf, opties.Grens, tegelijk, annulering).ConfigureAwait(false);
        geheugen.Bewaar(pdf, woorden);
        return woorden;
    }

    public async Task<IReadOnlyList<Stapelpaginatekst>> Stapelpaginas(byte[] pdf, CancellationToken annulering = default)
    {
        ArgumentNullException.ThrowIfNull(pdf);
        Begrens(pdf, PdfStapel.MaximumBytes);
        return await Vraag<List<Stapelpaginatekst>>(new(Leesvraag.Stapelpaginas, opties.Stapelgrens.Geheugen), pdf, opties.Stapelgrens, stapelTegelijk, annulering).ConfigureAwait(false);
    }

    public async Task<IReadOnlyList<byte[]>> Splits(byte[] pdf, IReadOnlyList<IReadOnlyList<int>> groepen, CancellationToken annulering = default)
    {
        ArgumentNullException.ThrowIfNull(pdf);
        ArgumentNullException.ThrowIfNull(groepen);
        Begrens(pdf, PdfStapel.MaximumBytes);
        var verwacht = groepen.Count(g => g.Count > 0);
        return await Vraag(new(Leesvraag.Splits, opties.Stapelgrens.Geheugen, Groepen: groepen), pdf, opties.Stapelgrens, stapelTegelijk,
            // Gedeelde onderdelen (lettertypen) komen in elk deel terug, dus samen kunnen de delen groter zijn dan de stapel.
            maximumStukken: 2 * PdfStapel.MaximumBytes,
            (_, bericht) => bericht.Stukken.Count == verwacht && bericht.Stukken.All(s => Bestandssoort.Extensie(s) == ".pdf")
                ? bericht.Stukken
                : throw new LezerVastgelopenException(null, new InvalidDataException("Het aantal delen klopt niet.")),
            annulering).ConfigureAwait(false);
    }

    public Task<Ingelezenstaat> Excelstaat(byte[] xlsx, CancellationToken annulering = default)
    {
        ArgumentNullException.ThrowIfNull(xlsx);
        return Vraag<Ingelezenstaat>(new(Leesvraag.Excelstaat, opties.Grens.Geheugen), xlsx, opties.Grens, tegelijk, annulering);
    }

    public async Task<Ocrlaag?> Ocr(byte[] inhoud, CancellationToken annulering = default)
    {
        ArgumentNullException.ThrowIfNull(inhoud);
        return await MetMotor(() => Vraag(new(Leesvraag.Ocr, opties.Ocrgrens.Geheugen), inhoud, opties.Ocrgrens, ocrTegelijk, 0,
            // De PDF van een foto wordt bewaard en getoond: iets anders dan een PDF komt er niet in.
            (proces, bericht) => proces.Uitpakken<Ocruitkomst>(bericht).Laag is var laag && (laag?.Pdf is not { } pdf || Bestandssoort.Extensie(pdf) == ".pdf")
                ? laag
                : throw new LezerVastgelopenException(null, new InvalidDataException("De foto kwam niet als PDF terug.")),
            annulering)).ConfigureAwait(false);
    }

    public async IAsyncEnumerable<Stapelscan> OcrPaginas(byte[] pdf, IReadOnlyList<int> paginas, [EnumeratorCancellation] CancellationToken annulering = default)
    {
        ArgumentNullException.ThrowIfNull(pdf);
        ArgumentNullException.ThrowIfNull(paginas);
        Begrens(pdf, PdfStapel.MaximumBytes);
        await stapelTegelijk.WaitAsync(annulering).ConfigureAwait(false);
        try
        {
            var (gedaan, mislukt) = (0, 0);
            Lezerproces? proces = null;
            try
            {
                while (gedaan < paginas.Count)
                {
                    IReadOnlyList<Tekstwoord> woorden = [];
                    if (mislukt < MaximumMislukt)
                    {
                        try
                        {
                            if (proces is null)
                            {
                                proces = await Neem(annulering).ConfigureAwait(false);
                                await proces.Stuur(new(Leesvraag.OcrPaginas, opties.Stapelgrens.Geheugen, Paginas: [.. paginas.Skip(gedaan)]), pdf, opties.Stapelgrens.Tijd, annulering).ConfigureAwait(false);
                            }

                            var bericht = await proces.Ontvang(opties.Stapelgrens.Tijd, 0, annulering).ConfigureAwait(false);
                            woorden = bericht.Soort == Berichtsoort.Pagina && proces.Uitpakken<Stapelscan>(bericht) is var scan && scan.Pagina == paginas[gedaan]
                                ? scan.Woorden
                                : throw new LezerVastgelopenException(null, new InvalidDataException("Een andere pagina dan gevraagd."));
                            mislukt = 0;
                        }
                        catch (ZonderMotorException) when (VolgendeMotor(motor))
                        {
                            proces?.Dispose();
                            proces = null;
                            continue;
                        }
                        catch (Exception fout) when (fout is LezerVastgelopenException or ZonderMotorException or LezerStartNietException)
                        {
                            proces?.Dispose();
                            proces = null;
                            var melding = Melding(fout, Leesvraag.OcrPaginas);
                            if (fout is not LezerVastgelopenException)
                            {
                                throw new DocumentException(melding, fout);
                            }

                            // Deze pagina laat het proces vallen: overslaan en met een nieuw proces verder.
                            mislukt++;
                        }
                        catch (DocumentException)
                        {
                            proces?.Dispose();
                            proces = null;
                            mislukt++;
                        }
                    }

                    yield return new Stapelscan(paginas[gedaan], woorden);
                    gedaan++;
                }
            }
            finally
            {
                proces?.Dispose();
            }
        }
        finally
        {
            stapelTegelijk.Release();
        }
    }

    /// <summary>
    /// Laat een leesproces, afgeschermd zoals bij een document, proberen wat een aanvaller erin zou willen. Zo is op elk
    /// systeem te zien wat echt dicht is.
    /// </summary>
    public async Task<IReadOnlyList<Proefregel>> Proef(Proefdoel doel, CancellationToken annulering = default) =>
        await Vraag<List<Proefregel>>(new(Leesvraag.Proef, opties.Grens.Geheugen, Doel: doel), [], opties.Grens, tegelijk, annulering).ConfigureAwait(false);

    private Task<T> Vraag<T>(Leesopdracht opdracht, byte[] document, Leesgrens grens, SemaphoreSlim beurt, CancellationToken annulering) =>
        Vraag(opdracht, document, grens, beurt, 0, (proces, bericht) => proces.Uitpakken<T>(bericht), annulering);

    private async Task<T> Vraag<T>(
        Leesopdracht opdracht, byte[] document, Leesgrens grens, SemaphoreSlim beurt, long maximumStukken, Func<Lezerproces, Ontvangen, T> pak, CancellationToken annulering)
    {
        ObjectDisposedException.ThrowIf(opgeruimd, this);
        await beurt.WaitAsync(annulering).ConfigureAwait(false);
        try
        {
            using var proces = await Neem(annulering).ConfigureAwait(false);
            await proces.Stuur(opdracht, document, grens.Tijd, annulering).ConfigureAwait(false);
            var bericht = await proces.Ontvang(grens.Tijd, maximumStukken, annulering).ConfigureAwait(false);
            return bericht.Soort == Berichtsoort.Uitkomst
                ? pak(proces, bericht)
                : throw new LezerVastgelopenException(null, new InvalidDataException("Geen uitkomst."));
        }
        catch (Exception fout) when (fout is LezerVastgelopenException or LezerStartNietException)
        {
            throw new DocumentException(Melding(fout, opdracht.Vraag), fout);
        }
        finally
        {
            beurt.Release();
        }
    }

    /// <summary>De melding voor de gebruiker; de oorzaak gaat naar het log, zonder iets uit het document.</summary>
    private string Melding(Exception fout, Leesvraag vraag)
    {
        switch (fout)
        {
            case LezerStartNietException:
                waarschuw($"Het leesproces start niet: {opties.Programma} ({fout.InnerException?.Message ?? fout.Message})");
                return Startniet;
            case LezerVastgelopenException { Code: var code }:
                waarschuw($"Het leesproces viel om bij {vraag} (afsluitcode {code?.ToString(System.Globalization.CultureInfo.InvariantCulture) ?? "onbekend"}); het bestand is niet gelezen.");
                return Vastgelopen;
            default:
                return Zondermotor;
        }
    }

    /// <summary>Start de tekstherkenning niet, dan de volgende uit de opties (één keer per soort, ook voor later).</summary>
    private async Task<T> MetMotor<T>(Func<Task<T>> doe)
    {
        while (true)
        {
            var gebruikt = motor;
            try
            {
                return await doe().ConfigureAwait(false);
            }
            catch (ZonderMotorException) when (VolgendeMotor(gebruikt))
            {
                // Opnieuw met de volgende.
            }
            catch (ZonderMotorException fout)
            {
                throw new DocumentException(Zondermotor, fout);
            }
        }
    }

    private bool VolgendeMotor(int gebruikt)
    {
        lock (slot)
        {
            if (gebruikt + 1 >= opties.Ocr.Count)
            {
                return false;
            }

            if (motor == gebruikt)
            {
                waarschuw($"De tekstherkenning {opties.Ocr[gebruikt]} start niet; verder met {opties.Ocr[gebruikt + 1]}.");
                motor = gebruikt + 1;
                Leeg();
            }

            return true;
        }
    }

    /// <summary>Een proces dat klaarstaat: uit de voorraad, of een nieuw. De voorraad wordt op de achtergrond aangevuld.</summary>
    private async Task<Lezerproces> Neem(CancellationToken annulering)
    {
        while (true)
        {
            Task<Lezerproces>? klaar;
            lock (slot)
            {
                ObjectDisposedException.ThrowIf(opgeruimd, this);
                voorraad.TryDequeue(out klaar);
                Vulaan();
            }

            var vers = klaar is null;
            Lezerproces proces;
            try
            {
                proces = await (klaar ?? Start()).WaitAsync(annulering).ConfigureAwait(false);
            }
            catch (LezerStartNietException) when (!vers)
            {
                continue;
            }
            catch (OperationCanceledException) when (klaar is not null)
            {
                Terug(klaar);
                throw;
            }

            if (proces.Leeft)
            {
                return proces;
            }

            // Klaargezet en intussen gestopt (bijv. door een vol geheugen): de volgende.
            proces.Dispose();
            if (vers)
            {
                throw new LezerStartNietException(new InvalidOperationException("Het leesproces stopte meteen na het starten."));
            }
        }
    }

    private Task<Lezerproces> Start()
    {
        var ocr = opties.Ocr.Count > 0 ? opties.Ocr[motor] : (Ocrsoort?)null;
        return Task.Run(async () =>
        {
            var proces = await Lezerproces.Start(opties, ocr).ConfigureAwait(false);
            Afscherming = proces.Afscherming;
            lock (slot)
            {
                if (!proces.Afscherming.Zoalsverwacht && !gemeld)
                {
                    gemeld = true;
                    waarschuw($"Het leesproces is op dit systeem niet helemaal afgeschermd ({proces.Afscherming}); zie beveiliging §4.15.");
                }
            }

            return proces;
        });
    }

    /// <summary>Binnen <see cref="slot"/>.</summary>
    private void Vulaan()
    {
        while (voorraad.Count < opties.Voorraad)
        {
            var start = Start();
            _ = start.ContinueWith(t => _ = t.Exception, CancellationToken.None, TaskContinuationOptions.OnlyOnFaulted, TaskScheduler.Default);
            voorraad.Enqueue(start);
        }
    }

    private void Terug(Task<Lezerproces> klaar)
    {
        lock (slot)
        {
            if (!opgeruimd)
            {
                voorraad.Enqueue(klaar);
                return;
            }
        }

        Weg(klaar);
    }

    /// <summary>Binnen <see cref="slot"/>.</summary>
    private void Leeg()
    {
        while (voorraad.TryDequeue(out var klaar))
        {
            Weg(klaar);
        }
    }

    private static void Weg(Task<Lezerproces> klaar) =>
        _ = klaar.ContinueWith(t => t.Result.Dispose(), CancellationToken.None, TaskContinuationOptions.OnlyOnRanToCompletion, TaskScheduler.Default);

    /// <summary>Een te groot bestand gaat niet eens naar het leesproces.</summary>
    private static void Begrens(byte[] inhoud, long maximum)
    {
        if (inhoud.Length > maximum)
        {
            throw new DocumentException($"Het bestand is groter dan {maximum / 1024 / 1024} MB.");
        }
    }

    public void Dispose()
    {
        lock (slot)
        {
            if (opgeruimd)
            {
                return;
            }

            opgeruimd = true;
            Leeg();
        }
    }

    /// <summary>
    /// De woorden van de laatste documenten, op de inhoud van het bestand: een factuur openen en er velden op aanwijzen
    /// vraagt ze steeds opnieuw. Alleen wie precies hetzelfde bestand heeft, krijgt ze; een andere administratie dus niet.
    /// </summary>
    private sealed class Woordgeheugen
    {
        private const int MaximumDocumenten = 32;
        private const int MaximumWoorden = 50_000;

        private readonly Lock slot = new();
        private readonly LinkedList<(string Sleutel, IReadOnlyList<Tekstwoord> Woorden)> lijst = new();

        internal IReadOnlyList<Tekstwoord>? Zoek(byte[] inhoud)
        {
            var sleutel = Sleutel(inhoud);
            lock (slot)
            {
                for (var knoop = lijst.First; knoop is not null; knoop = knoop.Next)
                {
                    if (knoop.Value.Sleutel == sleutel)
                    {
                        lijst.Remove(knoop);
                        lijst.AddFirst(knoop);
                        return knoop.Value.Woorden;
                    }
                }

                return null;
            }
        }

        internal void Bewaar(byte[] inhoud, IReadOnlyList<Tekstwoord> woorden)
        {
            if (woorden.Count > MaximumWoorden)
            {
                return;
            }

            var sleutel = Sleutel(inhoud);
            lock (slot)
            {
                if (lijst.Any(d => d.Sleutel == sleutel))
                {
                    return;
                }

                lijst.AddFirst((sleutel, woorden));
                while (lijst.Count > MaximumDocumenten)
                {
                    lijst.RemoveLast();
                }
            }
        }

        private static string Sleutel(byte[] inhoud) => Convert.ToHexString(SHA256.HashData(inhoud));
    }
}

/// <summary>De uitkomst van de tekstherkenning; de laag is leeg als er geen tekst gevonden is.</summary>
internal sealed record Ocruitkomst(Ocrlaag? Laag);
