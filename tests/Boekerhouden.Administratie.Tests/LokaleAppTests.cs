using Boekerhouden.Administratie.Data;
using Boekerhouden.Administratie.Diensten;
using Boekerhouden.Administratie.Identiteit;
using Boekerhouden.Administratie.Lokaal;
using Boekerhouden.Boekhouding.Grootboek;
using Boekerhouden.Boekhouding.Regels;
using Boekerhouden.Documenten;
using Microsoft.AspNetCore.Components.Authorization;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore.Diagnostics;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Xunit.Abstractions;

namespace Boekerhouden.Administratie.Tests;

/// <summary>
/// De Windows-app zonder venster: dezelfde diensten als in het venster, met een SQLite-bestand en de lokale gebruiker,
/// zonder inloggen en zonder server.
/// </summary>
public sealed class LokaleAppTests(ITestOutputHelper uitvoer) : IAsyncLifetime
{
    private readonly string map = Path.Combine(Path.GetTempPath(), "lokale-app-" + Guid.NewGuid().ToString("N"));
    private ServiceProvider? diensten;

    public async Task InitializeAsync()
    {
        diensten = Bouw();
        await LokaleApp.Start(diensten, "Piet Proef");
    }

    public async Task DisposeAsync()
    {
        if (diensten is not null)
        {
            await diensten.DisposeAsync();
        }

        SqliteConnection.ClearAllPools();
        Directory.Delete(map, recursive: true);
    }

    [Fact]
    public async Task Proefgegevens_voor_de_stresstest_van_de_Windows_app()
    {
        var wie = diensten!.GetRequiredService<LokaleSessie>().Gebruiker.AlsUitvoerder();

        var uitkomst = await Proefgegevens.Vul(diensten!, wie, Proefomvang.Klein, 2026);

        Assert.Equal((1 + 3 * 3, 12, 3), (uitkomst.Boekingen, uitkomst.Mutaties, uitkomst.Facturen));
        Assert.Equal(4, uitkomst.Tijden.Count);
        var grootboek = diensten!.GetRequiredService<GrootboekDienst>();
        Assert.Equal(1234.56m, (await grootboek.Proefbalans(wie, uitkomst.Administratie, 2025)).Regels.Single(r => r.Rekening.Nummer == "0500").Saldo * -1);
        Assert.Equal(-1234.56m, (await grootboek.Kaart(wie, uitkomst.Administratie, "0500", new(2026, 1, 1), new(2026, 12, 31))).Beginsaldo);
        Assert.Empty(await grootboek.ControleerKeten(wie, uitkomst.Administratie));
        var bank = diensten!.GetRequiredService<BankDienst>();
        Assert.Equal(12, (await bank.Lijst(wie, uitkomst.Administratie, ookGeboekt: true)).Count);
        Assert.Equal(Proefgegevens.EigenIban, Assert.Single(await bank.Stand(wie, uitkomst.Administratie)).Iban);
        Assert.Equal(3, (await diensten!.GetRequiredService<InkoopDienst>().Lijst(wie, uitkomst.Administratie)).Count);
    }

    /// <summary>De volle proef van de Windows-app (twee jaar, honderden mutaties) op SQLite, met de tijden; alleen met BOEKERHOUDEN_STRESS.</summary>
    [StressFact]
    public async Task Volle_proef_van_de_Windows_app_op_SQLite()
    {
        var wie = diensten!.GetRequiredService<LokaleSessie>().Gebruiker.AlsUitvoerder();
        var uitkomst = await Proefgegevens.Vul(diensten!, wie, new Proefomvang(), 2026);
        foreach (var (stap, ms) in uitkomst.Tijden)
        {
            uitvoer.WriteLine($"{stap}: {ms} ms");
        }

        Assert.Empty(await diensten!.GetRequiredService<GrootboekDienst>().ControleerKeten(wie, uitkomst.Administratie));
    }

