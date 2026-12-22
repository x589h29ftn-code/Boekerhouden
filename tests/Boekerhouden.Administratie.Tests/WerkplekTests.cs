using System.Net;
using System.Net.Http.Json;
using System.Security.Claims;
using System.Text.Json;
using Boekerhouden.Administratie.Data;
using Boekerhouden.Administratie.Diensten;
using Boekerhouden.Administratie.Identiteit;
using Boekerhouden.Administratie.Lokaal;
using Microsoft.AspNetCore.Components.Authorization;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.Extensions.DependencyInjection;

namespace Boekerhouden.Administratie.Tests;

/// <summary>De webapp als kantoorserver: inloggen met een gekoppelde werkplek, zonder wachtwoorden.</summary>
public sealed class KantoorserverFixture : AdministratieFixture
{
    /// <summary>De geheime sleutel van de werkplek van de kantoor-pc zelf (PKCS#8), zoals de Windows-app hem aan de server opgeeft.</summary>
    public byte[] EigenWerkplek { get; } = NieuweSleutel();

    protected override void ConfigureWebHost(IWebHostBuilder builder)
    {
        base.ConfigureWebHost(builder);
        builder.UseSetting("Kantoorserver:Aan", "true");
        using var eigen = Werkpleksleutel.Van(EigenWerkplek);
        builder.UseSetting("Kantoorserver:EigenWerkplek", ApparaatDienst.Vingerafdruk(eigen.Publiek));
    }

    private static byte[] NieuweSleutel()
    {
        using var sleutel = Werkpleksleutel.Nieuw();
        return sleutel.Geheim;
    }

    protected override void Diensten(IServiceCollection diensten)
    {
        base.Diensten(diensten);
        // Het cookie (stempel en werkplek) bij elk verzoek controleren en verversen (in de app: elke minuut), zodat een
        // test meteen ziet of een sessie vervalt.
        diensten.Configure<SecurityStampValidatorOptions>(o => o.ValidationInterval = TimeSpan.Zero);
    }
}

/// <summary>
/// Werkplekken van de kantoorserver: een pc meldt zich met zijn sleutel, de beheerder koppelt hem aan een gebruiker,
/// daarna logt de pc in met een ondertekende uitdaging. En wat er niet mag: zonder koppeling, met een andere sleutel,
/// een uitdaging twee keer, een gebruiker die uit staat, doorwerken op een werkplek die ontkoppeld of aan een ander
/// gekoppeld is.
/// </summary>
public sealed class WerkplekTests(KantoorserverFixture app) : IClassFixture<KantoorserverFixture>
{
    private HttpClient NieuweClient() => app.CreateClient(new WebApplicationFactoryClientOptions { AllowAutoRedirect = false, HandleCookies = true });

    private static async Task<(string Stand, string Code, string? Uitdaging)> Meld(HttpClient client, Werkpleksleutel sleutel, string naam = "piet", string computer = "PC-02")
    {
        var antwoord = await client.PostAsJsonAsync("/werkplek/meld", new Werkplekmelding(Convert.ToBase64String(sleutel.Publiek), naam, computer));
        Assert.Equal(HttpStatusCode.OK, antwoord.StatusCode);
        var json = await antwoord.Content.ReadFromJsonAsync<JsonElement>();
        return (json.GetProperty("stand").GetString()!, json.GetProperty("code").GetString()!, json.GetProperty("uitdaging").GetString());
    }

    private static string Binnen(string uitdaging, byte[] handtekening) =>
        $"/werkplek/binnen?uitdaging={uitdaging}&handtekening={Uri.EscapeDataString(Convert.ToBase64String(handtekening))}";

    private async Task<Guid> Gebruiker(string naam)
    {
        var nieuw = await app.Dienst<GebruikerDienst>().MaakZonderWachtwoord(naam, null, null, [], await app.Beheerder());
        Assert.True(nieuw.IsGelukt, string.Join("; ", nieuw.Fouten));
        return nieuw.Waarde;
    }

    /// <summary>Melden en inloggen zoals het venster van een gekoppelde werkplek; de client houdt het cookie.</summary>
    private static async Task LogIn(HttpClient client, Werkpleksleutel sleutel, string naam, string computer)
    {
        var melding = await Meld(client, sleutel, naam, computer);
        Assert.Equal("Gekoppeld", melding.Stand);
        Assert.Equal("/", (await client.GetAsync(Binnen(melding.Uitdaging!, sleutel.Teken(melding.Uitdaging!)))).Headers.Location!.OriginalString);
    }

