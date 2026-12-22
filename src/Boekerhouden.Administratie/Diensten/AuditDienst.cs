using Boekerhouden.Administratie.Data;
using Microsoft.EntityFrameworkCore;

namespace Boekerhouden.Administratie.Diensten;

/// <summary>Schrijft het wijzigingslog. Regels worden alleen toegevoegd; de database weigert wijzigen en verwijderen.</summary>
public sealed class AuditDienst(IDbContextFactory<AdministratieDbContext> dbFactory, TimeProvider tijd)
{
    public async Task Log(Uitvoerder wie, string actie, string? onderwerp = null, string? details = null, Guid? administratie = null)
    {
        ArgumentNullException.ThrowIfNull(wie);
        await using var db = await dbFactory.CreateDbContextAsync();
        db.AuditRegels.Add(new AuditRegel
        {
            Tijdstip = tijd.GetUtcNow(),
            GebruikerId = wie.Id,
            Gebruiker = wie.Naam,
            AdministratieId = administratie,
            Actie = actie,
            Onderwerp = Kort(onderwerp, 500),
            Details = Kort(details, 4000),
        });
        await db.SaveChangesAsync();
    }

    /// <summary>Te lange tekst inkorten (de kolommen zijn begrensd): het log mag een handeling nooit laten mislukken.</summary>
    private static string? Kort(string? tekst, int maximum) =>
        tekst is { Length: var lengte } && lengte > maximum ? string.Concat(tekst.AsSpan(0, maximum - 1), "…") : tekst;

    /// <param name="voor">Alleen regels van vóór deze (het id), om verder terug te bladeren.</param>
    /// <param name="inzage">
    /// Ook wie welk document opende en wat hij downloadde (<see cref="Inzagelog"/>). Dat zijn er veel meer dan
    /// wijzigingen; het scherm laat ze standaard weg, anders zijn de wijzigingen niet meer te vinden.
    /// </param>
    public async Task<IReadOnlyList<AuditRegel>> Recent(string? zoek = null, int aantal = 500, bool inzage = true, long? voor = null)
    {
        await using var db = await dbFactory.CreateDbContextAsync();
        var query = db.AuditRegels.AsNoTracking();
        if (voor is { } id)
        {
            query = query.Where(a => a.Id < id);
        }

        if (!inzage)
        {
            query = query.Where(a => a.Actie != AuditActies.DocumentBekeken && a.Actie != AuditActies.ExportGemaakt && a.Actie != AuditActies.DownloadGestart);
        }

        if (!string.IsNullOrWhiteSpace(zoek))
        {
            var patroon = $"%{zoek.Trim()}%";
            // PostgreSQL: ILIKE; in SQLite is LIKE al ongevoelig voor hoofdletters.
            query = db.Database.IsNpgsql()
                ? query.Where(a => EF.Functions.ILike(a.Gebruiker, patroon)
                                   || EF.Functions.ILike(a.Actie, patroon)
                                   || (a.Onderwerp != null && EF.Functions.ILike(a.Onderwerp, patroon)))
                : query.Where(a => EF.Functions.Like(a.Gebruiker, patroon)
                                   || EF.Functions.Like(a.Actie, patroon)
                                   || (a.Onderwerp != null && EF.Functions.Like(a.Onderwerp, patroon)));
        }

        return await query.OrderByDescending(a => a.Id).Take(aantal).ToListAsync();
    }
}

/// <summary>Vaste omschrijvingen van handelingen in het wijzigingslog.</summary>
public static class AuditActies
{
    public const string Ingelogd = "Ingelogd";
    public const string InloggenMislukt = "Inloggen mislukt";
    public const string AccountGeblokkeerd = "Account geblokkeerd";
    public const string Uitgelogd = "Uitgelogd";
    public const string SessieBeeindigd = "Sessie beëindigd";
    public const string IngelogdUitAnderLand = "Ingelogd vanuit een ander land";
    public const string IngelogdOpNieuwApparaat = "Ingelogd op een nieuw apparaat";
    public const string SessieVerplaatst = "Sessie gestopt: ineens een andere plek";
    public const string ToegangGeweigerd = "Toegang geweigerd";
    public const string TijdelijkWachtwoordVerlopen = "Tijdelijk wachtwoord verlopen";
    public const string WachtwoordGewijzigd = "Wachtwoord gewijzigd";
    public const string EersteBeheerderAangemaakt = "Eerste beheerder aangemaakt";
    public const string GebruikerAangemaakt = "Gebruiker aangemaakt";
    public const string GebruikerGewijzigd = "Gebruiker gewijzigd";
    public const string WerkwijzeGewijzigd = "Werkwijze gewijzigd";
    public const string WerkplekAangemeld = "Werkplek aangemeld";
    public const string WerkplekGekoppeld = "Werkplek gekoppeld";
    public const string WerkplekVerwijderd = "Werkplek verwijderd";
    public const string WerkplekGeweigerd = "Werkplek geweigerd";
    public const string WerkplekToegelaten = "Werkplek toegelaten";
    public const string IngelogdMetWerkplek = "Ingelogd met werkplek";
    public const string LidmaatschapIngetrokken = "Lidmaatschap ingetrokken";
    public const string AdministratieAangemaakt = "Administratie aangemaakt";
    public const string AdministratieGearchiveerd = "Administratie gearchiveerd";
    public const string AdministratieHersteld = "Administratie uit het archief gehaald";
    public const string AdministratieVerwijderd = "Administratie verwijderd";
    public const string DownloadGestart = "Administratie downloaden gestart";
    public const string AdministratieGedownload = "Administratie gedownload";
    public const string DownloadAfgebroken = "Administratie downloaden afgebroken";
    public const string AuditfileGemaakt = "Auditfile gemaakt";
    public const string AuditfileIngelezen = "Auditfile ingelezen";
    public const string DashboardGewijzigd = "Dashboard aangepast";
    public const string LidToegevoegd = "Lid toegevoegd";
    public const string RekeningToegevoegd = "Grootboekrekening toegevoegd";
    public const string RekeningGewijzigd = "Grootboekrekening gewijzigd";
    public const string DagboekToegevoegd = "Dagboek toegevoegd";
    public const string DagboekVerwijderd = "Dagboek verwijderd";

