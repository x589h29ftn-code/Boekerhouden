using System.IO.Compression;
using System.Net;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using Boekerhouden.Administratie.Data;
using Boekerhouden.Administratie.Diensten;
using Boekerhouden.Boekhouding.Btw;
using Boekerhouden.Boekhouding.Facturen;
using Boekerhouden.Boekhouding.Grootboek;
using Boekerhouden.Boekhouding.Verkoop;
using ClosedXML.Excel;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace Boekerhouden.Administratie.Tests;

/// <summary>De app met een klok die vooruit kan, en een machine zonder browser om PDF's mee te maken.</summary>
public sealed class ZonderBrowserFixture : AdministratieFixture
{
    public Verschuifklok Klok { get; } = new();

    protected override void ConfigureWebHost(IWebHostBuilder builder)
    {
        base.ConfigureWebHost(builder);
        builder.UseSetting("Pdf:Browser", Path.Combine(Path.GetTempPath(), "geen-browser"));
    }

    protected override void Diensten(IServiceCollection diensten) => diensten.AddSingleton<TimeProvider>(Klok);
}

/// <summary>
/// Een klant die weggaat, neemt alles mee (beveiliging §4.12): wat er in de zip zit, wie hem mag maken, en dat een halve
/// download nooit voor een hele doorgaat.
/// </summary>
public sealed class MeeneemTests(ZonderBrowserFixture app) : IClassFixture<ZonderBrowserFixture>
{
    private MeeneemDienst Dienst => app.Dienst<MeeneemDienst>();

    /// <summary>Eén keer gemaakt: twee keer dezelfde PDF maken geeft niet dezelfde bytes.</summary>
    private static readonly byte[] Stapel = Documenten.Tests.FictieveStapel.Pdf();

    /// <summary>
    /// Een administratie met van alles: een memoriaalboeking, een afschrift, een geboekte inkoopfactuur en een die nog
    /// wacht, een in Sifer gemaakte en een ingelezen verkoopfactuur, een concept en een stapel.
    /// </summary>
    private async Task<(Uitvoerder Wie, Guid Id)> Gevuld(string naam)
    {
        var wie = await app.Beheerder();
        var id = await app.Administratie(naam);
        Assert.True((await app.Dienst<GrootboekDienst>().Boek(wie, id, new("MEM", "2025-0001", new(2025, 12, 31), "Beginbalans", [new Journaalregel("1100", 1000m), new Journaalregel("0500", -1000m)]))).IsGelukt);
        Assert.True((await app.Dienst<BankDienst>().Lees(wie, id, BankTests.Afschrift(), "ing.mt940")).IsGelukt);

        var inrichting = app.Dienst<InrichtingDienst>();
        Assert.True((await inrichting.WijzigInstellingen(wie, id, await inrichting.Instellingen(wie, id) with
        {
            BtwNummer = "NL123456782B01",
            KvkNummer = "12345678",
            Ibans = ["NL20INGB0001234567"],
            Contact = new Contactgegevens("Dorpsstraat 1", "1234 AB", "Ergens", null, "info@voorbeeld.test"),
        })).IsGelukt);

        var inkoop = app.Dienst<InkoopDienst>();
        var gelezen = await inkoop.Lees(wie, id, new MemoryStream(InkoopTests.Belnet()), "belnet.xml", null);
        var geboekt = await inkoop.Boek(wie, id, gelezen.DocumentId!.Value, new Factuurinvoer(null, new("Belnet / Telecom: B.V.", "NL91ABNA0417164300", null, null), "BN-2026-0411",
            new(2026, 4, 1), new(2026, 4, 15), "Telefoon", [new("", "4310", "I21", 20.65m, 4.34m)]));
        Assert.True(geboekt.IsGelukt, string.Join("; ", geboekt.Fouten));
        Assert.Equal(Documentstatus.TeVerwerken, (await inkoop.Lees(wie, id, new MemoryStream(InkoopTests.Belnet("BN-2026-0500")), "..\\..\\wacht nog.xml", null)).Status);

        var klant = await inrichting.VoegRelatieToe(wie, id, new RelatieInvoer("Hotel De Klant B.V.", "NL800000006B01", null, null, new Klantgegevens(true, "Laan 2", "5678 CD", "Elders", Omzetrekening: "8010")), null);
        var code = (await inrichting.Relaties(wie, id)).Single(r => r.Id == klant.Waarde).Code;
        var verkoop = app.Dienst<VerkoopDienst>();
        var gemaakt = await verkoop.Bewaar(wie, id, null, new Verkoopinvoer(code, new(2026, 3, 1), new(2026, 3, 31), "Advies", [new Verkoopregel("Advies", 1m, 100m, "8000", "V21")]));
        Assert.True((await verkoop.MaakDefinitief(wie, id, gemaakt.Waarde)).IsGelukt);
        await verkoop.Bewaar(wie, id, null, new Verkoopinvoer(code, new(2026, 5, 1), new(2026, 5, 31), "Nog een concept", [new Verkoopregel("Advies", 1m, 50m, "8000", "V21")]));
        var ingelezen = await app.Dienst<VerkoopimportDienst>().Lees(wie, id, new MemoryStream(Verkoopfactuur("OUD-2026-077")), "oud-077.xml", "application/xml");
        Assert.True(ingelezen.Geboekt, ingelezen.Melding);

        var stapel = await app.Dienst<StapelDienst>().Lees(wie, id, Factuursoort.Inkoop, new MemoryStream(Stapel), "stapel december.pdf");
        Assert.True(stapel.IsGelukt, string.Join("; ", stapel.Fouten));
        return (wie, id);
    }

