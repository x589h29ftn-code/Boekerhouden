using Npgsql;

namespace Boekerhouden.Tests.Gedeeld;

/// <summary>Een eigen PostgreSQL-database per testklasse maken en weer opruimen.</summary>
internal static class Testdatabase
{
    public static async Task Maak(string server, string naam)
    {
        await using var verbinding = await Open(server);
        await Voer(verbinding, $"CREATE DATABASE \"{naam}\"");
    }

    /// <summary>
    /// Sluit de eigen verbindingen en gooit de database weg. Niet met <c>WITH (FORCE)</c>: is PostgreSQL net zelf de
    /// tabellen aan het bijhouden (autovacuum), dan weigert het dat aan een gewone rol, en keurt een geslaagde testronde
    /// zichzelf af. Zonder FORCE breekt PostgreSQL dat bijhouden zelf af en wacht het tot iedereen weg is.
    /// </summary>
    public static async Task RuimOp(string server, string naam)
    {
        NpgsqlConnection.ClearAllPools();
        await using var verbinding = await Open(server);
        await Voer(verbinding, $"SELECT pg_terminate_backend(pid) FROM pg_stat_activity WHERE datname = '{naam}' AND usename = current_user");
        await Voer(verbinding, $"DROP DATABASE IF EXISTS \"{naam}\"");
    }

    private static async Task<NpgsqlConnection> Open(string server)
    {
        var verbinding = new NpgsqlConnection(new NpgsqlConnectionStringBuilder(server) { Database = "postgres" }.ConnectionString);
        await verbinding.OpenAsync();
        return verbinding;
    }

    private static async Task Voer(NpgsqlConnection verbinding, string sql)
    {
        await using var opdracht = new NpgsqlCommand(sql, verbinding);
        await opdracht.ExecuteNonQueryAsync();
    }
}
