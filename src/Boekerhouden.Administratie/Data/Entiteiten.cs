using Boekerhouden.Boekhouding.Grootboek;
using Microsoft.AspNetCore.Identity;

namespace Boekerhouden.Administratie.Data;

public sealed class Gebruiker : IdentityUser<Guid>
{
    public string Naam { get; set; } = string.Empty;

    public string Initialen { get; set; } = string.Empty;

    public bool Actief { get; set; } = true;

    /// <summary>Na aanmaken of resetten door de beheerder moet de gebruiker eerst een eigen wachtwoord kiezen.</summary>
    public bool MoetWachtwoordWijzigen { get; set; }

    /// <summary>Tot wanneer een tijdelijk wachtwoord geldt; daarna geeft de beheerder een nieuw.</summary>
    public DateTimeOffset? TijdelijkWachtwoordTot { get; set; }
}

/// <summary>
/// Eén keer inloggen op één apparaat (beveiliging §4.1). Het inlogcookie verwijst ernaar; is de sessie beëindigd of te
/// oud, dan is het cookie niets meer waard, ook niet voor wie een kopie heeft. Beheer: <c>SessieDienst</c>.
/// </summary>
public sealed class Sessie
{
    public Guid Id { get; set; }

    public Guid GebruikerId { get; set; }

    public DateTimeOffset Begonnen { get; set; }

    /// <summary>Laatste handeling van de gebruiker; hoogstens een minuut oud.</summary>
    public DateTimeOffset LaatstActief { get; set; }

    public DateTimeOffset? Beeindigd { get; set; }

    /// <summary>Browser en systeem in gewone woorden ("Chrome op Windows"), alleen ter herkenning.</summary>
    public string Apparaat { get; set; } = string.Empty;

    /// <summary>Het IP-adres bij het inloggen, alleen ter herkenning.</summary>
    public string? Adres { get; set; }

    /// <summary>Het land bij dat adres (ISO, twee letters), of leeg als het onbekend is.</summary>
    public string? Land { get; set; }

    /// <summary>Ingelogd vanuit een land waar deze gebruiker anders niet is; tot hij zegt dat hij het was.</summary>
    public bool Ongewoon { get; set; }
}

/// <summary>
/// Een werkplek die bij de kantoorserver hoort: de sleutel van één Windows-gebruiker op één pc. De beheerder koppelt
/// het apparaat aan een gebruiker; daarna logt die werkplek zonder wachtwoord in met zijn sleutel (beveiliging §4.10).
/// </summary>
public sealed class Apparaat
{
    public Guid Id { get; set; }

    /// <summary>De publieke sleutel (ECDSA P-256, SubjectPublicKeyInfo).</summary>
    public byte[] Sleutel { get; set; } = [];

    /// <summary>SHA-256 van de sleutel (hex), om het apparaat terug te vinden.</summary>
    public string Vingerafdruk { get; set; } = string.Empty;

    /// <summary>De naam van het Windows-account, zoals de werkplek hem opgaf (alleen ter herkenning).</summary>
    public string WindowsNaam { get; set; } = string.Empty;

    public string Computer { get; set; } = string.Empty;

    public DateTimeOffset AangevraagdOp { get; set; }

    /// <summary>De gebruiker waaraan het apparaat gekoppeld is; leeg = wacht op de beheerder.</summary>
    public Guid? GebruikerId { get; set; }

    public DateTimeOffset? GekoppeldOp { get; set; }

    public string? GekoppeldDoor { get; set; }

    public DateTimeOffset? LaatstGezien { get; set; }

    /// <summary>
    /// Afgewezen of ontkoppeld door de beheerder: de werkplek krijgt bij elke aanmelding "geweigerd" (en staat niet
    /// opnieuw te wachten) tot de beheerder hem weer toelaat.
    /// </summary>
    public DateTimeOffset? GeweigerdOp { get; set; }

    public string? GeweigerdDoor { get; set; }
}

/// <summary>De rollen in het pakket zelf; de rechten in een administratie staan in <see cref="Lidmaatschap"/>.</summary>
public static class Rollen
{
    /// <summary>Gebruikers en leden beheren, het wijzigingslog inzien. Geeft geen inzage in de cijfers.</summary>
    public const string Beheerder = "Beheerder";

    /// <summary>Medewerker van het kantoor: mag administraties aanmaken (en wordt daar lid met de rol Kantoor).</summary>
    public const string Kantoor = "Kantoor";

    public static readonly IReadOnlyList<string> Alle = [Beheerder, Kantoor];
}

/// <summary>De rol van een gebruiker in één administratie.</summary>
public enum Lidmaatschapsrol
{
    /// <summary>Alleen overzichten en documenten bekijken.</summary>
    Inzien,

    /// <summary>Documenten inlezen, factureren, de bank bijwerken.</summary>
    Ondernemer,

    /// <summary>Alles, ook memoriaal, rekeningschema en periodes.</summary>
    Kantoor,
}

/// <summary>De administratie van één onderneming.</summary>
public sealed class Administratie
{
    public Guid Id { get; set; }

    public string Naam { get; set; } = string.Empty;

    public Ondernemingsvorm Ondernemingsvorm { get; set; }

    public string? KvkNummer { get; set; }

    public string? BtwNummer { get; set; }

    /// <summary>Het nummer van de klant bij het kantoor (bijv. 2920); vooraan in de lijst met administraties.</summary>
    public string? Klantnummer { get; set; }

    /// <summary>
    /// Btw-plichtig (standaard). Zo niet (vrijgesteld, kleineondernemersregeling), dan boekt het pakket zonder btw:
    /// inkoop inclusief btw op de kostenrekening, bank en memoriaal zonder btw-code, en de schermen tonen geen btw.
    /// </summary>
    public bool BtwPlichtig { get; set; } = true;

    // Betalingen aan de Belastingdienst: een vaste rekening per belasting (leeg = het pakket kiest), en of een betaling
    // met een geldig betalingskenmerk zelf geboekt mag worden.

    public string? RekeningOmzetbelasting { get; set; }

    public string? RekeningLoonheffingen { get; set; }

    public string? RekeningVennootschapsbelasting { get; set; }

    public string? RekeningInkomstenbelasting { get; set; }

    /// <summary>Kostenrekening voor de motorrijtuigenbelasting (een resultaatrekening).</summary>
    public string? RekeningMotorrijtuigenbelasting { get; set; }

    /// <summary>Een betaling aan de Belastingdienst met een geldig betalingskenmerk zelf boeken; standaard aan.</summary>
    public bool BelastingAutomatisch { get; set; } = true;

    /// <summary>Kostenplaatsen staan aan: beheren en op boekingsregels kiezen. Uitzetten laat wat er al geboekt is staan.</summary>
    public bool Kostenplaatsen { get; set; }

    /// <summary>Hoe vaak de administratie btw-aangifte doet (maand, kwartaal of jaar).</summary>
    public Boekhouding.Btw.Aangiftefrequentie Btwfrequentie { get; set; } = Boekhouding.Btw.Aangiftefrequentie.Kwartaal;