    private static byte[] Verkoopfactuur(string nummer) => Encoding.UTF8.GetBytes(UblFactuurSchrijver.Schrijf(
        new Verkoopfactuur("X", new Partij("Hotel De Klant B.V.", new("Laan 2", "5678 CD", "Elders"), "NL800000006B01"), nummer, new(2026, 2, 1), new(2026, 2, 15), "Brood",
            [new Verkoopregel("Brood", 1m, 400m, "8000", "V9")], Betalingskenmerk.Maak(nummer)),
        new Partij("Alles Mee B.V.", new("Dorpsstraat 1", "1234 AB", "Ergens"), "NL123456782B01", "12345678", "info@voorbeeld.test", ["NL20INGB0001234567"]), BtwCodes.Standaard));

    private async Task<Dictionary<string, byte[]>> Zip(Uitvoerder wie, Guid id)
    {
        var begin = await Dienst.Begin(wie, id);
        Assert.True(begin.IsGelukt, string.Join("; ", begin.Fouten));
        using var bestand = begin.Waarde!;
        using var stroom = new Webstroom();
        await bestand.Schrijf(stroom);
        return Uitgepakt(stroom.Ontvangen);
    }

    private static Dictionary<string, byte[]> Uitgepakt(byte[] zip)
    {
        using var archief = new ZipArchive(new MemoryStream(zip), ZipArchiveMode.Read);
        return archief.Entries.ToDictionary(e => e.FullName, e =>
        {
            using var stroom = e.Open();
            using var geheugen = new MemoryStream();
            stroom.CopyTo(geheugen);
            return geheugen.ToArray();
        });
    }

    private static List<List<string>> Rijen(byte[] excel)
    {
        using var boek = new XLWorkbook(new MemoryStream(excel));
        return [.. boek.Worksheets.First().RowsUsed().Select(r => r.Cells(1, 13).Select(c => c.GetFormattedString(System.Globalization.CultureInfo.InvariantCulture)).ToList())];
    }

