using Boekerhouden.Documenten;
using UglyToad.PdfPig.Content;
using UglyToad.PdfPig.Core;
using UglyToad.PdfPig.Fonts.Standard14Fonts;
using UglyToad.PdfPig.Writer;

namespace Boekerhouden.Lezer;

/// <summary>
/// Leest één document voor de app: afsluiten, warmdraaien, melden dat het klaarstaat, op de opdracht wachten, antwoorden
/// en stoppen. Stopt de app, dan gaat stdin dicht en stopt dit proces ook.
/// </summary>
internal static class Leesdienst
{
    internal static async Task<int> Draai(Startopties opties)
    {
        var afscherming = opties.Sluitaf();

        await using var invoer = Console.OpenStandardInput();
        await using var uitvoer = Console.OpenStandardOutput();

        // Wat een bibliotheek zou printen, hoort niet tussen de antwoorden.
        Console.SetOut(TextWriter.Null);

        // Na het afsluiten: zo blijkt meteen of het lezen zo nog werkt, en is .NET klaar met vertalen als het document komt.
        Draaiwarm();
        await Leesbericht.Schrijf(uitvoer, Berichtsoort.Klaar, afscherming);

        if (await Leesbericht.Lees(invoer, 16 * 1024 * 1024, PdfStapel.MaximumBytes) is not { Soort: Berichtsoort.Opdracht, Stukken: [var document] } bericht
            || bericht.Als<Leesopdracht>() is not { } opdracht)
        {
            return 0;
        }

        if (OperatingSystem.IsLinux())
        {
            Linuxafscherming.Geheugengrens(opdracht.Geheugen);
        }

        var motor = opties.Motor();
        var lezer = new DirecteLezer(motor);
        try
        {
            switch (opdracht.Vraag)
            {
                case Leesvraag.Lees:
                    await Leesbericht.Schrijf(uitvoer, Berichtsoort.Uitkomst, await lezer.Lees(document));
                    break;
                case Leesvraag.Woorden:
                    await Leesbericht.Schrijf(uitvoer, Berichtsoort.Uitkomst, await lezer.Woorden(document));
                    break;
                case Leesvraag.Stapelpaginas:
                    await Leesbericht.Schrijf(uitvoer, Berichtsoort.Uitkomst, await lezer.Stapelpaginas(document));
                    break;
                case Leesvraag.Splits:
                    await Leesbericht.Schrijf(uitvoer, Berichtsoort.Uitkomst, true, await lezer.Splits(document, opdracht.Groepen ?? []));
                    break;
                case Leesvraag.Ocr:
                    await Leesbericht.Schrijf(uitvoer, Berichtsoort.Uitkomst, new Ocruitkomst(await lezer.Ocr(document)));
                    break;
                case Leesvraag.OcrPaginas:
                    await foreach (var pagina in lezer.OcrPaginas(document, opdracht.Paginas ?? []))
                    {
                        await Leesbericht.Schrijf(uitvoer, Berichtsoort.Pagina, pagina);
                    }

                    break;
                case Leesvraag.Excelstaat:
                    await Leesbericht.Schrijf(uitvoer, Berichtsoort.Uitkomst, await lezer.Excelstaat(document));
                    break;
                case Leesvraag.Proef when opdracht.Doel is { } doel:
                    await Leesbericht.Schrijf(uitvoer, Berichtsoort.Uitkomst, Zelfproef.Probeer(doel));
                    break;
                default:
                    return 3;
            }
        }
        catch (DocumentException fout)
        {
            await Leesbericht.Schrijf(uitvoer, Berichtsoort.Fout, new Leesfout(fout.Message, motor is UitgesteldeOcr { ZonderMotor: true }));
        }

        // Niet netjes opruimen: het geheugen met het document gaat met het proces weg.
        return 0;
    }

    /// <summary>Leest een eigen PDF van één regel.</summary>
    internal static void Draaiwarm()
    {
        using var bouwer = new PdfDocumentBuilder();
        bouwer.AddPage(595, 842).AddText("Sifer 1", 12, new PdfPoint(50, 700), bouwer.AddStandard14Font(Standard14Font.Helvetica));
        _ = PdfTekst.Lees(bouwer.Build());
    }
}
