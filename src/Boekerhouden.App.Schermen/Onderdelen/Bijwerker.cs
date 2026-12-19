namespace Boekerhouden.App.Schermen.Onderdelen;

/// <summary>
/// Werkt een scherm bij zolang er iets onderweg is (een zending die verstuurd, ontvangen of herkend wordt): elke
/// 600 ms opnieuw ophalen, tot er een paar keer niets meer onderweg is. Stopt als het scherm weggaat.
/// </summary>
internal sealed class Bijwerker : IAsyncDisposable
{
    private readonly CancellationTokenSource stop = new();
    private Task lopend = Task.CompletedTask;

    /// <param name="scherm">Het scherm dat opnieuw getekend wordt.</param>
    /// <param name="ververs">Haalt de gegevens opnieuw op; waar zolang er nog iets onderweg is.</param>
    public Task Start(Scherm scherm, Func<Task<bool>> ververs)
    {
        ArgumentNullException.ThrowIfNull(scherm);
        lopend = Loop(scherm, ververs);
        return Task.CompletedTask;
    }

    private async Task Loop(Scherm scherm, Func<Task<bool>> ververs)
    {
        var rustig = 0;
        using var klok = new PeriodicTimer(TimeSpan.FromMilliseconds(600));
        try
        {
            while (rustig < 3 && await klok.WaitForNextTickAsync(stop.Token))
            {
                var onderweg = false;
                await scherm.VoerUit(async () => onderweg = await ververs());
                rustig = onderweg ? 0 : rustig + 1;
            }
        }
        catch (OperationCanceledException)
        {
            // Het scherm is weg.
        }
    }

    public async ValueTask DisposeAsync()
    {
        await stop.CancelAsync();
        await lopend;
        stop.Dispose();
    }
}
