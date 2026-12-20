namespace Boekerhouden.App.Schermen.Gegevens;

// De gegevens die de app van Sifer krijgt. Dit zijn de eigen antwoordmodellen voor de klant (mobiele-app.md §6, laag 7):
// alleen wat een klant mag zien, nooit een entiteit uit de database, nooit iets uit het leergeheugen, de regels,
// interne notities of het wijzigingslog.

/// <summary>De rol van een klant in één administratie (mobiele-app.md §3).</summary>
public enum Klantrol
{
    /// <summary>Overzicht, bank, scannen, berichten, facturen en documenten.</summary>
    Ondernemer,

    /// <summary>Overzicht, bank (alleen kijken), berichten, facturen en documenten; niet scannen (compagnon, financier).</summary>
    AlleenInzien,

    /// <summary>Alleen scannen, de eigen zendingen en berichten; geen cijfers en geen bank (bijv. een medewerker met bonnen).</summary>
    AlleenAanleveren,
}

/// <summary>
/// Hoe de klant aanlevert; de beheerder kiest het per administratie (mobiele-app.md §7a).
/// </summary>
public enum Werkwijze
{
    /// <summary>
    /// Een tabblad Bank met de afschriften: per betaling een bon toevoegen of privé aangeven (vegen), met een filter op
    /// betalingen zonder bon. Uploaden kan daarnaast gewoon.
    /// </summary>
    BankEnBonnen,

    /// <summary>Geen bank in de app: alleen bonnen en facturen insturen, met inkoop of verkoop en een opmerking.</summary>
    AlleenUploaden,
}

/// <summary>
/// Een administratie waarvan de klant lid is, met wat de beheerder voor de app instelde: de werkwijze, en of privé
/// meteen geboekt wordt (op de rekening die het kantoor koos: privéopnamen, of rekening-courant bij een BV).
/// </summary>
public sealed record AppAdministratie(Guid Id, string Naam, string Rechtsvorm, Klantrol Rol, Werkwijze Werkwijze = Werkwijze.BankEnBonnen, bool PriveMeteenBoeken = true);

/// <summary>Wie er ingelogd is, en bij welk kantoor hij klant is.</summary>
public sealed record Profiel(string Naam, string Initialen, string Email, string Kantoor);

/// <summary>Een bank- of kasrekening met het saldo volgens de boekhouding.</summary>
public sealed record Rekeningstand(string Naam, string Iban, decimal Saldo);

/// <summary>De omzet van één maand, dit jaar en vorig jaar.</summary>
public sealed record Maandomzet(int Maand, decimal Omzet, decimal VorigJaar);

/// <summary>
/// De cijfers van vandaag, zoals het dashboard van Sifer (<c>DashboardDienst</c>): bank en kas, btw van de lopende
/// periode, omzet en resultaat van dit jaar tegen vorig jaar, wat er nog binnen moet komen en wat er nog betaald moet
/// worden, en de liquiditeit aan het eind van elke maand.
/// </summary>
public sealed record Overzicht(
    DateOnly BankBijgewerktTot,
    IReadOnlyList<Rekeningstand> Rekeningen,
    IReadOnlyList<decimal> Liquiditeit,
    string BtwPeriode,
    decimal BtwTeBetalen,
    DateOnly BtwAangifteUiterlijk,
    decimal Omzet,
    decimal Kosten,
    decimal ResultaatVorigJaar,
    IReadOnlyList<Maandomzet> Maanden,
    decimal TeOntvangen,
    int TeOntvangenVervallen,
    decimal TeBetalen,
    int TeBetalenVervallen)
{
    public decimal Bank => Rekeningen.Sum(r => r.Saldo);

    public decimal Resultaat => Omzet - Kosten;
}

/// <summary>Een bankrekening van de administratie, met het saldo van het laatste afschrift.</summary>
public sealed record Bankrekening(Guid Id, string Naam, string Iban, decimal Saldo, DateOnly BijgewerktTot);

/// <summary>Hoe een bankmutatie ervoor staat, gezien vanuit de klant.</summary>
public enum Mutatiestand
{
    /// <summary>Een betaling die een bon of factuur nodig heeft en er (na de wachttijd) nog geen heeft.</summary>
    BonOntbreekt,

    /// <summary>Er hoort een factuur of bon bij (afgeletterd of meegestuurd).</summary>
    Gekoppeld,

