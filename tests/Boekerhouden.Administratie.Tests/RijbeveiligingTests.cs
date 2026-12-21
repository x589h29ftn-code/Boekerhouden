using Boekerhouden.Administratie.Data;
using Boekerhouden.Administratie.Diensten;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace Boekerhouden.Administratie.Tests;

/// <summary>
/// Row Level Security in PostgreSQL, het tweede slot naast de query filters (beveiliging §4.2, §4.14): wat de code
/// vergeet (een filter, of SQL buiten EF om), houdt de database tegen. Alleen PostgreSQL; de Windows-app op SQLite heeft
/// geen RLS. De testrol mag geen superuser zijn: die omzeilt de regels (de CI gebruikt daarom een gewone rol).
/// </summary>
public sealed class RijbeveiligingTests(AdministratieFixture app) : IClassFixture<AdministratieFixture>
{
    [Fact]
    public async Task De_testrol_omzeilt_de_regels_niet()
    {
        if (AdministratieFixture.IsSqlite)
        {
            return;
        }

        var rol = await app.LeesSqlZonderOpgave<bool>("SELECT (rolsuper OR rolbypassrls) AS \"Value\" FROM pg_roles WHERE rolname = current_user");

        Assert.False(Assert.Single(rol), "De testrol is superuser of BYPASSRLS: dan test de rijbeveiliging niets. Gebruik een gewone rol (BOEKERHOUDEN_TEST_DB).");
    }

    [Fact]
    public async Task Elke_tabel_met_een_administratie_heeft_de_regel_ook_voor_de_eigenaar()
    {
        if (AdministratieFixture.IsSqlite)
        {
            return;
        }

        var uitgezonderd = string.Join(", ", Rijbeveiligingsregels.Uitgezonderd.Select(u => $"'{u}'"));
        var zonder = await app.LeesSqlZonderOpgave<string>($"""
            SELECT c.relname AS "Value"
            FROM pg_class c
            JOIN pg_namespace n ON n.oid = c.relnamespace AND n.nspname = current_schema()
            JOIN information_schema.columns k ON k.table_schema = n.nspname AND k.table_name = c.relname AND k.column_name = 'AdministratieId'
            WHERE c.relkind = 'r' AND c.relname NOT IN ({uitgezonderd})
              AND NOT (c.relrowsecurity AND c.relforcerowsecurity
                       AND EXISTS (SELECT 1 FROM pg_policies p WHERE p.schemaname = n.nspname AND p.tablename = c.relname AND p.policyname = 'per_administratie'))
            """);
        var met = await app.LeesSqlZonderOpgave<int>("SELECT count(*)::int AS \"Value\" FROM pg_policies WHERE schemaname = current_schema() AND policyname = 'per_administratie'");

        Assert.Empty(zonder);
        Assert.True(met[0] >= 30, $"Maar {met[0]} tabellen met de regel.");
    }

    [Fact]
    public async Task Zonder_opgave_ziet_de_database_niets_en_met_opgave_alleen_die_administratie()
    {
        if (AdministratieFixture.IsSqlite)
        {
            return;
        }

        var (a, b) = await TweeAdministraties();

        // SQL buiten EF om, zonder opgave: niets, ook al staan er boekingen.
        Assert.Equal(0, Assert.Single(await app.LeesSqlZonderOpgave<int>("SELECT count(*)::int AS \"Value\" FROM \"Boekingen\"")));

        // Een context van A met een "vergeten" filter: alleen A.
        await using var db = await Fabriek().CreateDbContextAsync();
        db.Geopend = a;
        var gezien = await db.Boekingen.IgnoreQueryFilters().Select(x => x.AdministratieId).Distinct().ToListAsync();
        var rauw = await db.Database.SqlQueryRaw<Guid>("SELECT DISTINCT \"AdministratieId\" AS \"Value\" FROM \"Boekingsregels\"").ToListAsync();

        Assert.Equal([a], gezien);
        Assert.Equal([a], rauw);
        Assert.DoesNotContain(b, gezien);
    }

    [Fact]
    public async Task Het_overzicht_ziet_alleen_zijn_eigen_administraties()
    {
        if (AdministratieFixture.IsSqlite)
        {
            return;
        }

        var (a, b) = await TweeAdministraties();
        await using var db = await Fabriek().CreateDbContextAsync();
        db.Overzicht = [b];

        var gezien = await db.Boekingen.IgnoreQueryFilters().Select(x => x.AdministratieId).Distinct().ToListAsync();

        Assert.Equal([b], gezien);
        Assert.DoesNotContain(a, gezien);
    }

