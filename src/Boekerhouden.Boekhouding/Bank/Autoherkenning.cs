using Boekerhouden.Boekhouding.Regels;

namespace Boekerhouden.Boekhouding.Bank;

/// <summary>Wat het paneel Autoherkenning voorstelt voor een nieuwe regel bij een mutatie.</summary>
public sealed record Autoherkenningvoorstel(string Tekst, decimal Van, decimal Tot);

/// <summary>
/// Een regel maken bij een bankmutatie: de tekst en de bedragen die er alvast staan, en de controle of de regel wel past
/// op de mutatie waar hij bij gemaakt is. Anders zegt <em>Opslaan en toepassen</em> niets en gebeurt er ook niets.
/// </summary>
public static class Autoherkenning
{
    /// <summary>Woorden waar veel namen mee beginnen: alleen daarop zoeken past op van alles.</summary>
    private static readonly HashSet<string> Algemeen = new(StringComparer.OrdinalIgnoreCase)
    {
        "de", "het", "een", "van", "der", "den", "ter", "ten", "la", "le", "the", "st", "sint", "stichting", "vereniging", "coöperatie", "cooperatie",
        "gemeente", "provincie", "ministerie", "waterschap", "firma", "fa", "maatschap", "bv", "nv", "vof",
    };

    private static readonly HashSet<string> Maanden = new(StringComparer.OrdinalIgnoreCase)
    {
        "januari", "februari", "maart", "april", "mei", "juni", "juli", "augustus", "september", "oktober", "november", "december",
        "jan", "feb", "mrt", "apr", "jun", "jul", "aug", "sep", "sept", "okt", "nov", "dec",
    };

    public static Autoherkenningvoorstel Voorstel(Bankmutatie mutatie)
    {
        ArgumentNullException.ThrowIfNull(mutatie);
        var bedrag = Math.Abs(mutatie.Bedrag);
        return new(
            Tekst(mutatie),
            // Bankkosten van een paar cent: dan ook onder een euro.
            bedrag < 1 ? 0 : 1,
            // Ruim: anderhalf keer dit bedrag, op tientallen naar boven.
            Math.Ceiling(bedrag * 1.5m / 10m) * 10m);
    }

    /// <summary>
    /// De tekst waar de regel op zoekt: het begin van de naam van de tegenpartij tot en met het eerste woord dat iets zegt
    /// ("Telecom", "Gemeente Voorbeeld", "A. de Wit"), of zonder naam de eerste woorden van de omschrijving, tot wat elke
    /// keer anders is (een getal, een maand).
    /// </summary>
    private static string Tekst(Bankmutatie mutatie)
    {
        if (mutatie.TegenNaam is { Length: > 0 } naam)
        {
            var woorden = naam.Split(' ', StringSplitOptions.RemoveEmptyEntries);
            var eerste = Array.FindIndex(woorden, w => !ZegtNiets(w));
            return string.Join(' ', woorden.Take(eerste < 0 ? woorden.Length : eerste + 1));
        }

        var alles = mutatie.Omschrijving.Split(' ', StringSplitOptions.RemoveEmptyEntries);
        var vast = new List<string>();
        foreach (var woord in alles)
        {
            // "Peelo,PAS012": tot het leesteken hoort het nog bij de tekst.
            var schoon = woord.Any(char.IsDigit) ? VoorHetGetal(woord) : woord;
            if (schoon.Length == 0 || Maanden.Contains(schoon.Trim(',', '.', ':')))
            {
                break;
            }

            vast.Add(schoon);
            if (schoon != woord || (vast.Count >= 3 && !ZegtNiets(schoon)))
            {
                break;
            }
        }

        return vast.Sum(w => w.Count(char.IsLetter)) >= 3 ? string.Join(' ', vast) : string.Join(' ', alles.Take(3));
    }

    /// <summary>Een algemeen woord of een voorletter ("Stichting", "de", "J.P.").</summary>
    private static bool ZegtNiets(string woord)
    {
        var kaal = woord.Replace(".", string.Empty, StringComparison.Ordinal).Trim(',', '\'', '’');
        return kaal.Length < 2 || Algemeen.Contains(kaal) || (woord.Contains('.', StringComparison.Ordinal) && kaal.Length <= 4 && kaal.All(char.IsUpper));
    }

    private static string VoorHetGetal(string woord)
    {
        var teken = woord.IndexOfAny([',', ';', '/', '>']);
        return teken >= 2 && !woord[..teken].Any(char.IsDigit) ? woord[..teken] : string.Empty;
    }

    /// <summary>Waarom een nieuwe regel niet past op de mutatie waar hij bij gemaakt is, of leeg als hij past.</summary>
    public static string? PastNiet(Verwerkingsregel regel, Bankmutatie mutatie, Relaties.Relatie? relatie = null)
    {
        ArgumentNullException.ThrowIfNull(regel);
        var gegevens = Bankverwerker.Gegevens(mutatie, relatie);
        if (regel.Past(gegevens))
        {
            return null;
        }

        var reden = regel.PastBijna(gegevens)
            ? $"{Domain.Bedragen.Euro(Math.Abs(mutatie.Bedrag))} valt buiten het bedrag van en tot."
            : (regel.NaamBevat ?? regel.OmschrijvingBevat) is { } tekst ? $"“{tekst}” staat niet in de naam of de omschrijving." : "kijk de voorwaarden na.";
        return $"De regel past niet op deze mutatie: {reden}";
    }
}
