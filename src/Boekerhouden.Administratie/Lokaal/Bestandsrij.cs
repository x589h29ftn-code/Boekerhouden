namespace Boekerhouden.Administratie.Lokaal;

/// <summary>Wat het venster na een levering doet.</summary>
/// <param name="Straks">Over zoveel milliseconden nog eens leveren, of niet (leeg).</param>
/// <param name="Opgegeven">Wat de pagina ook na <see cref="Bestandsrij.HoogstensPogingen"/> keer niet aannam: niet meer in de rij, te melden.</param>
public sealed record Rijstap(int? Straks, IReadOnlyList<string> Opgegeven);

/// <summary>
/// De bestanden uit Windows die op de pagina wachten (<see cref="Bestandslevering"/>). Wat kort na elkaar binnenkomt
/// (meer bestanden tegelijk geopend: Windows start Sifer per bestand), gaat in één keer; er loopt hoogstens één levering
/// tegelijk. Wat de pagina nog niet kon aannemen (nog aan het laden), gaat terug vooraan in de rij en wordt elke halve
/// seconde nog eens geprobeerd; na <see cref="HoogstensPogingen"/> keer geeft de rij het op en zegt het venster dat (bijv.
/// een werkplek met een kantoorserver die nog geen bestanden aanneemt), in plaats van dat ze veel later ongemerkt
/// alsnog worden ingelezen. Het venster houdt de tijd bij en voert de levering uit.
/// </summary>
public sealed class Bestandsrij
{
    /// <summary>Zo lang wachten op meer bestanden voordat er geleverd wordt.</summary>
    public const int Bundelen = 350;

    /// <summary>Zo lang wachten voordat het nog eens wordt geprobeerd als de pagina de bestanden niet aannam.</summary>
    public const int NogEens = 500;

    /// <summary>Hoe vaak nog eens (elke halve seconde: twintig seconden).</summary>
    public const int HoogstensPogingen = 40;

    private readonly Lock slot = new();
    private readonly List<string> wachtend = [];
    private bool levert;
    private int pogingen;

    /// <summary>Hoeveel bestanden er wachten.</summary>
    public int Aantal
    {
        get
        {
            lock (slot)
            {
                return wachtend.Count;
            }
        }
    }

    /// <summary>Bestanden erbij (van elke draad: ook vóór het opstarten); de pagina krijgt weer alle pogingen.</summary>
    public void Voeg(IEnumerable<string> bestanden)
    {
        ArgumentNullException.ThrowIfNull(bestanden);
        lock (slot)
        {
            wachtend.AddRange(bestanden);
            pogingen = 0;
        }
    }

    /// <summary>Een nieuwe pagina: die krijgt weer alle pogingen.</summary>
    public void Opnieuw()
    {
        lock (slot)
        {
            pogingen = 0;
        }
    }

    /// <summary>
    /// Geeft wat wacht aan de pagina met <paramref name="lever"/>, die teruggeeft wat niet is afgeleverd. Een fout gaat
    /// naar <paramref name="fout"/> en geldt als niet afgeleverd. Loopt er al een levering, dan gebeurt er niets: die
    /// levert daarna wat er intussen bij kwam.
    /// </summary>
    public async Task<Rijstap> Lever(Func<IReadOnlyList<string>, Task<IReadOnlyList<string>>> lever, Action<Exception>? fout = null)
    {
        ArgumentNullException.ThrowIfNull(lever);
        List<string> lijst;
        lock (slot)
        {
            if (levert || wachtend.Count == 0)
            {
                return new(null, []);
            }

            lijst = [.. wachtend];
            wachtend.Clear();
            levert = true;
        }

        IReadOnlyList<string> over;
        try
        {
            over = await lever(lijst);
        }
        catch (Exception e) when (e is not OutOfMemoryException)
        {
            fout?.Invoke(e);
            over = lijst;
        }

        lock (slot)
        {
            levert = false;
            var meer = wachtend.Count > 0;
            if (over.Count == 0)
            {
                pogingen = 0;
                return new(meer ? Bundelen : null, []);
            }

            if (++pogingen <= HoogstensPogingen)
            {
                wachtend.InsertRange(0, over);
                return new(NogEens, []);
            }

            // Opgegeven: wat er intussen bij kwam, krijgt wel weer alle pogingen.
            pogingen = 0;
            return new(meer ? Bundelen : null, [.. over]);
        }
    }

    /// <summary>De melding als de pagina de bestanden niet aannam (met hoogstens tien namen).</summary>
    public static string Melding(IReadOnlyList<string> opgegeven)
    {
        ArgumentNullException.ThrowIfNull(opgegeven);
        var namen = opgegeven.Take(10).Select(p => $"- {Path.GetFileName(p)}").ToList();
        if (opgegeven.Count > 10)
        {
            namen.Add($"en nog {opgegeven.Count - 10}");
        }

        var (wat, ze) = opgegeven.Count == 1 ? ("Dit bestand is", "het") : ("Deze bestanden zijn", "ze");
        return $"{wat} niet ingelezen: de pagina kon {ze} niet aannemen. Werkt deze pc met een kantoorserver, kijk dan of die " +
            $"bijgewerkt is. Open {ze} daarna nog eens.{Environment.NewLine}{Environment.NewLine}{string.Join(Environment.NewLine, namen)}";
    }
}