    /// <summary>Komt deze client (het cookie van de werkplek) nog binnen, of wordt hij naar "niet gekoppeld" gestuurd?</summary>
    private static async Task<bool> KomtBinnen(HttpClient client)
    {
        var start = await client.GetAsync("/");
        if (start.StatusCode == HttpStatusCode.OK)
        {
            return true;
        }

        Assert.Equal(Kantoorserver.GeenWerkplek, start.Headers.Location!.AbsolutePath);
        return false;
    }

    /// <summary>
    /// De sessie van een gebruiker zoals een open venster hem na het inloggen met deze werkplek heeft (met het stempel
    /// van dat moment); zonder werkplek zoals na inloggen met een wachtwoord.
    /// </summary>
    private async Task<ClaimsPrincipal> Sessie(Guid gebruiker, Werkpleksleutel? werkplek)
    {
        await using var scope = app.Services.CreateAsyncScope();
        var persoon = await scope.ServiceProvider.GetRequiredService<UserManager<Gebruiker>>().FindByIdAsync(gebruiker.ToString());
        var sessie = await scope.ServiceProvider.GetRequiredService<IUserClaimsPrincipalFactory<Gebruiker>>().CreateAsync(persoon!);
        var begonnen = await app.Dienst<SessieDienst>().Begin(persoon!, new Sessieplek(null, "Edge op Windows", null));
        ((ClaimsIdentity)sessie.Identity!).AddClaim(new Claim(AdministratieClaims.Sessie, begonnen.ToString()));
        if (werkplek is not null)
        {
            ((ClaimsIdentity)sessie.Identity!).AddClaim(new Claim(AdministratieClaims.Werkplek, ApparaatDienst.Vingerafdruk(werkplek.Publiek)));
        }

        return sessie;
    }

    /// <summary>Houdt een open venster met deze sessie stand bij de controle van elke minuut?</summary>
    private async Task<bool> Geldig(ClaimsPrincipal sessie)
    {
        await using var scope = app.Services.CreateAsyncScope();
        return await ((HervaliderendeAuthenticatieStatus)scope.ServiceProvider.GetRequiredService<AuthenticationStateProvider>()).IsGeldig(sessie);
    }

    [Fact]
    public async Task Een_werkplek_meldt_zich_wordt_gekoppeld_en_logt_in_zonder_wachtwoord()
    {
        var beheerder = await app.Beheerder();
        var administratie = await app.Administratie("Gedeelde Zaak B.V.");
        var apparaten = app.Dienst<ApparaatDienst>();
        using var client = NieuweClient();
        using var sleutel = Werkpleksleutel.Nieuw();

        // Zonder koppeling: geen inlogpagina, alleen de melding dat de pc niet gekoppeld is.
        Assert.Equal(Kantoorserver.GeenWerkplek, (await client.GetAsync("/")).Headers.Location!.AbsolutePath);
        Assert.Equal(Kantoorserver.GeenWerkplek, (await client.GetAsync("/inloggen")).Headers.Location!.OriginalString);
        Assert.Equal(HttpStatusCode.OK, (await client.GetAsync(Kantoorserver.GeenWerkplek)).StatusCode);

        // Melden: wacht op de beheerder, met dezelfde controlecode als op de werkplek.
        var eerste = await Meld(client, sleutel);
        Assert.Equal(("Wacht", sleutel.Code(null), null), eerste);
        var wachtend = Assert.Single(await apparaten.Lijst(), a => a.GebruikerId is null && a.Computer == "PC-02");
        Assert.Equal(("piet", sleutel.Code(null)), (wachtend.WindowsNaam, wachtend.Code));

        // De beheerder koppelt de werkplek aan een gebruiker en geeft hem toegang tot één administratie.
        var piet = await Gebruiker("Piet Jansen");
        Assert.True((await apparaten.Koppel(beheerder, wachtend.Id, piet)).IsGelukt);
        Assert.True((await app.Dienst<AdministratieDienst>().ZetLid(administratie, piet, Lidmaatschapsrol.Ondernemer, beheerder)).IsGelukt);

        // Nu krijgt de werkplek een uitdaging; ondertekend opent die de app als Piet.
        var tweede = await Meld(client, sleutel);
        Assert.Equal("Gekoppeld", tweede.Stand);
        var binnen = await client.GetAsync(Binnen(tweede.Uitdaging!, sleutel.Teken(tweede.Uitdaging!)));
        Assert.Equal("/", binnen.Headers.Location!.OriginalString);
        var start = await client.GetAsync("/");
        Assert.Equal(HttpStatusCode.OK, start.StatusCode);
        Assert.Contains("Piet Jansen", await start.Content.ReadAsStringAsync(), StringComparison.Ordinal);

        // Het cookie wordt bij de controle ververst en houdt daarbij de werkplek: de sessie blijft binnen.
        Assert.True(await KomtBinnen(client));
        Assert.True(await KomtBinnen(client));
        Assert.Equal(HttpStatusCode.OK, (await client.GetAsync($"/a/{administratie}")).StatusCode);

        // Geen beheerder: het beheer van gebruikers blijft dicht; pagina's rond wachtwoorden bestaan niet.
        Assert.NotEqual(HttpStatusCode.OK, (await client.GetAsync("/beheer/gebruikers")).StatusCode);
        Assert.Equal("/", (await client.GetAsync("/wachtwoord-wijzigen")).Headers.Location!.OriginalString);
        Assert.NotNull(Assert.Single(await apparaten.Lijst(), a => a.GebruikerId == piet).LaatstGezien);
    }

