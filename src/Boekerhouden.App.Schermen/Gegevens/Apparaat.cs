namespace Boekerhouden.App.Schermen.Gegevens;

/// <summary>Of Sifer de camera mag gebruiken (mobiele-app.md §7b).</summary>
public enum Toestemming
{
    /// <summary>Nog nooit gevraagd: eerst uitleggen, dan pas de vraag van het systeem.</summary>
    NogNietGevraagd,

    Toegestaan,

    /// <summary>Geweigerd: het systeem vraagt het niet nog eens; alleen via de instellingen van de telefoon.</summary>
    Geweigerd,
}

/// <summary>Waar een pagina vandaan komt.</summary>
public enum Paginabron
{
    Camera,
    Fotobibliotheek,
    Bestand,
}

/// <summary>Een bestand dat de klant koos in de kiezer van het systeem (foto of document).</summary>
public sealed record GekozenBestand(string Naam, Paginabron Bron);

/// <summary>
/// Wat de telefoon doet: de camera-toestemming en de kiezers. In de app (MAUI) de echte functies van iOS en Android, in
/// de voorbeeldhost nagebootst (<see cref="VoorbeeldApparaat"/>). Alleen de camera vraagt toestemming: de fotokiezer en
/// de bestandskiezer van het systeem geven Sifer alleen wat de klant kiest, zonder toegang tot de rest.
/// </summary>
public interface IApparaat
{
    /// <summary>Hoe het nu staat, zonder iets te vragen.</summary>
    Task<Toestemming> Camera();

    /// <summary>Vraagt de camera (de vraag van het systeem); alleen na de eigen uitleg en een tik van de klant.</summary>
    Task<Toestemming> VraagCamera();

    /// <summary>Opent de instellingen van Sifer in de telefoon (na een weigering).</summary>
    Task OpenInstellingen();

    /// <summary>De kiezer van het systeem: foto's uit de fotobibliotheek, of bestanden (PDF, foto, e-factuur).</summary>
    Task<IReadOnlyList<GekozenBestand>> Kies(Paginabron bron);
}

/// <summary>
/// De telefoon nagebootst voor het voorbeeld: de camera is nog niet gevraagd tot de klant toestaat; met
/// <see cref="ZetCamera"/> is een stand te kiezen (ook geweigerd). Kiezen geeft een verzonnen bon of factuur.
/// </summary>
public sealed class VoorbeeldApparaat : IApparaat
{
    private Toestemming camera = Toestemming.NogNietGevraagd;

    public void ZetCamera(Toestemming stand) => camera = stand;

    public Task<Toestemming> Camera() => Task.FromResult(camera);

    public Task<Toestemming> VraagCamera()
    {
        if (camera == Toestemming.NogNietGevraagd)
        {
            camera = Toestemming.Toegestaan;
        }

        return Task.FromResult(camera);
    }

    public Task OpenInstellingen()
    {
        // In het voorbeeld zet de klant hem in de instellingen aan.
        camera = Toestemming.Toegestaan;
        return Task.CompletedTask;
    }

    public Task<IReadOnlyList<GekozenBestand>> Kies(Paginabron bron) =>
        Task.FromResult<IReadOnlyList<GekozenBestand>>(bron == Paginabron.Bestand
            ? [new("Factuur Bakkersgroothandel 2026-11873.pdf", Paginabron.Bestand)]
            : [new("IMG_4821.jpg", Paginabron.Fotobibliotheek)]);
}