    [Fact]
    public async Task De_zip_heeft_alle_facturen_met_leesbare_namen_en_dezelfde_inhoud()
    {
        var (wie, id) = await Gevuld("Alles Mee B.V.");

        var zip = await Zip(wie, id);

        Assert.Equal(InkoopTests.Belnet(), zip["Inkoopfacturen/2026/2026-04-01 Belnet Telecom B.V. BN-2026-0411.xml"]);
        Assert.Equal(InkoopTests.Belnet("BN-2026-0500"), zip["Inkoopfacturen/Nog te verwerken/wacht nog.xml"]);
        Assert.Equal(Verkoopfactuur("OUD-2026-077"), zip["Verkoopfacturen/2026/2026-02-01 Hotel De Klant B.V. OUD-2026-077.xml"]);
        Assert.Equal(Stapel, zip["Stapels/stapel december.pdf"]);

        // De factuur die in Sifer gemaakt is: hier zonder browser als webpagina, met de e-factuur erbij.
        var gemaakt = Assert.Single(zip.Keys, k => k.StartsWith("Verkoopfacturen/2026/2026-03-01 ", StringComparison.Ordinal));
        Assert.EndsWith(".html", gemaakt, StringComparison.Ordinal);
        Assert.Contains("Hotel De Klant B.V.", Encoding.UTF8.GetString(zip[gemaakt]), StringComparison.Ordinal);
        Assert.Contains("<cbc:ID>", Encoding.UTF8.GetString(zip[gemaakt.Replace("2026/2026", "2026/E-facturen/2026", StringComparison.Ordinal).Replace(".html", ".xml", StringComparison.Ordinal)]), StringComparison.Ordinal);

        var leesmij = Encoding.UTF8.GetString(zip[MeeneemDienst.Leesmij]);
        Assert.Contains("Alles Mee B.V.", leesmij, StringComparison.Ordinal);
        Assert.Contains("Boekjaren: 2025, 2026", leesmij, StringComparison.Ordinal);
        Assert.Contains("Facturen en documenten: 5", leesmij, StringComparison.Ordinal);
        Assert.Contains("kan Sifer geen PDF maken", leesmij, StringComparison.Ordinal);
        Assert.Equal(MeeneemDienst.Leesmij, zip.Keys.Last());
        Assert.All(zip.Keys, k => Assert.DoesNotContain("..", k, StringComparison.Ordinal));
        Assert.All(zip.Keys, k => Assert.DoesNotContain('\\', k));
    }

    [Fact]
    public async Task De_lijst_met_facturen_wijst_elk_bestand_aan_en_klopt_met_de_inhoud()
    {
        var (wie, id) = await Gevuld("Lijst Mee B.V.");

        var zip = await Zip(wie, id);

        var rijen = Rijen(zip["Overzichten/Facturen en documenten.xlsx"]).Skip(3).ToList();
        Assert.Equal(5, rijen.Count);
        var telefoon = Assert.Single(rijen, r => r[6] == "BN-2026-0411");
        Assert.Equal(["Inkoop", "geboekt", "01-04-2026", "15-04-2026"], telefoon[..4]);
        Assert.Equal(("24.99", "24.99"), (telefoon[8], telefoon[9]));
        Assert.StartsWith("INK 2026-", telefoon[10], StringComparison.Ordinal);
        Assert.Single(rijen, r => r[1] == "concept" && r[11].Length == 0);
        foreach (var rij in rijen.Where(r => r[11].Length > 0))
        {
            Assert.Equal(rij[12], Convert.ToHexStringLower(SHA256.HashData(zip[rij[11]])));
        }

        // De andere overzichten gaan open en hebben inhoud.
        Assert.Contains(Rijen(zip["Overzichten/Relaties.xlsx"]), r => r[1] == "Hotel De Klant B.V." && r[2] == "ja");
        Assert.True(Rijen(zip["Overzichten/Bankmutaties.xlsx"]).Count > 3);
        Assert.Contains("Overzichten/2025/Kolommenbalans 2025.xlsx", zip.Keys);
        Assert.True(Rijen(zip["Overzichten/2026/Grootboekkaarten 2026.xlsx"]).Count > 5);
        Assert.Contains(Rijen(zip["Overzichten/Openstaande crediteuren.xlsx"]), r => r.Any(c => c.Contains("BN-2026-0411", StringComparison.Ordinal)));
    }

    [Fact]
    public async Task Een_ander_pakket_leest_de_auditfile_weer_in()
    {
        var (wie, id) = await Gevuld("Overstap B.V.");
        var grootboek = app.Dienst<GrootboekDienst>();

        var zip = await Zip(wie, id);

        var naam = Assert.Single(zip.Keys, k => k.StartsWith("Auditfiles/", StringComparison.Ordinal) && k.EndsWith("2026.xaf", StringComparison.Ordinal));
        var elders = await app.Dienst<AuditfileDienst>().LeesIn(wie, new MemoryStream(zip[naam]), "over.xaf", Ondernemingsvorm.BV);
        Assert.True(elders.IsGelukt, string.Join("; ", elders.Fouten));
        var hier = await grootboek.Kolommenbalans(wie, id, 2026);
        var daar = await grootboek.Kolommenbalans(wie, elders.Waarde!.Administratie, 2026);
        Assert.Equal(
            hier.Regels.Where(r => r.Saldo != 0).Select(r => (r.Rekening.Nummer, r.Saldo)),
            daar.Regels.Where(r => r.Saldo != 0).Select(r => (r.Rekening.Nummer, r.Saldo)));
    }