    [Fact]
    public async Task Een_uitdaging_werkt_een_keer_en_alleen_met_de_eigen_sleutel()
    {
        var beheerder = await app.Beheerder();
        var apparaten = app.Dienst<ApparaatDienst>();
        using var sleutel = Werkpleksleutel.Nieuw();
        using var vreemd = Werkpleksleutel.Nieuw();
        await apparaten.Meld(sleutel.Publiek, "kees", "PC-03");
        var werkplek = (await apparaten.Lijst()).Single(a => a.Computer == "PC-03");
        Assert.True((await apparaten.Koppel(beheerder, werkplek.Id, await Gebruiker("Kees de Boer"))).IsGelukt);

        // Een andere sleutel ondertekent de uitdaging: geweigerd, en de uitdaging is verbruikt.
        var uitdaging = (await apparaten.Meld(sleutel.Publiek, "kees", "PC-03")).Uitdaging!;
        Assert.Null(await apparaten.Verifieer(uitdaging, vreemd.Teken(uitdaging)));
        Assert.Null(await apparaten.Verifieer(uitdaging, sleutel.Teken(uitdaging)));

        // De eigen sleutel: goed, maar maar één keer.
        uitdaging = (await apparaten.Meld(sleutel.Publiek, "kees", "PC-03")).Uitdaging!;
        var binnen = await apparaten.Verifieer(uitdaging, sleutel.Teken(uitdaging));
        Assert.Equal(("Kees de Boer", ApparaatDienst.Vingerafdruk(sleutel.Publiek)), (binnen!.Gebruiker.Naam, binnen.Werkplek));
        Assert.Null(await apparaten.Verifieer(uitdaging, sleutel.Teken(uitdaging)));

        // Verzonnen uitdaging, lege handtekening, een sleutel die geen sleutel is.
        Assert.Null(await apparaten.Verifieer("0123", sleutel.Teken("0123")));
        Assert.Null(await apparaten.Verifieer(null, null));
        Assert.Equal(Werkplekstand.Geweigerd, (await apparaten.Meld([1, 2, 3], "x", "y")).Stand);

        using var client = NieuweClient();
        Assert.Equal(Kantoorserver.GeenWerkplek, (await client.GetAsync(Binnen("0123", [1, 2, 3]))).Headers.Location!.OriginalString);
        Assert.Equal(Kantoorserver.GeenWerkplek, (await client.GetAsync("/werkplek/binnen")).Headers.Location!.OriginalString);
    }