    public Diensten.Belastinginstellingen Belasting() =>
        new(RekeningOmzetbelasting, RekeningLoonheffingen, RekeningVennootschapsbelasting, RekeningInkomstenbelasting, BelastingAutomatisch, RekeningMotorrijtuigenbelasting);

    /// <summary>De eigen bankrekening(en); staan ook op facturen, maar zijn niet van de leverancier.</summary>
    public List<string> Ibans { get; set; } = [];

    // Adres en contact van de onderneming: staan als afzender op de verkoopfacturen.

    public string? Straat { get; set; }

    public string? Postcode { get; set; }

    public string? Plaats { get; set; }

    /// <summary>Landcode (NL, BE …); leeg = Nederland.</summary>
    public string? Land { get; set; }

    public string? Email { get; set; }

    public string? Telefoon { get; set; }

    public string? Website { get; set; }

    /// <summary>De onderneming als afzender van een verkoopfactuur.</summary>
    public Boekhouding.Verkoop.Partij Afzender() =>
        new(Naam, new(Straat, Postcode, Plaats, Land), BtwNummer, KvkNummer, Email, [.. Ibans], Telefoon, Website);

    // Instellingen waarin de administratie afwijkt van het kantoor; leeg = de kantoorinstelling.

    /// <summary>Betalingstermijn in dagen als de factuur geen vervaldatum noemt.</summary>
    public int? Betalingstermijn { get; set; }

    /// <summary>Heeft de administratie een eigen limiet (ook "geen limiet")? Anders geldt die van het kantoor.</summary>
    public bool LimietAfwijkend { get; set; }

    /// <summary>Boven dit bedrag (inclusief btw) wordt nooit automatisch geboekt; leeg = geen limiet (besluit B2).</summary>
    public decimal? LimietAutomatisch { get; set; }

    /// <summary>Na hoeveel gelijke bevestigingen op rij een leverancier automatisch wordt verwerkt.</summary>
    public int? DrempelAutomatisch { get; set; }

    public decimal? Bandbreedte { get; set; }

    public bool? Adrescontrole { get; set; }

    /// <summary>Waar een kopie van elk geboekt document komt (met variabelen).</summary>
    public string? Documentmap { get; set; }

    public decimal? Betaalverschil { get; set; }

    public string? Verschilrekening { get; set; }

    /// <summary>De standaardomschrijving van een inkoopfactuur in deze administratie, met variabelen; leeg = die van het kantoor.</summary>
    public string? Standaardomschrijving { get; set; }

    /// <summary>De standaardomschrijving van een ingelezen verkoopfactuur; leeg = die van het kantoor.</summary>
    public string? StandaardomschrijvingVerkoop { get; set; }

    public Boekhouding.Regels.AfwijkendeInstellingen Afwijkend() =>
        new(DrempelAutomatisch, Bandbreedte, LimietAfwijkend, LimietAutomatisch, Betalingstermijn, Adrescontrole, Documentmap, Betaalverschil, Verschilrekening,
            Standaardomschrijving, StandaardomschrijvingVerkoop);

    public DateTimeOffset AangemaaktOp { get; set; }

    public string AangemaaktDoor { get; set; } = string.Empty;

    /// <summary>
    /// Gearchiveerd (einde van de klantrelatie): alleen nog inzien, niets wijzigen, en niet in de gewone lijst. Leeg =
    /// in gebruik.
    /// </summary>
    public DateTimeOffset? GearchiveerdOp { get; set; }

    public string? GearchiveerdDoor { get; set; }

    /// <summary>Tot en met deze datum is de administratie afgesloten: daar wordt niets meer geboekt of gewijzigd. Leeg = alles open.</summary>
    public DateOnly? AfgeslotenTot { get; set; }

    public DateTimeOffset? AfgeslotenOp { get; set; }

    public string? AfgeslotenDoor { get; set; }
}

/// <summary>
/// Een verwijderde administratie: wie en wanneer. Zolang deze rij er is, staat de database toe dat de boekingen van die
/// administratie worden verwijderd (de triggers weigeren dat verder altijd); het wijzigingslog blijft bewaard.
/// </summary>
public sealed class VerwijderdeAdministratie
{
    public Guid AdministratieId { get; set; }

    public string Naam { get; set; } = string.Empty;

    public DateTimeOffset VerwijderdOp { get; set; }

    public string VerwijderdDoor { get; set; } = string.Empty;
}

public sealed class Lidmaatschap
{
    public Guid AdministratieId { get; set; }

    public Guid GebruikerId { get; set; }

    public Lidmaatschapsrol Rol { get; set; }
}

/// <summary>Gegevens die bij één administratie horen; de database geeft alleen die van de geopende administratie.</summary>
public interface IVanAdministratie
{
    Guid AdministratieId { get; }
}

public sealed class Grootboekrekening : IVanAdministratie
{
    public Guid Id { get; set; }

    public Guid AdministratieId { get; set; }

    public string Nummer { get; set; } = string.Empty;

    public string Naam { get; set; } = string.Empty;

    public Rekeningsoort Soort { get; set; }

    public string? RgsCode { get; set; }

    public Rekeningfunctie Functie { get; set; }

    /// <summary>De btw-code die bij de rekening hoort; leeg = variabel.</summary>
    public string? BtwCode { get; set; }

    /// <summary>De margegroep (bijv. "Product X") van een omzet- of inkooprekening; leeg = geen.</summary>
    public string? Margegroep { get; set; }

    /// <summary>Hoe de rekening meetelt in de fiscale positie; leeg = automatisch op RGS-code en naam.</summary>
    public Boekhouding.Vpb.Fiscaalsoort? Fiscaal { get; set; }

    public Rekening NaarDomein() => new(Nummer, Naam, Soort, RgsCode, Functie, BtwCode, Margegroep, Fiscaal);
}

public sealed class Dagboekdefinitie : IVanAdministratie
{
    public Guid Id { get; set; }

    public Guid AdministratieId { get; set; }

    public string Code { get; set; } = string.Empty;

    public string Naam { get; set; } = string.Empty;

    public Dagboeksoort Soort { get; set; }

    public string? Rekeningnummer { get; set; }

    /// <summary>Bij een bankdagboek: het IBAN van de rekening; afschriften van dat IBAN komen in dit dagboek.</summary>
    public string? Iban { get; set; }

    public Dagboek NaarDomein() => new(Code, Naam, Soort, Rekeningnummer);
}

/// <summary>
/// Een geboekte journaalpost. Wordt nooit gewijzigd of verwijderd (de database weigert dat); corrigeren gaat met een
/// tegenboeking. Volgnummer en hash vormen de keten (<see cref="Journaalketen"/>).
/// </summary>
public sealed class Boeking : IVanAdministratie
{
    public Guid Id { get; set; }

    public Guid AdministratieId { get; set; }

    public long Volgnummer { get; set; }

    public string Dagboek { get; set; } = string.Empty;

    public string Boekstuk { get; set; } = string.Empty;

    public DateOnly Datum { get; set; }

    public string Omschrijving { get; set; } = string.Empty;

    public DateTimeOffset GeboektOp { get; set; }