    [Fact]
    public async Task Alle_gegevens_gaan_mee_en_niets_van_een_ander()
    {
        var (wie, id) = await Gevuld("Compleet Mee B.V.");
        var (_, ander) = await Gevuld("Van Een Ander B.V.");

        var zip = await Zip(wie, id);

        await using var db = await app.Dienst<IDbContextFactory<AdministratieDbContext>>().CreateDbContextAsync();
        db.Systeemtaak = true;
        foreach (var soort in db.Model.GetEntityTypes().Select(t => t.ClrType).Where(typeof(IVanAdministratie).IsAssignableFrom))
        {
            var pad = $"Gegevens/{soort.Name}.json";
            if (MeeneemDienst.Overgeslagen.TryGetValue(soort, out var reden))
            {
                Assert.True(reden.Length > 10, $"{soort.Name}: geen reden");
                Assert.DoesNotContain(pad, zip.Keys);
                continue;
            }

            using var json = JsonDocument.Parse(zip[pad]);
            var aantal = await (Task<int>)typeof(MeeneemTests).GetMethod(nameof(Aantal), System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Static)!
                .MakeGenericMethod(soort).Invoke(null, [db, id])!;
            Assert.True(aantal == json.RootElement.GetArrayLength(), $"{soort.Name}: {json.RootElement.GetArrayLength()} van {aantal}");
            Assert.All(json.RootElement.EnumerateArray(), r => Assert.Equal(id, r.GetProperty("AdministratieId").GetGuid()));
        }

        Assert.NotEmpty(JsonDocument.Parse(zip["Gegevens/Boeking.json"]).RootElement.EnumerateArray());
        var eigen = JsonDocument.Parse(zip["Gegevens/Administratie.json"]).RootElement[0];
        Assert.Equal("Compleet Mee B.V.", eigen.GetProperty("Naam").GetString());
        Assert.False(eigen.TryGetProperty(nameof(Data.Administratie.Documentmap), out _));

        // Bedragen exact, soorten als woord: zonder Sifer te begrijpen.
        var regel = JsonDocument.Parse(zip["Gegevens/OpenstaandePost.json"]).RootElement.EnumerateArray().Single(p => p.GetProperty("Factuurnummer").GetString() == "BN-2026-0411");
        Assert.Equal((-24.99m, "Inkoop"), (regel.GetProperty("Bedrag").GetDecimal(), regel.GetProperty("Soort").GetString()));

        Assert.All(zip.Where(z => Path.GetExtension(z.Key) is ".json" or ".txt" or ".xaf" or ".html"), z =>
        {
            var tekst = Encoding.UTF8.GetString(z.Value);
            Assert.DoesNotContain("Van Een Ander", tekst, StringComparison.Ordinal);
            Assert.DoesNotContain(ander.ToString(), tekst, StringComparison.OrdinalIgnoreCase);
        });
    }

    private static Task<int> Aantal<T>(AdministratieDbContext db, Guid id)
        where T : class, IVanAdministratie => db.Set<T>().IgnoreQueryFilters().CountAsync(e => e.AdministratieId == id);

    [Fact]
    public async Task Alleen_ondernemer_en_kantoor_en_ook_uit_het_archief()
    {
        var beheerder = await app.Beheerder();
        var id = await app.Administratie("Rechten Mee B.V.");
        var administraties = app.Dienst<AdministratieDienst>();
        var kijker = await app.Gebruiker("Ingrid Inzien");
        await administraties.ZetLid(id, kijker.Id!.Value, Lidmaatschapsrol.Inzien, beheerder);
        var ondernemer = await app.Gebruiker("Onno Ondernemer");
        await administraties.ZetLid(id, ondernemer.Id!.Value, Lidmaatschapsrol.Ondernemer, beheerder);
        var buiten = await app.Gebruiker("Bas Buiten");
        // Een andere beheerder zonder lidmaatschap ziet geen cijfers, dus downloadt hij ze ook niet.
        var tweede = await app.Gebruiker("Bianca Beheerder");
        await app.MaakBeheerder(tweede);

        foreach (var wie in new[] { kijker, buiten, tweede })
        {
            await Assert.ThrowsAsync<GeenToegangException>(() => Dienst.Begin(wie, id));
            await Assert.ThrowsAsync<GeenToegangException>(() => Dienst.Overzicht(wie, id));
            await Assert.ThrowsAsync<GeenToegangException>(() => Dienst.NaarBestand(wie, id, Path.Combine(Path.GetTempPath(), Guid.NewGuid() + ".zip")));
        }

        Assert.True((await administraties.Archiveer(beheerder, id)).IsGelukt);

        Assert.Contains(MeeneemDienst.Leesmij, (await Zip(ondernemer, id)).Keys);
        Assert.False((await administraties.Open(kijker, id))!.MagMeenemen);
        Assert.True((await administraties.Open(ondernemer, id))!.MagMeenemen);
        var log = await app.Dienst<AuditDienst>().Recent();
        Assert.DoesNotContain(log, r => r.Actie == AuditActies.DownloadGestart && (r.GebruikerId == kijker.Id || r.GebruikerId == buiten.Id || r.GebruikerId == tweede.Id));
    }

