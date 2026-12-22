using System.Diagnostics.CodeAnalysis;
using Boekerhouden.Documenten;

namespace Boekerhouden.Lezer;

/// <summary>De opties waarmee de app het leesproces start, en het afsluiten daarvan.</summary>
/// <param name="Ocr">De tekstherkenning; leeg als die niet gevraagd is.</param>
/// <param name="Tesseract">Het pad van Tesseract, alleen als dat de tekstherkenning is.</param>
internal sealed record Startopties(Ocrsoort? Ocr, string? Tesseract, bool Opnieuwgestart, bool BestandenDicht)
{
    /// <summary>Staat in de omgeving na het opnieuw starten (Linux), met de uitkomst van stap 1.</summary>
    private const string Merk = "SIFER_LEZER_BESTANDEN";

    /// <summary>De grens bij het starten; per document gaat hij omlaag.</summary>
    internal const long Geheugen = 4096L * 1024 * 1024;

    internal static Startopties Van(string[] args)
    {
        string? Waarde(string naam) => args.FirstOrDefault(a => a.StartsWith(naam + "=", StringComparison.Ordinal))?[(naam.Length + 1)..];
        var ocr = Waarde("--ocr") switch { "paddle" => Ocrsoort.Paddle, "tesseract" => Ocrsoort.Tesseract, _ => (Ocrsoort?)null };
        var merk = Environment.GetEnvironmentVariable(Merk);
        return new Startopties(ocr, ocr == Ocrsoort.Tesseract ? Waarde("--tesseract") : null, merk is not null, merk == "dicht");
    }

    /// <summary>
    /// Sluit het proces af en zegt wat er gelukt is. Op Linux start het programma daarvoor één keer opnieuw; die eerste
    /// keer komt deze methode dus niet terug.
    /// </summary>
    [SuppressMessage("Performance", "CA1822", Justification = "Hoort bij de opties.")]
    internal Afscherming Sluitaf()
    {
        if (OperatingSystem.IsLinux())
        {
            if (!Opnieuwgestart)
            {
                Linuxafscherming.Opnieuw($"{Merk}={(Linuxafscherming.Voorbereiden(Geheugen, Tesseract) ? "dicht" : "open")}");
            }

            // Zonder opnieuw starten geldt de afscherming van bestanden maar voor één thread: dat telt niet.
            var aanroepen = Linuxafscherming.Afsluiten(programmas: Tesseract is not null);
            return new Afscherming(Wijzigen: BestandenDicht, Lezen: BestandenDicht, Netwerk: aanroepen, Programmas: aanroepen, Geheugen: Linuxafscherming.Geheugengrens(Geheugen));
        }

        // Op Windows zet de app het proces in een job (geheugen, andere programma's); die meldt dat zelf.
        return Afscherming.Geen with { Wijzigen = OperatingSystem.IsWindows() && Windowsafscherming.Verlaag() };
    }

    internal IOcrMotor? Motor() => Ocr switch
    {
        Ocrsoort.Paddle => new UitgesteldeOcr(() => PaddleOcr.Zoek()),
        Ocrsoort.Tesseract => new UitgesteldeOcr(() => TesseractOcr.Zoek(Tesseract)),
        _ => null,
    };
}