    public Guid? GeboektDoorId { get; set; }

    public string GeboektDoor { get; set; } = string.Empty;

    public string Hash { get; set; } = string.Empty;

    public string VorigeHash { get; set; } = string.Empty;

    /// <summary>
    /// De versie van de boeking: een aanpassing is een nieuwe versie met hetzelfde dagboek en boekstuk, achteraan in de
    /// keten. Alleen de laatste versie telt (<see cref="AdministratieDbContext.Geldend"/>); de vorige blijven bewaard.
    /// </summary>
    public int Versie { get; set; } = 1;

    /// <summary>Bij een nieuwe versie: de versie die hij vervangt.</summary>
    public Guid? Vervangt { get; set; }

    /// <summary>Bij een tegenboeking (terugdraaien): de boeking die hij ongedaan maakt.</summary>
    public Guid? Herstelt { get; set; }

    public List<Boekingsregel> Regels { get; set; } = [];

    public Journaalpost NaarDomein() => new(Dagboek, Boekstuk, Datum, Omschrijving,
        [.. Regels.OrderBy(r => r.Regelnummer).Select(r => new Journaalregel(r.Rekeningnummer, r.Bedrag, r.Omschrijving, r.BtwCode, r.Relatie, r.Factuurnummer, r.Kostenplaats))]);
}

public sealed class Boekingsregel : IVanAdministratie
{
    public long Id { get; set; }

    public Guid BoekingId { get; set; }

    public Guid AdministratieId { get; set; }

    public int Regelnummer { get; set; }

    public string Rekeningnummer { get; set; } = string.Empty;

    public decimal Bedrag { get; set; }

    public string? Omschrijving { get; set; }

    public string? BtwCode { get; set; }

    public string? Relatie { get; set; }

    public string? Factuurnummer { get; set; }

    /// <summary>De code van de kostenplaats; leeg = geen.</summary>
    public string? Kostenplaats { get; set; }
}

/// <summary>
/// Een kostenplaats van de administratie: een extra indeling van kosten en opbrengsten naast het grootboek, bijv. een
/// auto, afdeling of vestiging. Een boekingsregel kan er één hebben (<see cref="Boekingsregel.Kostenplaats"/>, de code).
/// Een kostenplaats die gebruikt is, gaat niet weg maar wordt afgesloten: er kan niet meer op geboekt worden.
/// </summary>
public sealed class Kostenplaats : IVanAdministratie
{
    public Guid Id { get; set; }

    public Guid AdministratieId { get; set; }

    public string Code { get; set; } = string.Empty;

    public string Naam { get; set; } = string.Empty;

    public bool Afgesloten { get; set; }
}

/// <summary>Eén regel in het wijzigingslog; wordt nooit gewijzigd of verwijderd (de database weigert dat).</summary>
public sealed class AuditRegel
{
    public long Id { get; set; }

    public DateTimeOffset Tijdstip { get; set; }

    public Guid? GebruikerId { get; set; }

    public string Gebruiker { get; set; } = string.Empty;

    /// <summary>De administratie waarin het gebeurde, of leeg (inloggen, gebruikersbeheer).</summary>
    public Guid? AdministratieId { get; set; }

    public string Actie { get; set; } = string.Empty;

    public string? Onderwerp { get; set; }

    public string? Details { get; set; }
}

/// <summary>Een leverancier of klant van de administratie.</summary>
public sealed class Handelsrelatie : IVanAdministratie
{
    public Guid Id { get; set; }

    public Guid AdministratieId { get; set; }

    public string Code { get; set; } = string.Empty;

    public string Naam { get; set; } = string.Empty;

    public List<string> Ibans { get; set; } = [];

    public string? BtwNummer { get; set; }

    public string? KvkNummer { get; set; }

    /// <summary>De standaard grootboekrekening (bijv. telefoonkosten).</summary>
    public string? Tegenrekening { get; set; }

    /// <summary>De omschrijving van een boeking van deze relatie (inkoop of ingelezen verkoop), met variabelen; leeg = de standaard.</summary>
    public string? Omschrijving { get; set; }

    /// <summary>De standaard kostenplaats voor facturen van deze relatie; leeg = geen.</summary>
    public string? Kostenplaats { get; set; }

    // Gegevens als klant: adres en contact (voor de verkoopfactuur), betalingstermijn en de standaard omzetrekening en btw-code.

    /// <summary>Een klant (debiteur): staat in de keuzelijst bij het factureren.</summary>
    public bool Klant { get; set; }

    public string? Straat { get; set; }

    public string? Postcode { get; set; }

    public string? Plaats { get; set; }

    /// <summary>Landcode (NL, BE …); leeg = Nederland.</summary>
    public string? Land { get; set; }

    public string? Email { get; set; }

    public string? Contactpersoon { get; set; }

    /// <summary>Betalingstermijn in dagen voor facturen aan deze klant; leeg = die van de administratie.</summary>
    public int? Betalingstermijn { get; set; }

    public string? Omzetrekening { get; set; }

    public string? Verkoopbtwcode { get; set; }

    /// <summary>De klant zoals hij op een verkoopfactuur staat.</summary>
    public Boekhouding.Verkoop.Partij AlsKlant() =>
        new(Naam, new(Straat, Postcode, Plaats, Land), BtwNummer, KvkNummer, Email, [.. Ibans], Contactpersoon: Contactpersoon);

    /// <summary>Facturen vanaf dit bedrag (inclusief btw) altijd zelf controleren.</summary>
    public decimal? ControleVanaf { get; set; }

    /// <summary>Facturen die meer dan dit percentage afwijken van de vorige altijd zelf controleren.</summary>
    public decimal? ControleAfwijking { get; set; }

    public DateTimeOffset AangemaaktOp { get; set; }

    public Boekhouding.Relaties.Relatie NaarDomein() => new(Code, Naam, [.. Ibans], BtwNummer, KvkNummer, Tegenrekening, ControleVanaf, ControleAfwijking, Omschrijving, Kostenplaats);
}

public enum Documentstatus
{
    /// <summary>Ingelezen; wacht op de gebruiker (zie de melding waarom).</summary>
    TeVerwerken,

    Geboekt,

    /// <summary>De virusscan vond iets: niet geopend, niet verwerkt, inhoud niet bewaard.</summary>
    Quarantaine,

    /// <summary>Bewaard zonder boeking: privé of geen boeking nodig (zie <see cref="Document.Soort"/>).</summary>
    Gearchiveerd,
}

/// <summary>Wat voor document het is; bepaalt hoe het verwerkt wordt.</summary>
public enum Documentsoort
{
    Factuur,

    /// <summary>Een creditnota: de bedragen worden omgekeerd geboekt, eventueel verrekend met een openstaande factuur.</summary>
    Creditnota,

    /// <summary>Privé: niet van de onderneming, dus niet boeken.</summary>
    Prive,

    /// <summary>Geen boeking nodig (bijv. een pakbon of offerte): alleen bewaren.</summary>
    Overig,
}

/// <summary>Een ingelezen document (inkoopfactuur, later ook bon of afschrift). De inhoud staat apart.</summary>
public sealed class Document : IVanAdministratie
{
    public Guid Id { get; set; }

