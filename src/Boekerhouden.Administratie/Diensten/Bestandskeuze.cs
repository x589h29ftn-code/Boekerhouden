using Microsoft.AspNetCore.Components.Forms;
using Microsoft.JSInterop;

namespace Boekerhouden.Administratie.Diensten;

/// <summary>
/// De bestanden van één keer kiezen of slepen in een <c>Sleepvlak</c>. Ze worden gelezen uit wat sleepvlak.js bij het
/// kiezen vasthield (<paramref name="vastgehouden"/>), niet uit het bestandsveld van de pagina: zo leest een ronde door
/// als de gebruiker intussen naar een andere pagina gaat en het veld er niet meer is. Hield de browser ze niet vast
/// (bijv. vlak na het laden van de pagina), dan uit het veld, zoals voorheen.
/// </summary>
public sealed class Bestandskeuze(IReadOnlyList<IBrowserFile> bestanden, IJSObjectReference? vastgehouden) : IBestandskeuze, IAsyncDisposable
{
    public IReadOnlyList<IBrowserFile> Bestanden { get; } = bestanden;

    /// <summary>Of de bestanden in de browser zijn vastgehouden (en dus ook na het weggaan van de pagina te lezen zijn).</summary>
    public bool IsVastgehouden => vastgehouden is not null;

    public async Task<byte[]?> Lees(int index, long maximum)
    {
        var bestand = Bestanden[index];
        if (bestand.Size > maximum)
        {
            return null;
        }

        // Een leeg bestand (bijv. een mislukte download): niets te lezen, de dienst meldt dat het leeg is. Een lege
        // stroom uit de browser gaf een fout, en dan heette het "kon niet worden gelezen".
        if (bestand.Size == 0)
        {
            return [];
        }

        try
        {
            using var geheugen = new MemoryStream();
            if (vastgehouden is not null)
            {
                var data = await vastgehouden.InvokeAsync<IJSStreamReference>("lees", index);
                await using (data)
                {
                    await using var stroom = await data.OpenReadStreamAsync(maximum);
                    await stroom.CopyToAsync(geheugen);
                }
            }
            else
            {
                await using var stroom = bestand.OpenReadStream(maximum);
                await stroom.CopyToAsync(geheugen);
            }

            return geheugen.ToArray();
        }
        catch (Exception fout) when (fout is IOException or JSException or InvalidOperationException or TimeoutException or ArgumentOutOfRangeException or OperationCanceledException)
        {
            // Te groot, weg uit de browser (bijv. van de schijf gehaald) of halverwege afgebroken: niet ingelezen. Is de
            // verbinding zelf weg (JSDisconnectedException), dan stopt de ronde.
            return null;
        }
    }

    public async ValueTask DisposeAsync()
    {
        if (vastgehouden is null)
        {
            return;
        }

        try
        {
            await vastgehouden.InvokeVoidAsync("los");
            await vastgehouden.DisposeAsync();
        }
        catch (Exception fout) when (fout is JSDisconnectedException or JSException or OperationCanceledException)
        {
            // De browser is al weg (en daarmee de bestanden), of het loslaten lukte niet: er is niets meer te doen.
        }
    }
}
