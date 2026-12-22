using System.Diagnostics;
using System.Net;
using System.Net.Sockets;
using System.Text;
using System.Text.Json;

namespace Boekerhouden.Documenten.Tests;

/// <summary>Eén leesproces-beheerder voor de tests die alleen lezen.</summary>
public sealed class LeesprocesFixture : IDisposable
{
    public List<string> Log { get; } = [];

    public Leesproces Lezer { get; }

    public LeesprocesFixture() => Lezer = Maak(Log);

    internal static Leesproces Maak(List<string> log, Func<Leesprocesopties, Leesprocesopties>? pas = null)
    {
        var opties = new Leesprocesopties(Leesprocesopties.Naastdeapp, [Ocrsoort.Paddle]);
        return new Leesproces(pas is null ? opties : pas(opties), melding =>
        {
            lock (log)
            {
                log.Add(melding);
            }
        });
    }

    public void Dispose() => Lezer.Dispose();
}

/// <summary>
/// Documenten lezen in het aparte proces (beveiliging §4.15): dezelfde uitkomst als in het eigen proces, en een bestand
/// dat het geheugen of de tijd opmaakt, kost alleen dat proces.
/// </summary>
public sealed class LeesprocesTests(LeesprocesFixture fixture) : IClassFixture<LeesprocesFixture>
{
    private static readonly DirecteLezer Direct = new();

    private static string Als(object? waarde) => JsonSerializer.Serialize(waarde, Leesbericht.Json);

    [Fact]
    public async Task Een_pdf_geeft_dezelfde_tekst_als_in_het_eigen_proces()
    {
        foreach (var pdf in (byte[][])[PdfHerkenningTests.Webwinkelfactuur(), FictiefAfschrift.OktoberPdf(), FictieveJaarrekening.Pdf(), FictiefLoonjournaal.Pdf()])
        {
            var verwacht = await Direct.Lees(pdf);
            var gelezen = await fixture.Lezer.Lees(pdf);
            Assert.NotEmpty(gelezen.Woorden);
            Assert.Equal(Als(verwacht), Als(gelezen));
            Assert.Equal(verwacht.Tekst, gelezen.Tekst);
            Assert.Equal(Als(await Direct.Woorden(pdf)), Als(await fixture.Lezer.Woorden(pdf)));
        }
    }

    [Fact]
    public async Task Een_stapel_en_de_losse_delen_ook()
    {
        var pdf = FictieveStapel.Pdf();
        var paginas = await fixture.Lezer.Stapelpaginas(pdf);
        Assert.Equal(Als(await Direct.Stapelpaginas(pdf)), Als(paginas));

        IReadOnlyList<IReadOnlyList<int>> groepen = [[1], [], [2, 3]];
        var delen = await fixture.Lezer.Splits(pdf, groepen);
        Assert.Equal([1, 2], delen.Select(d => PdfStapel.Paginas(d).Count));
        Assert.Equal(paginas[1].Regels, PdfStapel.Paginas(delen[1])[0].Regels);

        var fout = await Assert.ThrowsAsync<DocumentException>(() => fixture.Lezer.Splits(pdf, [[1], [1]]));
        Assert.Contains("staat er dubbel in", fout.Message, StringComparison.Ordinal);
    }

    [Fact]
    public async Task Een_staat_in_excel_ook()
    {
        var xlsx = ExcelActivastaatTests.Staat();
        Assert.Equal(Als(await Direct.Excelstaat(xlsx)), Als(await fixture.Lezer.Excelstaat(xlsx)));
        await Assert.ThrowsAsync<DocumentException>(() => fixture.Lezer.Excelstaat([1, 2, 3]));
    }

    [PaddleFact]
    public async Task Een_foto_en_een_gescande_pagina_met_tekstherkenning()
    {
        Assert.True(fixture.Lezer.KanOcr);
        var foto = await fixture.Lezer.Ocr(FotoverbeteringTests.Bon());
        Assert.NotNull(foto?.Pdf);
        Assert.Equal(".pdf", Bestandssoort.Extensie(foto.Pdf));
        Assert.True(foto.Woorden.Count > 10);

        var scans = new List<Stapelscan>();
        await foreach (var scan in fixture.Lezer.OcrPaginas(OcrTests.GescandePdf(), [1, 99, 1]))
        {
            scans.Add(scan);
        }

        // Een pagina die er niet is, houdt de rest niet tegen.
        Assert.Equal([1, 99, 1], scans.Select(s => s.Pagina));
        Assert.True(scans[0].Woorden.Count > 10);
        Assert.Empty(scans[1].Woorden);
        Assert.Equal(Als(scans[0]), Als(scans[2]));
    }

