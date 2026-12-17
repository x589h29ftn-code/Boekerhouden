using System.ComponentModel;
using System.Diagnostics;
using Boekerhouden.Administratie.Diensten;
using Boekerhouden.Administratie.Lokaal;

namespace Boekerhouden.Administratie.Windows;

/// <summary>
/// Start de app opnieuw (op de UI-thread): de vensters sluiten, en een nieuwe Sifer met <see cref="Eenmalig.Herstartoptie"/>
/// wacht tot deze het slot loslaat. <c>Application.Restart</c> startte de nieuwe terwijl deze het slot nog had: die gaf
/// dan zijn (lege) lijst aan deze door en stopte, en daarna stopte deze ook.
/// </summary>
internal sealed class Herstarter : IHerstart
{
    public void Herstart()
    {
        if (Application.OpenForms.Count > 0 && Application.OpenForms[0] is { } venster)
        {
            venster.BeginInvoke(Nu);
        }
        else
        {
            Nu();
        }
    }

    /// <summary>Nu opnieuw starten (op de UI-thread); blijft een venster open (afsluiten geannuleerd), dan niet.</summary>
    public static void Nu()
    {
        if (Environment.ProcessPath is not { } exe)
        {
            Application.Restart();
            return;
        }

        var annuleren = new CancelEventArgs();
        Application.Exit(annuleren);
        if (!annuleren.Cancel)
        {
            Process.Start(new ProcessStartInfo(exe, Eenmalig.Herstartoptie) { UseShellExecute = false })?.Dispose();
        }
    }
}
