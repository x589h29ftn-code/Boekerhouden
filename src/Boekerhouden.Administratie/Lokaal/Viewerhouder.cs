using Boekerhouden.Administratie.Components.Gedeeld;

namespace Boekerhouden.Administratie.Lokaal;

/// <summary>Het venster van de losse factuurviewer, zoals <see cref="Viewerhouder"/> het gebruikt (in de Windows-app een eigen venster met een WebView2).</summary>
public interface IViewervenster
{
    /// <summary>Staat het venster nog open (niet door de gebruiker gesloten)?</summary>
    bool Open { get; }

    /// <summary>
    /// Het venster in beeld met deze titel: de eerste keer erbij, daarna weer zichtbaar (ook als het geminimaliseerd is)
    /// en vooraan. Nooit met de focus: wie in het verwerkscherm typt, typt daar door.
    /// </summary>
    void Toon(string titel);

    /// <summary>Volgt als het venster dichtgaat.</summary>
    event Action? Gesloten;
}

/// <summary>
/// Eén losse factuurviewer in de Windows-app (bijv. op een tweede beeldscherm). Staat hij open, dan toont hetzelfde
/// venster het volgende document: geen nieuw venster met een nieuwe WebView2, geen knipperen en geen focus die van het
/// verwerkscherm wegspringt. Wat het venster toont, staat in zijn <see cref="Viewerbron"/>; is het hetzelfde document,
/// dan blijft alles staan (zoom en scrollplek) en komt alleen het venster weer in beeld.
/// </summary>
/// <param name="maak">Een nieuw venster voor deze bron, met deze titel (nog niet getoond).</param>
public sealed class Viewerhouder(Func<Viewerbron, string, IViewervenster> maak)
{
    private IViewervenster? venster;
    private Viewerbron? bron;

    /// <summary>Wie hoort dat de gebruiker het venster sloot: het verwerkscherm dat er het laatst een document in zette.</summary>
    private Action? gesloten;

    /// <summary>Staat de viewer open? Dan toont een volgende factuur zich daar.</summary>
    public bool Open => venster is { Open: true };

    /// <param name="gesloten">Volgt als de gebruiker het venster sluit (alleen de laatst meegegeven).</param>
    public void Toon(Guid administratie, Guid document, string titel, Action gesloten)
    {
        ArgumentNullException.ThrowIfNull(titel);
        ArgumentNullException.ThrowIfNull(gesloten);
        this.gesloten = gesloten;
        if (venster is { Open: true } bestaand && bron is not null)
        {
            bron.Toon(administratie, document);
            bestaand.Toon(titel);
            return;
        }

        var nieuweBron = new Viewerbron(administratie, document);
        var nieuw = maak(nieuweBron, titel);
        (venster, bron) = (nieuw, nieuweBron);
        nieuw.Gesloten += () =>
        {
            // Een eerder venster dat pas nu dichtgaat, zegt niets over het venster dat nu open staat.
            if (!ReferenceEquals(venster, nieuw))
            {
                return;
            }

            (venster, bron) = (null, null);
            this.gesloten?.Invoke();
        };
        nieuw.Toon(titel);
    }
}