    [Fact]
    public async Task Lokale_gebruiker_is_meteen_ingelogd_als_beheerder_en_kantoor()
    {
        var gebruiker = (await Status()).User;

        Assert.True(gebruiker.Identity?.IsAuthenticated);
        Assert.True(gebruiker.IsInRole(Rollen.Beheerder));
        Assert.True(gebruiker.IsInRole(Rollen.Kantoor));
        Assert.Equal("Piet Proef", gebruiker.AlsUitvoerder().Naam);
        Assert.True(File.Exists(Path.Combine(map, LokaleApp.Bestandsnaam)));

        // Opnieuw starten (zelfde bestand): dezelfde gebruiker, geen tweede.
        await using var opnieuw = Bouw();
        await LokaleApp.Start(opnieuw, "Piet Proef");
        Assert.Single(await opnieuw.GetRequiredService<GebruikerDienst>().Lijst());
        Assert.True(opnieuw.GetRequiredService<Werkomgeving>().Lokaal);

        // Wat de gebruiker uploadt, is van hem zelf: geen virusscanner (dus ook geen valse meldingen).
        Assert.Empty(opnieuw.GetServices<IVirusscanner>());
    }

    [Fact]
    public async Task Alles_downloaden_naar_een_bestand_op_deze_pc()
    {
        var wie = (await Status()).User.AlsUitvoerder();
        var id = (await diensten!.GetRequiredService<AdministratieDienst>().Maak(new AdministratieInvoer("Mee B.V.", Ondernemingsvorm.BV, null, null), wie)).Waarde;
        Assert.True((await diensten!.GetRequiredService<GrootboekDienst>().Boek(wie, id, new("MEM", "2026-0001", new(2026, 1, 1), "Beginbalans", [new("1100", 10m), new("0500", -10m)]))).IsGelukt);
        var meenemen = diensten!.GetRequiredService<MeeneemDienst>();
        var pad = Path.Combine(map, "mee.zip");

        // Op één pc met één gebruiker geldt geen grens per uur.
        for (var n = 0; n <= MeeneemDienst.MaximumPerUur; n++)
        {
            Assert.True((await meenemen.NaarBestand(wie, id, pad)).IsGelukt);
        }

        using var zip = System.IO.Compression.ZipFile.OpenRead(pad);
        Assert.Contains(zip.Entries, e => e.FullName == MeeneemDienst.Leesmij);
        Assert.Contains(zip.Entries, e => e.FullName.StartsWith("Auditfiles/", StringComparison.Ordinal));
        Assert.False(File.Exists(pad + ".deel"));
    }

    [Fact]
    public async Task Boekhouden_zonder_inloggen()
    {
        var wie = (await Status()).User.AlsUitvoerder();
        var diensten = this.diensten!;
        var administratie = await diensten.GetRequiredService<AdministratieDienst>().Maak(new AdministratieInvoer("Proef B.V.", Ondernemingsvorm.BV, null, null), wie);
        Assert.True(administratie.IsGelukt, string.Join("; ", administratie.Fouten));
        var id = administratie.Waarde;

        var grootboek = diensten.GetRequiredService<GrootboekDienst>();
        Assert.True((await grootboek.Boek(wie, id, new("MEM", "2026-0001", new(2026, 1, 1), "Beginbalans", [new("1100", 1234.56m), new("0500", -1234.56m)]))).IsGelukt);
        Assert.Equal(1234.56m, (await grootboek.Kaart(wie, id, "1100", new(2026, 1, 1), new(2026, 12, 31))).Eindsaldo);

        Assert.True((await diensten.GetRequiredService<KantoorDienst>().Wijzig(wie, Verwerkingsinstellingen.Standaard with { Drempel = 3 })).IsGelukt);

        var inkoop = diensten.GetRequiredService<InkoopDienst>();
        var gelezen = await inkoop.Lees(wie, id, new MemoryStream(InkoopTests.Belnet()), "belnet.xml", null);
        Assert.Equal(Documentstatus.TeVerwerken, gelezen.Status);
        var herkend = (await inkoop.Verwerking(wie, id, gelezen.DocumentId!.Value))!.Herkend!;
        Assert.True((await inkoop.Boek(wie, id, gelezen.DocumentId.Value, new Factuurinvoer(null, new("Belnet B.V.", herkend.Iban, herkend.BtwNummer, null), "BN-2026-0411",
            new(2026, 4, 1), new(2026, 4, 15), "Telefoon #maand", [new("", "4310", "I21", 20.65m, 4.34m)]))).IsGelukt);

        // IBAN van een relatie wijzigen: zonder wachtwoord (er is er geen), wel in het log.
        var inrichting = diensten.GetRequiredService<InrichtingDienst>();
        var relatie = (await inrichting.Relaties(wie, id)).Single();
        Assert.True((await inrichting.ZetIbans(wie, id, relatie.Id, ["NL20INGB0001234567"], "")).IsGelukt);
        Assert.Contains(await diensten.GetRequiredService<AuditDienst>().Recent(), r => r.Actie == AuditActies.IbanGewijzigd && r.Gebruiker == "Piet Proef");
    }

