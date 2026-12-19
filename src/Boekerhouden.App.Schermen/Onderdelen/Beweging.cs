namespace Boekerhouden.App.Schermen.Onderdelen;

/// <summary>
/// Hoe lang een beweging duurt waar het scherm op wacht (de rest staat in app.css). Gelijk aan de CSS, zodat een regel
/// eerst wegklapt en pas daarna uit de lijst gaat.
/// </summary>
public static class Beweging
{
    /// <summary>Een beantwoorde regel klapt dicht (.klapper.dicht).</summary>
    public static readonly TimeSpan Wegklappen = TimeSpan.FromMilliseconds(340);

    /// <summary>Een blad zakt weg (.blad.weg).</summary>
    public static readonly TimeSpan BladWeg = TimeSpan.FromMilliseconds(240);

    /// <summary>De melding onderaan verdwijnt (.melding.weg).</summary>
    public static readonly TimeSpan MeldingWeg = TimeSpan.FromMilliseconds(220);
}