    public const string DagboekGewijzigd = "Dagboek gewijzigd";
    public const string Geboekt = "Geboekt";
    public const string AutomatischGeboekt = "Automatisch geboekt";
    public const string DocumentIngelezen = "Document ingelezen";
    public const string StapelIngelezen = "Stapel ingelezen";
    public const string StapelGesplitst = "Stapel gesplitst";
    public const string StapelVerwijderd = "Stapel verwijderd";
    public const string RelatieToegevoegd = "Relatie toegevoegd";
    public const string RelatieGewijzigd = "Relatie gewijzigd";
    public const string IbanGewijzigd = "IBAN gewijzigd";
    public const string IbanWijzigingGeweigerd = "IBAN wijzigen geweigerd";
    public const string RegelToegevoegd = "Regel toegevoegd";
    public const string RegelVerwijderd = "Regel verwijderd";
    public const string RegelGewijzigd = "Regel gewijzigd";
    public const string BeginbalansGeboekt = "Beginbalans geboekt";
    public const string ConceptBewaard = "Concept bewaard";

    public const string ConceptVerwijderd = "Concept verwijderd";

    public const string RgsIngelezen = "RGS-werkboek ingelezen";
    public const string BtwaangifteVastgelegd = "Btw-aangifte vastgelegd";
    public const string BtwaangifteIngetrokken = "Btw-aangifte ingetrokken";
    public const string BtwfrequentieGewijzigd = "Btw-frequentie gewijzigd";
    public const string BtwjaaropstellingAangepast = "Btw-jaaropstelling aangepast";
    public const string FiscalepositieAangepast = "Fiscale positie aangepast";
    public const string LoonkoppelingGewijzigd = "Loonkoppeling gewijzigd";
    public const string FiscaleindelingGewijzigd = "Fiscale indeling gewijzigd";
    public const string RegelVerplaatst = "Regel verplaatst";
    public const string InstellingenGewijzigd = "Instellingen gewijzigd";

    public const string KantoorinstellingenGewijzigd = "Kantoorinstellingen gewijzigd";

    public const string KostenplaatsToegevoegd = "Kostenplaats toegevoegd";

    public const string KostenplaatsGewijzigd = "Kostenplaats gewijzigd";

    public const string KostenplaatsVerwijderd = "Kostenplaats verwijderd";

    public const string ZoektemplateBijgewerkt = "Factuurindeling van leverancier bijgewerkt";
    public const string GeleerdVergeten = "Geleerde keuzes vergeten";
    public const string ZoekplekVergeten = "Plek op de factuur vergeten";
    public const string ControleIngesteld = "Controlegrens van leverancier ingesteld";

    public const string DocumentOpgeslagen = "Document in de documentmap gezet";

