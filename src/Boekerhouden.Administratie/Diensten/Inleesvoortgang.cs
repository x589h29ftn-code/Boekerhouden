using Boekerhouden.Administratie.Data;

namespace Boekerhouden.Administratie.Diensten;

/// <summary>Waar een ingelezen bestand staat, in de volgorde van de ring (eerst wat goed ging).</summary>
public enum Inleestoestand
{
    Wacht,
    Bezig,
    Geboekt,
    TeVerwerken,
    Nakijken,
    Dubbel,
    Mislukt,
}

/// <summary>Eén bestand van een inleesronde, met de melding van het inlezen en waar je het terugvindt.</summary>
/// <param name="Waar">Bij overal inlezen: de werklijst waar het heen ging (bijv. "inkoop").</param>
public sealed record Inleesbestand(string Naam, Inleestoestand Toestand = Inleestoestand.Wacht, string? Melding = null, string? Adres = null, string? Waar = null)
{
    public bool IsKlaar => Toestand is not (Inleestoestand.Wacht or Inleestoestand.Bezig);

    /// <summary>De melding zonder de bestandsnaam ervoor (die staat er al naast), bijv. "er is geen bankdagboek …".</summary>
    public string? Reden => Melding is { } m && m.StartsWith(Naam + ": ", StringComparison.Ordinal) ? m[(Naam.Length + 2)..] : Melding;
}

/// <summary>
/// Eén keer slepen of kiezen: de bestanden met hun toestand. <see cref="Wat"/> is het meervoud van wat er binnenkomt
/// (bijv. "inkoopfacturen"); het nummer houdt opeenvolgende rondes uit elkaar.
/// </summary>
public sealed class Inleesronde(int nummer, string wat, IEnumerable<string> namen)
{
    private readonly List<Inleesbestand> bestanden = [.. namen.Select(n => new Inleesbestand(n))];

    public int Nummer { get; } = nummer;

    public string Wat { get; } = wat;

    public IReadOnlyList<Inleesbestand> Bestanden => bestanden;

    public bool IsAfgerond { get; private set; }

    public int Totaal => bestanden.Count;

    public int Klaar => bestanden.Count(b => b.IsKlaar);

    public int Aantal(Inleestoestand toestand) => bestanden.Count(b => b.Toestand == toestand);

    /// <summary>Iets om naar te kijken: niet herkend, al eerder ingelezen of niet ingelezen.</summary>
    public bool HeeftAandacht => bestanden.Any(b => b.Toestand is Inleestoestand.Nakijken or Inleestoestand.Dubbel or Inleestoestand.Mislukt);

    /// <summary>De kop van de kaart: "Inlezen: 3 van 12" tijdens het inlezen, daarna "12 inkoopfacturen binnen".</summary>
    public string Titel => IsAfgerond
        ? $"{Totaal} {(Totaal == 1 ? Enkelvoud(Wat) : Wat)} binnen"
        : $"Inlezen: {Klaar} van {Totaal}";

    /// <summary>Per toestand hoeveel, alleen wat er is, bijv. "8 automatisch geboekt, 3 te verwerken, 1 al ingelezen".</summary>
    public string Samenvatting => string.Join(", ", Toestanden.Where(t => Aantal(t) > 0).Select(t => $"{Aantal(t)} {Label(t)}"));

    /// <summary>De toestanden die een segment in de ring en een regel in de legenda krijgen, in deze volgorde.</summary>
    public static IReadOnlyList<Inleestoestand> Toestanden { get; } =
        [Inleestoestand.Geboekt, Inleestoestand.TeVerwerken, Inleestoestand.Nakijken, Inleestoestand.Dubbel, Inleestoestand.Mislukt];

    public static string Label(Inleestoestand toestand) => toestand switch
    {
        Inleestoestand.Wacht => "wacht",
        Inleestoestand.Bezig => "bezig",
        Inleestoestand.Geboekt => "automatisch geboekt",
        Inleestoestand.TeVerwerken => "te verwerken",
        Inleestoestand.Nakijken => "niet herkend",
        Inleestoestand.Dubbel => "al ingelezen",
        _ => "niet ingelezen",
    };

    /// <summary>De klasse van een toestand in de kaart (kleur van segment en bolletje).</summary>
    public static string Klasse(Inleestoestand toestand) => toestand switch
    {
        Inleestoestand.Geboekt => "geboekt",
        Inleestoestand.TeVerwerken => "te-verwerken",
        Inleestoestand.Nakijken => "nakijken",
        Inleestoestand.Dubbel => "dubbel",
        Inleestoestand.Mislukt => "mislukt",
        Inleestoestand.Bezig => "bezig",
        _ => "wacht",
    };

    internal void Zet(int index, Inleesbestand bestand) => bestanden[index] = bestand;

    internal void Rond(bool afgerond) => IsAfgerond = afgerond;

    private static string Enkelvoud(string meervoud) => meervoud switch
    {
        "inkoopfacturen" => "inkoopfactuur",
        "verkoopfacturen" => "verkoopfactuur",
        "documenten" => "document",
        _ => meervoud,
    };
}