    public Guid AdministratieId { get; set; }

    public string Bestandsnaam { get; set; } = string.Empty;

    public string Inhoudstype { get; set; } = string.Empty;

    public long Grootte { get; set; }

    /// <summary>SHA-256 van de inhoud: hetzelfde bestand twee keer inlezen wordt herkend.</summary>
    public string Sha256 { get; set; } = string.Empty;

    public Documentstatus Status { get; set; }

    public Documentsoort Soort { get; set; }

    /// <summary>Wat er herkend is, als JSON (<c>HerkendeFactuur</c>); leeg als er niets herkend is.</summary>
    public string? Herkend { get; set; }

    /// <summary>Waarom het document in Te verwerken staat, of wat de virusscan vond.</summary>
    public string? Melding { get; set; }

    public DateTimeOffset IngelezenOp { get; set; }

    public string IngelezenDoor { get; set; } = string.Empty;

    public Guid? BoekingId { get; set; }

    /// <summary>De bankmutatie waarbij de gebruiker deze factuur uploadde; na het boeken worden ze aan elkaar gekoppeld.</summary>
    public Guid? BanktransactieId { get; set; }

    /// <summary>
    /// De periodeverdeling als de factuur transitorisch geboekt is, als JSON (periode, verdeelrekening, de
    /// kostenrekeningen per regel en de boekstukken per maand); leeg zonder verdeling.
    /// </summary>
    public string? Verdeling { get; set; }

    /// <summary>Hoe de factuur geboekt is (handmatig of door autocodering); onbekend als hij niet geboekt is.</summary>
    public Verwerkingswijze Verwerking { get; set; }
}

public sealed class DocumentInhoud : IVanAdministratie
{
    public Guid DocumentId { get; set; }

    public Guid AdministratieId { get; set; }

    public byte[] Inhoud { get; set; } = [];

    /// <summary>
    /// Bij een scan of foto: de woorden die de OCR vond, met hun plek in PDF-punten (JSON). Leeg bij een PDF met tekst;
    /// die tekst komt uit de PDF zelf.
    /// </summary>
    public string? Tekstlaag { get; set; }
}

/// <summary>
/// Een factuur die (nog) niet (helemaal) betaald is. Bedragen volgen het grootboek: debiteur positief, crediteur
/// negatief. Het openstaande bedrag verandert bij afletteren; de boeking zelf nooit.
/// </summary>
public sealed class OpenstaandePost : IVanAdministratie
{
    public Guid Id { get; set; }

    public Guid AdministratieId { get; set; }

    public Boekhouding.Facturen.Factuursoort Soort { get; set; }

    public string Relatie { get; set; } = string.Empty;

    public string Factuurnummer { get; set; } = string.Empty;

    public DateOnly Datum { get; set; }

    public DateOnly Vervaldatum { get; set; }

    public decimal Bedrag { get; set; }

    public decimal Openstaand { get; set; }

    public string? Betalingskenmerk { get; set; }

    public Guid BoekingId { get; set; }

    public Guid? DocumentId { get; set; }

    public Boekhouding.Facturen.OpenPost NaarDomein() =>
        new(Id, Soort, Relatie, Factuurnummer, Datum, Vervaldatum, Bedrag, Openstaand, Betalingskenmerk);
}

/// <summary>Een keuze van de gebruiker (rekening en btw-code) waar het leergeheugen van leert.</summary>
public sealed class Leerkeuze : IVanAdministratie
{
    public long Id { get; set; }

    public Guid AdministratieId { get; set; }

    /// <summary>De sleutel van het leergeheugen, bijv. <c>F|relatie|BELNET</c>.</summary>
    public string Sleutel { get; set; } = string.Empty;

    public string Rekeningnummer { get; set; } = string.Empty;

    public string? BtwCode { get; set; }

    /// <summary>Het totaal van de bevestigde factuur, voor de bandbreedte van automatisch verwerken.</summary>
    public decimal? Bedrag { get; set; }

    public string? Iban { get; set; }

    public List<string>? Postcodes { get; set; }

    /// <summary>Het sjabloon voor de omschrijving (met variabelen), als de gebruiker dat gebruikte.</summary>
    public string? Omschrijving { get; set; }

    public DateTimeOffset Tijdstip { get; set; }

    public Boekhouding.Regels.Bevestiging NaarDomein() =>
        new(new(Rekeningnummer, BtwCode), Bedrag, Iban, Postcodes, Omschrijving);
}

/// <summary>Een regel van de gebruiker voor automatisch verwerken (zie <c>Verwerkingsregel</c> in het domein).</summary>
public sealed class Automatiseringsregel : IVanAdministratie
{
    public Guid Id { get; set; }

    public Guid AdministratieId { get; set; }

    public int Volgorde { get; set; }

    public string Naam { get; set; } = string.Empty;

    public string Rekeningnummer { get; set; } = string.Empty;

    public string? BtwCode { get; set; }

    public bool Automatisch { get; set; }

    public Boekhouding.Regels.Verwerkingssoort? Soort { get; set; }

    public string? Relatie { get; set; }

    public string? NaamBevat { get; set; }

    public decimal? BedragVan { get; set; }

    public decimal? BedragTot { get; set; }

    public string? OmschrijvingBevat { get; set; }

    public string? TegenIban { get; set; }

    public Boekhouding.Regels.Regelrichting Richting { get; set; }

    /// <summary>Het sjabloon voor de omschrijving van de boeking, met variabelen zoals <c>#factuurnummer</c>.</summary>
    public string? Omschrijving { get; set; }

    public Boekhouding.Regels.Verwerkingsregel NaarDomein() =>
        new(Naam, Rekeningnummer, BtwCode, Automatisch, Soort, Relatie, NaamBevat, BedragVan, BedragTot, OmschrijvingBevat, TegenIban, Richting, Omschrijving);
}

/// <summary>De instellingen van het kantoor: de standaard voor elke administratie (één rij).</summary>
public sealed class Kantoorinstellingen
{
    public const int EnigeId = 1;

    public int Id { get; set; } = EnigeId;

    public int DrempelAutomatisch { get; set; } = 2;

    public decimal Bandbreedte { get; set; } = Boekhouding.Regels.Leergeheugen.StandaardBandbreedte;

    public decimal? LimietAutomatisch { get; set; }

    public int Betalingstermijn { get; set; } = 30;

    public bool Adrescontrole { get; set; } = true;

    public string? Documentmap { get; set; }

    /// <summary>Kleine betaalverschillen tot dit bedrag automatisch afboeken; leeg = uit.</summary>
    public decimal? Betaalverschil { get; set; }

    public string? Verschilrekening { get; set; }

    /// <summary>De versie van het ingelezen RGS-werkboek (bijv. "3.8"); leeg = niet ingelezen.</summary>
    public string? RgsVersie { get; set; }

    public string? RgsBestand { get; set; }

    public DateTimeOffset? RgsIngelezenOp { get; set; }

    public string? RgsIngelezenDoor { get; set; }