    [Fact]
    public async Task Een_gebruiker_die_uit_staat_of_een_ontkoppelde_werkplek_komt_niet_meer_binnen()
    {
        var beheerder = await app.Beheerder();
        var apparaten = app.Dienst<ApparaatDienst>();
        var gebruikers = app.Dienst<GebruikerDienst>();
        using var sleutel = Werkpleksleutel.Nieuw();
        await apparaten.Meld(sleutel.Publiek, "anna", "PC-04");
        var werkplek = (await apparaten.Lijst()).Single(a => a.Computer == "PC-04");
        var anna = await Gebruiker("Anna Smit");
        Assert.True((await apparaten.Koppel(beheerder, werkplek.Id, anna)).IsGelukt);

        // Uitgezet tussen de uitdaging en het inloggen: geweigerd; daarna krijgt de werkplek geen uitdaging meer.
        var uitdaging = (await apparaten.Meld(sleutel.Publiek, "anna", "PC-04")).Uitdaging!;
        Assert.True((await gebruikers.ZetActief(anna, false, beheerder)).IsGelukt);
        Assert.Null(await apparaten.Verifieer(uitdaging, sleutel.Teken(uitdaging)));
        Assert.Equal(Werkplekstand.Geweigerd, (await apparaten.Meld(sleutel.Publiek, "anna", "PC-04")).Stand);
        Assert.Equal(["Kies een actieve gebruiker."], (await apparaten.Koppel(beheerder, werkplek.Id, anna)).Fouten);

        // Weer aan, dan ontkoppeld: de werkplek blijft geweigerd (hij staat niet meteen weer te wachten), tot de
        // beheerder hem toelaat; daarna wacht hij op koppelen.
        Assert.True((await gebruikers.ZetActief(anna, true, beheerder)).IsGelukt);
        Assert.Equal(Werkplekstand.Gekoppeld, (await apparaten.Meld(sleutel.Publiek, "anna", "PC-04")).Stand);
        Assert.True((await apparaten.Weiger(beheerder, werkplek.Id)).IsGelukt);
        Assert.Equal(Werkplekstand.Geweigerd, (await apparaten.Meld(sleutel.Publiek, "anna", "PC-04")).Stand);
        Assert.Equal(Werkplekstand.Geweigerd, (await apparaten.Meld(sleutel.Publiek, "anna", "PC-04")).Stand);
        Assert.True((await apparaten.Lijst()).Single(a => a.Id == werkplek.Id).Geweigerd);
        Assert.True((await apparaten.Toelaten(beheerder, werkplek.Id)).IsGelukt);
        Assert.Equal(Werkplekstand.Wacht, (await apparaten.Meld(sleutel.Publiek, "anna", "PC-04")).Stand);
        Assert.Equal(["Deze werkplek is niet geweigerd (meer)."], (await apparaten.Toelaten(beheerder, werkplek.Id)).Fouten);

        // De enige actieve beheerder kan niet uit.
        Assert.Equal(["Dit is de enige actieve beheerder; maak eerst iemand anders beheerder."], (await gebruikers.ZetActief(beheerder.Id!.Value, false, beheerder)).Fouten);
    }

    [Fact]
    public async Task Ontkoppelen_beeindigt_de_lopende_sessie_van_de_werkplek_en_niet_die_van_een_andere()
    {
        var beheerder = await app.Beheerder();
        var apparaten = app.Dienst<ApparaatDienst>();
        using var client = NieuweClient();
        using var tweede = NieuweClient();
        using var sleutel = Werkpleksleutel.Nieuw();
        using var laptop = Werkpleksleutel.Nieuw();
        var lisa = await Gebruiker("Lisa de Vries");
        foreach (var (s, computer) in new[] { (sleutel, "PC-05"), (laptop, "LAPTOP-05") })
        {
            await apparaten.Meld(s.Publiek, "lisa", computer);
            Assert.True((await apparaten.Koppel(beheerder, (await apparaten.Lijst()).Single(a => a.Computer == computer).Id, lisa)).IsGelukt);
        }

        // Lisa werkt op twee werkplekken; op beide staat een venster open.
        await LogIn(client, sleutel, "lisa", "PC-05");
        await LogIn(tweede, laptop, "lisa", "LAPTOP-05");
        var venster = await Sessie(lisa, sleutel);
        var opLaptop = await Sessie(lisa, laptop);
        Assert.True(await KomtBinnen(client));
        Assert.True(await Geldig(venster));

        // Opnieuw aan dezelfde gebruiker koppelen laat de sessie staan.
        var werkplek = (await apparaten.Lijst()).Single(a => a.Computer == "PC-05");
        Assert.True((await apparaten.Koppel(beheerder, werkplek.Id, lisa)).IsGelukt);
        Assert.True(await KomtBinnen(client));
        Assert.True(await Geldig(venster));

        // Ontkoppeld: het cookie en het open venster gelden niet meer, en de pc staat weer te wachten.
        Assert.True((await apparaten.Verwijder(beheerder, werkplek.Id)).IsGelukt);
        Assert.False(await Geldig(venster));
        Assert.False(await KomtBinnen(client));
        Assert.Equal("Wacht", (await Meld(client, sleutel, "lisa", "PC-05")).Stand);
        Assert.False(await KomtBinnen(client));

        // De laptop werkt gewoon door, zonder opnieuw in te loggen: wat Lisa daar invult, blijft staan.
        Assert.True(await KomtBinnen(tweede));
        Assert.True(await Geldig(opLaptop));

        // Een sessie zonder werkplek (zoals na inloggen met een wachtwoord) hoort niet op de kantoorserver.
        Assert.False(await Geldig(await Sessie(lisa, null)));
    }

