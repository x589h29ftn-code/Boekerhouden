using System.Text.RegularExpressions;
using Boekerhouden.Administratie.Data;
using Boekerhouden.Administratie.Diensten;
using Boekerhouden.Boekhouding.Facturen;
using Boekerhouden.Boekhouding.Grootboek;
using Boekerhouden.Boekhouding.Regels;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace Boekerhouden.Administratie.Tests;

/// <summary>
/// Een fixture waarin een losse regel in het wijzigingslog (<see cref="AuditDienst.Log"/>, met een eigen verbinding) faalt
/// zodra <see cref="Gestopt"/> aan staat. Zo gaat het als het venster dichtgaat of het proces stopt vlak nadat een boeking is
/// opgeslagen: wat dan nog los zou worden gelogd, komt er nooit.
/// </summary>
public sealed class GestoptLogFixture : AdministratieFixture
{
    public bool Gestopt { get; set; }

    protected override void Diensten(IServiceCollection diensten) =>
        diensten.AddSingleton(d => new AuditDienst(new Fabriek(this, d.GetRequiredService<IDbContextFactory<AdministratieDbContext>>()), d.GetRequiredService<TimeProvider>()));

    private sealed class Fabriek(GestoptLogFixture fixture, IDbContextFactory<AdministratieDbContext> echt) : IDbContextFactory<AdministratieDbContext>
    {
        public AdministratieDbContext CreateDbContext() =>
            fixture.Gestopt ? throw new InvalidOperationException("Het proces is gestopt.") : echt.CreateDbContext();
    }
}

/// <summary>
/// Boeken en inlezen schrijven hun regel in het wijzigingslog in dezelfde transactie als de wijziging zelf: stopt het proces
/// direct daarna, dan staat er geen boeking zonder regel in het log.
/// </summary>
public sealed class WijzigingslogSamenTests(GestoptLogFixture app) : IClassFixture<GestoptLogFixture>
{
    private async Task<T> Gestopt<T>(Func<Task<T>> handeling)
    {
        app.Gestopt = true;
        try
        {
            return await handeling();
        }
        finally
        {
            app.Gestopt = false;
        }
    }

    private async Task<List<string>> Log(Guid id) =>
        [.. (await app.Dienst<AuditDienst>().Recent()).Where(r => r.AdministratieId == id).Select(r => r.Actie)];

    [Fact]
    public async Task Boeken_in_het_memoriaal_en_perioden_afsluiten_en_heropenen()
    {
        var wie = await app.Beheerder();
        var id = await app.Administratie("Samen Memoriaal B.V.");
        var grootboek = app.Dienst<GrootboekDienst>();
        var perioden = app.Dienst<PeriodeDienst>();

        var geboekt = await Gestopt(() => grootboek.Boek(wie, id, new Journaalpost("MEM", "2026-0001", new(2026, 1, 10), "Inbreng",
            [new Journaalregel("1100", 1000m), new Journaalregel("0500", -1000m)])));
        var rekening = await Gestopt(() => grootboek.VoegRekeningToe(wie, id, new RekeningInvoer("4399", "Overige kosten proef", Rekeningsoort.Resultaat, "WBedKanCea")));
        var afgesloten = await Gestopt(() => perioden.SluitAf(wie, id, new(2026, 1, 31)));
        var heropend = await Gestopt(() => perioden.Heropen(wie, id, null, "Correctie"));

        Assert.True(geboekt.IsGelukt, string.Join("; ", geboekt.Fouten));
        Assert.True(rekening.IsGelukt, string.Join("; ", rekening.Fouten));
        Assert.True(afgesloten.IsGelukt, string.Join("; ", afgesloten.Fouten));
        Assert.True(heropend.IsGelukt, string.Join("; ", heropend.Fouten));
        var log = await Log(id);
        Assert.Contains(AuditActies.Geboekt, log);
        Assert.Contains(AuditActies.RekeningToegevoegd, log);
        Assert.Contains(AuditActies.PeriodeAfgesloten, log);
        Assert.Contains(AuditActies.PeriodeHeropend, log);
    }

