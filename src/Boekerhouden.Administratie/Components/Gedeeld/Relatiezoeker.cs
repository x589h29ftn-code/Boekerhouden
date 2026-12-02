using System.Globalization;
using System.Text;

namespace Boekerhouden.Administratie.Components.Gedeeld;

/// <summary>Een relatie in een keuzelijst: de code (de waarde) en de naam die je ziet.</summary>
public sealed record Relatieoptie(string Code, string Naam);

/// <summary>
/// Zoeken in een lange lijst relaties (honderden leveranciers of klanten): elk woord van de zoektekst moet in de naam
/// of de code staan, zonder op hoofdletters of accenten te letten ("muller" vindt "Müller"). De volgorde: eerst wat met
/// de zoektekst begint, dan waar elk woord het begin van een woord in de naam is, dan waar het ergens in de naam staat,
/// en als laatste wat alleen via de code past; binnen elke groep de volgorde van de lijst.
/// </summary>
public static class Relatiezoeker
{
    public static IReadOnlyList<Relatieoptie> Zoek(IEnumerable<Relatieoptie> opties, string? tekst)
    {
        ArgumentNullException.ThrowIfNull(opties);
        var woorden = Gewoon(tekst).Split(' ', StringSplitOptions.RemoveEmptyEntries);
        if (woorden.Length == 0)
        {
            return [.. opties];
        }

        var heel = string.Join(' ', woorden);
        return
        [
            .. opties
                .Select((o, i) => (Optie: o, Volgorde: i, Rang: Rang(Gewoon(o.Naam), Gewoon(o.Code), woorden, heel)))
                .Where(x => x.Rang is not null)
                .OrderBy(x => x.Rang)
                .ThenBy(x => x.Volgorde)
                .Select(x => x.Optie),
        ];
    }

    /// <summary>0 = begint ermee, 1 = elk woord aan het begin van een woord, 2 = in de naam, 3 = via de code; leeg = past niet.</summary>
    private static int? Rang(string naam, string code, string[] woorden, string heel)
    {
        if (naam.StartsWith(heel, StringComparison.Ordinal) || code.StartsWith(heel, StringComparison.Ordinal))
        {
            return 0;
        }

        var delen = naam.Split(' ');
        var rang = 1;
        foreach (var w in woorden)
        {
            var hier = delen.Any(d => d.StartsWith(w, StringComparison.Ordinal)) ? 1
                : naam.Contains(w, StringComparison.Ordinal) ? 2
                : code.Contains(w, StringComparison.Ordinal) ? 3
                : (int?)null;
            if (hier is null)
            {
                return null;
            }

            rang = Math.Max(rang, hier.Value);
        }

        return rang;
    }

    /// <summary>Kleine letters, zonder accenten, leestekens als spatie.</summary>
    private static string Gewoon(string? tekst)
    {
        if (string.IsNullOrWhiteSpace(tekst))
        {
            return string.Empty;
        }

        var uit = new StringBuilder(tekst.Length);
        foreach (var c in tekst.Normalize(NormalizationForm.FormD))
        {
            switch (CharUnicodeInfo.GetUnicodeCategory(c))
            {
                case UnicodeCategory.NonSpacingMark:
                    break;
                case var _ when char.IsLetterOrDigit(c):
                    uit.Append(char.ToLowerInvariant(c));
                    break;
                default:
                    uit.Append(' ');
                    break;
            }
        }

        return string.Join(' ', uit.ToString().Split(' ', StringSplitOptions.RemoveEmptyEntries));
    }
}
