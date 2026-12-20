using Boekerhouden.App.Schermen.Gegevens;

namespace Boekerhouden.App.Schermen.Onderdelen;

/// <summary>Hoe een betaling in de bank heet en eruitziet: het icoon van de soort, de naam, en de stand voor de klant.</summary>
public static class Bankweergave
{
    /// <summary>Het icoon in het rondje voor de regel (iconen.svg).</summary>
    public static string Icoon(Transactiesoort soort) => soort switch
    {
        Transactiesoort.Pin => "credit-card",
        Transactiesoort.Ideal => "globe-simple",
        Transactiesoort.Incasso => "repeat",
        Transactiesoort.Ontvangst => "arrow-down-left",
        Transactiesoort.Kosten => "bank",
        Transactiesoort.Opname => "money",
        Transactiesoort.Belasting => "buildings",
        Transactiesoort.Lonen => "users",
        Transactiesoort.EigenRekening => "arrows-left-right",
        Transactiesoort.Rente => "percent",
        _ => "arrow-up-right",
    };

    public static string Naam(Transactiesoort soort) => soort switch
    {
        Transactiesoort.Pin => "Pinbetaling",
        Transactiesoort.Ideal => "iDEAL",
        Transactiesoort.Incasso => "Incasso",
        Transactiesoort.Ontvangst => "Ontvangen",
        Transactiesoort.Kosten => "Kosten bank",
        Transactiesoort.Opname => "Geldopname",
        Transactiesoort.Belasting => "Belasting",
        Transactiesoort.Lonen => "Lonen",
        Transactiesoort.EigenRekening => "Eigen rekening",
        Transactiesoort.Rente => "Rente",
        _ => "Overboeking",
    };

    public static Stipsoort Stip(Bankmutatie mutatie)
    {
        ArgumentNullException.ThrowIfNull(mutatie);
        return mutatie.Stand switch
        {
            Mutatiestand.BonOntbreekt => Stipsoort.LetOp,
            Mutatiestand.Bezig => Stipsoort.Open,
            Mutatiestand.GeenBonNodig => Stipsoort.Uit,
            _ => Stipsoort.Klaar,
        };
    }

    public static string Stand(Bankmutatie mutatie)
    {
        ArgumentNullException.ThrowIfNull(mutatie);
        return mutatie.Stand switch
        {
            Mutatiestand.BonOntbreekt => "Bon ontbreekt",
            Mutatiestand.Bezig => "Nog niet verwerkt",
            Mutatiestand.GeenBonNodig => "Geen bon nodig",
            _ => mutatie.Gekoppeld ?? "In orde",
        };
    }
}
