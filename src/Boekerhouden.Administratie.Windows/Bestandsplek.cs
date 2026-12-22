using System.Diagnostics;
using Boekerhouden.Administratie.Diensten;

namespace Boekerhouden.Administratie.Windows;

/// <summary>
/// Vraagt met het gewone venster van Windows waar een bestand moet komen (standaard in Downloads). Het venster opent via
/// de berichtenrij en niet vanuit de klik zelf: een venster dat wacht terwijl WebView2 nog in zijn gebeurtenis zit, laat
/// de pagina hangen.
/// </summary>
internal sealed class Bestandsplek : IBestandsplek
{
    public Task<string?> Kies(string bestandsnaam)
    {
        if (Application.OpenForms.Count == 0 || Application.OpenForms[0] is not { } venster)
        {
            return Task.FromResult<string?>(null);
        }

        var keuze = new TaskCompletionSource<string?>(TaskCreationOptions.RunContinuationsAsynchronously);
        venster.BeginInvoke(() =>
        {
            try
            {
                using var dialoog = new SaveFileDialog
                {
                    Title = "Alles downloaden",
                    FileName = bestandsnaam,
                    DefaultExt = "zip",
                    Filter = "Zip-bestand (*.zip)|*.zip",
                    InitialDirectory = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), "Downloads"),
                };
                keuze.SetResult(dialoog.ShowDialog(venster) == DialogResult.OK ? dialoog.FileName : null);
            }
            catch (Exception fout) when (fout is not OutOfMemoryException)
            {
                keuze.SetException(fout);
            }
        });
        return keuze.Task;
    }

    public void Toon(string pad)
    {
        // De map met het bestand aangewezen; is het intussen weg, dan gebeurt er niets.
        if (File.Exists(pad))
        {
            var verkenner = new ProcessStartInfo("explorer.exe") { UseShellExecute = true, Arguments = $"/select,\"{pad}\"" };
            Process.Start(verkenner)?.Dispose();
        }
    }
}
