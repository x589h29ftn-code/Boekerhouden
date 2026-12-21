namespace Boekerhouden.Administratie.Diensten;

/// <summary>
/// Wat de gebruiker in de zijbalk heeft opengeklapt (bijv. Inrichting), zolang de verbinding open is: de zijbalk
/// wordt op elke pagina opnieuw getekend, deze stand blijft. Scoped, dus per gebruiker en tabblad.
/// Ook de administratie en de aantallen van de vorige pagina: daarmee staan de zijbalk en de titel er meteen als de
/// gebruiker verder klikt (anders was het hele venster even leeg). Alleen om te tonen: de toegang wordt op elke pagina
/// opnieuw gecontroleerd en de inhoud komt pas daarna.
/// </summary>
public sealed class Zijbalkstand
{
    private readonly HashSet<string> open = new(StringComparer.Ordinal);

    private (Guid? Wie, AdministratieKop Kop, Zijbalkaantallen? Aantallen)? vorige;

    /// <summary>De administratie zoals de vorige pagina haar zag; leeg bij een andere administratie of gebruiker.</summary>
    public (AdministratieKop Kop, Zijbalkaantallen? Aantallen)? Vorige(Uitvoerder wie, Guid administratie)
    {
        ArgumentNullException.ThrowIfNull(wie);
        return vorige is { } v && v.Wie == wie.Id && v.Kop.Id == administratie ? (v.Kop, v.Aantallen) : null;
    }

    public void Onthoud(Uitvoerder wie, AdministratieKop kop, Zijbalkaantallen? aantallen)
    {
        ArgumentNullException.ThrowIfNull(wie);
        ArgumentNullException.ThrowIfNull(kop);
        vorige = (wie.Id, kop, aantallen);
    }

    /// <summary>De toegang is weg (of de administratie): niets meer vooraf tonen.</summary>
    public void Vergeet() => vorige = null;

    public bool IsOpen(string groep) => open.Contains(groep);

    public void Wissel(string groep)
    {
        if (!open.Remove(groep))
        {
            open.Add(groep);
        }
    }
}
