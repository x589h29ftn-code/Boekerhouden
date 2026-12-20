namespace Boekerhouden.App.Schermen.Gegevens;

/// <summary>
/// Waar de schermen hun gegevens vandaan halen. In de app is dat de API van Sifer (<c>/api/app/v1</c>,
/// mobiele-app.md §11), in de voorbeeldhost <see cref="Voorbeeldgegevens"/>. Elke methode met een administratie
/// weigert een administratie waarvan de klant geen lid is, of waarvoor zijn rol of de werkwijze het niet toelaat, met
/// <see cref="GeenToegangException"/>; zo doet de API het ook.
/// </summary>
public interface IAppGegevens
{
    Task<Profiel> Profiel();

    /// <summary>Alleen de administraties waarvan de klant lid is, met de werkwijze die de beheerder instelde.</summary>
    Task<IReadOnlyList<AppAdministratie>> Administraties();

    /// <summary>De cijfers; niet bij <see cref="Klantrol.AlleenAanleveren"/>.</summary>
    Task<Overzicht> Overzicht(Guid administratie);

    /// <summary>De bankrekeningen; alleen bij <see cref="Werkwijze.BankEnBonnen"/> en niet bij <see cref="Klantrol.AlleenAanleveren"/>.</summary>
    Task<IReadOnlyList<Bankrekening>> Bankrekeningen(Guid administratie);

    /// <summary>De mutaties van een rekening, nieuwste eerst (de afschriften); als bij <see cref="Bankrekeningen"/>.</summary>
    Task<IReadOnlyList<Bankmutatie>> Bankmutaties(Guid administratie, Guid rekening);

    /// <summary>
    /// Een afschrijving privé aangeven (of dat terugdraaien). Staat privé meteen boeken aan, dan boekt Sifer hem meteen
    /// op de rekening die het kantoor koos. Niet bij <see cref="Klantrol.AlleenInzien"/>.
    /// </summary>
    Task<Bankmutatie> ZetPrive(Guid administratie, Guid mutatie, bool prive);

    /// <summary>Een opmerking bij een betaling voor het kantoor ("lunch met een klant"); leeg haalt hem weg.</summary>
    Task<Bankmutatie> ZetOpmerking(Guid administratie, Guid mutatie, string? opmerking);

    /// <summary>Hoe compleet de bonnen van de lopende maand zijn; als bij <see cref="Bankrekeningen"/>.</summary>
    Task<Volledigheid> Volledigheid(Guid administratie);

    /// <summary>Open vragen van het kantoor, en wat Sifer bij een eigen zending zag.</summary>
    Task<IReadOnlyList<Vraag>> Vragen(Guid administratie);

    Task Beantwoord(Guid administratie, Guid vraag, Antwoord antwoord);

    /// <summary>Bij <see cref="Klantrol.AlleenAanleveren"/> alleen de eigen zendingen.</summary>
    Task<IReadOnlyList<Zending>> Zendingen(Guid administratie);

    /// <summary>Niet bij <see cref="Klantrol.AlleenInzien"/>.</summary>
    Task<Zending> Verstuur(Guid administratie, NieuweZending zending);

    Task<IReadOnlyList<Gesprek>> Gesprekken(Guid administratie);

    Task<Gesprek> NieuwGesprek(Guid administratie, string onderwerp, string tekst, Koppeling? over, IReadOnlyList<string> bijlagen);

    Task<Bericht> Stuur(Guid administratie, Guid gesprek, string tekst);

    Task MarkeerGelezen(Guid administratie, Guid gesprek);

    /// <summary>Niet bij <see cref="Klantrol.AlleenAanleveren"/>.</summary>
    Task<IReadOnlyList<Verkoopfactuur>> Verkoopfacturen(Guid administratie);

    /// <summary>Niet bij <see cref="Klantrol.AlleenAanleveren"/>.</summary>
    Task<Openstaand> Openstaand(Guid administratie);

    /// <summary>De voorkeuren van de klant (vegen).</summary>
    Task<Voorkeuren> Voorkeuren();

    Task BewaarVoorkeuren(Voorkeuren voorkeuren);

    /// <summary>De toestellen van de klant zelf.</summary>
    Task<IReadOnlyList<Toestel>> Toestellen();

    Task Ontkoppel(Guid toestel);
}

/// <summary>Geen lid, of niet het recht. Zoals in Sifer zelf zonder onderscheid met "bestaat niet".</summary>
public sealed class GeenToegangException : Exception
{
    public GeenToegangException()
        : base("Deze administratie bestaat niet of je hebt er geen toegang toe.")
    {
    }

    public GeenToegangException(string melding)
        : base(melding)
    {
    }

    public GeenToegangException(string melding, Exception binnen)
        : base(melding, binnen)
    {
    }
}
