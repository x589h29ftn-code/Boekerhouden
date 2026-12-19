using Boekerhouden.App.Schermen.Gegevens;

namespace Boekerhouden.App.Schermen.Onderdelen;

/// <summary>Hoe een zending in een lijst en op zijn eigen scherm heet en staat.</summary>
public static class Zendingweergave
{
    public static string Titel(Zending zending)
    {
        ArgumentNullException.ThrowIfNull(zending);
        return zending.Relatie ?? (zending.Paginas > 1 ? "Document" : "Bon");
    }

    public static (Stipsoort Soort, string Tekst) Stand(Zending zending)
    {
        ArgumentNullException.ThrowIfNull(zending);
        return zending.Stand switch
        {
            Zendingstand.Versturen => (Stipsoort.Bezig, $"Versturen {zending.Voortgang}%"),
            Zendingstand.Ontvangen => (Stipsoort.Bezig, "Ontvangen"),
            Zendingstand.Herkend => (Stipsoort.Open, "Herkend"),
            Zendingstand.Geboekt => (Stipsoort.Klaar, "Geboekt"),
            _ => (Stipsoort.LetOp, "Vraag"),
        };
    }

    public static string Soort(Zendingsoort soort) => soort == Zendingsoort.Verkoop ? "Verkoop" : "Inkoop";

    public static string Standnaam(Zendingstand stand) => stand switch
    {
        Zendingstand.Versturen => "Verstuurd",
        Zendingstand.Ontvangen => "Ontvangen",
        Zendingstand.Herkend => "Herkend",
        Zendingstand.Geboekt => "Geboekt",
        _ => "Vraag",
    };

    /// <summary>Een kleine bon of een A4: alleen voor de miniatuur in het voorbeeld (de app krijgt straks een echte).</summary>
    public static bool IsBon(Zending zending)
    {
        ArgumentNullException.ThrowIfNull(zending);
        return zending.Paginas == 1 && (zending.Bedrag ?? 0) < 250;
    }

    /// <summary>Is hij nog onderweg (versturen of ontvangen), dan wordt de lijst bijgewerkt.</summary>
    public static bool Onderweg(Zending zending)
    {
        ArgumentNullException.ThrowIfNull(zending);
        return zending.Stand is Zendingstand.Versturen or Zendingstand.Ontvangen;
    }
}
