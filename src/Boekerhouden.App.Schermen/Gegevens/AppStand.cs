namespace Boekerhouden.App.Schermen.Gegevens;

/// <summary>Een knop in de melding onderaan, zoals "Ongedaan maken".</summary>
public sealed record Meldingsactie(string Label, Func<Task> Uitvoeren);

/// <summary>
/// De toestand van de app zolang hij open is: wie er ingelogd is, welke administratie gekozen is, wat er openstaat (de
/// stipjes bij de tabbladen) en de korte melding onderaan. Eén per sessie (scoped).
/// </summary>
public sealed class AppStand(IAppGegevens gegevens, TimeProvider tijd)
{
    private int meldingNummer;

    public IReadOnlyList<AppAdministratie> Administraties { get; private set; } = [];

    public AppAdministratie? Huidige { get; private set; }

    public Profiel? Profiel { get; private set; }

    /// <summary>Wat vegen doet (Meer, Vegen).</summary>
    public Voorkeuren Voorkeuren { get; private set; } = new();

    /// <summary>Vragen van het kantoor die nog een antwoord nodig hebben (stipje bij Berichten).</summary>
    public int OpenVragen { get; private set; }

    /// <summary>Wat Sifer bij een eigen zending zag: onleesbaar of dubbel (stipje bij Ingestuurd).</summary>
    public int Nakijken { get; private set; }

    /// <summary>Betalingen van deze maand zonder bon of factuur (stipje bij Bank).</summary>
    public int Ontbrekend { get; private set; }

    /// <summary>De bevestiging onderaan ("Verstuurd"), die vanzelf weer weggaat.</summary>
    public string? Melding { get; private set; }

    /// <summary>De knop in de melding, bijv. "Ongedaan maken".</summary>
    public Meldingsactie? Meldingsactie { get; private set; }

    /// <summary>Er is iets veranderd dat de kaders (tabbalk, melding) moeten tonen. Kan van een andere draad komen.</summary>
    public event Action? Gewijzigd;

    /// <summary>Er is een andere administratie gekozen: een open scherm haalt zijn gegevens opnieuw op.</summary>
    public event Func<Task>? Gewisseld;

    public DateTimeOffset Nu => tijd.GetUtcNow();

    public DateOnly Vandaag => DateOnly.FromDateTime(Opmaak.Lokaal(Nu).DateTime);

    public Klantrol Rol => Huidige?.Rol ?? Klantrol.AlleenInzien;

    /// <summary>
    /// Haalt profiel en administraties één keer op. De gekozen administratie is <paramref name="voorkeur"/> (een link of
    /// melding die naar een administratie wijst, <c>?a=</c>) als de klant daar lid van is, anders de eerste.
    /// </summary>
    public async Task Laad(Guid? voorkeur = null)
    {
        if (Huidige is not null)
        {
            return;
        }

        Profiel = await gegevens.Profiel();
        Voorkeuren = await gegevens.Voorkeuren();
        Administraties = await gegevens.Administraties();
        Huidige = Administraties.FirstOrDefault(a => a.Id == voorkeur) ?? (Administraties.Count > 0 ? Administraties[0] : null);
        await Tel();
    }

    /// <summary>Kiest een andere administratie; een administratie waarvan de klant geen lid is, bestaat hier niet.</summary>
    public async Task Kies(Guid administratie)
    {
        Huidige = Administraties.FirstOrDefault(a => a.Id == administratie) ?? throw new GeenToegangException();
        await Tel();
        foreach (var scherm in Gewisseld?.GetInvocationList().Cast<Func<Task>>() ?? [])
        {
            await scherm();
        }
    }

    /// <summary>Bewaart andere voorkeuren (bij het account, dus op elk toestel).</summary>
    public async Task BewaarVoorkeuren(Voorkeuren nieuw)
    {
        await gegevens.BewaarVoorkeuren(nieuw);
        Voorkeuren = nieuw;
        Gewijzigd?.Invoke();
    }

    /// <summary>Telt opnieuw wat er openstaat (na een antwoord, een bon of privé).</summary>
    public async Task Tel()
    {
        if (Huidige is not { } a)
        {
            return;
        }

        var vragen = await gegevens.Vragen(a.Id);
        OpenVragen = vragen.Count(v => !v.Automatisch);
        Nakijken = vragen.Count(v => v.Automatisch);
        Ontbrekend = Rechten.ZietBank(a) ? (await gegevens.Volledigheid(a.Id)).Ontbreekt : 0;
        Gewijzigd?.Invoke();
    }

    /// <summary>Toont een korte bevestiging die na een paar seconden weggaat; met een knop blijft hij langer staan.</summary>
    public void Meld(string tekst, Meldingsactie? actie = null)
    {
        var nummer = Interlocked.Increment(ref meldingNummer);
        Melding = tekst;
        Meldingsactie = actie;
        Gewijzigd?.Invoke();
        _ = WisNa(nummer, TimeSpan.FromSeconds(actie is null ? 3.5 : 6));
    }

    /// <summary>De knop in de melding is gekozen: uitvoeren en de melding weghalen.</summary>
    public async Task VoerMeldingsactieUit()
    {
        if (Meldingsactie is not { } actie)
        {
            return;
        }

        Interlocked.Increment(ref meldingNummer);
        Melding = null;
        Meldingsactie = null;
        Gewijzigd?.Invoke();
        await actie.Uitvoeren();
    }

    private async Task WisNa(int nummer, TimeSpan duur)
    {
        await Task.Delay(duur, tijd);
        if (nummer == Volatile.Read(ref meldingNummer))
        {
            Melding = null;
            Meldingsactie = null;
            Gewijzigd?.Invoke();
        }
    }
}
