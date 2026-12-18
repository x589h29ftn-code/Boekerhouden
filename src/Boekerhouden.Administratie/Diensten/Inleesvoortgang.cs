using Boekerhouden.Administratie.Data;
using Microsoft.AspNetCore.Components.Forms;
using Microsoft.JSInterop;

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

/// <summary>Wat de kaart van één ingelezen bestand toont: de toestand, de melding en waar je het terugvindt.</summary>
/// <param name="Waar">Bij overal inlezen: de werklijst waar het heen ging (bijv. "inkoop").</param>
public sealed record Inleesuitslag(Inleestoestand Toestand, string? Melding, string? Adres = null, string? Waar = null);

/// <summary>
/// De bestanden met hun toestand, van één keer slepen of kiezen, plus wat er tijdens die ronde nog bij kwam (bijv. op
/// een andere pagina losgelaten): één kaart. <see cref="Wat"/> is het meervoud van wat er binnenkomt (bijv.
/// "inkoopfacturen", of "documenten" als het gemengd is); het nummer houdt opeenvolgende rondes uit elkaar.
/// </summary>
public sealed class Inleesronde
{
    private readonly List<Inleesbestand> bestanden = [];
    private int lopendeDelen;

    internal Inleesronde(int nummer, string wat)
    {
        Nummer = nummer;
        Wat = wat;
    }

    public int Nummer { get; }

    public string Wat { get; private set; }

    public IReadOnlyList<Inleesbestand> Bestanden => bestanden;

    /// <summary>Alle delen zijn klaar (een bestand dat niet aan de beurt kwam, telt dan als niet ingelezen).</summary>
    public bool IsAfgerond => lopendeDelen == 0;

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

    /// <summary>
    /// Of er iets uit deze ronde op de pagina met dit adres staat (bijv. "/a/…/inkoop": een factuur die naar Inkoop
    /// ging), om die pagina na de ronde opnieuw te laden.
    /// </summary>
    public bool Raakt(string adres)
    {
        ArgumentNullException.ThrowIfNull(adres);
        return bestanden.Any(b => b.Adres is { } a
            && (a.Equals(adres, StringComparison.OrdinalIgnoreCase) || a.StartsWith(adres + "/", StringComparison.OrdinalIgnoreCase)));
    }

    internal void Zet(int index, Inleesbestand bestand) => bestanden[index] = bestand;

    /// <summary>Bestanden erbij (een nieuwe ronde, of een keer slepen terwijl deze nog loopt).</summary>
    internal Inleesdeel Erbij(string wat, IEnumerable<string> namen)
    {
        if (wat != Wat)
        {
            Wat = "documenten";
        }

        var begin = bestanden.Count;
        bestanden.AddRange(namen.Select(n => new Inleesbestand(n)));
        lopendeDelen++;
        return new Inleesdeel(this, begin, bestanden.Count - begin);
    }

    internal void Rond(Inleesdeel deel)
    {
        deel.IsAfgerond = true;
        lopendeDelen--;
    }

    private static string Enkelvoud(string meervoud) => meervoud switch
    {
        "inkoopfacturen" => "inkoopfactuur",
        "verkoopfacturen" => "verkoopfactuur",
        "documenten" => "document",
        _ => meervoud,
    };
}

/// <summary>Eén keer slepen of kiezen binnen een ronde: de bestanden vanaf <see cref="Begin"/> in de ronde.</summary>
public sealed class Inleesdeel
{
    internal Inleesdeel(Inleesronde ronde, int begin, int aantal)
    {
        Ronde = ronde;
        Begin = begin;
        Aantal = aantal;
    }

    public Inleesronde Ronde { get; }

    public int Begin { get; }

    public int Aantal { get; }

    public bool IsAfgerond { get; internal set; }

    /// <summary>De plek in de ronde van het <paramref name="index"/>-de bestand van dit deel.</summary>
    internal int Plek(int index)
    {
        ArgumentOutOfRangeException.ThrowIfNegative(index);
        ArgumentOutOfRangeException.ThrowIfGreaterThanOrEqual(index, Aantal);
        return Begin + index;
    }
}