    [OcrFact]
    public async Task Tesseract_werkt_met_dezelfde_afscherming()
    {
        using var lezer = LeesprocesFixture.Maak([], o => o with { Ocr = [Ocrsoort.Tesseract], Tesseract = TesseractOcr.Pad() });
        var laag = await lezer.Ocr(OcrTests.Scan());
        Assert.True(laag!.Woorden.Count > 10);
        if (OperatingSystem.IsLinux())
        {
            Assert.True(lezer.Afscherming!.Netwerk);
        }
    }

    [PaddleFact]
    public async Task Start_de_ene_tekstherkenning_niet_dan_de_andere()
    {
        var log = new List<string>();
        using var lezer = LeesprocesFixture.Maak(log, o => o with { Ocr = [Ocrsoort.Tesseract, Ocrsoort.Paddle], Tesseract = "/bestaat/niet/tesseract" });
        Assert.NotEmpty((await lezer.Ocr(OcrTests.Scan()))!.Woorden);
        Assert.Single(log, m => m.Contains("Tesseract start niet", StringComparison.Ordinal));

        using var geen = LeesprocesFixture.Maak([], o => o with { Ocr = [Ocrsoort.Tesseract], Tesseract = "/bestaat/niet/tesseract" });
        var fout = await Assert.ThrowsAsync<DocumentException>(() => geen.Ocr(OcrTests.Scan()));
        Assert.Equal("De tekstherkenning (OCR) kon niet starten.", fout.Message);
    }

    [Fact]
    public async Task Een_onleesbaar_bestand_geeft_dezelfde_melding()
    {
        foreach (var inhoud in (byte[][])["%PDF-1.7 en dan niets"u8.ToArray(), "geen pdf"u8.ToArray(), []])
        {
            var verwacht = await Assert.ThrowsAsync<DocumentException>(() => Direct.Lees(inhoud));
            var fout = await Assert.ThrowsAsync<DocumentException>(() => fixture.Lezer.Lees(inhoud));
            Assert.Equal(verwacht.Message, fout.Message);
        }

        Assert.DoesNotContain(fixture.Log, m => m.Contains("viel om", StringComparison.Ordinal));
    }

    [Fact]
    public async Task Een_bestand_dat_het_geheugen_vult_kost_alleen_het_leesproces()
    {
        // Een paar kilobyte die uitgepakt 1,5 GB is, met een grens van 400 MB.
        var bom = VijandigePdf.Geheugenbom(1536);
        Assert.True(bom.Length < 50_000, $"{bom.Length}");
        using var lezer = LeesprocesFixture.Maak([], o => o with { Grens = o.Grens with { Geheugen = 400L * 1024 * 1024 } });
        _ = await lezer.Lees(PdfHerkenningTests.Webwinkelfactuur());

        // Een nette fout of een document zonder tekst: beide goed, als het maar binnen de grens blijft.
        var lezen = lezer.Lees(bom);
        var piek = 0L;
        while (!lezen.IsCompleted)
        {
            foreach (var proces in Process.GetProcessesByName("Sifer.Lezer"))
            {
                using (proces)
                {
                    piek = Math.Max(piek, proces.WorkingSet64);
                }
            }

            await Task.Delay(20);
        }

        if (lezen.IsCompletedSuccessfully)
        {
            Assert.Empty((await lezen).Woorden);
        }
        else
        {
            await Assert.ThrowsAsync<DocumentException>(() => lezen);
        }

        // Naast de grens voor gegevens telt hier ook de programmacode mee (zo'n 100 MB).
        if (OperatingSystem.IsLinux())
        {
            Assert.InRange(piek, 1, 600L * 1024 * 1024);
        }

        Assert.NotEmpty((await lezer.Lees(PdfHerkenningTests.Webwinkelfactuur())).Woorden);
    }

