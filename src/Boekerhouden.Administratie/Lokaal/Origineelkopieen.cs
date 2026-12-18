using Boekerhouden.Boekhouding.Facturen;

namespace Boekerhouden.Administratie.Lokaal;

/// <summary>
/// De kopieën van originelen die de Windows-app opent in het standaardprogramma (dat kan alleen een bestand openen).
/// Ze staan in een eigen map onder de tijdelijke map (<c>%TEMP%\Boekerhouden\Openen</c>), per document een vaste naam:
/// hetzelfde document nog eens openen schrijft het niet opnieuw weg. Bij het starten ruimt <see cref="Ruim"/> op wat
/// ouder is dan een dag, ook de losse mappen van eerdere versies; een bestand dat nog open staat, blijft tot een volgende
/// keer. Zo blijven facturen van klanten niet voorgoed buiten de gegevensmap staan.
/// </summary>
public sealed class Origineelkopieen(string basis, TimeProvider tijd)
{
    /// <summary>Hoe lang een kopie blijft staan (de gebruiker kan hem nog open hebben).</summary>
    public static readonly TimeSpan Bewaren = TimeSpan.FromDays(1);

    /// <summary><c>%TEMP%\Boekerhouden</c>.</summary>
    public static string StandaardBasis => Path.Combine(Path.GetTempPath(), "Boekerhouden");

    public string Map => Path.Combine(basis, "Openen");

    /// <summary>
    /// De kopie van een document om te openen: <c>Openen\&lt;document&gt;\&lt;naam&gt;&lt;extensie&gt;</c>. Staat hij er al
    /// (dezelfde inhoud), dan blijft hij staan: het standaardprogramma kan hem nog open hebben.
    /// </summary>
    public string Schrijf(Guid document, string bestandsnaam, string extensie, byte[] inhoud)
    {
        ArgumentNullException.ThrowIfNull(bestandsnaam);
        ArgumentNullException.ThrowIfNull(inhoud);
        if (extensie is not (".pdf" or ".xml"))
        {
            // Het standaardprogramma start wat er staat: een kopie is nooit een programma of script.
            throw new ArgumentException("Alleen een PDF of XML wordt geopend.", nameof(extensie));
        }

        var map = Path.Combine(Map, document.ToString("N"));
        Directory.CreateDirectory(map);
        // Eerst veilig maken: een schuine streep in de naam is geen map (ook niet op een ander platform).
        var naam = Documentpad.Veilig(Path.GetFileNameWithoutExtension(Documentpad.Veilig(bestandsnaam)));
        var pad = Path.Combine(map, naam + extensie);
        if (Gelijk(pad, inhoud))
        {
            // Weer gebruikt: dan telt de dag van bewaren opnieuw.
            try
            {
                File.SetLastWriteTimeUtc(pad, tijd.GetUtcNow().UtcDateTime);
            }
            catch (Exception fout) when (fout is IOException or UnauthorizedAccessException)
            {
                // Open in een programma dat dat niet toestaat: dan ruimt een volgende start hem iets eerder op.
            }

            return pad;
        }

        // Eerst naast het bestand, dan op zijn plek: een afgebroken schrijfactie laat zo nooit een half document achter.
        var nieuw = pad + ".nieuw";
        File.WriteAllBytes(nieuw, inhoud);
        File.Move(nieuw, pad, overwrite: true);
        return pad;
    }

    /// <summary>
    /// Ruimt kopieën op die ouder zijn dan <see cref="Bewaren"/>, en de mappen met een willekeurige naam die eerdere
    /// versies per keer openen maakten. Wat nog open staat of niet weg kan, blijft staan.
    /// </summary>
    /// <returns>Hoeveel mappen er weg zijn.</returns>
    public int Ruim()
    {
        var grens = tijd.GetUtcNow().UtcDateTime - Bewaren;
        var weg = 0;
        IEnumerable<string> mappen = [.. Mappen(Map, _ => true), .. Mappen(basis, IsLosseMap)];
        foreach (var map in mappen)
        {
            try
            {
                if (Directory.EnumerateFiles(map, "*", SearchOption.AllDirectories).All(b => File.GetLastWriteTimeUtc(b) < grens)
                    && Directory.GetLastWriteTimeUtc(map) < grens)
                {
                    Directory.Delete(map, recursive: true);
                    weg++;
                }
            }
            catch (Exception fout) when (fout is IOException or UnauthorizedAccessException)
            {
                // Nog open (of al weg): een volgende keer.
            }
        }

        return weg;
    }

    private static IEnumerable<string> Mappen(string map, Func<string, bool> past)
    {
        try
        {
            return Directory.Exists(map) ? [.. Directory.EnumerateDirectories(map).Where(m => past(Path.GetFileName(m)))] : [];
        }
        catch (Exception fout) when (fout is IOException or UnauthorizedAccessException)
        {
            return [];
        }
    }

    /// <summary>Een map van een eerdere versie: een GUID van 32 tekens zonder streepjes.</summary>
    private static bool IsLosseMap(string naam) => naam.Length == 32 && Guid.TryParseExact(naam, "N", out _);

    private static bool Gelijk(string pad, byte[] inhoud)
    {
        try
        {
            return File.Exists(pad) && new FileInfo(pad).Length == inhoud.Length && File.ReadAllBytes(pad).AsSpan().SequenceEqual(inhoud);
        }
        catch (Exception fout) when (fout is IOException or UnauthorizedAccessException)
        {
            // Niet te lezen (open in een programma dat dat niet toestaat): het staat er, en een document verandert niet.
            return true;
        }
    }
}