    /// <summary>Lettergrootte van de overzichten (kolommenbalans) in procenten; 100 = normaal.</summary>
    public int OverzichtLetter { get; set; } = 100;

    /// <summary>Bedragen in de overzichten afgerond op hele euro's (1.200 in plaats van 1.200,45).</summary>
    public bool OverzichtHeleEuros { get; set; }

    /// <summary>
    /// Beheerders en medewerkers van het kantoor loggen alleen in met een passkey, niet met wachtwoord en een code
    /// (beveiliging §4.14: een code geeft een phishingsite live door, een passkey werkt alleen op de echte site).
    /// </summary>
    public bool AlleenPasskeys { get; set; }

    /// <summary>De standaardomschrijving van een inkoopfactuur, met variabelen; leeg = uit.</summary>
    public string? Standaardomschrijving { get; set; }

    /// <summary>De standaardomschrijving van een ingelezen verkoopfactuur, met variabelen; leeg = uit.</summary>
    public string? StandaardomschrijvingVerkoop { get; set; }

    public Boekhouding.Regels.Verwerkingsinstellingen NaarDomein() =>
        new(DrempelAutomatisch, Bandbreedte, LimietAutomatisch, Betalingstermijn, Adrescontrole, Documentmap, Betaalverschil, Verschilrekening, Standaardomschrijving,
            StandaardomschrijvingVerkoop);
}

/// <summary>Een aangewezen plek op de factuur van een leverancier (zoektemplate), per veld de laatste.</summary>
public sealed class Zoekplek : IVanAdministratie
{
    public long Id { get; set; }

    public Guid AdministratieId { get; set; }

    /// <summary>De code van de relatie.</summary>
    public string Relatie { get; set; } = string.Empty;

    public Boekhouding.Herkenning.Factuurveld Veld { get; set; }

    public int Pagina { get; set; }

    public double X0 { get; set; }

    public double Y0 { get; set; }

    public double X1 { get; set; }

    public double Y1 { get; set; }

    public bool Voorrang { get; set; }

    public DateTimeOffset Tijdstip { get; set; }

    public Boekhouding.Herkenning.Zoekgebied NaarDomein() => new(Veld, Pagina, X0, Y0, X1, Y1, Voorrang);
}


/// <summary>Een ingelezen bankafschrift: de saldi, om het aansluiten op het volgende afschrift te controleren.</summary>
public sealed class Afschrift : IVanAdministratie
{
    public Guid Id { get; set; }

    public Guid AdministratieId { get; set; }

    public string Dagboek { get; set; } = string.Empty;

    public string Iban { get; set; } = string.Empty;

    public string? Nummer { get; set; }

    public DateOnly? Begindatum { get; set; }

    public decimal Beginsaldo { get; set; }

    public DateOnly? Einddatum { get; set; }

    public decimal Eindsaldo { get; set; }

    public string Bestandsnaam { get; set; } = string.Empty;

    /// <summary>Bijv. dat het beginsaldo niet aansluit op het vorige afschrift.</summary>
    public string? Melding { get; set; }

    public DateTimeOffset IngelezenOp { get; set; }

    public string IngelezenDoor { get; set; } = string.Empty;
}

/// <summary>
/// Hoe een bankmutatie of factuur geboekt is, voor het automatiseringspercentage: door de gebruiker, door een regel of
/// wat Sifer geleerd heeft (autocodering), automatisch afgeletterd op een openstaande post, of anders automatisch (een
/// ingelezen verkoopfactuur van een bekende klant, een terugkerende factuur). Onbekend: niet geboekt, of geboekt voordat
/// dit werd bijgehouden.
/// </summary>
public enum Verwerkingswijze
{
    Onbekend,
    Handmatig,
    Autocodering,
    Afgeletterd,
    Automatisch,
}

public enum Banktransactiestatus
{
    TeVerwerken,
    Geboekt,

    /// <summary>Door de gebruiker verwijderd (bijv. dubbel ingelezen): niet meer in de lijsten, wel voor het saldo van het afschrift en de sleutel.</summary>
    Verwijderd,
}

/// <summary>Een mutatie van een bankafschrift. Wordt één keer geboekt; de sleutel voorkomt dat hij twee keer wordt ingelezen.</summary>
public sealed class Banktransactie : IVanAdministratie
{
    public Guid Id { get; set; }

    public Guid AdministratieId { get; set; }

    public Guid AfschriftId { get; set; }

    /// <summary>De plaats op het afschrift.</summary>
    public int Volgorde { get; set; }

    public string Dagboek { get; set; } = string.Empty;

    public string Iban { get; set; } = string.Empty;

    public DateOnly Datum { get; set; }

    /// <summary>Ontvangst positief, betaling negatief.</summary>
    public decimal Bedrag { get; set; }

    public string Omschrijving { get; set; } = string.Empty;

    public string? TegenIban { get; set; }

    public string? TegenNaam { get; set; }

    public string? Betalingskenmerk { get; set; }

    public string? EndToEndId { get; set; }

    /// <summary>SHA-256 van <see cref="Boekhouding.Bank.Bankmutatie.Sleutel"/>: dezelfde mutatie nog eens inlezen wordt herkend.</summary>
    public string Sleutel { get; set; } = string.Empty;

    public Banktransactiestatus Status { get; set; }

    /// <summary>Waarom de mutatie nog te verwerken is, of hoe hij geboekt is.</summary>
    public string? Melding { get; set; }

    public Guid? BoekingId { get; set; }

    /// <summary>
    /// Bij het inlezen stond er al een mutatie met dezelfde datum en hetzelfde bedrag (een ander bestand dat overlapt):
    /// niet automatisch verwerken tot de gebruiker hem verwijdert of zegt dat hij niet dubbel is.
    /// </summary>
    public bool MogelijkDubbel { get; set; }

    /// <summary>Hoe de mutatie geboekt is: handmatig, door autocodering of automatisch afgeletterd.</summary>
    public Verwerkingswijze Verwerking { get; set; }

    public Boekhouding.Bank.Bankmutatie NaarDomein() => new(Datum, Bedrag, Omschrijving, TegenIban, TegenNaam, Betalingskenmerk, EndToEndId);
}

/// <summary>Een btw-code van het kantoor: de soort bepaalt de rubrieken in de aangifte, het tarief het percentage.</summary>
public sealed class Btwcodedefinitie
{
    public string Code { get; set; } = string.Empty;

    public string Omschrijving { get; set; } = string.Empty;

    public Boekhouding.Btw.Btwsoort Soort { get; set; }

    public Boekhouding.Btw.Tarief Tarief { get; set; }

    public bool Actief { get; set; } = true;

    public int Volgorde { get; set; }

    public Boekhouding.Btw.BtwCode NaarDomein() => new(Code, Omschrijving, Soort, Tarief, Actief: Actief);
}

/// <summary>Een btw-percentage vanaf een datum (bijv. hoog 21% vanaf 1-10-2012).</summary>
public sealed class Btwtariefrecord
{
    public int Id { get; set; }

    public Boekhouding.Btw.Tarief Tarief { get; set; }

    public DateOnly Vanaf { get; set; }

