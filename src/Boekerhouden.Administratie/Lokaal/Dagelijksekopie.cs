using Boekerhouden.Administratie.Diensten;
using Microsoft.Data.Sqlite;

namespace Boekerhouden.Administratie.Lokaal;

/// <summary>
/// De dagelijkse reservekopie van de Windows-app: niet meer vóór het venster (dat hield het openen tegen, bij een grote
/// database tientallen seconden), maar op de achtergrond zodra de app open is, en daarna elk uur kijken of er weer een
/// nodig is. Een kantoorserver of een app die dagen openstaat, maakte na de start anders geen kopie meer.
/// </summary>
public sealed class Dagelijksekopie(Reservekopieen kopieen, AuditDienst audit, TimeProvider tijd)
{
    /// <summary>Hoe vaak de app kijkt of er een kopie nodig is (<see cref="Reservekopieen.DagelijkseNodig"/>: na 20 uur).</summary>
    public static readonly TimeSpan Interval = TimeSpan.FromHours(1);

    /// <summary>De tijd tussen twee keer kijken; korter in tests.</summary>
    internal TimeSpan Wachttijd { get; init; } = Interval;

    /// <summary>Maakt de kopie als die nodig is; geeft wat er misging, of leeg.</summary>
    public async Task<string?> MaakAlsNodig(Uitvoerder wie)
    {
        if (!kopieen.DagelijkseNodig())
        {
            return null;
        }

        try
        {
            // Op een eigen draad: de kopie van een grote database duurt even, en de app werkt intussen door.
            var dagelijks = await Task.Run(() => kopieen.Maak(Reservekopiesoort.Dagelijks)).ConfigureAwait(false);
            await audit.Log(wie, AuditActies.ReservekopieGemaakt, dagelijks.Bestand, "dagelijks" + (dagelijks.Opmerking is { } o ? $"; {o}" : null)).ConfigureAwait(false);
            return null;
        }
        catch (Exception fout) when (fout is IOException or UnauthorizedAccessException or InvalidOperationException or SqliteException)
        {
            return $"De dagelijkse reservekopie is niet gelukt: {fout.Message}";
        }
    }

    /// <summary>
    /// Meteen, en daarna elk <see cref="Interval"/>, tot <paramref name="stop"/>. Een fout meldt hij één keer, tot het weer lukt
    /// (niet elk uur dezelfde melding).
    /// </summary>
    public async Task Houd(Uitvoerder wie, Action<string> melden, CancellationToken stop)
    {
        ArgumentNullException.ThrowIfNull(melden);
        string? gemeld = null;
        try
        {
            using var klok = new PeriodicTimer(Wachttijd, tijd);
            do
            {
                var fout = await MaakAlsNodig(wie).ConfigureAwait(false);
                if (fout is not null && gemeld is null)
                {
                    melden(fout);
                }

                gemeld = fout;
            }
            while (await klok.WaitForNextTickAsync(stop).ConfigureAwait(false));
        }
        catch (Exception fout) when (fout is OperationCanceledException or ObjectDisposedException)
        {
            // De app sluit.
        }
    }
}
