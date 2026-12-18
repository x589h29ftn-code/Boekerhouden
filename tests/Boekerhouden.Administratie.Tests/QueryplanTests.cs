using System.Collections.Concurrent;
using System.Data.Common;
using Boekerhouden.Administratie.Data;
using Boekerhouden.Administratie.Diensten;
using Boekerhouden.Boekhouding.Grootboek;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Diagnostics;
using Microsoft.Extensions.DependencyInjection;

namespace Boekerhouden.Administratie.Tests;

/// <summary>Het administratiepakket dat op SQLite van elke query ook het plan vastlegt (EXPLAIN QUERY PLAN).</summary>
public sealed class QueryplanFixture : AdministratieFixture
{
    public Planopname Opname { get; } = new();

    protected override void Diensten(IServiceCollection diensten)
    {
        if (IsSqlite)
        {
            diensten.ConfigureDbContext<SqliteAdministratieDbContext>(o => o.AddInterceptors(Opname), ServiceLifetime.Singleton);
        }
    }
}

/// <summary>Legt van elke SELECT het plan van SQLite vast, zolang <see cref="Aan"/> waar is.</summary>
public sealed class Planopname : DbCommandInterceptor
{
    private readonly ConcurrentQueue<(string Sql, IReadOnlyList<(long Id, long Ouder, string Stap)> Plan)> plannen = new();

    public bool Aan { get; set; }

    public IReadOnlyList<(string Sql, IReadOnlyList<(long Id, long Ouder, string Stap)> Plan)> Plannen => [.. plannen];

    public override InterceptionResult<DbDataReader> ReaderExecuting(DbCommand command, CommandEventData eventData, InterceptionResult<DbDataReader> result)
    {
        Leg(command);
        return result;
    }

    public override ValueTask<InterceptionResult<DbDataReader>> ReaderExecutingAsync(DbCommand command, CommandEventData eventData, InterceptionResult<DbDataReader> result,
        CancellationToken cancellationToken = default)
    {
        Leg(command);
        return ValueTask.FromResult(result);
    }

    private void Leg(DbCommand opdracht)
    {
        if (!Aan || !opdracht.CommandText.TrimStart().StartsWith("SELECT", StringComparison.OrdinalIgnoreCase))
        {
            return;
        }

        using var uitleg = opdracht.Connection!.CreateCommand();
        uitleg.Transaction = opdracht.Transaction;
        uitleg.CommandText = "EXPLAIN QUERY PLAN " + opdracht.CommandText;
        foreach (DbParameter p in opdracht.Parameters)
        {
            var kopie = uitleg.CreateParameter();
            kopie.ParameterName = p.ParameterName;
            kopie.Value = p.Value;
            uitleg.Parameters.Add(kopie);
        }

        var plan = new List<(long, long, string)>();
        using var lezer = uitleg.ExecuteReader();
        while (lezer.Read())
        {
            plan.Add((lezer.GetInt64(0), lezer.GetInt64(1), lezer.GetString(3)));
        }

        plannen.Enqueue((opdracht.CommandText, plan));
    }
}

/// <summary>
/// De sommen per rekening (saldi, aansluitingen, de bankstand, de beginbalans van de auditfile): de database telt op,
/// en op SQLite met een plan dat niet voor elke boeking alle regels van een rekening doorloopt. Zonder statistieken
/// (de Windows-app draait geen ANALYZE) koos SQLite bij een join met één rekening en een datum dat plan: 10.000
/// bankboekingen kostten zo 28 seconden bij het openen van een mutatie en 30 bij de aansluitingen.
/// </summary>
public sealed class QueryplanTests(QueryplanFixture app) : IClassFixture<QueryplanFixture>
{
    private static readonly IReadOnlyList<Widgetkeuze> Alles = [.. Enum.GetValues<Widget>().Select(w => new Widgetkeuze(w))];

    /// <summary>
    /// Een plan waarin binnen één lus eerst de boekingen (via hun eigen index) en dáárbinnen de regels van een rekening
    /// of een kostenplaats worden doorlopen (elke index op de regels behalve die op de boeking zelf): per boeking alle
    /// regels van die rekening of kostenplaats.
    /// </summary>
    private static bool PerBoekingAlleRegels(IReadOnlyList<(long Id, long Ouder, string Stap)> plan) =>
        plan.Where(s => s.Stap.StartsWith("SCAN ", StringComparison.Ordinal) || s.Stap.StartsWith("SEARCH ", StringComparison.Ordinal))
            .GroupBy(s => s.Ouder)
            .Any(lus => lus.SkipWhile(s => !s.Stap.Contains("_Boekingen_", StringComparison.Ordinal))
                .Any(s => s.Stap.Contains("IX_Boekingsregels_AdministratieId_", StringComparison.Ordinal)));