    public decimal Percentage { get; set; }

    public Boekhouding.Btw.Btwtariefregel NaarDomein() => new(Tarief, Vanaf, Percentage);
}

public enum Verkoopstatus
{
    /// <summary>Nog te wijzigen of te verwijderen; heeft geen nummer en geen boeking.</summary>
    Concept,

    /// <summary>Genummerd en geboekt; wijzigen kan alleen nog met een creditfactuur.</summary>
    Definitief,
}

/// <summary>
/// Een verkoopfactuur die in het pakket gemaakt wordt: eerst een concept, dan definitief (nummer, boeking, openstaande
/// post). De klant staat er als momentopname in (<see cref="Klantgegevens"/>), zodat de factuur gelijk blijft als de
/// relatie later verandert.
/// </summary>
public sealed class Verkoopdocument : IVanAdministratie
{
    public Guid Id { get; set; }

    public Guid AdministratieId { get; set; }

    public Verkoopstatus Status { get; set; }

    /// <summary>Het factuurnummer (bijv. 20260001); leeg zolang het een concept is.</summary>
    public string? Nummer { get; set; }

    /// <summary>De code van de klant.</summary>
    public string Relatie { get; set; } = string.Empty;

    /// <summary>De klant zoals op de factuur (JSON van <c>Partij</c>).</summary>
    public string Klantgegevens { get; set; } = string.Empty;

    public DateOnly Datum { get; set; }

    public DateOnly Vervaldatum { get; set; }

    public string Omschrijving { get; set; } = string.Empty;

    /// <summary>Het kenmerk van de klant (inkoopordernummer, project), op de factuur als "Uw referentie".</summary>
    public string? Referentie { get; set; }

    /// <summary>Een eigen tekst onder de regels van deze factuur.</summary>
    public string? Tekst { get; set; }

    public string? Betalingskenmerk { get; set; }

    /// <summary>Bij een creditfactuur: de factuur die hij crediteert.</summary>
    public Guid? CreditVoorId { get; set; }

    public Guid? BoekingId { get; set; }

    /// <summary>De periodeverdeling (JSON: periode, verdeelrekening en de boekstukken per maand); leeg zonder verdeling.</summary>
    public string? Verdeling { get; set; }

    /// <summary>Hoe de factuur geboekt is: zelf definitief gemaakt (handmatig) of vanzelf (ingelezen van een bekende klant, terugkerend).</summary>
    public Verwerkingswijze Verwerking { get; set; }

    /// <summary>De lay-out waarmee de factuur wordt opgemaakt; leeg = de standaard van de administratie.</summary>
    public Guid? LayoutId { get; set; }

    /// <summary>De terugkerende factuur waaruit deze is gemaakt.</summary>
    public Guid? AbonnementId { get; set; }

    /// <summary>Ingelezen uit een ander pakket (het origineel in <see cref="Verkoopbestand"/>): het nummer komt van daar.</summary>
    public bool Ingelezen { get; set; }

    /// <summary>Bij een ingelezen factuur het nummer van het andere pakket, zolang hij nog niet geboekt is.</summary>
    public string? ExternNummer { get; set; }

    /// <summary>Waarom een ingelezen factuur niet vanzelf geboekt is.</summary>
    public string? Melding { get; set; }

    public DateTimeOffset AangemaaktOp { get; set; }

    public string AangemaaktDoor { get; set; } = string.Empty;

    public DateTimeOffset? DefinitiefOp { get; set; }

    public string? DefinitiefDoor { get; set; }

    public List<Verkoopdocumentregel> Regels { get; set; } = [];
}

/// <summary>Eén regel van een verkoopfactuur: aantal × prijs, met korting, omzetrekening en btw-code.</summary>
public sealed class Verkoopdocumentregel : IVanAdministratie
{
    public long Id { get; set; }

    public Guid VerkoopdocumentId { get; set; }

    public Guid AdministratieId { get; set; }

    public int Volgorde { get; set; }

    public string Omschrijving { get; set; } = string.Empty;

    public decimal Aantal { get; set; }

    public string? Eenheid { get; set; }

    /// <summary>Prijs per eenheid exclusief btw (tot vier decimalen).</summary>
    public decimal Prijs { get; set; }

    /// <summary>Korting in procenten.</summary>
    public decimal Korting { get; set; }

    public string Rekeningnummer { get; set; } = string.Empty;

    public string BtwCode { get; set; } = string.Empty;

    /// <summary>Een vast bedrag: op de factuur alleen het bedrag, zonder aantal, eenheid en prijs.</summary>
    public bool Vast { get; set; }

    public string? Kostenplaats { get; set; }

    public Boekhouding.Verkoop.Verkoopregel NaarDomein() => new(Omschrijving, Aantal, Prijs, Rekeningnummer, BtwCode, Eenheid, Korting, Vast, Kostenplaats);
}

/// <summary>
/// Een lay-out van de verkoopfactuur: het ontwerp (JSON van <c>Factuurontwerp</c>) en het logo. Een administratie kan
/// er meer hebben; één is de standaard.
/// </summary>
public sealed class Factuurlayout : IVanAdministratie
{
    public Guid Id { get; set; }

    public Guid AdministratieId { get; set; }

    public string Naam { get; set; } = string.Empty;

    public bool Standaard { get; set; }

    public string Ontwerp { get; set; } = string.Empty;

    /// <summary>Het logo (PNG of JPEG), of leeg.</summary>
    public byte[]? Logo { get; set; }

    public string? Logotype { get; set; }

    public DateTimeOffset GewijzigdOp { get; set; }

    public string GewijzigdDoor { get; set; } = string.Empty;
}

/// <summary>
/// Een terugkerende verkoopfactuur (huur, abonnement, vaste dienst): de klant, de regels en de planning. Elke keer
/// wordt er een factuur van gemaakt (concept, of meteen definitief); <see cref="Volgende"/> is het volgnummer van de
/// eerste die nog niet gemaakt is.
/// </summary>
public sealed class Abonnement : IVanAdministratie
{
    public Guid Id { get; set; }

    public Guid AdministratieId { get; set; }

    public string Naam { get; set; } = string.Empty;

    public string Relatie { get; set; } = string.Empty;

    public Boekhouding.Verkoop.Herhaling Herhaling { get; set; }

    public DateOnly Begin { get; set; }

    public DateOnly? Einde { get; set; }

    public int Volgende { get; set; }

    /// <summary>De omschrijving van de factuur, met variabelen als <c>#periode</c>.</summary>
    public string Omschrijving { get; set; } = string.Empty;

    /// <summary>De regels (JSON van <c>Verkoopregel</c>), de omschrijvingen met variabelen.</summary>
    public string Regels { get; set; } = "[]";

    public string? Referentie { get; set; }

    public string? Tekst { get; set; }

    public Guid? LayoutId { get; set; }

    /// <summary>De omzet van elke factuur verdelen over zijn periode (bijv. een jaarabonnement per maand).</summary>
    public bool Verdelen { get; set; }

    public string? Verdeelrekening { get; set; }