    [Fact]
    public async Task Een_afschrift_inlezen_een_mutatie_boeken_en_een_mutatie_verwijderen()
    {
        var wie = await app.Beheerder();
        var id = await app.Administratie("Samen Bank B.V.");
        var bank = app.Dienst<BankDienst>();

        var gelezen = await Gestopt(() => bank.Lees(wie, id, BankTests.Afschrift(), "ing.mt940"));
        Assert.True(gelezen.IsGelukt, string.Join("; ", gelezen.Fouten));
        var mutaties = await bank.Lijst(wie, id);
        Assert.True(mutaties.Count >= 2);
        var geboekt = await Gestopt(() => bank.OpRekening(wie, id, [mutaties[0].Id], "4300", null));
        var weg = await Gestopt(() => bank.Verwijder(wie, id, [mutaties[1].Id]));

        Assert.True(geboekt.IsGelukt, string.Join("; ", geboekt.Fouten));
        Assert.True(weg.IsGelukt, string.Join("; ", weg.Fouten));
        var log = await Log(id);
        Assert.Contains(AuditActies.AfschriftIngelezen, log);
        Assert.Contains(AuditActies.Geboekt, log);
        Assert.Contains(AuditActies.BankmutatiesVerwijderd, log);
    }

    [Fact]
    public async Task Een_inkoopfactuur_inlezen_en_boeken_met_de_hand_en_automatisch()
    {
        var wie = await app.Beheerder();
        var id = await app.Administratie("Samen Inkoop B.V.");
        var inkoop = app.Dienst<InkoopDienst>();

        var gelezen = await Gestopt(() => inkoop.Lees(wie, id, new MemoryStream(InkoopTests.Belnet()), "belnet.xml", null));
        Assert.NotNull(gelezen.DocumentId);
        var geboekt = await Gestopt(() => inkoop.Boek(wie, id, gelezen.DocumentId.Value, new Factuurinvoer(null,
            new NieuweRelatie("Belnet B.V.", "NL63TRIO0212345678", "NL123456782B01", null), "BN-2026-0411", new(2026, 4, 1), new(2026, 4, 15), "Abonnement",
            [new Factuurregel("Abonnement", "4310", "I21", 20.65m, 4.34m)])));
        Assert.True(geboekt.IsGelukt, string.Join("; ", geboekt.Fouten));

        // Een regel die de volgende factuur van Belnet meteen boekt.
        await using (var db = await app.Dienst<Toegang>().Open(wie, id, Recht.Boekhouden))
        {
            db.Regels.Add(new Automatiseringsregel { Id = Guid.NewGuid(), AdministratieId = id, Naam = "Belnet is telefoon", Rekeningnummer = "4310", BtwCode = "I21", Automatisch = true, Soort = Verwerkingssoort.Inkoopfactuur, NaamBevat = "Belnet", BedragVan = 10, BedragTot = 30 });
            await db.SaveChangesAsync();
        }

        var automatisch = await Gestopt(() => inkoop.Lees(wie, id, new MemoryStream(InkoopTests.Belnet("BN-2026-0511", "2026-05-01")), "belnet-mei.xml", null));

        Assert.True(automatisch.IsGeboekt, automatisch.Melding);
        var log = await Log(id);
        Assert.Contains(AuditActies.Geboekt, log);
        Assert.Contains(AuditActies.AutomatischGeboekt, log);
    }

    [Fact]
    public async Task Een_verkoopfactuur_definitief_maken()
    {
        var wie = await app.Beheerder();
        var id = await app.Administratie("Samen Verkoop B.V.");
        var inrichting = app.Dienst<InrichtingDienst>();
        var nu = await inrichting.Instellingen(wie, id);
        Assert.True((await inrichting.WijzigInstellingen(wie, id, nu with
        {
            BtwNummer = "NL123456782B01",
            KvkNummer = "12345678",
            Ibans = ["NL20INGB0001234567"],
            Contact = new Contactgegevens("Dorpsstraat 1", "1234 AB", "Ergens", null, "info@voorbeeld.test"),
        })).IsGelukt);
        var klant = await inrichting.VoegRelatieToe(wie, id, new RelatieInvoer("Klant B.V.", null, null, null, new Klantgegevens(true, "Laan 2", "5678 CD", "Elders")), null);
        var code = (await inrichting.Relaties(wie, id)).Single(r => r.Id == klant.Waarde).Code;
        var verkoop = app.Dienst<VerkoopDienst>();
        var concept = await Gestopt(() => verkoop.Bewaar(wie, id, null, new Verkoopinvoer(code, new(2026, 3, 1), new(2026, 3, 31), "Werk",
            [new Boekhouding.Verkoop.Verkoopregel("Advies", 1m, 100m, "8000", "V21")])));
        Assert.True(concept.IsGelukt, string.Join("; ", concept.Fouten));

        var definitief = await Gestopt(() => verkoop.MaakDefinitief(wie, id, concept.Waarde));

        Assert.True(definitief.IsGelukt, string.Join("; ", definitief.Fouten));
        Assert.Contains(AuditActies.VerkoopfactuurDefinitief, await Log(id));
    }

