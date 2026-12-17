using System.Collections.Concurrent;
using System.Diagnostics;
using System.IO.Pipes;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;

namespace Boekerhouden.Administratie.Lokaal;

/// <summary>
/// Eén Sifer tegelijk per gebruiker en gegevensmap (de Windows-app). Wie het slot heeft, is de eerste; een volgende
/// start (bijv. dubbelklikken op een afschrift) geeft zijn bestanden aan de eerste en stopt. De eerste luistert vanaf
/// het moment dat hij het slot heeft, ook als het venster er nog niet is: bestanden wachten tot <see cref="Koppel"/>.
/// Bij opnieuw starten (<see cref="Herstartoptie"/>) wacht de nieuwe start tot de vorige het slot loslaat, in plaats
/// van zijn (lege) lijst aan de stervende vorige te geven en te stoppen.
/// </summary>
public sealed class Eenmalig : IDisposable
{
    /// <summary>De optie op de opdrachtregel waarmee de app zichzelf opnieuw start.</summary>
    public const string Herstartoptie = "--herstart";

    private static readonly TimeSpan Stap = TimeSpan.FromMilliseconds(250);
    private readonly Mutex slot;
    private readonly string naam;
    private readonly ConcurrentQueue<IReadOnlyList<string>> wachtrij = new();
    private readonly CancellationTokenSource stoppen = new();
    private readonly Lock vergrendeling = new();
    private Action<IReadOnlyList<string>>? ontvanger;
    private Task? luisteraar;
    private bool losgelaten;

    private Eenmalig(Mutex slot, string naam)
    {
        this.slot = slot;
        this.naam = naam;
    }

    /// <summary>
    /// Het slot nemen of de bestanden doorgeven. Geeft het slot terug als deze start de eerste is (houd het vast zolang
    /// de app draait), of null als de bestanden zijn doorgegeven aan de Sifer die al draait. Sluit de vorige net af
    /// (geen gehoor op de pijp), dan wacht deze start tot het slot vrijkomt. Lukt geen van beide binnen
    /// <paramref name="wachten"/>, dan <see cref="TimeoutException"/>. Bij <paramref name="herstart"/> alleen wachten
    /// op het slot: de vorige is aan het afsluiten en moet niets meer krijgen.
    /// </summary>
    public static Eenmalig? Begin(string map, IReadOnlyList<string> bestanden, bool herstart, TimeSpan wachten)
    {
        ArgumentNullException.ThrowIfNull(bestanden);
        var naam = Naam(map);
        var slot = new Mutex(false, $@"Local\{naam}");
        var klok = Stopwatch.StartNew();
        try
        {
            while (true)
            {
                if (Neem(slot, Stap))
                {
                    return new Eenmalig(slot, naam);
                }

                if (!herstart && GeefDoor(naam, bestanden, Stap))
                {
                    slot.Dispose();
                    return null;
                }

                if (klok.Elapsed >= wachten)
                {
                    throw new TimeoutException("Sifer draait al, maar reageert niet.");
                }
            }
        }
        catch
        {
            slot.Dispose();
            throw;
        }
    }

    /// <summary>Of de opdrachtregel een herstart is (de app startte zichzelf opnieuw).</summary>
    public static bool IsHerstart(IEnumerable<string> args) => args.Contains(Herstartoptie, StringComparer.Ordinal);

    /// <summary>Per gebruiker en gegevensmap (een proef in een eigen map stoort de gewone app niet).</summary>
    public static string Naam(string map) =>
        $"Sifer-{Environment.UserName}-{Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(Path.GetFullPath(map).ToUpperInvariant())))[..16]}";

    /// <summary>Luisteren naar een volgende start; wat binnenkomt vóór <see cref="Koppel"/> wacht in een rij.</summary>
    public void Luister()
    {
        luisteraar ??= Task.Run(() => LuisterLus(stoppen.Token));
    }

