using Microsoft.JSInterop;

namespace Boekerhouden.Administratie.Components.Gedeeld;

/// <summary>
/// De koppeling met een viewer uit factuurviewer.js (bekijk, wijsAan, toon). Het openen van een PDF duurt even; komt
/// de koppeling pas terug als het scherm al bij een ander document is (of dicht is), dan hoort hij bij niemand meer en
/// moet hij meteen weg. Anders bleef per overgeslagen factuur een viewer met zijn worker en luisteraars staan.
/// </summary>
internal static class Viewerkoppeling
{
    /// <summary>De viewer stoppen (document, worker en luisteraars weg) en de koppeling loslaten.</summary>
    public static async Task Sluit(IJSObjectReference? koppeling)
    {
        if (koppeling is null)
        {
            return;
        }

        try
        {
            await koppeling.InvokeVoidAsync("sluit");
            await koppeling.DisposeAsync();
        }
        catch (JSDisconnectedException)
        {
            // Het circuit is al weg: de browser ruimt zelf op.
        }
    }
}