    [Fact]
    public async Task Een_bestand_dat_te_lang_duurt_wordt_gestopt()
    {
        using var lezer = LeesprocesFixture.Maak([], o => o with { Grens = o.Grens with { Tijd = TimeSpan.FromSeconds(1.5) } });
        _ = await lezer.Lees(PdfHerkenningTests.Webwinkelfactuur());
        var klok = Stopwatch.StartNew();
        var fout = await Assert.ThrowsAsync<DocumentException>(() => lezer.Lees(VijandigePdf.Tijdvreter(60)));
        Assert.Contains("duurt te lang", fout.Message, StringComparison.Ordinal);
        Assert.True(klok.Elapsed < TimeSpan.FromSeconds(20), $"{klok.Elapsed}");
    }

    [Fact]
    public async Task Annuleren_stopt_het_lezen()
    {
        using var stop = new CancellationTokenSource(TimeSpan.FromMilliseconds(500));
        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => fixture.Lezer.Lees(VijandigePdf.Tijdvreter(60), stop.Token));
    }

    [Fact]
    public async Task Veel_tegelijk_en_door_elkaar()
    {
        var pdfs = Enumerable.Range(1, 12).Select(i => FictiefLoonjournaal.Pdf($"{i}.000,00")).ToList();
        var gelezen = await Task.WhenAll(pdfs.Select(p => fixture.Lezer.Lees(p)));
        for (var i = 0; i < pdfs.Count; i++)
        {
            Assert.Contains($"{i + 1}.000,00", gelezen[i].Tekst, StringComparison.Ordinal);
        }
    }

    [Fact]
    public async Task Staat_het_programma_er_niet_dan_wordt_niets_geopend()
    {
        var log = new List<string>();
        using var lezer = LeesprocesFixture.Maak(log, o => o with { Programma = Path.Combine(AppContext.BaseDirectory, "bestaat-niet") });
        var fout = await Assert.ThrowsAsync<DocumentException>(() => lezer.Lees(PdfHerkenningTests.Webwinkelfactuur()));
        Assert.StartsWith("Het lezen van documenten start niet.", fout.Message, StringComparison.Ordinal);
        Assert.Contains(log, m => m.Contains("start niet", StringComparison.Ordinal));
    }

    [Fact]
    public async Task Het_proces_krijgt_geen_instellingen_of_wachtwoorden_mee()
    {
        Environment.SetEnvironmentVariable("ConnectionStrings__Proef", "Password=geheim-van-de-app");
        using var proces = await Lezerproces.Start(new Leesprocesopties(Leesprocesopties.Naastdeapp, []), null);
        Assert.True(proces.Leeft);
        if (OperatingSystem.IsLinux())
        {
            var omgeving = await File.ReadAllTextAsync($"/proc/{proces.Id}/environ");
            Assert.DoesNotContain("geheim", omgeving, StringComparison.Ordinal);
            Assert.DoesNotContain("ConnectionStrings", omgeving, StringComparison.Ordinal);
            Assert.Contains("ORT_DISABLE_TELEMETRY=1", omgeving, StringComparison.Ordinal);
            Assert.True(proces.Afscherming.Volledig, $"{proces.Afscherming}");
        }

        proces.Dispose();
        Assert.False(proces.Leeft);
    }
}