    [Fact]
    public async Task Een_tegelijk_en_hoogstens_tien_per_uur_met_een_signaal_voor_de_beheerder()
    {
        var beheerder = await app.Beheerder();
        var id = await app.Administratie("Grenzen Mee B.V.");
        var wie = await app.Gebruiker("Gijs Grens");
        await app.Dienst<AdministratieDienst>().ZetLid(id, wie.Id!.Value, Lidmaatschapsrol.Ondernemer, beheerder);

        using (var eerste = (await Dienst.Begin(wie, id)).Waarde!)
        {
            Assert.Equal("Grenzen Mee B.V. " + app.Klok.GetLocalNow().ToString("yyyy-MM-dd", System.Globalization.CultureInfo.InvariantCulture) + ".zip", eerste.Bestandsnaam);
            Assert.Contains("loopt al een download", (await Dienst.Begin(wie, id)).Fouten[0], StringComparison.Ordinal);
            Assert.Contains("loopt al", await Dienst.Belet(wie), StringComparison.Ordinal);
            Assert.Null(await Dienst.Belet(beheerder));
        }

        for (var n = 1; n < MeeneemDienst.MaximumPerUur; n++)
        {
            using var volgende = (await Dienst.Begin(wie, id)).Waarde!;
        }

        Assert.Contains("dit uur al", (await Dienst.Begin(wie, id)).Fouten[0], StringComparison.Ordinal);
        Assert.Contains(await app.Dienst<Inzagelog>().Signalen(), s => s.Actie == AuditActies.DownloadGestart && s.GebruikerId == wie.Id && s.Onderwerp == "Grenzen Mee B.V.");

        app.Klok.Verder(TimeSpan.FromMinutes(61));
        using var later = (await Dienst.Begin(wie, id)).Waarde;
        Assert.NotNull(later);
    }

    [Fact]
    public async Task Een_afgebroken_download_staat_als_afgebroken_in_het_log_en_laat_niets_achter()
    {
        var (wie, id) = await Gevuld("Afgebroken Mee B.V.");
        var map = Directory.CreateTempSubdirectory("meenemen-");
        try
        {
            // De verbinding valt weg.
            using (var bestand = (await Dienst.Begin(wie, id)).Waarde!)
            {
                await Assert.ThrowsAsync<IOException>(() => bestand.Schrijf(new Kapottestroom()));
            }

            // De gebruiker annuleert halverwege.
            using var stoppen = new CancellationTokenSource();
            var doel = Path.Combine(map.FullName, "alles.zip");
            await Assert.ThrowsAnyAsync<OperationCanceledException>(() => Dienst.NaarBestand(wie, id, doel, new Voortgang(v => stoppen.Cancel()), stoppen.Token));
            Assert.Empty(map.EnumerateFiles());

            var regels = (await app.Dienst<AuditDienst>().Recent()).Where(r => r.AdministratieId == id).ToList();
            Assert.Equal(2, regels.Count(r => r.Actie == AuditActies.DownloadGestart));
            Assert.Equal(2, regels.Count(r => r.Actie == AuditActies.DownloadAfgebroken));
            Assert.DoesNotContain(regels, r => r.Actie == AuditActies.AdministratieGedownload);
            Assert.Null((await Dienst.Overzicht(wie, id)).Laatst);

            // Een plek waar niet geschreven kan worden: een gewone melding.
            var fout = await Dienst.NaarBestand(wie, id, Path.Combine(map.FullName, "bestaat-niet", "alles.zip"));
            Assert.Contains("kon niet worden opgeslagen", fout.Fouten[0], StringComparison.Ordinal);

            // En daarna lukt het gewoon, over een ouder bestand heen, met de voortgang tot het eind.
            await File.WriteAllTextAsync(doel, "oud");
            var stand = default(Meeneemvoortgang);
            Assert.True((await Dienst.NaarBestand(wie, id, doel, new Voortgang(v => stand = v))).IsGelukt);
            Assert.Equal(new Meeneemvoortgang(5, 5), stand);
            Assert.Equal([doel], map.EnumerateFiles().Select(f => f.FullName));
            Assert.Contains(MeeneemDienst.Leesmij, Uitgepakt(await File.ReadAllBytesAsync(doel)).Keys);
            var overzicht = await Dienst.Overzicht(wie, id);
            Assert.Equal((5, wie.Naam), (overzicht.Documenten, overzicht.LaatstDoor));
            Assert.Equal([2025, 2026], overzicht.Boekjaren);
            Assert.True(overzicht.Bytes > 1000);
        }
        finally
        {
            map.Delete(recursive: true);
        }
    }