    /// <summary>Meteen definitief maken (nummer, boeking); anders een concept om na te kijken.</summary>
    public bool Automatisch { get; set; }

    public bool Actief { get; set; } = true;

    public DateTimeOffset AangemaaktOp { get; set; }

    public string AangemaaktDoor { get; set; } = string.Empty;

    public DateTimeOffset? LaatstGemaaktOp { get; set; }
}

/// <summary>Het origineel van een ingelezen verkoopfactuur (PDF, e-factuur of scan).</summary>
public sealed class Verkoopbestand : IVanAdministratie
{
    public Guid VerkoopdocumentId { get; set; }

    public Guid AdministratieId { get; set; }

    public string Bestandsnaam { get; set; } = string.Empty;

    public string Inhoudstype { get; set; } = string.Empty;

    /// <summary>SHA-256 van de inhoud: hetzelfde bestand twee keer inlezen wordt herkend.</summary>
    public string Sha256 { get; set; } = string.Empty;

    public byte[] Inhoud { get; set; } = [];
}

/// <summary>De indeling van het dashboard van een administratie, per gebruiker: welke widgets in welke volgorde.</summary>
public sealed class Dashboardindeling : IVanAdministratie
{
    public Guid AdministratieId { get; set; }

    public Guid GebruikerId { get; set; }

    /// <summary>De widgets in volgorde, met een eventuele keuze erachter, bijv. <c>bank,btw:maand,maandgrafiek</c>.</summary>
    public string Widgets { get; set; } = string.Empty;

    public DateTimeOffset GewijzigdOp { get; set; }
}

/// <summary>Een vast actief van de administratie (zie <see cref="Boekhouding.Activa.Activum"/>).</summary>
public sealed class Activum : IVanAdministratie
{
    public Guid Id { get; set; }

    public Guid AdministratieId { get; set; }

    /// <summary>Doorlopend nummer binnen de administratie (1, 2, 3 …).</summary>
    public int Nummer { get; set; }

    public string Omschrijving { get; set; } = string.Empty;

    public DateOnly Aanschafdatum { get; set; }

    public decimal Aanschafwaarde { get; set; }

    public decimal Restwaarde { get; set; }

    public DateOnly BeginAfschrijving { get; set; }

    /// <summary>In maanden.</summary>
    public int Looptijd { get; set; }

    public Boekhouding.Activa.Afschrijvingsmethode Methode { get; set; }

    public string Activarekening { get; set; } = string.Empty;

    public string Afschrijvingsrekening { get; set; } = string.Empty;

    public string Kostenrekening { get; set; } = string.Empty;

    public decimal AfgeschrevenVoorBegin { get; set; }

    /// <summary>De boeking van de aanschaf, bijv. "INK 2026-0012" (de inkoopfactuur); leeg bij handmatig ingevoerd.</summary>
    public string? Bron { get; set; }

    public string? Notitie { get; set; }

    /// <summary>Helemaal buiten gebruik (verkocht, ingeruild, gesloopt): de datum; de boekingen staan in <see cref="ActivumDesinvestering"/>.</summary>
    public DateOnly? BuitenGebruikOp { get; set; }

    /// <summary>Bij een vervoermiddel: privégebruik ja of nee en hoe onderbouwd (voor de btw privégebruik).</summary>
    public Boekhouding.Activa.Privegebruik Privegebruik { get; set; }

    /// <summary>Bij een auto: de cataloguswaarde (inclusief btw en bpm), voor het forfait van de btw privégebruik.</summary>
    public decimal? Cataloguswaarde { get; set; }

    public DateTimeOffset AangemaaktOp { get; set; }

    public string AangemaaktDoor { get; set; } = string.Empty;

    /// <summary>De wijzigingen van de afschrijving per datum (<see cref="Boekhouding.Activa.Herziening"/>), als JSON; leeg = geen.</summary>
    public string? Herzieningen { get; set; }

    public IReadOnlyList<Boekhouding.Activa.Herziening> HerzieningLijst() =>
        string.IsNullOrEmpty(Herzieningen) ? [] : System.Text.Json.JsonSerializer.Deserialize<List<Boekhouding.Activa.Herziening>>(Herzieningen) ?? [];

    public void ZetHerzieningen(IEnumerable<Boekhouding.Activa.Herziening> herzieningen)
    {
        var lijst = herzieningen.OrderBy(h => h.Maand).ToList();
        Herzieningen = lijst.Count == 0 ? null : System.Text.Json.JsonSerializer.Serialize(lijst);
    }

    public Boekhouding.Activa.Activum NaarDomein() =>
        new(Omschrijving, Aanschafdatum, Aanschafwaarde, Restwaarde, BeginAfschrijving, Looptijd, Methode, Activarekening, Afschrijvingsrekening, Kostenrekening, AfgeschrevenVoorBegin)
        {
            Herzieningen = HerzieningLijst(),
        };
}

/// <summary>De geboekte afschrijving van één actief in één maand, met de boeking in het memoriaal.</summary>
public sealed class Afschrijving : IVanAdministratie
{
    public long Id { get; set; }

    public Guid AdministratieId { get; set; }

    public Guid ActivumId { get; set; }

    /// <summary>De eerste dag van de maand.</summary>
    public DateOnly Maand { get; set; }

    public decimal Bedrag { get; set; }

    /// <summary>Dagboek en boekstuk, bijv. "MEM 2026-0040".</summary>
    public string Boekstuk { get; set; } = string.Empty;
}

/// <summary>Een (gedeeltelijke) desinvestering van een actief: verkoop, inruil of sloop, met de bedragen en de boeking.</summary>
public sealed class ActivumDesinvestering : IVanAdministratie
{
    public long Id { get; set; }

    public Guid AdministratieId { get; set; }

    public Guid ActivumId { get; set; }

    public DateOnly Datum { get; set; }

    public Boekhouding.Activa.Desinvesteringssoort Soort { get; set; }

    /// <summary>Welk deel van het actief, in procenten (100 = alles).</summary>
    public decimal Deel { get; set; }

    public decimal Aanschaf { get; set; }

    public decimal Afschrijving { get; set; }

    public decimal Restwaarde { get; set; }

    public decimal Opbrengst { get; set; }

    public string? Opbrengstrekening { get; set; }

    public string Resultaatrekening { get; set; } = string.Empty;

    /// <summary>Dagboek en boekstuk, bijv. "MEM 2026-0041".</summary>
    public string Boekstuk { get; set; } = string.Empty;

    /// <summary>Teruggedraaid met deze tegenboeking; telt dan niet meer mee.</summary>
    public string? Tegenboeking { get; set; }

    public DateTimeOffset GeboektOp { get; set; }

    public string GeboektDoor { get; set; } = string.Empty;

    public Boekhouding.Activa.Desinvesteringsstap NaarStap() => new(Datum, Aanschaf, Afschrijving, Restwaarde);
}

/// <summary>
/// Een extra afschrijving van een actief (bijv. een bijzondere waardevermindering): eenmalig op een datum, met een eigen
/// memoriaalboeking (kosten tegen de cumulatieve afschrijving). Het plan schrijft daarna minder af.
/// </summary>
public sealed class ActivumExtraAfschrijving : IVanAdministratie
{
    public long Id { get; set; }

