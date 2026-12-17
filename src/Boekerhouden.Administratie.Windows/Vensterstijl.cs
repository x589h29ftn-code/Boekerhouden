using System.Diagnostics;
using System.Runtime.InteropServices;
using Microsoft.Web.WebView2.Core;

namespace Boekerhouden.Administratie.Windows;

/// <summary>
/// Wat een venster van de app tot een Windows-app maakt in plaats van een browser in een kader: de titelbalk in de
/// kleur van de kopbalk (één donkere balk bovenaan), de achtergrond van de app vóór de schermen er zijn (geen witte
/// flits), en geen browsergedrag (geen menu met Terug/Opnieuw laden/Inspecteren, geen adres linksonder bij een link,
/// geen ontwikkelhulpmiddelen; F5 en Ctrl+R in het script hieronder). Bestanden openen vanuit Windows (<see cref="Openen"/>)
/// doet de pagina zelf (<c>openen.js</c> in de app, ook bij een kantoorserver).
/// </summary>
internal static partial class Vensterstijl
{
    /// <summary>De kopbalk (<c>--bh-inkt</c> in uitstraling.css).</summary>
    public static readonly Color Kopbalk = Color.FromArgb(0x17, 0x22, 0x38);

    /// <summary>De achtergrond van de app, licht en donker (<c>--bh-vlak</c> in vormgeving.css en donker.css).</summary>
    public static Color Achtergrond(bool donker) => donker ? Color.FromArgb(0x15, 0x19, 0x1f) : Color.FromArgb(0xf3, 0xf4, 0xf6);

    /// <summary>Het bericht van het script als de weergave licht of donker wordt.</summary>
    public const string Themabericht = "sifer:thema:";

    // Bewerken: wat het menu in een veld en bij geselecteerde tekst houdt; de rest (terug, opnieuw laden, opslaan als,
    // afdrukken, inspecteren, ...) is browsergedrag.
    private static readonly HashSet<string> Bewerken = new(StringComparer.OrdinalIgnoreCase)
    {
        "cut", "copy", "paste", "pasteAndMatchStyle", "selectAll", "undo", "redo", "emoji", "spellCheck", "copyLinkLocation",
    };

    /// <summary>
    /// In elke pagina (ook die van de kantoorserver): F5 en Ctrl+R laden de app niet opnieuw (een half ingevuld formulier
    /// zou weg zijn), en de weergave (licht of donker) gaat naar het venster, behalve tijdens het afdrukken (dan is hij
    /// even licht). Komt vóór de scripts van de pagina, dus vóór thema.js.
    /// </summary>
    private const string Script = """
        (function () {
          addEventListener('keydown', function (e) {
            if (e.key === 'F5' || ((e.ctrlKey || e.metaKey) && (e.key === 'r' || e.key === 'R'))) { e.preventDefault(); }
          }, true);
          var afdrukken = false, vorige = null;
          function meld() {
            if (afdrukken || !document.documentElement) { return; }
            var donker = document.documentElement.getAttribute('data-bs-theme') === 'dark';
            if (donker === vorige) { return; }
            vorige = donker;
            try { window.chrome.webview.postMessage('sifer:thema:' + (donker ? 'donker' : 'licht')); } catch (_) { }
          }
          addEventListener('beforeprint', function () { afdrukken = true; });
          addEventListener('afterprint', function () { afdrukken = false; setTimeout(meld, 0); });
          addEventListener('DOMContentLoaded', function () {
            meld();
            new MutationObserver(meld).observe(document.documentElement, { attributes: true, attributeFilter: ['data-bs-theme'] });
          });
        })();
        """;

    /// <summary>De titelbalk dezelfde kleur als de kopbalk (Windows 11), en anders in elk geval donker (Windows 10).</summary>
    public static void Titelbalk(IntPtr venster)
    {
        Zet(venster, 20, 1);                                                          // DWMWA_USE_IMMERSIVE_DARK_MODE
        Zet(venster, 35, Kopbalk.R | (Kopbalk.G << 8) | (Kopbalk.B << 16));            // DWMWA_CAPTION_COLOR
        Zet(venster, 34, Kopbalk.R | (Kopbalk.G << 8) | (Kopbalk.B << 16));            // DWMWA_BORDER_COLOR
        Zet(venster, 36, 0xFFFFFF);                                                   // DWMWA_TEXT_COLOR
    }

    /// <summary>De instellingen van de webweergave; <paramref name="thema"/> krijgt licht (onwaar) of donker (waar).</summary>
    public static void Pas(CoreWebView2 kern, Action<bool>? thema = null)
    {
        ArgumentNullException.ThrowIfNull(kern);
        kern.Settings.IsStatusBarEnabled = false;
        kern.Settings.IsSwipeNavigationEnabled = false;
        kern.Settings.AreDevToolsEnabled = Debugger.IsAttached;
        kern.ContextMenuRequested += (_, e) => Menu(e);
        _ = kern.AddScriptToExecuteOnDocumentCreatedAsync(Script);
        if (thema is not null)
        {
            kern.WebMessageReceived += (_, e) =>
            {
                string? bericht;
                try
                {
                    bericht = e.TryGetWebMessageAsString();
                }
                catch (ArgumentException)
                {
                    return;
                }

                if (bericht?.StartsWith(Themabericht, StringComparison.Ordinal) == true)
                {
                    thema(bericht[Themabericht.Length..] == "donker");
                }
            };
        }
    }

    /// <summary>Alleen knippen, kopiëren, plakken e.d.; is er niets te bewerken, dan geen menu.</summary>
    private static void Menu(CoreWebView2ContextMenuRequestedEventArgs e)
    {
        var items = e.MenuItems;
        for (var i = items.Count - 1; i >= 0; i--)
        {
            if (items[i].Kind != CoreWebView2ContextMenuItemKind.Separator && !Bewerken.Contains(items[i].Name))
            {
                items.RemoveAt(i);
            }
        }

        // Geen scheidingslijnen aan het begin, aan het eind of twee achter elkaar.
        for (var i = items.Count - 1; i >= 0; i--)
        {
            var scheiding = items[i].Kind == CoreWebView2ContextMenuItemKind.Separator;
            if (scheiding && (i == 0 || i == items.Count - 1 || items[i - 1].Kind == CoreWebView2ContextMenuItemKind.Separator))
            {
                items.RemoveAt(i);
            }
        }

        if (items.Count == 0)
        {
            e.Handled = true;
        }
    }

    private static void Zet(IntPtr venster, int attribuut, int waarde)
    {
        // Een oudere Windows kent het attribuut niet: dan blijft de gewone titelbalk.
        _ = DwmSetWindowAttribute(venster, attribuut, ref waarde, sizeof(int));
    }

    [LibraryImport("dwmapi.dll")]
    private static partial int DwmSetWindowAttribute(IntPtr venster, int attribuut, ref int waarde, int grootte);
}