    [Fact]
    public void Dezelfde_naam_krijgt_een_nummer_en_een_naam_maakt_geen_map()
    {
        using var stroom = new MemoryStream();
        using var archief = new ZipArchive(stroom, ZipArchiveMode.Create);
        var zip = new Zipschrijver(archief, TimeProvider.System);

        Assert.Equal("Inkoopfacturen/2026/bon.pdf", zip.Vrij("Inkoopfacturen/2026/bon.pdf"));
        Assert.Equal("Inkoopfacturen/2026/BON (2).pdf", zip.Vrij("Inkoopfacturen/2026/BON.pdf"));
        Assert.Equal("Inkoopfacturen/2026/bon (3).pdf", zip.Vrij("Inkoopfacturen/2026/bon.pdf"));
        Assert.Equal("Inkoopfacturen/onbekend/x.pdf", zip.Vrij("Inkoopfacturen/../x.pdf"));
    }

    // Het adres in de webapp.
    [Fact]
    public async Task Het_adres_geeft_de_zip_alleen_kort_na_het_inloggen_aan_wie_het_mag()
    {
        var (beheerder, id) = await Gevuld("Webadres Mee B.V.");
        var wie = await app.Gebruiker("Willem Web");
        await app.Dienst<AdministratieDienst>().ZetLid(id, wie.Id!.Value, Lidmaatschapsrol.Ondernemer, beheerder);
        var pagina = $"/a/{id}/downloaden";
        var zip = new Uri(pagina + "/zip", UriKind.Relative);
        using var client = app.CreateClient(new WebApplicationFactoryClientOptions { AllowAutoRedirect = false, HandleCookies = true });
        await app.LogIn(client, wie);
        var html = await client.GetStringAsync(new Uri(pagina, UriKind.Relative));
        Assert.Contains($"action=\"/a/{id}/downloaden/zip\"", html, StringComparison.Ordinal);
        Assert.DoesNotContain(">Archief<", html, StringComparison.Ordinal);
        FormUrlEncodedContent Formulier() => new(new Dictionary<string, string> { ["__RequestVerificationToken"] = Aanmelden.Token(html) });

        // Geen link van elders, geen adres om naartoe te gaan.
        Assert.Equal(HttpStatusCode.BadRequest, (await client.PostAsync(zip, new FormUrlEncodedContent([]))).StatusCode);
        Assert.NotEqual(HttpStatusCode.OK, (await client.GetAsync(zip)).StatusCode);

        var antwoord = await client.PostAsync(zip, Formulier());
        Assert.Equal(HttpStatusCode.OK, antwoord.StatusCode);
        Assert.Equal("application/zip", antwoord.Content.Headers.ContentType?.MediaType);
        Assert.StartsWith("Webadres Mee B.V. 20", antwoord.Content.Headers.ContentDisposition?.FileNameStar, StringComparison.Ordinal);
        Assert.True(antwoord.Headers.CacheControl?.NoStore);
        Assert.Contains(MeeneemDienst.Leesmij, Uitgepakt(await antwoord.Content.ReadAsByteArrayAsync()).Keys);

        // Later op de dag: eerst opnieuw inloggen.
        app.Klok.Verder(TimeSpan.FromMinutes(11));
        var oud = await client.PostAsync(zip, Formulier());
        Assert.Equal($"{pagina}?opnieuw=1", oud.Doel());
        Assert.Contains("Log opnieuw in om alles te downloaden.", await client.GetStringAsync(new Uri(pagina + "?opnieuw=1", UriKind.Relative)), StringComparison.Ordinal);
        var regels = (await app.Dienst<AuditDienst>().Recent()).Where(r => r.AdministratieId == id && r.GebruikerId == wie.Id).ToList();
        Assert.Single(regels, r => r.Actie == AuditActies.DownloadGestart);
        Assert.Single(regels, r => r.Actie == AuditActies.AdministratieGedownload);
    }

