namespace Boekerhouden.Administratie.Components.Gedeeld;

/// <summary>
/// Welk document de losse factuurviewer van de Windows-app (<see cref="LosseViewer"/>) toont. Het venster blijft bij
/// een volgende factuur staan en wisselt alleen van document: geen nieuw venster met een nieuwe WebView2, geen
/// knipperen en geen focus die van het verwerkscherm wegspringt.
/// </summary>
public sealed class Viewerbron(Guid administratie, Guid document)
{
    public Guid Administratie { get; private set; } = administratie;

    public Guid Document { get; private set; } = document;

    /// <summary>Er staat een ander document klaar (op de thread van de aanroeper; de viewer schakelt zelf over).</summary>
    public event Action? Gewisseld;

    /// <summary>Toont een ander document; is het hetzelfde, dan blijft alles zoals het is (ook zoom en scrollplek).</summary>
    /// <returns>Of er iets wisselde.</returns>
    public bool Toon(Guid administratie, Guid document)
    {
        if (administratie == Administratie && document == Document)
        {
            return false;
        }

        (Administratie, Document) = (administratie, document);
        Gewisseld?.Invoke();
        return true;
    }

    /// <summary>Is dit (nog) het document dat de viewer moet tonen? Een trage lading van een vorig document valt dan af.</summary>
    public bool Is(Guid administratie, Guid document) => administratie == Administratie && document == Document;
}
