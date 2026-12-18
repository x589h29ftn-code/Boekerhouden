using System.Diagnostics;
using Boekerhouden.Administratie.Diensten;
using Boekerhouden.Administratie.Lokaal;
using Boekerhouden.Documenten;

namespace Boekerhouden.Administratie.Windows;

/// <summary>
/// Documenten openen zonder webserver. Het origineel gaat naar het standaardprogramma, maar alleen als PDF of XML
/// (op de inhoud bepaald, niet op de naam), zodat een geüpload programma nooit wordt gestart; de kopie daarvoor staat
/// in een eigen map in %TEMP% en gaat na een dag weer weg (<see cref="Origineelkopieen"/>).
/// </summary>
internal sealed class Documentvenster(InkoopDienst inkoop, IServiceProvider diensten) : IDocumentvenster
{
    public async Task OpenOrigineel(Uitvoerder wie, Guid administratie, Guid document)
    {
        if (await inkoop.Inhoud(wie, administratie, document) is not { } bestand)
        {
            return;
        }

        if (Bestandssoort.Extensie(bestand.Inhoud) is not { } extensie)
        {
            MessageBox.Show("Dit document is geen PDF of XML en wordt daarom niet geopend.", "Sifer", MessageBoxButtons.OK, MessageBoxIcon.Information);
            return;
        }

        var pad = kopieen.Schrijf(document, bestand.Bestandsnaam, extensie, bestand.Inhoud);
        Process.Start(new ProcessStartInfo(pad) { UseShellExecute = true })?.Dispose();

        // De app staat vaak dagen open: ook dan blijven kopieën van eerdere dagen niet staan.
        _ = Task.Run(kopieen.Ruim);
    }

    private readonly Origineelkopieen kopieen = new(Origineelkopieen.StandaardBasis, TimeProvider.System);

    /// <summary>Eén losse factuurviewer: staat hij open, dan toont hetzelfde venster het volgende document.</summary>
    private readonly Viewerhouder viewer = new((bron, titel) => new ViewerVenster(diensten, bron, titel));

    private OpenpostenVensterExtern? openposten;

    /// <summary>Eén venster met openstaande posten: staat het al open, dan komt het naar voren.</summary>
    public void OpenOpenposten(Guid administratie, string titel)
    {
        if (openposten is { IsDisposed: false } bestaand)
        {
            bestaand.Activate();
            return;
        }

        var venster = new OpenpostenVensterExtern(diensten, administratie, titel);
        openposten = venster;
        venster.Show();
    }

    public bool ViewerOpen => viewer.Open;

    public void OpenViewer(Guid administratie, Guid document, string titel, Action gesloten) => viewer.Toon(administratie, document, titel, gesloten);
}