/// <summary>
/// De bestanden van één keer kiezen of slepen, te lezen zolang de ronde loopt (zie <c>Bestandskeuze</c>).
/// </summary>
public interface IBestandskeuze
{
    IReadOnlyList<IBrowserFile> Bestanden { get; }

    /// <summary>
    /// De inhoud van een bestand; leeg als het groter is dan <paramref name="maximum"/> of niet (meer) te lezen is. Is
    /// de verbinding met de browser weg, dan <see cref="JSDisconnectedException"/>: dan komt er niets meer binnen.
    /// </summary>
    Task<byte[]?> Lees(int index, long maximum);
}

/// <summary>
/// De voortgang van het inlezen rechtsonder (<c>Inleesvoortganghouder</c> in de layout): hoeveel bestanden er binnen
/// zijn en wat er met elk gebeurde (automatisch geboekt, te verwerken, niet herkend, al ingelezen, niet ingelezen).
/// Eén per sessie (scoped), net als de ronde zelf (<see cref="Lees"/>): die loopt door als de gebruiker intussen naar
/// een andere pagina gaat, en de kaart blijft staan. Eén ronde tegelijk: wat er intussen bij komt, sluit aan.
/// </summary>
public sealed class Inleesvoortgang
{
    private Task vorige = Task.CompletedTask;
    private Inleesronde? lopend;
    private int nummer;

    /// <summary>De ronde op de kaart (leeg als de kaart dicht is; een lopende ronde gaat dan gewoon door).</summary>
    public Inleesronde? Huidig { get; private set; }

    /// <summary>De ronde die nu loopt, ook als de kaart dicht is; leeg als er geen loopt.</summary>
    public Inleesronde? Lopend => lopend is { IsAfgerond: false } ? lopend : null;

    public event Action? Gewijzigd;

    /// <summary>Een ronde is klaar, ook als de kaart dicht was (bijv. om de aantallen in de zijbalk bij te werken).</summary>
    public event Action<Inleesronde>? Afgerond;

    /// <summary>
    /// Een nieuwe ronde (vervangt de vorige kaart), of, als er nog een loopt, bestanden erbij op dezelfde kaart (ook als
    /// die intussen dicht was): het nieuwe deel.
    /// </summary>
    public Inleesdeel Begin(string wat, IEnumerable<string> namen)
    {
        ArgumentNullException.ThrowIfNull(namen);
        if (lopend is not { IsAfgerond: false })
        {
            lopend = new Inleesronde(++nummer, wat);
        }

        var deel = lopend.Erbij(wat, namen);
        Huidig = lopend;
        Gewijzigd?.Invoke();
        return deel;
    }

    public void Bezig(Inleesdeel deel, int index)
    {
        ArgumentNullException.ThrowIfNull(deel);
        var plek = deel.Plek(index);
        deel.Ronde.Zet(plek, deel.Ronde.Bestanden[plek] with { Toestand = Inleestoestand.Bezig });
        Meld(deel.Ronde);
    }

    public void Klaar(Inleesdeel deel, int index, Inleestoestand toestand, string? melding, string? adres = null, string? waar = null)
    {
        ArgumentNullException.ThrowIfNull(deel);
        var plek = deel.Plek(index);
        deel.Ronde.Zet(plek, deel.Ronde.Bestanden[plek] with { Toestand = toestand, Melding = melding, Adres = adres, Waar = waar });
        Meld(deel.Ronde);
    }