    [Fact]
    public async Task Een_buitenstaander_en_wie_alleen_inziet_krijgen_geen_zip()
    {
        var beheerder = await app.Beheerder();
        var id = await app.Administratie("Dicht Mee B.V.");
        var eigen = await app.Administratie("Eigen Mee B.V.");
        var administraties = app.Dienst<AdministratieDienst>();
        var kijker = await app.Gebruiker("Karin Kijker");
        await administraties.ZetLid(id, kijker.Id!.Value, Lidmaatschapsrol.Inzien, beheerder);
        await administraties.ZetLid(eigen, kijker.Id.Value, Lidmaatschapsrol.Ondernemer, beheerder);
        var buiten = await app.Gebruiker("Bob Buiten");
        await administraties.ZetLid(eigen, buiten.Id!.Value, Lidmaatschapsrol.Ondernemer, beheerder);

        foreach (var wie in new[] { kijker, buiten })
        {
            using var client = app.CreateClient(new WebApplicationFactoryClientOptions { AllowAutoRedirect = false, HandleCookies = true });
            await app.LogIn(client, wie);
            // Een geldig token van de eigen administratie, op het adres van een andere.
            var token = Aanmelden.Token(await client.GetStringAsync(new Uri($"/a/{eigen}/downloaden", UriKind.Relative)));

            var antwoord = await client.PostAsync(new Uri($"/a/{id}/downloaden/zip", UriKind.Relative), new FormUrlEncodedContent(new Dictionary<string, string> { ["__RequestVerificationToken"] = token }));

            Assert.Equal(HttpStatusCode.NotFound, antwoord.StatusCode);
        }

        using var inzien = app.CreateClient(new WebApplicationFactoryClientOptions { AllowAutoRedirect = false, HandleCookies = true });
        await app.LogIn(inzien, kijker);
        Assert.Contains("Alleen de ondernemer en het kantoor", await inzien.GetStringAsync(new Uri($"/a/{id}/downloaden", UriKind.Relative)), StringComparison.Ordinal);
        Assert.DoesNotContain($"/a/{id}/downloaden\"", await inzien.GetStringAsync(new Uri($"/a/{id}", UriKind.Relative)), StringComparison.Ordinal);
    }

    [Fact]
    public async Task De_beheerder_archiveert_ook_waar_hij_geen_lid_is_maar_ziet_er_niets_mee()
    {
        await app.Beheerder();
        var id = await app.Administratie("Archief Beheer B.V.");
        var beheerder = await app.Gebruiker("Bram Beheerder");
        await app.MaakBeheerder(beheerder);
        var dienst = app.Dienst<AdministratieDienst>();
        var kantoor = await app.Gebruiker("Kees Kantoor");

        Assert.True((await dienst.Archiveer(beheerder, id)).IsGelukt);

        Assert.NotNull((await dienst.AlleMetLeden(beheerder)).Single(a => a.Id == id).Gearchiveerd);
        Assert.Null(await dienst.Open(beheerder, id));
        await Assert.ThrowsAsync<GeenToegangException>(() => app.Dienst<GrootboekDienst>().Posten(beheerder, id));
        await Assert.ThrowsAsync<GeenToegangException>(() => dienst.Herstel(kantoor, id));
        Assert.False((await dienst.Archiveer(beheerder, Guid.NewGuid())).IsGelukt);
        Assert.True((await dienst.Herstel(beheerder, id)).IsGelukt);
        Assert.Null((await dienst.AlleMetLeden(beheerder)).Single(a => a.Id == id).Gearchiveerd);
    }

    private sealed class Voortgang(Action<Meeneemvoortgang> bij) : IProgress<Meeneemvoortgang>
    {
        public void Report(Meeneemvoortgang value) => bij(value);
    }

    /// <summary>Zoals het antwoord van een webserver: alleen vooruit, en alleen asynchroon.</summary>
    private sealed class Webstroom : Stream
    {
        private readonly MemoryStream inhoud = new();

        public byte[] Ontvangen => inhoud.ToArray();

        public override bool CanRead => false;

