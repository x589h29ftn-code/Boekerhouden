using System.Text.RegularExpressions;

namespace Boekerhouden.Boekhouding.Herkenning;

/// <summary>
/// Wat er op een kassabon gekocht is. Een bon heeft meestal geen kopregel, het bonnummer staat vaak onderaan, en de naam
/// van het artikel staat niet altijd bij de prijs: bij een tankstation erboven ("Pomp 9 Diesel B7", dan "34,05 L × €
/// 1,955/L  66,57"), bij een kledingwinkel eronder (eerst het artikelnummer met de prijs, dan de naam).
/// </summary>
internal static partial class Bonregels
{
    /// <summary>Is dit een kassabon? Woorden die alleen daarop staan, en geen factuurnummer (dat zoekt de aanroeper uit).</summary>
    public static bool IsBon(IEnumerable<string> regels) => regels.Any(r => Kenmerk().IsMatch(r));

    /// <summary>
    /// De naam van het eerste artikel, met "e.a." erachter als er meer zijn; leeg als er geen artikel te vinden is (een
    /// parkeerkaart met alleen een bedrag).
    /// </summary>
    /// <param name="regels">De regels van de bon.</param>
    /// <param name="begin">De eerste regel waar een artikel kan staan: onder de kopregel, of onder het adres van de winkel.</param>
    /// <param name="isTotaal">Hier houden de artikelen op: een totaal of een btw-regel.</param>
    /// <param name="isGeenArtikel">Een label, contactgegevens of een datum: geen artikel en geen naam van een artikel.</param>
    public static string? Omschrijving(IReadOnlyList<string> regels, int begin, Func<string, bool> isTotaal, Func<string, bool> isGeenArtikel)
    {
        string? eerste = null;
        for (var i = begin; i < regels.Count && !isTotaal(regels[i]); i++)
        {
            if (Bedrag().Match(regels[i]) is not { Success: true } bedrag || GeenArtikel().IsMatch(regels[i]) || isGeenArtikel(regels[i][..bedrag.Index]))
            {
                continue;
            }

            // De naam staat voor het bedrag, anders op de regel erboven of (onder een artikelnummer) eronder.
            var naam = Artikel(regels[i][..bedrag.Index]);
            bool Los(int r) => r >= begin && r < regels.Count && !Bedrag().IsMatch(regels[r]) && !GeenArtikel().IsMatch(regels[r]) && !isGeenArtikel(regels[r]) && !isTotaal(regels[r]);
            naam ??= Los(i - 1) ? Artikel(regels[i - 1]) : null;
            naam ??= Los(i + 1) ? Artikel(regels[i + 1]) : null;
            if (naam is null)
            {
                continue;
            }

            if (eerste is not null)
            {
                return $"{eerste} e.a.";
            }

            eerste = naam;
        }

        return eerste;
    }

    /// <summary>De naam van een artikel zonder aantal, artikelnummer of pompnummer ervoor en zonder stukprijs erachter; leeg zonder echt woord.</summary>
    private static string? Artikel(string tekst)
    {
        var naam = Achteraan().Replace(Vooraan().Replace(tekst, string.Empty), string.Empty).Trim();
        return naam.Count(char.IsLetter) >= 3 ? Kolomgat().Replace(naam, " ") : null;
    }

    [GeneratedRegex(@"\b(?:kassa(?:bon|nummer)?|bonn?(?:r|um\p{L}*)?|ticket|pin(?:nen|betaling)?|pay|contant|contactloos|terminal|kwitantie|tafel|pomp)\b", RegexOptions.IgnoreCase)]
    private static partial Regex Kenmerk();

    [GeneratedRegex(@"(?<![0-9.,])-?(?:[0-9]{1,3}(?:[.,][0-9]{3})+|[0-9]+)[.,][0-9]{2}(?![0-9]|[.,][0-9]|\s?%)")]
    private static partial Regex Bedrag();

    /// <summary>Korting, statiegeld en wat er verder over de bon zelf gaat (wie hielp, welke kassa), met de leesfouten van een vage bon.</summary>
    [GeneratedRegex(@"^\s*(?:bonus|korting|uw\s+voordeel|voordeel|statiegeld|emballage|zegels|kassa|kassi\p{L}*|verk\p{L}{1,2}per|medewerk\p{L}*|bediend|bediening|filiaal|winkel\s*:?\s*[0-9]|tafel|terminal|bonn\p{L}*|ticket|tijd|aanta\p{L}\b)|geholpen\s+door|-\s?[0-9]+[.,][0-9]{2}\s*$", RegexOptions.IgnoreCase)]
    private static partial Regex GeenArtikel();

    /// <summary>"1    ", "2 x ", "3x", "12 st ", een artikelnummer of "Pomp 9 " vooraan (een 1 wordt ook als l of I gelezen).</summary>
    [GeneratedRegex(@"^\s*(?:[0-9]{2}[-/][0-9]{2}\s+)?(?:pomp\s*[0-9]{1,2}\s+|(?:[0-9]{1,3}\s*(?:x|×|st\.?|stuks?)\s*(?=\s|\p{L})|[0-9Il|]{1,2}\s+)?(?:[0-9]{6,}\s*)?)", RegexOptions.IgnoreCase)]
    private static partial Regex Vooraan();

    [GeneratedRegex(@"(?:\s+(?:€|eur|[0-9]+\s*(?:x|×))|\s{2,}[0-9]+(?:\s*(?:st\.?|stuks?))?)+\s*$", RegexOptions.IgnoreCase)]
    private static partial Regex Achteraan();

    [GeneratedRegex(@"\s{2,}")]
    private static partial Regex Kolomgat();
}
