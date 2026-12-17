using System.Text.Json;
using Boekerhouden.Administratie.Diensten;

namespace Boekerhouden.Administratie.Lokaal;

/// <summary>
/// Bestanden uit Windows (dubbelklikken, <i>Openen met</i>, op het pictogram slepen) aan de pagina geven: eerst de inhoud
/// in stukken (<c>window.siferDeel</c>), zodat een groot bestand niet één script van honderden MB wordt, dan de lijst
/// (<c>window.siferOpen</c>, openen.js in de app). Een bestand dat te groot is of niet te lezen, gaat met de reden mee,
/// zodat de pagina het meldt in plaats van het stil over te slaan. Het venster voert de scripts uit (WebView2).
/// </summary>
public static class Bestandslevering
{
    /// <summary>Zoveel bytes per stuk (als base64 een script van 2 MB).</summary>
    public const int Stuk = 3 * 512 * 1024;

    /// <summary>Of de pagina bestanden kan aannemen (openen.js is geladen).</summary>
    internal const string Klaar = "typeof window.siferOpen === 'function' && typeof window.siferDeel === 'function'";

    /// <summary>Hoe groot een bestand mag zijn: een auditfile zoals bij Nieuwe administratie, de rest zoals bij inlezen.</summary>
    public static long Maximum(string pad) =>
        string.Equals(Path.GetExtension(pad), ".xaf", StringComparison.OrdinalIgnoreCase) ? AuditfileDienst.MaximumBytes : InleesDienst.MaximumBytes;

    public static string TeGroot(string naam, long maximum) => $"{naam} is groter dan {maximum / 1024 / 1024} MB en is niet ingelezen.";

    public static string Onleesbaar(string naam) => $"{naam} kon niet worden gelezen en is niet ingelezen; open hem nog eens.";

    /// <summary>
    /// Geeft de bestanden aan de pagina. <paramref name="voerUit"/> voert een script uit en geeft de uitkomst als JSON
    /// (zoals <c>ExecuteScriptAsync</c>). Geeft terug wat niet is afgeleverd (de pagina was er niet klaar voor, of ging
    /// halverwege weg): dat kan later nog eens. Wat te groot of onleesbaar is, is wel afgeleverd (met de reden).
    /// </summary>
    public static async Task<IReadOnlyList<string>> Lever(Func<string, Task<string>> voerUit, IReadOnlyList<string> bestanden,
        Action<Exception>? fout = null, int stuk = Stuk)
    {
        ArgumentNullException.ThrowIfNull(voerUit);
        ArgumentNullException.ThrowIfNull(bestanden);
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(stuk);
        if (bestanden.Count == 0)
        {
            return [];
        }

        if (await voerUit(Klaar) != "true")
        {
            return bestanden;
        }

        var lijst = new List<object>();
        foreach (var pad in bestanden)
        {
            var naam = Path.GetFileName(pad);
            var sleutel = Guid.NewGuid().ToString("N");
            try
            {
                var info = new FileInfo(pad);
                var maximum = Maximum(pad);
                if (info.Length > maximum)
                {
                    lijst.Add(new { naam, reden = TeGroot(naam, maximum) });
                    continue;
                }

                var grootte = 0L;
                var buffer = new byte[stuk];
                await using (var stroom = new FileStream(pad, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete, 81920, useAsync: true))
                {
                    int gelezen;
                    while ((gelezen = await stroom.ReadAtLeastAsync(buffer, stuk, throwOnEndOfStream: false)) > 0)
                    {
                        grootte += gelezen;
                        if (grootte > maximum)
                        {
                            break;
                        }

                        var deel = Convert.ToBase64String(buffer, 0, gelezen);
                        if (await voerUit($"window.siferDeel({Json(sleutel)}, {Json(deel)})") != "true")
                        {
                            return bestanden;
                        }
                    }
                }

                if (grootte > maximum)
                {
                    // Gegroeid sinds het begin van het lezen: de stukken die al op de pagina zijn, gooit die weg.
                    lijst.Add(new { naam, sleutel, reden = TeGroot(naam, maximum) });
                    continue;
                }

                lijst.Add(new { naam, sleutel, grootte, gewijzigd = new DateTimeOffset(info.LastWriteTimeUtc).ToUnixTimeMilliseconds() });
            }
            catch (Exception e) when (e is IOException or UnauthorizedAccessException)
            {
                fout?.Invoke(e);
                lijst.Add(new { naam, sleutel, reden = Onleesbaar(naam) });
            }
        }

        return await voerUit($"window.siferOpen({JsonSerializer.Serialize(lijst)})") == "true" ? [] : bestanden;
    }

    private static string Json(string tekst) => JsonSerializer.Serialize(tekst);
}
