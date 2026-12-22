using System.ComponentModel;
using System.Diagnostics;
using System.Runtime.InteropServices;

namespace Boekerhouden.Documenten;

/// <summary>Eén leesproces voor één document: starten, vragen, antwoord lezen en altijd weer stoppen.</summary>
internal sealed class Lezerproces : IDisposable
{
    /// <summary>Zoveel tijd om te starten; ruim, want bij het opstarten van een drukke pc duurt alles langer.</summary>
    private static readonly TimeSpan Starttijd = TimeSpan.FromSeconds(60);

    private readonly Process proces;
    private readonly Leesjob? job;
    private readonly Stream invoer;
    private readonly Stream uitvoer;
    private int gestopt;

    private Lezerproces(Process proces, Leesjob? job)
    {
        (this.proces, this.job) = (proces, job);
        (invoer, uitvoer) = (proces.StandardInput.BaseStream, proces.StandardOutput.BaseStream);
    }

    /// <summary>Wat dit proces niet meer kan.</summary>
    internal Afscherming Afscherming { get; private set; } = Afscherming.Geen;

    internal int Id => proces.Id;

    internal bool Leeft => gestopt == 0 && !proces.HasExited;

    /// <summary>De afsluitcode als het proces uit zichzelf stopte, voor het log.</summary>
    internal int? Afsluitcode { get; private set; }

    /// <summary>Start het proces en wacht tot het klaarstaat (afgeschermd en warmgedraaid).</summary>
    internal static async Task<Lezerproces> Start(Leesprocesopties opties, Ocrsoort? ocr)
    {
        var start = new ProcessStartInfo(opties.Programma)
        {
            RedirectStandardInput = true,
            RedirectStandardOutput = true,
            RedirectStandardError = true,
            UseShellExecute = false,
            CreateNoWindow = true,
            WorkingDirectory = Path.GetDirectoryName(opties.Programma),
        };
        start.ArgumentList.Add("--lees");
        if (ocr is { } soort)
        {
            start.ArgumentList.Add($"--ocr={(soort == Ocrsoort.Paddle ? "paddle" : "tesseract")}");
            if (soort == Ocrsoort.Tesseract)
            {
                start.ArgumentList.Add($"--tesseract={opties.Tesseract}");
            }
        }

        Omgeving(start.Environment);
        Process proces;
        try
        {
            proces = Process.Start(start) ?? throw new InvalidOperationException("Er is geen proces gestart.");
        }
        catch (Exception fout) when (fout is Win32Exception or InvalidOperationException or IOException)
        {
            throw new LezerStartNietException(fout);
        }

        // Wat het proces op stderr zet, kan tekst uit het document zijn: lezen (anders loopt het vast) en weggooien.
        proces.ErrorDataReceived += (_, _) => { };
        proces.BeginErrorReadLine();
        Leesjob? job = null;
        try
        {
            job = OperatingSystem.IsWindows() ? new Leesjob(proces, ocr == Ocrsoort.Tesseract ? 8u : 1u, opties.Stapelgrens.Geheugen) : null;
            var lezer = new Lezerproces(proces, job);
            try
            {
                var klaar = await lezer.Bewaakt(Starttijd, t => Leesbericht.Lees(lezer.uitvoer, 4096, 0, t), CancellationToken.None).ConfigureAwait(false);
                if (klaar is not { Soort: Berichtsoort.Klaar } || klaar.Als<Afscherming>() is not { } afscherming)
                {
                    throw new InvalidDataException("Het leesproces meldt zich niet goed.");
                }

                lezer.Afscherming = job is null ? afscherming : afscherming with { Programmas = true, Geheugen = true };
                return lezer;
            }
            catch (Exception fout) when (fout is DocumentException or InvalidDataException)
            {
                lezer.Dispose();
                throw new LezerStartNietException(fout);
            }
        }
        catch (Win32Exception fout)
        {
            (job as IDisposable)?.Dispose();
            proces.Kill(entireProcessTree: true);
            proces.Dispose();
            throw new LezerStartNietException(fout);
        }
    }

    /// <summary>
    /// Een lege omgeving met alleen wat .NET nodig heeft om te starten: de databaseverbinding, het certificaat en andere
    /// geheimen van de app staan er dus niet in.
    /// </summary>
    private static void Omgeving(IDictionary<string, string?> omgeving)
    {
        string[] doorgeven = OperatingSystem.IsWindows()
            ? ["SystemRoot", "windir", "SystemDrive", "TEMP", "TMP"]
            : ["LANG", "LC_ALL", "TZ", "TESSDATA_PREFIX", "DOTNET_SYSTEM_GLOBALIZATION_INVARIANT"];
        var mee = doorgeven.Select(n => (Naam: n, Waarde: Environment.GetEnvironmentVariable(n))).Where(v => v.Waarde is not null).ToList();
        omgeving.Clear();
        foreach (var (naam, waarde) in mee)
        {
            omgeving[naam] = waarde;
        }

        // Dezelfde .NET als de app (bij een zelfstandige app staat die ernaast en telt dit niet).
        if (Path.GetDirectoryName(RuntimeEnvironment.GetRuntimeDirectory().TrimEnd(Path.DirectorySeparatorChar)) is { } framework
            && Path.GetFullPath(Path.Combine(framework, "..", "..")) is var wortel && Directory.Exists(Path.Combine(wortel, "host", "fxr")))
        {
            omgeving["DOTNET_ROOT"] = wortel;
        }

        // Geen ingang voor een debugger of profiler, geen dump met klantgegevens; het proces leeft kort.
        omgeving[PaddleOcr.ZonderMeting] = "1";
        omgeving["DOTNET_EnableDiagnostics"] = "0";
        omgeving["DOTNET_DbgEnableMiniDump"] = "0";
        omgeving["DOTNET_TieredPGO"] = "0";
        omgeving["DOTNET_gcServer"] = "0";
        omgeving["DOTNET_gcConcurrent"] = "0";
    }