    /// <summary>Het venster is er: eerst wat al wachtte, daarna alles wat binnenkomt (op een andere draad).</summary>
    public void Koppel(Action<IReadOnlyList<string>> ontvangen)
    {
        ArgumentNullException.ThrowIfNull(ontvangen);
        lock (vergrendeling)
        {
            ontvanger = ontvangen;
            while (wachtrij.TryDequeue(out var bestanden))
            {
                ontvangen(bestanden);
            }
        }
    }

    /// <summary>
    /// Niet meer luisteren (het venster is dicht). Een volgende start krijgt dan geen gehoor en wacht op het slot,
    /// in plaats van zijn bestanden aan een venster te geven dat er niet meer is.
    /// </summary>
    public void Stop()
    {
        lock (vergrendeling)
        {
            ontvanger = null;
        }

        if (!stoppen.IsCancellationRequested)
        {
            stoppen.Cancel();
        }

        try
        {
            luisteraar?.Wait(TimeSpan.FromSeconds(2));
        }
        catch (AggregateException)
        {
            // Afgebroken: precies de bedoeling.
        }
    }

    /// <summary>Stoppen en het slot loslaten (op de draad die het nam), zodat een herstart direct verder kan.</summary>
    public void Dispose()
    {
        Stop();
        if (!losgelaten)
        {
            losgelaten = true;
            try
            {
                slot.ReleaseMutex();
            }
            catch (ApplicationException)
            {
                // Een andere draad: het slot komt vrij als het proces stopt.
            }

            slot.Dispose();
        }

        stoppen.Dispose();
    }

    private static bool Neem(Mutex slot, TimeSpan wachten)
    {
        try
        {
            return slot.WaitOne(wachten);
        }
        catch (AbandonedMutexException)
        {
            // De vorige stopte zonder los te laten (bijv. vastgelopen en afgesloten): het slot is nu van deze start.
            return true;
        }
    }

    private static bool GeefDoor(string naam, IReadOnlyList<string> bestanden, TimeSpan wachten)
    {
        try
        {
            using var pijp = new NamedPipeClientStream(".", naam, PipeDirection.Out);
            pijp.Connect(wachten);
            using var schrijver = new StreamWriter(pijp, new UTF8Encoding(false));
            schrijver.Write(JsonSerializer.Serialize(bestanden));
            return true;
        }
        catch (Exception fout) when (fout is TimeoutException or IOException or UnauthorizedAccessException)
        {
            return false;
        }
    }

    private async Task LuisterLus(CancellationToken stop)
    {
        while (!stop.IsCancellationRequested)
        {
            try
            {
                await using var pijp = new NamedPipeServerStream(naam, PipeDirection.In, 1, PipeTransmissionMode.Byte, PipeOptions.Asynchronous);
                await pijp.WaitForConnectionAsync(stop).ConfigureAwait(false);
                using var lezer = new StreamReader(pijp, Encoding.UTF8);
                var bestanden = JsonSerializer.Deserialize<string[]>(await lezer.ReadToEndAsync(stop).ConfigureAwait(false)) ?? [];
                Ontvang([.. bestanden.Where(File.Exists)]);
            }
            catch (OperationCanceledException)
            {
                return;
            }
            catch (IOException)
            {
                // Een afgebroken start, of de pijp van een vorige Sifer is nog niet weg: even wachten en opnieuw.
                await Wacht(stop).ConfigureAwait(false);
            }
            catch (JsonException)
            {
                // Iets anders dan een lijst bestanden: negeren.
            }
        }
    }

    private void Ontvang(IReadOnlyList<string> bestanden)
    {
        lock (vergrendeling)
        {
            if (ontvanger is { } o)
            {
                o(bestanden);
            }
            else if (!stoppen.IsCancellationRequested)
            {
                wachtrij.Enqueue(bestanden);
            }
        }
    }

    private static async Task Wacht(CancellationToken stop)
    {
        try
        {
            await Task.Delay(Stap, stop).ConfigureAwait(false);
        }
        catch (OperationCanceledException)
        {
            // Stoppen.
        }
    }
}