    [Fact]
    public async Task Opnieuw_starten_zonder_nieuwe_migraties_migreert_niet()
    {
        // De eerste start (InitializeAsync) maakte de database; nu staat er niets open. Migreren zou toch het slot nemen
        // en het hele model met de migraties vergelijken: dat hoort bij een start niet te gebeuren.
        var log = new Logvanger();
        await using var opnieuw = Bouw(s => s.AddLogging(l => l.SetMinimumLevel(LogLevel.Trace).AddProvider(log)));

        await LokaleApp.Start(opnieuw, "Piet Proef");

        Assert.Contains(log.Gebeurtenissen, g => g.Id == RelationalEventId.CommandExecuted.Id);
        Assert.DoesNotContain(log.Gebeurtenissen, g => g.Id == RelationalEventId.MigrateUsingConnection.Id || g.Id == RelationalEventId.MigrationsNotApplied.Id);
        Assert.Single(await opnieuw.GetRequiredService<GebruikerDienst>().Lijst());
    }

    [Fact]
    public async Task Het_leesproces_start_pas_bij_het_eerste_document()
    {
        // De diensten die het gebruiken zijn er, maar er draait nog niets (dat kost tijd en geheugen bij elke start, ook als
        // er die dag geen document komt).
        Assert.True(PaddleOcr.ModellenAanwezig());
        var eigen = Bouw();
        _ = eigen.GetRequiredService<InkoopDienst>();
        _ = eigen.GetRequiredService<StapelDienst>();
        var lezer = Assert.IsType<Leesproces>(Assert.Single(eigen.GetServices<IDocumentlezer>()));
        Assert.True(lezer.KanOcr);
        Assert.Null(lezer.Afscherming);

        // De container ruimt hem op, met de processen die klaarstaan.
        await eigen.DisposeAsync();
        await Assert.ThrowsAsync<ObjectDisposedException>(() => lezer.Lees("%PDF-"u8.ToArray()));
    }

    private ServiceProvider Bouw(Action<IServiceCollection>? extra = null)
    {
        var services = new ServiceCollection();
        LokaleApp.ConfigureerDiensten(services, map);
        extra?.Invoke(services);
        return services.BuildServiceProvider();
    }

    /// <summary>Wat er gelogd wordt (de gebeurtenissen van EF Core).</summary>
    private sealed class Logvanger : ILoggerProvider
    {
        public System.Collections.Concurrent.ConcurrentQueue<EventId> Gebeurtenissen { get; } = new();

        public ILogger CreateLogger(string categoryName) => new Logger(this);

        public void Dispose()
        {
        }

        private sealed class Logger(Logvanger vanger) : ILogger
        {
            public IDisposable? BeginScope<TState>(TState state)
                where TState : notnull => null;

            public bool IsEnabled(LogLevel logLevel) => true;

            public void Log<TState>(LogLevel logLevel, EventId eventId, TState state, Exception? exception, Func<TState, Exception?, string> formatter) =>
                vanger.Gebeurtenissen.Enqueue(eventId);
        }
    }

    private async Task<AuthenticationState> Status()
    {
        await using var scope = diensten!.CreateAsyncScope();
        return await scope.ServiceProvider.GetRequiredService<AuthenticationStateProvider>().GetAuthenticationStateAsync();
    }
}
