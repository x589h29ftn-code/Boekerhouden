using System.Data.Common;
using System.Runtime.CompilerServices;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Diagnostics;

namespace Boekerhouden.Administratie.Data;

/// <summary>
/// Row Level Security in PostgreSQL, het tweede slot naast de query filters (beveiliging §4.2, §4.14). Op elke tabel met
/// gegevens van een administratie staat een regel die alleen de rijen toelaat van de administratie die de verbinding
/// heeft opgegeven (<c>app.administratie</c>), van een lijst (<c>app.administraties</c>, het kantooroverzicht), of alles
/// voor een uitdrukkelijk gemarkeerde systeemtaak (<c>app.systeem</c>). Een vergeten filter, een fout in een query of
/// SQL buiten EF om geeft dan nog steeds geen gegevens van een andere administratie.
/// <para>
/// Deze interceptor geeft de context door aan de database: bij elke verbinding opnieuw (een verbinding uit de pool kan
/// van een ander verzoek komen) en vóór elke opdracht als de context intussen een andere administratie opende. Zonder
/// opgave ziet een verbinding geen enkele rij (fail closed). In SQLite (de Windows-app) is er geen RLS; daar is één
/// kantoor de enige gebruiker van het bestand.
/// </para>
/// <para>
/// Waar dit niet tegen helpt: wie zelf SQL kan uitvoeren (een SQL-injectie, of code in het webproces), kan met
/// <c>set_config</c> ook de opgave veranderen. RLS vangt fouten in onze eigen code op, geen aanvaller met een eigen
/// SQL-opdracht; daartegen helpen alleen parameters (EF Core) en documenten lezen in een apart proces.
/// </para>
/// </summary>
public sealed class Rijbeveiliging : DbConnectionInterceptor, IDbCommandInterceptor, IDbTransactionInterceptor
{
    public const string Instelling = "app.administratie";
    public const string Lijst = "app.administraties";
    public const string Systeemtaak = "app.systeem";

    /// <summary>Wat er op een (open) verbinding is opgegeven; weg zodra de verbinding sluit of opnieuw opent.</summary>
    private static readonly ConditionalWeakTable<DbConnection, string> Opgegeven = [];

    public override void ConnectionOpened(DbConnection connection, ConnectionEndEventData eventData)
    {
        ArgumentNullException.ThrowIfNull(connection);
        ArgumentNullException.ThrowIfNull(eventData);
        Geef(connection, Bereik(eventData.Context));
    }

    public override async Task ConnectionOpenedAsync(DbConnection connection, ConnectionEndEventData eventData, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(connection);
        ArgumentNullException.ThrowIfNull(eventData);
        await GeefAsync(connection, Bereik(eventData.Context), cancellationToken);
    }

    public override InterceptionResult ConnectionClosing(DbConnection connection, ConnectionEventData eventData, InterceptionResult result)
    {
        ArgumentNullException.ThrowIfNull(connection);
        Opgegeven.Remove(connection);
        return result;
    }

    public override ValueTask<InterceptionResult> ConnectionClosingAsync(DbConnection connection, ConnectionEventData eventData, InterceptionResult result)
    {
        ArgumentNullException.ThrowIfNull(connection);
        Opgegeven.Remove(connection);
        return ValueTask.FromResult(result);
    }

    // Een teruggedraaide transactie draait ook set_config terug. Dan niet meer uitgaan van wat we eerder opgaven, maar bij
    // de volgende opdracht opnieuw opgeven.
    public void TransactionRolledBack(DbTransaction transaction, TransactionEndEventData eventData) => Vergeet(eventData);

    public Task TransactionRolledBackAsync(DbTransaction transaction, TransactionEndEventData eventData, CancellationToken cancellationToken = default)
    {
        Vergeet(eventData);
        return Task.CompletedTask;
    }

    public void RolledBackToSavepoint(DbTransaction transaction, TransactionEventData eventData) => Vergeet(eventData);

    public Task RolledBackToSavepointAsync(DbTransaction transaction, TransactionEventData eventData, CancellationToken cancellationToken = default)
    {
        Vergeet(eventData);
        return Task.CompletedTask;
    }

    public InterceptionResult<DbDataReader> ReaderExecuting(DbCommand command, CommandEventData eventData, InterceptionResult<DbDataReader> result)
    {
        Bij(command, eventData);
        return result;
    }

