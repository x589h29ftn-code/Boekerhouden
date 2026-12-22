using Boekerhouden.Documenten;

namespace Boekerhouden.Administratie.Diensten;

/// <summary>Het lezen van documenten: het aparte leesproces naast de app, met de tekstherkenning uit de instellingen.</summary>
internal static partial class Documentlezing
{
    internal static void Voegtoe(IServiceCollection services, IConfiguration configuratie) =>
        services.AddSingleton<IDocumentlezer>(sp =>
        {
            var log = sp.GetRequiredService<ILoggerFactory>().CreateLogger<Leesproces>();
            return new Leesproces(Opties(configuratie), melding => Waarschuwing(log, melding));
        });

    /// <summary>
    /// Tekstherkenning (OCR) voor scans en foto's: PaddleOCR (de modellen naast de app; leest foto's van bonnen veel beter)
    /// en anders Tesseract (pad in "Ocr:Tesseract", anders het zoekpad en de gebruikelijke installatiemappen).
    /// "Ocr:Motor" = "tesseract" kiest Tesseract, "Ocr:Aan" = false zet het uit. Zonder motor blijven scans in Te
    /// verwerken met een melding. De modellen laden pas als er een scan of foto komt.
    /// </summary>
    internal static Leesprocesopties Opties(IConfiguration configuratie)
    {
        if (!configuratie.GetValue("Ocr:Aan", true))
        {
            return new Leesprocesopties(Leesprocesopties.Naastdeapp, []);
        }

        var tesseract = TesseractOcr.Pad(configuratie["Ocr:Tesseract"]);
        var kiesTesseract = string.Equals(configuratie["Ocr:Motor"], "tesseract", StringComparison.OrdinalIgnoreCase);
        List<Ocrsoort> motoren = [];
        if (!kiesTesseract && PaddleOcr.ModellenAanwezig())
        {
            motoren.Add(Ocrsoort.Paddle);
        }

        if (tesseract is not null)
        {
            motoren.Add(Ocrsoort.Tesseract);
        }

        return new Leesprocesopties(Leesprocesopties.Naastdeapp, motoren, tesseract);
    }

    [LoggerMessage(Level = LogLevel.Warning, Message = "{Melding}")]
    private static partial void Waarschuwing(ILogger log, string melding);
}