        public override bool CanSeek => false;

        public override bool CanWrite => true;

        public override long Length => throw new NotSupportedException();

        public override long Position { get => throw new NotSupportedException(); set => throw new NotSupportedException(); }

        public override ValueTask WriteAsync(ReadOnlyMemory<byte> buffer, CancellationToken cancellationToken = default) => inhoud.WriteAsync(buffer, cancellationToken);

        public override Task WriteAsync(byte[] buffer, int offset, int count, CancellationToken cancellationToken) => WriteAsync(buffer.AsMemory(offset, count), cancellationToken).AsTask();

        public override Task FlushAsync(CancellationToken cancellationToken) => Task.CompletedTask;

        public override void Write(byte[] buffer, int offset, int count) => throw new InvalidOperationException("Synchroon schrijven mag niet.");

        public override void Flush() => throw new InvalidOperationException("Synchroon legen mag niet.");

        public override int Read(byte[] buffer, int offset, int count) => throw new NotSupportedException();

        public override long Seek(long offset, SeekOrigin origin) => throw new NotSupportedException();

        public override void SetLength(long value) => throw new NotSupportedException();
    }

    /// <summary>Een verbinding die na de eerste bytes wegvalt.</summary>
    private sealed class Kapottestroom : MemoryStream
    {
        public override ValueTask WriteAsync(ReadOnlyMemory<byte> buffer, CancellationToken cancellationToken = default) =>
            Length > 2000 ? ValueTask.FromException(new IOException("De verbinding is verbroken.")) : base.WriteAsync(buffer, cancellationToken);
    }
}

/// <summary>Met een browser op de machine: de verkoopfacturen die in Sifer gemaakt zijn, komen als PDF in de zip.</summary>
public sealed class MeeneemPdfTests(AdministratieFixture app) : IClassFixture<AdministratieFixture>
{
    [PdfBrowserFact]
    public async Task Zelfgemaakte_verkoopfacturen_als_pdf_in_volgorde()
    {
        var wie = await app.Beheerder();
        var id = await app.Administratie("Veel Facturen B.V.");
        var inrichting = app.Dienst<InrichtingDienst>();
        Assert.True((await inrichting.WijzigInstellingen(wie, id, await inrichting.Instellingen(wie, id) with
        {
            BtwNummer = "NL123456782B01",
            KvkNummer = "12345678",
            Ibans = ["NL20INGB0001234567"],
            Contact = new Contactgegevens("Dorpsstraat 1", "1234 AB", "Ergens", null, "info@voorbeeld.test"),
        })).IsGelukt);
        var klant = await inrichting.VoegRelatieToe(wie, id, new RelatieInvoer("Klant B.V.", null, null, null, new Klantgegevens(true, "Laan 2", "5678 CD", "Elders")), null);
        var code = (await inrichting.Relaties(wie, id)).Single(r => r.Id == klant.Waarde).Code;
        var verkoop = app.Dienst<VerkoopDienst>();
        for (var n = 1; n <= 5; n++)
        {
            var concept = await verkoop.Bewaar(wie, id, null, new Verkoopinvoer(code, new(2026, 3, n), new(2026, 3, 31), "Werk", [new Verkoopregel($"Klus {n}", 1m, 100m * n, "8000", "V21")]));
            Assert.True((await verkoop.MaakDefinitief(wie, id, concept.Waarde)).IsGelukt);
        }

        using var stroom = new MemoryStream();
        using (var bestand = (await app.Dienst<MeeneemDienst>().Begin(wie, id)).Waarde!)
        {
            await bestand.Schrijf(stroom);
        }

        using var archief = new ZipArchive(new MemoryStream(stroom.ToArray()), ZipArchiveMode.Read);
        var pdfs = archief.Entries.Where(e => e.FullName.EndsWith(".pdf", StringComparison.Ordinal)).ToList();
        Assert.Equal(["2026-03-01", "2026-03-02", "2026-03-03", "2026-03-04", "2026-03-05"], pdfs.Select(p => p.Name[..10]));
        Assert.All(pdfs, p =>
        {
            using var s = p.Open();
            var begin = new byte[5];
            s.ReadExactly(begin);
            Assert.Equal("%PDF-"u8.ToArray(), begin);
        });
        Assert.Equal(5, archief.Entries.Count(e => e.FullName.StartsWith("Verkoopfacturen/2026/E-facturen/", StringComparison.Ordinal)));
    }
}