    /// <summary>
    /// Klaar met dit deel; een bestand dat nog niet aan de beurt was (afgebroken), telt als niet ingelezen. De ronde is
    /// afgerond als al haar delen klaar zijn.
    /// </summary>
    public void Afronden(Inleesdeel deel)
    {
        ArgumentNullException.ThrowIfNull(deel);
        if (deel.IsAfgerond)
        {
            return;
        }

        for (var i = 0; i < deel.Aantal; i++)
        {
            var plek = deel.Plek(i);
            if (!deel.Ronde.Bestanden[plek].IsKlaar)
            {
                deel.Ronde.Zet(plek, deel.Ronde.Bestanden[plek] with { Toestand = Inleestoestand.Mislukt, Melding = "Niet ingelezen: het inlezen is afgebroken." });
            }
        }

        deel.Ronde.Rond(deel);
        Meld(deel.Ronde);
        if (deel.Ronde.IsAfgerond)
        {
            Afgerond?.Invoke(deel.Ronde);
        }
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
    /// Leest de gekozen bestanden één voor één in, met de kaart. Los van de pagina: gaat de gebruiker intussen naar een
    /// andere pagina, dan leest de ronde door (de browser houdt de bestanden vast, zie <c>Bestandskeuze</c>), en een
    /// tweede keer slepen sluit aan op dezelfde kaart en wacht tot de eerste klaar is. Het zware werk
    /// (<paramref name="verwerk"/>: herkennen, OCR, boeken) loopt niet op de draad van de schermen: in de Windows-app is
    /// dat de draad van het venster, en SQLite is daar synchroon, dus anders reageerde het venster per bestand niet.
    /// </summary>
    /// <param name="wat">Het meervoud van wat er binnenkomt, voor de kaart (bijv. "inkoopfacturen").</param>
    /// <param name="maximum">Hoeveel bestanden er hoogstens worden ingelezen; de rest wordt gemeld.</param>
    /// <param name="maximumBytes">Hoe groot een bestand mag zijn.</param>
    /// <param name="verwerk">Leest één bestand in, buiten de draad van de schermen: alleen diensten aanroepen, niets van de pagina.</param>
    /// <param name="klaar">Na elk bestand, weer op de draad van de schermen: wat de kaart toont.</param>
    public async Task Lees<T>(string wat, IBestandskeuze keuze, int maximum, long maximumBytes,
        Func<IBrowserFile, byte[], Task<T>> verwerk, Func<IBrowserFile, T, Inleesuitslag> klaar)
    {
        ArgumentNullException.ThrowIfNull(keuze);
        ArgumentNullException.ThrowIfNull(verwerk);
        ArgumentNullException.ThrowIfNull(klaar);
        var bestanden = keuze.Bestanden;
        var deel = Begin(wat, bestanden.Select(b => b.Name));

        // Op de beurt: eerst wat er al liep (een keten, zodat elke keer slepen na de vorige komt).
        var beurt = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        await Interlocked.Exchange(ref vorige, beurt.Task);
        try
        {
            for (var i = 0; i < bestanden.Count; i++)
            {
                var bestand = bestanden[i];
                if (i >= maximum)
                {
                    Klaar(deel, i, Inleestoestand.Mislukt, TeVeel(maximum));
                    continue;
                }

                Bezig(deel, i);
                if (await keuze.Lees(i, maximumBytes) is not { } inhoud)
                {
                    Klaar(deel, i, Inleestoestand.Mislukt, Onleesbaar(bestand.Name, bestand.Size, maximumBytes));
                    continue;
                }

                var uitkomst = await Task.Run(() => verwerk(bestand, inhoud));
                var uitslag = klaar(bestand, uitkomst);
                Klaar(deel, i, uitslag.Toestand, uitslag.Melding, uitslag.Adres, uitslag.Waar);
            }
        }
        catch (JSDisconnectedException)
        {
            // De browser is weg (venster dicht of opnieuw geladen): de rest komt niet meer binnen; Afronden meldt hem.
        }
        finally
        {
            Afronden(deel);
            beurt.SetResult();
        }
    }

    /// <summary>Een bestand dat niet aan de server is gegeven: te groot, of weg uit de browser.</summary>
    public static string Onleesbaar(string naam, long grootte, long maximum) => grootte > maximum
        ? $"{naam} is groter dan {maximum / 1024 / 1024} MB en is niet ingelezen."
        : $"{naam} kon niet worden gelezen en is niet ingelezen; lees hem nog eens in.";

    /// <summary>
    /// Alle gekozen of gesleepte bestanden. <c>GetMultipleFiles(n)</c> gooit bij meer dan n bestanden (dan bleef de pagina
    /// hangen op een fout); zo leest de pagina de eerste n in en meldt de rest met <see cref="TeVeel"/>.
    /// </summary>
    public static IReadOnlyList<IBrowserFile> Alle(InputFileChangeEventArgs e)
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