    /// <summary>Privé: door de klant aangegeven (en, als het kantoor dat zo instelde, meteen geboekt).</summary>
    Prive,

    /// <summary>Er is geen bon nodig: bankkosten, belastingen, lonen, rente, een overboeking naar een eigen rekening.</summary>
    GeenBonNodig,

    /// <summary>Nog niet bekeken: nog binnen de wachttijd, Sifer en het kantoor zijn ermee bezig.</summary>
    Bezig,
}

/// <summary>Wat voor betaling het is, zoals een bank het noemt (voor het icoon en het detailscherm).</summary>
public enum Transactiesoort
{
    Pin,
    Ideal,
    Incasso,
    Overboeking,
    Ontvangst,
    Kosten,
    Opname,
    Belasting,
    Lonen,
    EigenRekening,
    Rente,
}

/// <summary>
/// Een regel op het bankafschrift; <paramref name="Categorie"/> = de rekening waarop Sifer hem boekte ("Inkoop
/// grondstoffen", "Bankkosten"), zoals een bank-app een categorie toont; leeg zolang hij niet geboekt is.
/// </summary>
public sealed record Bankmutatie(
    Guid Id,
    Guid Rekening,
    DateOnly Datum,
    string Tegenpartij,
    string? TegenIban,
    string Omschrijving,
    decimal Bedrag,
    Mutatiestand Stand,
    string? Gekoppeld,
    string? Opmerking,
    Transactiesoort Soort = Transactiesoort.Overboeking,
    TimeOnly? Tijd = null,
    string? Categorie = null)
{
    /// <summary>Een bon toevoegen of privé aangeven kan bij een afschrijving die (nog) geen bon heeft.</summary>
    public bool KanAanvullen => Bedrag < 0 && Stand is Mutatiestand.BonOntbreekt or Mutatiestand.Bezig or Mutatiestand.Prive;
}

/// <summary>Iets wat Sifer of het kantoor vraagt (in Berichten en bij Ingestuurd).</summary>
public enum Vraagsoort
{
    /// <summary>Van het kantoor: is dit document zakelijk of privé?</summary>
    Zakelijk,

    /// <summary>Van het kantoor: een vrije vraag.</summary>
    Vrij,

    /// <summary>Een ingestuurde zending die niet te lezen is.</summary>
    Onleesbaar,

    /// <summary>Een ingestuurde zending die al eerder binnenkwam.</summary>
    Dubbel,
}

/// <summary>Een vraag van het kantoor, of iets wat Sifer bij een eigen zending zag.</summary>
public sealed record Vraag(
    Guid Id,
    Vraagsoort Soort,
    string Titel,
    string Tekst,
    string Van,
    string VanInitialen,
    DateTimeOffset Gesteld,
    Guid? Zending,
    Koppeling? Over = null)
{
    /// <summary>Gesteld door Sifer zelf (bij een zending), niet door iemand van het kantoor.</summary>
    public bool Automatisch => Soort is Vraagsoort.Onleesbaar or Vraagsoort.Dubbel;
}

/// <summary>
/// Hoe compleet de bonnen van een maand zijn: van de betalingen die een bon of factuur nodig hebben (dus niet bankkosten,
/// belastingen, lonen of een overboeking naar een eigen rekening), hoeveel er een hebben of privé zijn.
/// </summary>
public sealed record Volledigheid(string Maand, int Betalingen, int Compleet)
{
    public int Ontbreekt => Betalingen - Compleet;
}

/// <summary>Hoe de klant een vraag beantwoordt.</summary>
public enum Antwoordsoort
{
    /// <summary>Met een foto of bestand (een nieuwe zending).</summary>
    Bon,

    /// <summary>Het was privé.</summary>
    Prive,

    /// <summary>Het is zakelijk.</summary>
    Zakelijk,

    /// <summary>Met een eigen uitleg.</summary>
    Anders,
}

public sealed record Antwoord(Antwoordsoort Soort, string? Tekst = null, int Paginas = 0);

/// <summary>Hoe ver een zending is (mobiele-app.md §7).</summary>
public enum Zendingstand
{
    Versturen,
    Ontvangen,
    Herkend,
    Geboekt,
    Vraag,
}

/// <summary>Wat de klant koos: inkoop of verkoop. Sifer controleert het (een verkoopfactuur draagt het eigen IBAN of KvK-nummer).</summary>
public enum Zendingsoort
{
    Inkoop,
    Verkoop,
}

