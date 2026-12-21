namespace Boekerhouden.Documenten;

/// <summary>
/// Een OCR-motor die pas laadt bij de eerste scan of foto, en dan één keer. Het laden van PaddleOCR kost tijd en
/// geheugen (drie neurale netwerken), en de meeste facturen zijn PDF's met tekst: zo start de app zonder dat werk. De
/// kandidaten gaan op volgorde (bijv. PaddleOCR, anders Tesseract); de eerste die er is, blijft. Is er geen enkele, dan
/// geeft elke herkenning een <see cref="DocumentException"/>. Wie deze motor opruimt, ruimt ook de geladen motor op.
/// </summary>
public sealed class UitgesteldeOcr(params Func<IOcrMotor?>[] kandidaten) : IOcrMotor, IDisposable
{
    private readonly Lock slot = new();
    private IOcrMotor? motor;
    private bool geprobeerd;
    private bool opgeruimd;

    /// <summary>Is er al een motor geladen (of geprobeerd)?</summary>
    public bool Geladen
    {
        get
        {
            lock (slot)
            {
                return geprobeerd;
            }
        }
    }

    /// <summary>Hangt af van de motor die het wordt, dus die wordt hier al geladen (vlak voor de eerste herkenning).</summary>
    public bool LeestZacht => Motor() is { LeestZacht: true };

    public Task<OcrUitkomst> LeesAsync(byte[] afbeelding, CancellationToken annulering = default) => Geladenmotor().LeesAsync(afbeelding, annulering);

    public Task<OcrUitkomst> LeesAsync(byte[] afbeelding, double regelhoogte, CancellationToken annulering) => Geladenmotor().LeesAsync(afbeelding, regelhoogte, annulering);

    public Task<Tekstligging?> LiggingAsync(byte[] foto, CancellationToken annulering = default) => Geladenmotor().LiggingAsync(foto, annulering);

    private IOcrMotor Geladenmotor() => Motor() ?? throw new DocumentException("De tekstherkenning (OCR) kon niet starten.");

    private IOcrMotor? Motor()
    {
        lock (slot)
        {
            ObjectDisposedException.ThrowIf(opgeruimd, this);
            if (!geprobeerd)
            {
                geprobeerd = true;
                motor = kandidaten.Select(k => k()).FirstOrDefault(m => m is not null);
            }

            return motor;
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
            (motor as IDisposable)?.Dispose();
        }
    }
}