/// <summary>
/// De voortgang van het inlezen rechtsonder (<c>Inleesvoortganghouder</c> in de layout): hoeveel bestanden er binnen
/// zijn en wat er met elk gebeurde (automatisch geboekt, te verwerken, niet herkend, al ingelezen, niet ingelezen).
/// Eén per sessie (scoped), zodat de kaart blijft staan als de pagina na het inlezen naar de werklijst gaat. De pagina
/// die inleest meldt elk bestand; de kaart tekent alleen.
/// </summary>
public sealed class Inleesvoortgang
{
    private int nummer;

    public Inleesronde? Huidig { get; private set; }

    public event Action? Gewijzigd;

    /// <summary>Een nieuwe ronde (vervangt de vorige kaart).</summary>
    public Inleesronde Begin(string wat, IEnumerable<string> namen)
    {
        Huidig = new Inleesronde(++nummer, wat, namen);
        Gewijzigd?.Invoke();
        return Huidig;
    }

    public void Bezig(Inleesronde ronde, int index)
    {
        ArgumentNullException.ThrowIfNull(ronde);
        ronde.Zet(index, ronde.Bestanden[index] with { Toestand = Inleestoestand.Bezig });
        Meld(ronde);
    }

    public void Klaar(Inleesronde ronde, int index, Inleestoestand toestand, string? melding, string? adres = null, string? waar = null)
    {
        ArgumentNullException.ThrowIfNull(ronde);
        ronde.Zet(index, ronde.Bestanden[index] with { Toestand = toestand, Melding = melding, Adres = adres, Waar = waar });
        Meld(ronde);
    }

    /// <summary>Klaar met inlezen; een bestand dat nog niet aan de beurt was (afgebroken), telt als niet ingelezen.</summary>
    public void Afronden(Inleesronde ronde)
    {
        ArgumentNullException.ThrowIfNull(ronde);
        for (var i = 0; i < ronde.Totaal; i++)
        {
            if (!ronde.Bestanden[i].IsKlaar)
            {
                ronde.Zet(i, ronde.Bestanden[i] with { Toestand = Inleestoestand.Mislukt, Melding = "Niet ingelezen: het inlezen is afgebroken." });
            }
        }

        ronde.Rond(true);
        Meld(ronde);
    }

    /// <summary>De kaart sluiten; met een nummer alleen als dat nog de huidige ronde is (bijv. na het vanzelf sluiten).</summary>
    public void Sluit(int? ronde = null)
    {
        if (Huidig is null || (ronde is { } n && Huidig.Nummer != n))
        {
            return;
        }

        Huidig = null;
        Gewijzigd?.Invoke();
    }

    /// <summary>
    /// Alle gekozen of gesleepte bestanden. <c>GetMultipleFiles(n)</c> gooit bij meer dan n bestanden (dan bleef de pagina
    /// hangen op een fout); zo leest de pagina de eerste n in en meldt de rest met <see cref="TeVeel"/>.
    /// </summary>
    public static IReadOnlyList<Microsoft.AspNetCore.Components.Forms.IBrowserFile> Alle(Microsoft.AspNetCore.Components.Forms.InputFileChangeEventArgs e)
    {
        ArgumentNullException.ThrowIfNull(e);
        return e.GetMultipleFiles(Math.Max(1, e.FileCount));
    }

    public static string TeVeel(int maximum) => $"Niet ingelezen: hoogstens {maximum} bestanden tegelijk; lees de rest daarna in.";

    /// <summary>Een inkoopdocument: geboekt, te verwerken, niet herkend, al ingelezen of niet ingelezen (ook quarantaine).</summary>
    public static Inleestoestand Toestand(Inleesuitkomst uitkomst)
    {
        ArgumentNullException.ThrowIfNull(uitkomst);
        return uitkomst switch
        {
            { Dubbel: true } => Inleestoestand.Dubbel,
            { DocumentId: null } or { Status: Documentstatus.Quarantaine } => Inleestoestand.Mislukt,
            { IsGeboekt: true } => Inleestoestand.Geboekt,
            { NietHerkend: true } => Inleestoestand.Nakijken,
            _ => Inleestoestand.TeVerwerken,
        };
    }

    public static Inleestoestand Toestand(Verkoopinleesuitkomst uitkomst)
    {
        ArgumentNullException.ThrowIfNull(uitkomst);
        return uitkomst switch
        {
            { Dubbel: true } => Inleestoestand.Dubbel,
            { Id: null } => Inleestoestand.Mislukt,
            { Geboekt: true } => Inleestoestand.Geboekt,
            _ => Inleestoestand.TeVerwerken,
        };
    }

    public static Inleestoestand Toestand(Overalingelezen uitkomst)
    {
        ArgumentNullException.ThrowIfNull(uitkomst);
        return uitkomst switch
        {
            { Dubbel: true } => Inleestoestand.Dubbel,
            { Gelukt: false } => Inleestoestand.Mislukt,
            { Geboekt: true } => Inleestoestand.Geboekt,
            { Nakijken: true } => Inleestoestand.Nakijken,
            _ => Inleestoestand.TeVerwerken,
        };
    }

    private void Meld(Inleesronde ronde)
    {
        if (ReferenceEquals(ronde, Huidig))
        {
            Gewijzigd?.Invoke();
        }
    }
}