public sealed record Btwregel(decimal Tarief, decimal Btw);

/// <summary>Wanneer een zending een stand bereikte.</summary>
public sealed record Standmoment(Zendingstand Stand, DateTimeOffset Moment);

/// <summary>
/// Een bon of factuur die de klant instuurde, met wat Sifer erin herkende; <paramref name="Bij"/> = de betaling waar hij
/// bij hoort ("Pinbetaling 12 dec"), als de klant hem vanuit de bank instuurde.
/// </summary>
public sealed record Zending(
    Guid Id,
    DateTimeOffset Verstuurd,
    int Paginas,
    Zendingsoort Gekozen,
    string? Opmerking,
    Zendingstand Stand,
    int Voortgang,
    string? Relatie,
    DateOnly? Datum,
    decimal? Bedrag,
    Zendingsoort? Geboekt,
    IReadOnlyList<Btwregel> Btw,
    string? Melding,
    IReadOnlyList<Standmoment> Verloop,
    string? Bij = null);

/// <summary>
/// Wat de klant verstuurt: de pagina's, inkoop of verkoop, een opmerking, eventueel de betaling waar het bij hoort, en per
/// pagina de bijsnijding (<see cref="Pagina"/>; leeg = zoals hij is).
/// </summary>
public sealed record NieuweZending(int Paginas, Zendingsoort Soort, string? Opmerking, Guid? Mutatie = null, IReadOnlyList<Pagina>? Bewerkingen = null);

/// <summary>Wat vegen over een betaling doet; de klant kiest het zelf per richting (Meer, Vegen).</summary>
public enum Veegactie
{
    Prive,
    FotoMaken,
    Uploaden,
    Niets,
}

/// <summary>De voorkeuren van de klant in de app (bij zijn account bewaard, dus op elk toestel gelijk).</summary>
public sealed record Voorkeuren(Veegactie NaarRechts = Veegactie.Prive, Veegactie NaarLinks = Veegactie.FotoMaken);

public enum Gespreksstand
{
    WachtOpKantoor,
    WachtOpKlant,
    Afgerond,
}

/// <summary>Waar een gesprek over gaat: een factuur, een bon of een betaling.</summary>
public sealed record Koppeling(string Soort, string Omschrijving, decimal? Bedrag);

/// <summary>Een bericht in een gesprek. Interne notities van het kantoor komen hier nooit in.</summary>
public sealed record Bericht(Guid Id, bool VanKlant, string Afzender, DateTimeOffset Moment, string Tekst, IReadOnlyList<string> Bijlagen);

/// <summary>Een gesprek met het kantoor.</summary>
public sealed record Gesprek(
    Guid Id,
    string Onderwerp,
    Gespreksstand Stand,
    string Behandelaar,
    string BehandelaarInitialen,
    Koppeling? Over,
    IReadOnlyList<Bericht> Berichten,
    bool Ongelezen)
{
    public Bericht? Laatste => Berichten.Count == 0 ? null : Berichten[^1];
}

public enum Factuurstand
{
    Open,
    Vervallen,
    Betaald,
}

/// <summary>Een verkoopfactuur van de klant, met de stand van de betaling.</summary>
public sealed record Verkoopfactuur(string Nummer, string Klant, DateOnly Datum, DateOnly Vervaldatum, decimal Exclusief, decimal Btw, decimal Betaald)
{
    public decimal Totaal => Exclusief + Btw;

    public decimal Open => Totaal - Betaald;

    public Factuurstand Stand(DateOnly vandaag) =>
        Open == 0 ? Factuurstand.Betaald : vandaag > Vervaldatum ? Factuurstand.Vervallen : Factuurstand.Open;
}

/// <summary>Een openstaande post: een factuur die nog (deels) betaald moet worden, door of aan de klant.</summary>
public sealed record Openpost(string Relatie, string Factuurnummer, DateOnly Datum, DateOnly Vervaldatum, decimal Open);

public sealed record Openstaand(IReadOnlyList<Openpost> TeOntvangen, IReadOnlyList<Openpost> TeBetalen);

/// <summary>Een toestel dat aan het account van de klant gekoppeld is (mobiele-app.md §5).</summary>
public sealed record Toestel(Guid Id, string Naam, bool Tablet, DateTimeOffset Gekoppeld, DateTimeOffset LaatstGebruikt, bool DitToestel);