    [Fact]
    public async Task Schrijven_in_een_andere_administratie_weigert_de_database()
    {
        if (AdministratieFixture.IsSqlite)
        {
            return;
        }

        var (a, b) = await TweeAdministraties();
        await using var db = await Fabriek().CreateDbContextAsync();
        db.Geopend = a;

        // Buiten de controle van de context om (rauwe SQL): een rekening in B aanmaken met A geopend.
        var fout = await Assert.ThrowsAnyAsync<System.Data.Common.DbException>(() => db.Database.ExecuteSqlAsync(
            $"""INSERT INTO "Kostenplaatsen" ("Id", "AdministratieId", "Code", "Naam", "Afgesloten") VALUES ({Guid.NewGuid()}, {b}, 'X', 'Ingeslopen', false)"""));

        Assert.Contains("row-level security", fout.Message, StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public async Task Bij_een_volgende_opdracht_op_dezelfde_verbinding_geldt_de_nieuwe_administratie()
    {
        if (AdministratieFixture.IsSqlite)
        {
            return;
        }

        var (a, b) = await TweeAdministraties();
        await using var db = await Fabriek().CreateDbContextAsync();
        await db.Database.OpenConnectionAsync();
        db.Geopend = a;
        var eerst = await db.Boekingen.IgnoreQueryFilters().Select(x => x.AdministratieId).Distinct().ToListAsync();
        db.Geopend = b;
        var daarna = await db.Boekingen.IgnoreQueryFilters().Select(x => x.AdministratieId).Distinct().ToListAsync();

        Assert.Equal([a], eerst);
        Assert.Equal([b], daarna);
    }

    [Fact]
    public async Task Na_een_teruggedraaide_transactie_geldt_de_opgave_gewoon_weer()
    {
        if (AdministratieFixture.IsSqlite)
        {
            return;
        }

        var (a, _) = await TweeAdministraties();
        await using var db = await Fabriek().CreateDbContextAsync();
        await db.Database.OpenConnectionAsync();
        await using (var transactie = await db.Database.BeginTransactionAsync())
        {
            // De opgave komt binnen de transactie, en PostgreSQL draait hem met de transactie terug.
            db.Geopend = a;
            Assert.NotEmpty(await db.Boekingen.ToListAsync());
            await transactie.RollbackAsync();
        }

        Assert.NotEmpty(await db.Boekingen.AsNoTracking().ToListAsync());

        await using var tweede = await db.Database.BeginTransactionAsync();
        await tweede.CreateSavepointAsync("voor");
        db.Geopend = null;
        Assert.Empty(await db.Boekingen.IgnoreQueryFilters().AsNoTracking().ToListAsync());
        db.Geopend = a;
        await tweede.RollbackToSavepointAsync("voor");
        Assert.NotEmpty(await db.Boekingen.AsNoTracking().ToListAsync());
    }

    [Fact]
    public async Task Een_migratie_die_gegevens_bijwerkt_raakt_de_rijen_alleen_als_systeemtaak()
    {
        if (AdministratieFixture.IsSqlite)
        {
            return;
        }

        await TweeAdministraties();
        const string bijwerken = "UPDATE \"Rekeningen\" SET \"Naam\" = \"Naam\"";
        await using var db = await Fabriek().CreateDbContextAsync();
        Assert.Equal(0, await db.Database.ExecuteSqlRawAsync(bijwerken));

        db.Systeemtaak = true;
        Assert.True(await db.Database.ExecuteSqlRawAsync(bijwerken) > 0);

        // Na het migreren staat de systeemtaak weer uit.
        await Opstart.Migreer(db);
        Assert.False(db.Systeemtaak);
        Assert.Equal(0, await db.Database.ExecuteSqlRawAsync(bijwerken));
    }

    private IDbContextFactory<AdministratieDbContext> Fabriek() => app.Services.GetRequiredService<IDbContextFactory<AdministratieDbContext>>();

    private async Task<(Guid A, Guid B)> TweeAdministraties()
    {
        var wie = await app.Beheerder();
        var a = await app.Administratie("Rij A B.V.");
        var b = await app.Administratie("Rij B B.V.");
        var grootboek = app.Dienst<GrootboekDienst>();
        foreach (var id in new[] { a, b })
        {
            var uitkomst = await grootboek.Boek(wie, id, new Boekhouding.Grootboek.Journaalpost(
                "MEM", "2026-0001", new DateOnly(2026, 1, 1), "Proef", [new("1100", 10m), new("0500", -10m)]));
            Assert.True(uitkomst.IsGelukt, string.Join("; ", uitkomst.Fouten));
        }

        return (a, b);
    }
}