    internal Task Stuur(Leesopdracht opdracht, byte[] document, TimeSpan limiet, CancellationToken annulering)
    {
        if (OperatingSystem.IsWindows())
        {
            job?.Begrens(opdracht.Geheugen);
        }

        return Bewaakt(limiet, async t =>
        {
            await Leesbericht.Schrijf(invoer, Berichtsoort.Opdracht, opdracht, [document], t).ConfigureAwait(false);
            return true;
        }, annulering);
    }

    /// <summary>Het volgende antwoord. Is het bestand niet te lezen, dan een <see cref="DocumentException"/> met de reden.</summary>
    internal async Task<Ontvangen> Ontvang(TimeSpan limiet, long maximumStukken, CancellationToken annulering)
    {
        var bericht = await Bewaakt(limiet, async t =>
            await Leesbericht.Lees(uitvoer, Leesproces.MaximumAntwoord, maximumStukken, t).ConfigureAwait(false) ?? throw new EndOfStreamException(), annulering).ConfigureAwait(false);
        if (bericht.Soort != Berichtsoort.Fout)
        {
            return bericht;
        }

        var fout = Uitpakken<Leesfout>(bericht);
        throw fout.ZonderMotor ? new ZonderMotorException() : new DocumentException(fout.Melding);
    }

    /// <summary>De inhoud van een antwoord; klopt die niet, dan is het proces niet te vertrouwen en telt het als vastgelopen.</summary>
    internal T Uitpakken<T>(Ontvangen bericht)
    {
        try
        {
            return bericht.Als<T>() ?? throw new InvalidDataException("Het antwoord is leeg.");
        }
        catch (InvalidDataException fout)
        {
            throw Vastgelopen(fout);
        }
    }

    /// <summary>
    /// Doet iets met het proces binnen een tijdslimiet. Bij overschrijding, annuleren of een kapot antwoord stopt het
    /// proces meteen; een lezen van een pipe is niet overal te annuleren, het stoppen van de andere kant wel.
    /// </summary>
    private async Task<T> Bewaakt<T>(TimeSpan limiet, Func<CancellationToken, Task<T>> doe, CancellationToken annulering)
    {
        using var tijd = CancellationTokenSource.CreateLinkedTokenSource(annulering);
        tijd.CancelAfter(limiet);
        await using var stop = tijd.Token.Register(Stop).ConfigureAwait(false);
        try
        {
            return await doe(tijd.Token).ConfigureAwait(false);
        }
        catch (Exception fout) when (fout is IOException or InvalidDataException or OperationCanceledException or ObjectDisposedException)
        {
            annulering.ThrowIfCancellationRequested();
            if (tijd.IsCancellationRequested)
            {
                throw new DocumentException("Het lezen van dit bestand duurt te lang en is gestopt.", fout);
            }

            throw Vastgelopen(fout);
        }
    }

    private LezerVastgelopenException Vastgelopen(Exception fout)
    {
        // Stopte het proces zelf (een crash of een grens van het systeem), dan is de afsluitcode er zo. Stuurde het onzin,
        // dan niet wachten.
        if (gestopt == 0 && proces.WaitForExit(fout is IOException ? 2000 : 0))
        {
            Afsluitcode = proces.ExitCode;
        }

        Stop();
        return new LezerVastgelopenException(Afsluitcode, fout);
    }

    private void Stop()
    {
        if (Interlocked.Exchange(ref gestopt, 1) == 1)
        {
            return;
        }

        try
        {
            proces.Kill(entireProcessTree: true);
        }
        catch (Exception fout) when (fout is InvalidOperationException or Win32Exception or AggregateException)
        {
            // Al gestopt.
        }
    }

    public void Dispose()
    {
        Stop();
        (job as IDisposable)?.Dispose();
        proces.Dispose();
    }
}

/// <summary>Het leesproces start niet: dat ligt aan de installatie, niet aan het bestand.</summary>
internal sealed class LezerStartNietException(Exception binnen) : Exception("Het leesproces start niet.", binnen);

/// <summary>Het leesproces viel weg of gaf onzin terug bij dit bestand.</summary>
internal sealed class LezerVastgelopenException(int? code, Exception binnen) : Exception("Het leesproces is vastgelopen.", binnen)
{
    internal int? Code { get; } = code;
}

/// <summary>De tekstherkenning kon in het leesproces niet starten.</summary>
internal sealed class ZonderMotorException() : Exception("De tekstherkenning (OCR) kon niet starten.");