    public const string DocumentNietOpgeslagen = "Document niet in de documentmap gezet";
    public const string DocumentQuarantaine = "Document in quarantaine";
    public const string TweestapAan = "Tweestapsverificatie aangezet";
    public const string TweestapUit = "Tweestapsverificatie uitgezet";
    public const string HerstelcodesVernieuwd = "Herstelcodes vernieuwd";
    public const string HerstelcodeGebruikt = "Ingelogd met herstelcode";
    public const string WachtwoordGeweigerdPasskey = "Inloggen met wachtwoord geweigerd (alleen passkeys)";
    public const string ToegangHersteld = "Toegang hersteld";
    public const string DocumentBekeken = "Document bekeken";
    public const string ExportGemaakt = "Export gemaakt";
    public const string OngewoonVeelInzage = "Ongewoon veel inzage";
    public const string InzageGeweigerd = "Inzage geweigerd (grens per uur)";
    public const string TweedeStapMislukt = "Tweede stap mislukt";
    public const string PasskeyToegevoegd = "Passkey toegevoegd";
    public const string PasskeyVerwijderd = "Passkey verwijderd";
    public const string IngelogdMetPasskey = "Ingelogd met passkey";
    public const string AfschriftIngelezen = "Bankafschrift ingelezen";
    public const string BankmutatiesVerwijderd = "Bankmutaties verwijderd";
    public const string BankmutatieTerug = "Bankmutatie terug naar Te verwerken";
    public const string GeenDubbeleBankmutatie = "Bankmutatie gemarkeerd als niet dubbel";
    public const string BankdagboekGekoppeld = "Bankdagboek gekoppeld aan rekening";
    public const string Afgeletterd = "Afgeletterd";
    public const string IbanGeleerd = "IBAN geleerd bij relatie";
    public const string DocumentGearchiveerd = "Document bewaard zonder boeking";
    public const string DocumentTeruggezet = "Document terug naar Te verwerken";
    public const string DocumentVerwijderd = "Document verwijderd";
    public const string BoekingTeruggedraaid = "Boeking teruggedraaid";
    public const string Herboekt = "Herboekt";
    public const string BoekingAangepast = "Boeking aangepast";
    public const string CreditnotaVerrekend = "Creditnota verrekend";
    public const string OpnieuwVerwerkt = "Opnieuw automatisch verwerkt";
    public const string BtwtariefToegevoegd = "Btw-tarief toegevoegd";
    public const string BtwtariefVerwijderd = "Btw-tarief verwijderd";
    public const string BtwcodeToegevoegd = "Btw-code toegevoegd";
    public const string BtwcodeGewijzigd = "Btw-code gewijzigd";
    public const string VerkoopconceptGemaakt = "Verkoopfactuur (concept) gemaakt";
    public const string VerkoopconceptGewijzigd = "Verkoopfactuur (concept) gewijzigd";
    public const string VerkoopconceptVerwijderd = "Verkoopfactuur (concept) verwijderd";
    public const string VerkoopfactuurDefinitief = "Verkoopfactuur definitief";
    public const string VerkoopfactuurIngelezen = "Verkoopfactuur ingelezen";
    public const string VerkoopfactuurIngelezenGeboekt = "Ingelezen verkoopfactuur geboekt";
    public const string VerkoopfactuurEmail = "Verkoopfactuur als e-mail klaargezet";
    public const string LayoutToegevoegd = "Factuurlay-out toegevoegd";
    public const string LayoutGewijzigd = "Factuurlay-out gewijzigd";
    public const string LayoutVerwijderd = "Factuurlay-out verwijderd";
    public const string AbonnementToegevoegd = "Terugkerende factuur toegevoegd";
    public const string AbonnementGewijzigd = "Terugkerende factuur gewijzigd";
    public const string AbonnementVerwijderd = "Terugkerende factuur verwijderd";
    public const string AbonnementenGemaakt = "Terugkerende facturen gemaakt";
    public const string KetenGecontroleerd = "Journaal gecontroleerd";
    public const string PeriodeAfgesloten = "Periode afgesloten";
    public const string PeriodeHeropend = "Periode heropend";
    public const string ActivumToegevoegd = "Vast actief toegevoegd";
    public const string ActivastaatIngelezen = "Staat vaste activa ingelezen";
    public const string ActivumGewijzigd = "Vast actief gewijzigd";
    public const string ActivumVerwijderd = "Vast actief verwijderd";
    public const string ActivumHerzien = "Afschrijving vast actief gewijzigd";
    public const string ActivumHerzieningVerwijderd = "Wijziging afschrijving verwijderd";
    public const string AfschrijvingenGeboekt = "Afschrijvingen geboekt";
    public const string ActivumGedesinvesteerd = "Vast actief gedesinvesteerd";
    public const string DesinvesteringTeruggedraaid = "Desinvestering teruggedraaid";
    public const string ActivumExtraAfgeschreven = "Extra afschrijving vast actief";
    public const string ExtraAfschrijvingTeruggedraaid = "Extra afschrijving teruggedraaid";
    public const string DatabaseBijgewerkt = "Database bijgewerkt";
    public const string ReservekopieGemaakt = "Reservekopie gemaakt";
    public const string ReservekopieVerwijderd = "Reservekopie verwijderd";
    public const string ReservekopieKlaargezet = "Reservekopie klaargezet om terug te zetten";
    public const string ReservekopieTeruggezet = "Reservekopie teruggezet";
    public const string ReservekopieInstelling = "Tweede map voor reservekopieën ingesteld";
}
