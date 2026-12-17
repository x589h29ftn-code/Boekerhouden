namespace Boekerhouden.Administratie.Components.Gedeeld;

/// <summary>
/// Iets pas doen als de gebruiker even stopt met typen, bijv. zoeken: elke nieuwe aanroep breekt de vorige af (ook als
/// die al bezig is, via het token) en wacht eerst <paramref name="wachttijd"/>. Zo zoekt het zoekvenster niet bij elke
/// toets de hele administratie door.
/// </summary>
public sealed class Typpauze(TimeSpan wachttijd) : IDisposable
{
    /// <summary>De gewone wachttijd na de laatste toets.</summary>
    public static readonly TimeSpan Standaard = TimeSpan.FromMilliseconds(250);

    private CancellationTokenSource? lopend;

    /// <summary>
    /// Wacht en voert dan <paramref name="werk"/> uit, met een token dat afbreekt zodra er een nieuwe aanroep komt.
    /// Geeft onwaar als het werk is afgebroken (of niet meer aan de beurt kwam); het afbreken zelf geeft geen fout.
    /// </summary>
    public async Task<bool> Voer(Func<CancellationToken, Task> werk)
    {
        ArgumentNullException.ThrowIfNull(werk);
        var bron = new CancellationTokenSource();
        Interlocked.Exchange(ref lopend, bron)?.Cancel();
        try
        {
            await Task.Delay(wachttijd, bron.Token);
            await werk(bron.Token);
            return !bron.IsCancellationRequested;
        }
        catch (OperationCanceledException) when (bron.IsCancellationRequested)
        {
            return false;
        }
        finally
        {
            // Alleen opruimen als er intussen geen nieuwe is: die kan de bron nog willen afbreken.
            if (Interlocked.CompareExchange(ref lopend, null, bron) == bron)
            {
                bron.Dispose();
            }
        }
    }

    /// <summary>Breekt af wat wacht of loopt (bijv. bij het sluiten van het venster).</summary>
    public void Stop() => Interlocked.Exchange(ref lopend, null)?.Cancel();

    public void Dispose() => Stop();
}
