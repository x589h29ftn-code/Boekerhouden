using Boekerhouden.Boekhouding.Beginbalans;

namespace Boekerhouden.Documenten;

/// <summary>De balans uit een jaarrekening als PDF (met tekst), voor de beginbalans van het volgende jaar.</summary>
public static class PdfJaarrekening
{
    public static Jaarrekeningbalans? Lees(byte[] pdf) => Lees(PdfTekst.Woorden(pdf));

    /// <summary>Uit de woorden van een PDF die al gelezen is.</summary>
    public static Jaarrekeningbalans? Lees(IReadOnlyList<Tekstwoord> woorden) => Jaarrekeninglezer.Lees(PdfTekst.Regels(woorden));
}
