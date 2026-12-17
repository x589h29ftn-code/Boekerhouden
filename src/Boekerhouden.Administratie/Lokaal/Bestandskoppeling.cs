namespace Boekerhouden.Administratie.Lokaal;

/// <summary>Een waarde in het register van de gebruiker: de sleutel, de naam ("" is de standaardwaarde) en de tekst (null: een lege waarde).</summary>
public sealed record Registerwaarde(string Sleutel, string Naam, string? Tekst);

/// <summary>
/// Sifer in <i>Openen met</i> van Windows, voor deze gebruiker (geen beheerdersrechten, nooit als standaardprogramma):
/// welke waarden er in het register moeten staan. Alleen schrijven, en Verkenner laten verversen, als er iets ontbreekt
/// of anders is (de eerste start, of de map van de app is verplaatst), niet bij elke start.
/// </summary>
public static class Bestandskoppeling
{
    public const string Programmanaam = "Sifer.Bestand";

    /// <summary>De soorten die Sifer in <i>Openen met</i> aanbiedt.</summary>
    public static readonly IReadOnlyList<string> Extensies = [".xaf", ".mt940", ".940", ".sta", ".pdf", ".xml", ".jpg", ".jpeg", ".png"];

    public static IReadOnlyList<Registerwaarde> Gewenst(string exe) =>
    [
        new($@"Software\Classes\{Programmanaam}", "", "Document voor Sifer"),
        new($@"Software\Classes\{Programmanaam}\DefaultIcon", "", $"\"{exe}\",0"),
        new($@"Software\Classes\{Programmanaam}\shell\open\command", "", $"\"{exe}\" \"%1\""),
        .. Extensies.Select(e => new Registerwaarde($@"Software\Classes\{e}\OpenWithProgids", Programmanaam, null)),
    ];

    /// <summary>
    /// Of er geschreven moet worden. <paramref name="lees"/> geeft de huidige waarde (sleutel, naam), of null als die er
    /// niet is.
    /// </summary>
    public static bool MoetSchrijven(string exe, Func<string, string, object?> lees)
    {
        ArgumentNullException.ThrowIfNull(lees);
        return Gewenst(exe).Any(w => lees(w.Sleutel, w.Naam) is not { } huidig
            || (w.Tekst is not null && !string.Equals(huidig as string, w.Tekst, StringComparison.Ordinal)));
    }
}
