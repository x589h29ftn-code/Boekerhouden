using System.Runtime.InteropServices;
using Boekerhouden.Administratie.Components.Gedeeld;
using Boekerhouden.Administratie.Lokaal;
using Microsoft.AspNetCore.Components.WebView.WindowsForms;

namespace Boekerhouden.Administratie.Windows;

/// <summary>
/// De factuur in een eigen venster, bijv. op een tweede beeldscherm; een aangewezen gebied gaat naar het verwerkscherm.
/// Bij een volgende factuur blijft het venster staan en wisselt alleen het document (<see cref="Viewerbron"/>, zie
/// <see cref="Viewerhouder"/>). Het neemt nooit zelf de focus: wie in het verwerkscherm typt, typt daar door.
/// </summary>
internal sealed partial class ViewerVenster : Form, IViewervenster
{
    private const int ShowNoActivate = 4;
    private const uint ZonderMaat = 0x0001, ZonderPlek = 0x0002, ZonderActiveren = 0x0010;

    private bool dicht;

    public ViewerVenster(IServiceProvider diensten, Viewerbron bron, string titel)
    {
        Text = Titel(titel);
        Icon = Merk.Icoon ?? Icon;
        Size = new Size(900, 1100);
        StartPosition = FormStartPosition.WindowsDefaultLocation;
        var webview = new BlazorWebView { Dock = DockStyle.Fill, HostPage = Path.Combine("wwwroot", "index.html"), Services = diensten };
        webview.RootComponents.Add<LosseViewer>("#app", new Dictionary<string, object?> { [nameof(LosseViewer.Bron)] = bron });
        // Zoomen (Ctrl+wiel, Ctrl+/-) doet de viewer zelf, op de factuur; het venster zelf zoomt dus niet mee.
        webview.BlazorWebViewInitialized += (_, e) =>
        {
            Vensterstijl.Pas(e.WebView.CoreWebView2);
            e.WebView.CoreWebView2.Settings.IsZoomControlEnabled = false;
        };
        Controls.Add(webview);
    }

    public event Action? Gesloten;

    public bool Open => !dicht && !IsDisposed;

    /// <summary>Het venster komt erbij zonder het verwerkscherm de focus af te nemen.</summary>
    protected override bool ShowWithoutActivation => true;

    /// <summary>
    /// De eerste keer erbij, daarna weer in beeld: een geminimaliseerd venster komt terug op zijn plek (in zijn gewone
    /// maat), en het venster komt vooraan te staan. Beide zonder de focus te nemen.
    /// </summary>
    /// <remarks>
    /// Was het venster gemaximaliseerd vóór het minimaliseren, dan komt het toch in zijn gewone maat terug: Windows zet
    /// een venster alleen gemaximaliseerd terug door het te activeren (SW_RESTORE, SW_SHOWMAXIMIZED), en dan pakt de
    /// viewer de focus van het verwerkscherm. Doorlopend typen gaat voor; maximaliseren is één klik.
    /// </remarks>
    public void Toon(string titel)
    {
        Text = Titel(titel);
        if (!Visible)
        {
            Show();
        }
        else if (WindowState == FormWindowState.Minimized)
        {
            ShowWindow(Handle, ShowNoActivate);
        }

        SetWindowPos(Handle, IntPtr.Zero, 0, 0, 0, 0, ZonderMaat | ZonderPlek | ZonderActiveren);
    }

    protected override void OnHandleCreated(EventArgs e)
    {
        base.OnHandleCreated(e);
        Vensterstijl.Titelbalk(Handle);
    }

    protected override void OnFormClosed(FormClosedEventArgs e)
    {
        dicht = true;
        base.OnFormClosed(e);
        Gesloten?.Invoke();
    }

    private static string Titel(string titel) => $"{titel} – Sifer";

    [LibraryImport("user32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static partial bool ShowWindow(IntPtr venster, int stand);

    /// <summary>Met <c>IntPtr.Zero</c> (HWND_TOP) als <paramref name="na"/>: vooraan, boven de andere vensters.</summary>
    [LibraryImport("user32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static partial bool SetWindowPos(IntPtr venster, IntPtr na, int x, int y, int breedte, int hoogte, uint vlaggen);
}
