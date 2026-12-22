namespace Boekerhouden.Boekhouding.Herkenning;

/// <summary>Een stukje tekst uit een afbeelding op de factuur, met zijn plek als deel van de pagina (0–1, van linksboven).</summary>
public sealed record Briefdeel(string Tekst, double X0, double Y0, double X1, double Y1)
{
    internal double Hoogte => Y1 - Y0;
}

/// <summary>
/// Wat er over de leverancier bekend is buiten de getypte tekst van een PDF om: de tekst uit de afbeeldingen (het logo of
/// het hele briefpapier) en de titel van het bestand. Alleen voor wie de leverancier is; bedragen, datums en het
/// factuurnummer komen altijd uit de tekst zelf.
/// </summary>
/// <param name="Regels">De tekst uit de afbeeldingen, als regels over de hele breedte ("KvK 12345678    IBAN NL…").</param>
/// <param name="Delen">Dezelfde tekst in losse stukken met hun plek, om het logo (de grootste letters bovenaan) te vinden.</param>
/// <param name="Titels">
/// Titel en onderwerp van het bestand. Daar staat van alles in (de naam van een programma of een medewerker), dus ze
/// tellen alleen als ze bij het webadres op de factuur passen.
/// </param>
public sealed record Briefhoofd(IReadOnlyList<string> Regels, IReadOnlyList<Briefdeel>? Delen = null, IReadOnlyList<string>? Titels = null)
{
    public static Briefhoofd Leeg { get; } = new([]);
}