    public Guid AdministratieId { get; set; }

    public Guid ActivumId { get; set; }

    public DateOnly Datum { get; set; }

    public decimal Bedrag { get; set; }

    /// <summary>De kostenrekening van de boeking (die van het actief, of bijv. bijzondere waardeverminderingen).</summary>
    public string Kostenrekening { get; set; } = string.Empty;

    public string? Omschrijving { get; set; }

    /// <summary>Dagboek en boekstuk, bijv. "MEM 2026-0042".</summary>
    public string Boekstuk { get; set; } = string.Empty;

    /// <summary>Teruggedraaid met deze tegenboeking; telt dan niet meer mee.</summary>
    public string? Tegenboeking { get; set; }

    public DateTimeOffset GeboektOp { get; set; }

    public string GeboektDoor { get; set; } = string.Empty;

    public Boekhouding.Activa.Extraafschrijving NaarDomein() => new(Datum, Bedrag);
}

/// <summary>
/// Een formulier dat tussentijds bewaard is, om later verder te gaan: een inkoopfactuur of een bankmutatie die nog niet
/// geboekt is. Na het boeken verdwijnt het concept.
/// </summary>
public sealed class Concept : IVanAdministratie
{
    public long Id { get; set; }

    public Guid AdministratieId { get; set; }

    /// <summary>Waar het concept bij hoort, bijv. "inkoop" of "bank".</summary>
    public string Soort { get; set; } = string.Empty;

    /// <summary>Het document of de bankmutatie.</summary>
    public Guid Sleutel { get; set; }

    /// <summary>De inhoud van het formulier (JSON).</summary>
    public string Inhoud { get; set; } = string.Empty;

    public DateTimeOffset BewaardOp { get; set; }

    public string BewaardDoor { get; set; } = string.Empty;
}

/// <summary>
/// Een btw-aangifte zoals die is ingediend (vastgelegd): per rubriek grondslag en btw. Wordt er later nog in die periode
/// geboekt, dan is het verschil met de nieuwe berekening de suppletie.
/// </summary>
public sealed class IngediendeAangifte : IVanAdministratie
{
    public long Id { get; set; }

    public Guid AdministratieId { get; set; }

    public DateOnly Van { get; set; }

    public DateOnly Tot { get; set; }

    /// <summary>De rubrieken (JSON: rubriek, grondslag, btw).</summary>
    public string Rubrieken { get; set; } = "[]";

    public decimal Voorbelasting { get; set; }

    public DateTimeOffset VastgelegdOp { get; set; }

    public string VastgelegdDoor { get; set; } = string.Empty;

    /// <summary>De boeking van het afronden op hele euro's ("dagboek boekstuk"), leeg als er niets af te ronden was.</summary>
    public string? Afrondingsboeking { get; set; }
}

/// <summary>Een bedrag in de jaaropstelling omzetbelasting dat met de hand is aangepast (per jaar en sleutel).</summary>
public sealed class Btwaanpassing : IVanAdministratie
{
    public long Id { get; set; }

    public Guid AdministratieId { get; set; }

    public int Jaar { get; set; }

    /// <summary>De sleutel van de cel, bijv. <c>1a.btw</c> of <c>afdracht.2026-04-01</c>.</summary>
    public string Sleutel { get; set; } = string.Empty;

    public decimal Bedrag { get; set; }

    public DateTimeOffset GewijzigdOp { get; set; }

    public string GewijzigdDoor { get; set; } = string.Empty;
}

/// <summary>Bij welke rekening van de administratie een rekening uit het salarispakket hoort (onthouden bij het importeren).</summary>
public sealed class Loonrekeningkoppeling : IVanAdministratie
{
    public long Id { get; set; }

    public Guid AdministratieId { get; set; }

    /// <summary>Het rekeningnummer in het salarispakket, bijv. 2100.</summary>
    public string Loonrekening { get; set; } = string.Empty;

    /// <summary>De naam in het salarispakket, bijv. "Netto loon".</summary>
    public string Loonnaam { get; set; } = string.Empty;

    /// <summary>De rekening in deze administratie.</summary>
    public string Rekeningnummer { get; set; } = string.Empty;
}

public enum Stapelstatus
{
    /// <summary>Ingelezen; de gebruiker zet de knippen.</summary>
    Open,

    /// <summary>Gesplitst: de facturen staan los bij inkoop of verkoop.</summary>
    Verwerkt,
}

/// <summary>
/// Een stapel: één PDF met veel facturen (bijv. een gescande jaaradministratie) die de gebruiker in losse facturen
/// knipt. De PDF zelf staat apart (<see cref="StapelInhoud"/>).
/// </summary>
public sealed class Stapel : IVanAdministratie
{
    public Guid Id { get; set; }

    public Guid AdministratieId { get; set; }

    /// <summary>Inkoop of verkoop: waar de facturen na het splitsen heen gaan.</summary>
    public Boekhouding.Facturen.Factuursoort Soort { get; set; }

    public string Bestandsnaam { get; set; } = string.Empty;

    public long Grootte { get; set; }

    public string Sha256 { get; set; } = string.Empty;

    public int Paginas { get; set; }

    /// <summary>Per pagina het voorstel en de keuze van de gebruiker (JSON, zie <c>StapelDienst</c>).</summary>
    public string Indeling { get; set; } = "[]";

    /// <summary>De gebruiker heeft de knippen zelf gewijzigd: een nieuw voorstel (na de tekstherkenning) schrijft ze niet over.</summary>
    public bool Aangepast { get; set; }

    /// <summary>Pagina's zonder tekst die nog door de tekstherkenning moeten.</summary>
    public int TeLezen { get; set; }

    public Stapelstatus Status { get; set; }

    public DateTimeOffset IngelezenOp { get; set; }

    public string IngelezenDoor { get; set; } = string.Empty;

    public DateTimeOffset? VerwerktOp { get; set; }

    /// <summary>In hoeveel facturen de stapel is gesplitst.</summary>
    public int? Facturen { get; set; }
}

public sealed class StapelInhoud : IVanAdministratie
{
    public Guid StapelId { get; set; }

    public Guid AdministratieId { get; set; }

    public byte[] Inhoud { get; set; } = [];

    /// <summary>De woorden die de tekstherkenning vond, per pagina (JSON); leeg bij een PDF met tekst.</summary>
    public string? Tekstlaag { get; set; }
}

/// <summary>
/// Een code uit het RGS-werkboek dat de beheerder heeft ingelezen (voor het hele kantoor): om uit te kiezen bij het
/// rekeningschema. Het werkboek zelf staat niet in het pakket.
/// </summary>
public sealed class Rgscoderegel
{
    public string Code { get; set; } = string.Empty;

    /// <summary>De lange omschrijving uit het werkboek (met de context, bijv. "… inventaris").</summary>
    public string Omschrijving { get; set; } = string.Empty;

    public int Niveau { get; set; }

    /// <summary>De volgorde in het werkboek.</summary>
    public int Volgorde { get; set; }
}