/// <summary>Het leesproces probeert alles wat een aanvaller erin zou willen; op Linux mag er niets lukken.</summary>
public sealed class LeesprocesOntsnappingTests
{
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task Geen_bestanden_geen_netwerk_geen_programmas(bool tesseract)
    {
        if (!OperatingSystem.IsLinux() || (tesseract && TesseractOcr.Pad() is null))
        {
            return;
        }

        // Een geheim van de app, op een plek waar de app het zelf ook heeft: naast de programmabestanden.
        var geheim = Path.Combine(AppContext.BaseDirectory, $"appsettings.Proef{tesseract}.json");
        await File.WriteAllTextAsync(geheim, "{}");
        using var luisteraar = new TcpListener(IPAddress.Loopback, 0);
        luisteraar.Start();
        var start = new ProcessStartInfo(Leesprocesopties.Naastdeapp) { RedirectStandardOutput = true, RedirectStandardError = true };
        foreach (var argument in (string[])["--proef", $"--bestand={geheim}", $"--poort={((IPEndPoint)luisteraar.LocalEndpoint).Port}", $"--proces={Environment.ProcessId}",
            tesseract ? "--ocr=tesseract" : "--ocr=paddle", $"--tesseract={TesseractOcr.Pad()}"])
        {
            start.ArgumentList.Add(argument);
        }

        using var proces = Process.Start(start)!;
        var fouten = proces.StandardError.ReadToEndAsync();
        var uitvoer = await proces.StandardOutput.ReadToEndAsync();
        await proces.WaitForExitAsync();
        File.Delete(geheim);

        Assert.True(proces.ExitCode == 0, uitvoer + await fouten);
        Assert.DoesNotContain("OPEN", uitvoer, StringComparison.Ordinal);
        Assert.DoesNotContain("FOUT", uitvoer, StringComparison.Ordinal);
        Assert.Equal(7, uitvoer.Split('\n').Count(r => r.StartsWith("dicht", StringComparison.Ordinal)));
        Assert.Contains("wijzigen ja, lezen ja, netwerk ja, programma's ja, geheugen ja", uitvoer, StringComparison.Ordinal);
        Assert.False(luisteraar.Pending());
    }
}

/// <summary>
/// De app vertrouwt het leesproces niet: een overgenomen proces kan onzin terugsturen, zwijgen of stoppen. Nagebootst met
/// een script dat zich netjes meldt en dan iets anders doet.
/// </summary>
public sealed class VijandigLeesprocesTests : IDisposable
{
    private readonly string map = Directory.CreateTempSubdirectory("lezer").FullName;
    private readonly List<string> log = [];

    public void Dispose() => Directory.Delete(map, recursive: true);

    private static readonly byte[] Pdf = "%PDF-1.7"u8.ToArray();

    private async Task<Leesproces> Bootsna(params byte[][] antwoorden)
    {
        using var uit = new MemoryStream();
        await Leesbericht.Schrijf(uit, Berichtsoort.Klaar, Afscherming.Geen);
        foreach (var antwoord in antwoorden)
        {
            uit.Write(antwoord);
        }

        await File.WriteAllBytesAsync(Path.Combine(map, "antwoord"), uit.ToArray());
        var script = Path.Combine(map, "lezer.sh");
        await File.WriteAllTextAsync(script, $"#!/bin/sh\ncat '{map}/antwoord'\nexec sleep 30\n");
        if (!OperatingSystem.IsWindows())
        {
            File.SetUnixFileMode(script, UnixFileMode.UserRead | UnixFileMode.UserWrite | UnixFileMode.UserExecute);
        }

        return LeesprocesFixture.Maak(log, o => o with { Programma = script, Voorraad = 0, Grens = o.Grens with { Tijd = TimeSpan.FromSeconds(3) }, Stapelgrens = o.Stapelgrens with { Tijd = TimeSpan.FromSeconds(3) } });
    }

    private static async Task<byte[]> Bericht<T>(Berichtsoort soort, T inhoud, params byte[][] stukken)
    {
        using var uit = new MemoryStream();
        await Leesbericht.Schrijf(uit, soort, inhoud, stukken);
        return uit.ToArray();
    }

    [Fact]
    public async Task Onzin_een_verkeerd_antwoord_of_een_ontbrekend_veld_is_een_onleesbaar_bestand()
    {
        if (OperatingSystem.IsWindows())
        {
            return;
        }

        byte[][] antwoorden =
        [
            Encoding.ASCII.GetBytes("dit is geen bericht, maar wel lang genoeg"),
            await Bericht(Berichtsoort.Uitkomst, "een tekst in plaats van een lijst"),
            await Bericht(Berichtsoort.Uitkomst, new { Paginas = 1 }),
            await Bericht<object?>(Berichtsoort.Uitkomst, null),
            await Bericht(Berichtsoort.Uitkomst, new { Paginas = 1, Regels = (string[]?)null, Bijlagen = Array.Empty<int>(), Woorden = Array.Empty<int>() }),
            await Bericht(Berichtsoort.Pagina, new Stapelscan(1, [])),
            await Bericht(Berichtsoort.Uitkomst, new PdfInhoud(1, [], [], []), [1, 2, 3]),
            // Zegt 200 MB te sturen en stuurt niets.
            [(byte)Berichtsoort.Uitkomst, 0, 0, 128, 12, 0, 0, 0, 0],
        ];
        foreach (var antwoord in antwoorden)
        {
            using var lezer = await Bootsna(antwoord);
            await Assert.ThrowsAsync<DocumentException>(() => lezer.Lees(Pdf));
        }

        // In het log staat dat het misging, niet wat het proces stuurde.
        Assert.Contains(log, m => m.Contains("viel om bij Lees", StringComparison.Ordinal));
        Assert.DoesNotContain(log, m => m.Contains("geen bericht", StringComparison.Ordinal));
    }