    /// <summary>
    /// In de diensten komt na het opslaan of de commit van een wijziging geen losse regel in het log meer: die hoort met
    /// <see cref="AuditDienst.Voeg"/> vóór het opslaan in dezelfde context.
    /// </summary>
    [Fact]
    public void Na_opslaan_of_commit_volgt_geen_losse_regel_in_het_log()
    {
        var map = Path.Combine(ViewerwisselTests.Repository(), "src", "Boekerhouden.Administratie", "Diensten");
        var opslaan = new Regex(@"\.(SaveChangesAsync|CommitAsync)\(", RegexOptions.CultureInvariant);
        var fouten = new List<string>();
        foreach (var bestand in Directory.EnumerateFiles(map, "*.cs"))
        {
            var regels = File.ReadAllLines(bestand);
            for (var i = 0; i < regels.Length; i++)
            {
                if (!opslaan.IsMatch(regels[i]))
                {
                    continue;
                }

                // De paar regels erna, tot de methode iets teruggeeft.
                for (var j = i + 1; j < Math.Min(regels.Length, i + 8) && !regels[j].TrimStart().StartsWith("return", StringComparison.Ordinal); j++)
                {
                    if (regels[j].Contains("audit.Log(", StringComparison.Ordinal))
                    {
                        fouten.Add($"{Path.GetFileName(bestand)}:{j + 1}");
                    }
                }
            }
        }

        Assert.Empty(fouten);
    }

    [Fact]
    public async Task Een_kopie_in_de_documentmap_komt_er_in_een_keer_en_een_achtergebleven_deel_gaat_weg()
    {
        var map = Path.Combine(Path.GetTempPath(), "boekerhouden-tests", Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(map);
        try
        {
            // Wat een eerdere ronde achterliet toen het proces stopte, en wat een andere ronde nu aan het schrijven is.
            var oud = Path.Combine(map, "~oud" + InkoopDienst.Deelextensie);
            await File.WriteAllBytesAsync(oud, [1, 2]);
            File.SetLastWriteTimeUtc(oud, DateTime.UtcNow.AddHours(-2));
            var bezig = Path.Combine(map, "~bezig" + InkoopDienst.Deelextensie);
            await File.WriteAllBytesAsync(bezig, [3]);
            var pad = Path.Combine(map, "2026-04-01 Belnet B.V. BN-1.pdf");

            var eerste = await InkoopDienst.SchrijfNieuw(pad, [10, 20, 30]);
            var zelfde = await InkoopDienst.SchrijfNieuw(pad, [10, 20, 30]);
            var ander = await InkoopDienst.SchrijfNieuw(pad, [40]);

            Assert.Equal(pad, eerste);
            Assert.Equal(pad, zelfde);
            Assert.Equal(Path.Combine(map, "2026-04-01 Belnet B.V. BN-1 (2).pdf"), ander);
            Assert.Equal([10, 20, 30], await File.ReadAllBytesAsync(pad));
            Assert.Equal([40], await File.ReadAllBytesAsync(ander));
            Assert.False(File.Exists(oud));
            Assert.True(File.Exists(bezig));
            Assert.Equal(
                ["2026-04-01 Belnet B.V. BN-1 (2).pdf", "2026-04-01 Belnet B.V. BN-1.pdf", "~bezig" + InkoopDienst.Deelextensie],
                Directory.EnumerateFiles(map).Select(Path.GetFileName).Order(StringComparer.Ordinal));
        }
        finally
        {
            Directory.Delete(map, recursive: true);
        }
    }
}