    [Fact]
    public async Task Een_werkplek_aan_een_ander_koppelen_logt_de_vorige_gebruiker_daar_uit()
    {
        var beheerder = await app.Beheerder();
        var apparaten = app.Dienst<ApparaatDienst>();
        using var client = NieuweClient();
        using var opPc08 = NieuweClient();
        using var sleutel = Werkpleksleutel.Nieuw();
        using var pc08 = Werkpleksleutel.Nieuw();
        var mark = await Gebruiker("Mark Bos");
        var sanne = await Gebruiker("Sanne Bos");
        foreach (var (s, naam, computer) in new[] { (sleutel, "balie", "PC-06"), (pc08, "mark", "PC-08") })
        {
            await apparaten.Meld(s.Publiek, naam, computer);
            Assert.True((await apparaten.Koppel(beheerder, (await apparaten.Lijst()).Single(a => a.Computer == computer).Id, mark)).IsGelukt);
        }

        var werkplek = (await apparaten.Lijst()).Single(a => a.Computer == "PC-06");
        await LogIn(client, sleutel, "balie", "PC-06");
        await LogIn(opPc08, pc08, "mark", "PC-08");
        var vanMark = await Sessie(mark, sleutel);
        Assert.True(await Geldig(vanMark));

        // Aan Sanne gekoppeld: de pc werkt niet als Mark door; opnieuw inloggen opent hem als Sanne. Mark werkt op zijn
        // eigen pc gewoon door.
        Assert.True((await apparaten.Koppel(beheerder, werkplek.Id, sanne)).IsGelukt);
        Assert.False(await Geldig(vanMark));
        Assert.False(await KomtBinnen(client));
        Assert.True(await KomtBinnen(opPc08));
        Assert.True(await Geldig(await Sessie(mark, pc08)));
        await LogIn(client, sleutel, "balie", "PC-06");
        var start = await client.GetAsync("/");
        Assert.Equal(HttpStatusCode.OK, start.StatusCode);
        Assert.Contains("Sanne Bos", await start.Content.ReadAsStringAsync(), StringComparison.Ordinal);

        // Zo ook als de Windows-app hem bij de start als eigen werkplek van de kantoor-pc aan zijn gebruiker koppelt.
        var vanSanne = await Sessie(sanne, sleutel);
        Assert.True(await Geldig(vanSanne));
        await apparaten.ZorgEigen(sleutel.Publiek, beheerder.Id!.Value, "balie", "PC-06");
        Assert.False(await Geldig(vanSanne));
        Assert.False(await KomtBinnen(client));
    }