    [Fact]
    public async Task Losse_delen_moeten_kloppen()
    {
        if (OperatingSystem.IsWindows())
        {
            return;
        }

        using (var teWeinig = await Bootsna(await Bericht(Berichtsoort.Uitkomst, true, Pdf)))
        {
            await Assert.ThrowsAsync<DocumentException>(() => teWeinig.Splits(Pdf, [[1], [2]]));
        }

        using var programma = await Bootsna(await Bericht(Berichtsoort.Uitkomst, true, Pdf, "MZ een programma"u8.ToArray()));
        await Assert.ThrowsAsync<DocumentException>(() => programma.Splits(Pdf, [[1], [2]]));
    }

    [Fact]
    public async Task Een_foto_komt_als_pdf_terug_of_niet()
    {
        if (OperatingSystem.IsWindows())
        {
            return;
        }

        using var lezer = await Bootsna(await Bericht(Berichtsoort.Uitkomst, new Ocruitkomst(new Ocrlaag([], "MZ een programma"u8.ToArray()))));
        await Assert.ThrowsAsync<DocumentException>(() => lezer.Ocr([0xFF, 0xD8, 0xFF]));
    }

    [Fact]
    public async Task Een_stapel_waarvan_het_lezen_steeds_vastloopt_houdt_een_keer_op()
    {
        if (OperatingSystem.IsWindows())
        {
            return;
        }

        // Steeds pagina 1, ook als er een andere gevraagd is.
        using var lezer = await Bootsna(await Bericht(Berichtsoort.Pagina, new Stapelscan(1, [new Tekstwoord(1, "een", 0, 0, 1, 1)])));
        var scans = new List<Stapelscan>();
        await foreach (var scan in lezer.OcrPaginas(Pdf, [1, 2, 3, 4, 5, 6, 7]))
        {
            scans.Add(scan);
        }

        Assert.Equal([1, 2, 3, 4, 5, 6, 7], scans.Select(s => s.Pagina));
        Assert.Equal(1, scans.Count(s => s.Woorden.Count > 0));
    }

    [Fact]
    public async Task Een_genoemde_lengte_kost_nog_geen_geheugen()
    {
        // 200 MB aangekondigd, niets gestuurd: er is niets klaargezet voor wat er niet komt.
        byte[] kop = [(byte)Berichtsoort.Uitkomst, 0, 0, 128, 12, 0, 0, 0, 0];
        var voor = GC.GetAllocatedBytesForCurrentThread();
        await Assert.ThrowsAsync<EndOfStreamException>(() => Leesbericht.Lees(new MemoryStream(kop), Leesproces.MaximumAntwoord, 0));
        Assert.True(GC.GetAllocatedBytesForCurrentThread() - voor < 4 * 1024 * 1024);

        // Boven de grens: meteen weg, voordat er iets gelezen is.
        await Assert.ThrowsAsync<InvalidDataException>(() => Leesbericht.Lees(new MemoryStream(kop), 1024, 0));
        await Assert.ThrowsAsync<InvalidDataException>(() => Leesbericht.Lees(new MemoryStream([4, 0, 0, 0, 0, 255, 255, 255, 127]), 1024, 0));
        await Assert.ThrowsAsync<InvalidDataException>(() => Leesbericht.Lees(new MemoryStream([4, 0, 0, 0, 0, 1, 0, 0, 0, 255, 255, 255, 255]), 1024, 1024));
        Assert.Null(await Leesbericht.Lees(new MemoryStream(), 1024, 0));
    }
}