    public InterceptionResult<int> NonQueryExecuting(DbCommand command, CommandEventData eventData, InterceptionResult<int> result)
    {
        Bij(command, eventData);
        return result;
    }

    public InterceptionResult<object> ScalarExecuting(DbCommand command, CommandEventData eventData, InterceptionResult<object> result)
    {
        Bij(command, eventData);
        return result;
    }

    public async ValueTask<InterceptionResult<DbDataReader>> ReaderExecutingAsync(DbCommand command, CommandEventData eventData, InterceptionResult<DbDataReader> result, CancellationToken cancellationToken = default)
    {
        await BijAsync(command, eventData, cancellationToken);
        return result;
    }

    public async ValueTask<InterceptionResult<int>> NonQueryExecutingAsync(DbCommand command, CommandEventData eventData, InterceptionResult<int> result, CancellationToken cancellationToken = default)
    {
        await BijAsync(command, eventData, cancellationToken);
        return result;
    }

    public async ValueTask<InterceptionResult<object>> ScalarExecutingAsync(DbCommand command, CommandEventData eventData, InterceptionResult<object> result, CancellationToken cancellationToken = default)
    {
        await BijAsync(command, eventData, cancellationToken);
        return result;
    }

    private static void Vergeet(TransactionEventData eventData)
    {
        ArgumentNullException.ThrowIfNull(eventData);
        if (eventData.Context?.Database.GetDbConnection() is { } verbinding)
        {
            Opgegeven.Remove(verbinding);
        }
    }

    /// <summary>"administratie|lijst|systeem", zoals het naar de database gaat.</summary>
    internal static (string Administratie, string Lijst, string Systeem) Waarden(AdministratieDbContext? db) =>
        db is null
            ? ("", "", "")
            : (db.Geopend?.ToString() ?? "", db.Overzicht is { } lijst ? string.Join(',', lijst) : "", db.Systeemtaak ? "aan" : "");

    private static string Bereik(DbContext? context)
    {
        var (administratie, lijst, systeem) = Waarden(context as AdministratieDbContext);
        return $"{administratie}|{lijst}|{systeem}";
    }

    private static void Bij(DbCommand command, CommandEventData eventData)
    {
        if (command.Connection is { } verbinding && Nodig(verbinding, Bereik(eventData.Context)) is { } bereik)
        {
            Geef(verbinding, bereik, command.Transaction);
        }
    }

    private static async Task BijAsync(DbCommand command, CommandEventData eventData, CancellationToken stoppen)
    {
        if (command.Connection is { } verbinding && Nodig(verbinding, Bereik(eventData.Context)) is { } bereik)
        {
            await GeefAsync(verbinding, bereik, stoppen, command.Transaction);
        }
    }

    private static string? Nodig(DbConnection verbinding, string bereik) =>
        Opgegeven.TryGetValue(verbinding, out var nu) && nu == bereik ? null : bereik;

    private static void Geef(DbConnection verbinding, string bereik, DbTransaction? transactie = null)
    {
        using var opdracht = Opdracht(verbinding, bereik, transactie);
        opdracht.ExecuteNonQuery();
        Opgegeven.AddOrUpdate(verbinding, bereik);
    }

    private static async Task GeefAsync(DbConnection verbinding, string bereik, CancellationToken stoppen, DbTransaction? transactie = null)
    {
        await using var opdracht = Opdracht(verbinding, bereik, transactie);
        await opdracht.ExecuteNonQueryAsync(stoppen);
        Opgegeven.AddOrUpdate(verbinding, bereik);
    }

    /// <summary>De drie instellingen voor de hele sessie (niet per transactie: EF werkt meestal zonder transactie).</summary>
    private static DbCommand Opdracht(DbConnection verbinding, string bereik, DbTransaction? transactie)
    {
        var delen = bereik.Split('|');
        var opdracht = verbinding.CreateCommand();
        opdracht.Transaction = transactie;
        opdracht.CommandText = $"SELECT set_config('{Instelling}', @a, false), set_config('{Lijst}', @l, false), set_config('{Systeemtaak}', @s, false)";
        Parameter(opdracht, "a", delen[0]);
        Parameter(opdracht, "l", delen[1]);
        Parameter(opdracht, "s", delen[2]);
        return opdracht;
    }

    private static void Parameter(DbCommand opdracht, string naam, string waarde)
    {
        var parameter = opdracht.CreateParameter();
        parameter.ParameterName = naam;
        parameter.Value = waarde;
        opdracht.Parameters.Add(parameter);
    }
}