    [Fact]
    public async Task De_werkplek_van_de_kantoor_pc_zelf_blijft_gekoppeld()
    {
        var beheerder = await app.Beheerder();
        var apparaten = app.Dienst<ApparaatDienst>();
        using var eigen = Werkpleksleutel.Van(app.EigenWerkplek);
        await apparaten.ZorgEigen(eigen.Publiek, beheerder.Id!.Value, "bea", "KANTOOR-PC");
        var kantoorPc = Assert.Single(await apparaten.Lijst(), a => a.KantoorPc);
        Assert.Equal(("KANTOOR-PC", beheerder.Id), (kantoorPc.Computer, kantoorPc.GebruikerId));

        // Het venster van de server is binnen als de beheerder.
        using var client = NieuweClient();
        await LogIn(client, eigen, "bea", "KANTOOR-PC");
        Assert.True(await KomtBinnen(client));

        // Ontkoppelen of aan een ander koppelen kan niet: de beheerder zou zichzelf buitensluiten tot een herstart.
        const string Blijft = "Dit is de werkplek van de kantoor-pc zelf; die blijft gekoppeld.";
        var karel = await Gebruiker("Karel Kantoor");
        Assert.Equal([Blijft], (await apparaten.Verwijder(beheerder, kantoorPc.Id)).Fouten);
        Assert.Equal([Blijft], (await apparaten.Koppel(beheerder, kantoorPc.Id, karel)).Fouten);
        Assert.Equal(beheerder.Id, Assert.Single(await apparaten.Lijst(), a => a.KantoorPc).GebruikerId);
        Assert.True(await KomtBinnen(client));
        Assert.Equal("Gekoppeld", (await Meld(client, eigen, "bea", "KANTOOR-PC")).Stand);

        // Op het scherm: bij deze werkplek geen knop Ontkoppelen; een andere gekoppelde werkplek heeft hem wel.
        using var ander = Werkpleksleutel.Nieuw();
        await apparaten.Meld(ander.Publiek, "karel", "PC-07");
        var pc07 = Assert.Single(await apparaten.Lijst(), a => a.Computer == "PC-07");
        Assert.False(pc07.KantoorPc);
        Assert.True((await apparaten.Koppel(beheerder, pc07.Id, karel)).IsGelukt);
        var scherm = await (await client.GetAsync("/beheer/gebruikers")).Content.ReadAsStringAsync();
        Assert.DoesNotContain("Ontkoppelen", Rij(scherm, "KANTOOR-PC"), StringComparison.Ordinal);
        Assert.Contains(">kantoor-pc<", Rij(scherm, "KANTOOR-PC"), StringComparison.Ordinal);
        Assert.Contains("Ontkoppelen", Rij(scherm, "PC-07"), StringComparison.Ordinal);
    }

    /// <summary>De tabelregel (tr) van het scherm waarin deze tekst staat.</summary>
    private static string Rij(string html, string tekst)
    {
        var plek = html.IndexOf(tekst, StringComparison.Ordinal);
        Assert.True(plek >= 0, $"{tekst} staat niet op het scherm.");
        var begin = html.LastIndexOf("<tr", plek, StringComparison.Ordinal);
        return html[begin..(html.IndexOf("</tr>", plek, StringComparison.Ordinal) + 5)];
    }

    [Fact]
    public async Task Toegang_per_administratie_is_te_geven_en_weer_af_te_nemen()
    {
        var beheerder = await app.Beheerder();
        var administratie = await app.Administratie("Toegang B.V.");
        var dienst = app.Dienst<AdministratieDienst>();
        var toegang = app.Dienst<Toegang>();
        var id = await Gebruiker("Tom Toegang");
        var tom = new Uitvoerder(id, "Tom Toegang");

        Assert.Null(await toegang.Rol(tom, administratie));
        Assert.True((await dienst.ZetLid(administratie, id, Lidmaatschapsrol.Inzien, beheerder)).IsGelukt);
        Assert.Equal(Lidmaatschapsrol.Inzien, await toegang.Rol(tom, administratie));
        Assert.Single(await dienst.Lijst(tom));

        Assert.True((await dienst.VerwijderLid(administratie, id, beheerder)).IsGelukt);
        Assert.Null(await toegang.Rol(tom, administratie));
        Assert.Empty(await dienst.Lijst(tom));
        await Assert.ThrowsAsync<GeenToegangException>(() => app.Dienst<GrootboekDienst>().Schema(tom, administratie));
    }

    [Fact]
    public async Task Een_afgewezen_aanmelding_komt_niet_terug_tot_hij_is_toegelaten_of_verwijderd()
    {
        var beheerder = await app.Beheerder();
        var apparaten = app.Dienst<ApparaatDienst>();
        using var sleutel = Werkpleksleutel.Nieuw();
        Assert.Equal(Werkplekstand.Wacht, (await apparaten.Meld(sleutel.Publiek, "piet", "PC-09")).Stand);
        var werkplek = (await apparaten.Lijst()).Single(a => a.Computer == "PC-09");

        Assert.True((await apparaten.Weiger(beheerder, werkplek.Id)).IsGelukt);
        Assert.Equal(Werkplekstand.Geweigerd, (await apparaten.Meld(sleutel.Publiek, "piet", "PC-09")).Stand);
        var regel = (await apparaten.Lijst()).Single(a => a.Computer == "PC-09");
        Assert.True(regel.Geweigerd);
        Assert.Null(regel.GebruikerId);

        // Koppelen kan ook meteen: dan is hij niet meer geweigerd.
        var piet = await Gebruiker("Piet Pas");
        Assert.True((await apparaten.Koppel(beheerder, werkplek.Id, piet)).IsGelukt);
        Assert.Equal(Werkplekstand.Gekoppeld, (await apparaten.Meld(sleutel.Publiek, "piet", "PC-09")).Stand);

        // Verwijderen haalt hem helemaal weg: meldt hij zich weer, dan wacht hij opnieuw.
        Assert.True((await apparaten.Weiger(beheerder, werkplek.Id)).IsGelukt);
        Assert.True((await apparaten.Verwijder(beheerder, werkplek.Id)).IsGelukt);
        Assert.Equal(Werkplekstand.Wacht, (await apparaten.Meld(sleutel.Publiek, "piet", "PC-09")).Stand);

        // In het wijzigingslog.
        var log = await app.Dienst<AuditDienst>().Recent("PC-09");
        Assert.Contains(log, r => r.Actie == AuditActies.WerkplekGeweigerd);
    }

