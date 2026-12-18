namespace Boekerhouden.Administratie.Diensten;

/// <summary>
/// Bestanden die op de ene pagina worden losgelaten en op de volgende worden ingelezen (bijv. een staat vaste activa
/// op het overzicht vaste activa, ingelezen op de pagina om de staat over te nemen, of loonjournaals die overal zijn
/// losgelaten en in het memoriaal één voor één worden gekoppeld). Per sessie (scoped), per doel op volgorde van
/// binnenkomst, en alleen op te halen door de pagina waarvoor ze bedoeld zijn.
/// </summary>
public sealed class Bestandoverdracht
{
    /// <summary>Hoeveel bestanden er hoogstens per doel wachten (ze staan in het geheugen).</summary>
    public const int MaximumPerDoel = 25;

    private readonly List<(string Doel, string Naam, byte[] Inhoud)> bestanden = [];

    /// <summary>
    /// Achteraan voor dit doel; niet als er al <see cref="MaximumPerDoel"/> wachten (dan onwaar). Wacht hetzelfde bestand
    /// (naam en inhoud) er al, dan blijft het bij die ene (waar): twee keer "Openen met" op hetzelfde loonjournaal zou het
    /// anders twee keer laten boeken.
    /// </summary>
    public bool Geef(string doel, string naam, byte[] inhoud)
    {
        ArgumentNullException.ThrowIfNull(doel);
        ArgumentNullException.ThrowIfNull(naam);
        ArgumentNullException.ThrowIfNull(inhoud);
        if (bestanden.Any(b => b.Doel == doel && b.Naam == naam && b.Inhoud.AsSpan().SequenceEqual(inhoud)))
        {
            return true;
        }

        if (Aantal(doel) >= MaximumPerDoel)
        {
            return false;
        }

        bestanden.Add((doel, naam, inhoud));
        return true;
    }

    /// <summary>In plaats van wat er voor dit doel wachtte (bijv. een staat die de pagina meteen inleest: de laatste telt).</summary>
    public void Vervang(string doel, string naam, byte[] inhoud)
    {
        ArgumentNullException.ThrowIfNull(doel);
        bestanden.RemoveAll(b => b.Doel == doel);
        Geef(doel, naam, inhoud);
    }

    /// <summary>Het eerste bestand voor dit doel, of leeg; daarna is het weg.</summary>
    public (string Naam, byte[] Inhoud)? Neem(string doel)
    {
        var i = bestanden.FindIndex(b => b.Doel == doel);
        if (i < 0)
        {
            return null;
        }

        var b = bestanden[i];
        bestanden.RemoveAt(i);
        return (b.Naam, b.Inhoud);
    }

    /// <summary>Hoeveel bestanden er voor dit doel wachten.</summary>
    public int Aantal(string doel) => bestanden.Count(b => b.Doel == doel);
}