    private void GeenPlanPerBoekingAlleRegels()
    {
        Assert.NotEmpty(app.Opname.Plannen);
        var fout = app.Opname.Plannen.Where(p => PerBoekingAlleRegels(p.Plan))
            .Select(p => p.Sql + "\n" + string.Join("\n", p.Plan.Select(s => $"  {s.Ouder}/{s.Id} {s.Stap}"))).ToList();
        Assert.True(fout.Count == 0, string.Join("\n\n", fout));
    }

    [Fact]
    public async Task Saldi_aansluitingen_bankstand_en_auditfile_lopen_nooit_per_boeking_alle_regels_van_een_rekening_door()
    {
        var wie = await app.Beheerder();
        var id = await app.Administratie("Queryplan B.V.");
        var grootboek = app.Dienst<GrootboekDienst>();
        Assert.True((await grootboek.Boek(wie, id, new Journaalpost("MEM", "2025-0001", new(2025, 12, 31), "Beginbalans",
            [new Journaalregel("1100", 5000m), new Journaalregel("1510", -500m), new Journaalregel("0500", -4500m)]))).IsGelukt);
        var bank = app.Dienst<BankDienst>();
        Assert.True((await bank.Lees(wie, id, BankTests.Afschrift(), "ing.mt940")).IsGelukt);
        var mutatie = (await bank.Lijst(wie, id))[0];

        app.Opname.Aan = true;
        try
        {
            await app.Dienst<DashboardDienst>().Laad(wie, id, Alles);
            await app.Dienst<AansluitingDienst>().Aansluitingen(wie, id);
            await bank.Stand(wie, id);
            Assert.NotNull(await bank.Verwerking(wie, id, mutatie.Id));
            await app.Dienst<KantooroverzichtDienst>().Stand(wie);
            await app.Dienst<AuditfileDienst>().Maak(wie, id, 2026);
        }
        finally
        {
            app.Opname.Aan = false;
        }

        if (!AdministratieFixture.IsSqlite)
        {
            return; // PostgreSQL kiest met zijn statistieken; het plan vastleggen kan alleen op SQLite.
        }

        GeenPlanPerBoekingAlleRegels();
    }

    [Fact]
    public async Task Kostenplaatsen_grootboekkaart_en_overzichten_lopen_nooit_per_boeking_alle_regels_door()
    {
        var wie = await app.Beheerder();
        var id = await app.Administratie("Queryplan kostenplaats B.V.");
        await app.Kostenplaatsen(wie, id, true);
        Assert.True((await app.Dienst<KostenplaatsDienst>().VoegToe(wie, id, "AUTO1", "Auto")).IsGelukt);
        var grootboek = app.Dienst<GrootboekDienst>();
        Assert.True((await grootboek.Boek(wie, id, new Journaalpost("MEM", "2026-0001", new(2026, 3, 31), "Brandstof",
            [new Journaalregel("4300", 100m, Kostenplaats: "AUTO1"), new Journaalregel("1100", -100m)]))).IsGelukt);
        var (van, tot) = (new DateOnly(2026, 1, 1), new DateOnly(2026, 12, 31));

        app.Opname.Aan = true;
        try
        {
            var kostenplaatsen = app.Dienst<KostenplaatsDienst>();
            Assert.Single(await kostenplaatsen.Boekingen(wie, id, "AUTO1", van, tot));
            await kostenplaatsen.Overzicht(wie, id, van, tot);
            await grootboek.Kaart(wie, id, "1100", van, tot);
            await grootboek.Maandoverzicht(wie, id, van, tot);
            await grootboek.Kolommenbalans(wie, id, 2026);
            await app.Dienst<OpenpostenDienst>().CrediteurenExcel(wie, id, tot);
            await app.Dienst<ActivaDienst>().Activastaat(wie, id, 2026);
        }
        finally
        {
            app.Opname.Aan = false;
        }

        if (!AdministratieFixture.IsSqlite)
        {
            return;
        }

        GeenPlanPerBoekingAlleRegels();
    }
}