    [Fact]
    public async Task Weigeren_en_toelaten_mag_alleen_de_beheerder()
    {
        var apparaten = app.Dienst<ApparaatDienst>();
        using var sleutel = Werkpleksleutel.Nieuw();
        await apparaten.Meld(sleutel.Publiek, "kees", "PC-11");
        var werkplek = (await apparaten.Lijst()).Single(a => a.Computer == "PC-11");
        var medewerker = new Uitvoerder(await Gebruiker("Kees Kantoor"), "Kees Kantoor");

        await Assert.ThrowsAsync<GeenToegangException>(() => apparaten.Weiger(medewerker, werkplek.Id));
        await Assert.ThrowsAsync<GeenToegangException>(() => apparaten.Toelaten(medewerker, werkplek.Id));
        await Assert.ThrowsAsync<GeenToegangException>(() => apparaten.Verwijder(medewerker, werkplek.Id));
    }

    [Fact]
    public async Task Er_kunnen_niet_eindeloos_werkplekken_wachten()
    {
        var apparaten = app.Dienst<ApparaatDienst>();
        var standen = new List<Werkplekstand>();
        for (var i = 0; i < ApparaatDienst.MaximumWachtend + 3; i++)
        {
            using var sleutel = Werkpleksleutel.Nieuw();
            standen.Add((await apparaten.Meld(sleutel.Publiek, $"vreemd{i}", "ONBEKEND")).Stand);
        }

        Assert.Contains(Werkplekstand.Wacht, standen);
        Assert.Equal(Werkplekstand.Geweigerd, standen[^1]);
        Assert.True((await apparaten.Lijst()).Count(a => a.GebruikerId is null) <= ApparaatDienst.MaximumWachtend);

        // Opruimen, zodat de andere tests in deze klasse weer kunnen melden.
        var beheerder = await app.Beheerder();
        foreach (var a in (await apparaten.Lijst()).Where(a => a.Computer == "ONBEKEND"))
        {
            await apparaten.Verwijder(beheerder, a.Id);
        }
    }

    [Fact]
    public void De_sleutel_van_een_werkplek_is_te_bewaren_en_terug_te_lezen()
    {
        using var sleutel = Werkpleksleutel.Nieuw();
        using var terug = Werkpleksleutel.Van(sleutel.Geheim);

        Assert.Equal(sleutel.Publiek, terug.Publiek);
        Assert.Equal(sleutel.Code(null), terug.Code(null));
        Assert.Matches(@"^\d{3} \d{3}$", sleutel.Code(null));
        // Een ander servercertificaat (iemand ertussen) geeft een andere code.
        Assert.NotEqual(sleutel.Code("AB12"), sleutel.Code("CD34"));
        Assert.Equal(sleutel.Code("ab12"), sleutel.Code("AB12"));
    }

    [Fact]
    public void Het_certificaat_van_de_kantoorserver_wordt_een_keer_gemaakt_en_daarna_hergebruikt()
    {
        var map = Path.Combine(Path.GetTempPath(), "kantoorserver-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(map);
        try
        {
            using var eerste = Kantoorserver.Certificaat(map);
            using var tweede = Kantoorserver.Certificaat(map);

            Assert.Equal(eerste.Thumbprint, tweede.Thumbprint);
            Assert.True(tweede.HasPrivateKey);
            Assert.True(tweede.NotAfter > DateTime.Now.AddYears(10));
        }
        finally
        {
            Directory.Delete(map, recursive: true);
        }
    }
}
