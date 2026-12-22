using Boekerhouden.Tests.Gedeeld;
using Npgsql;

namespace Boekerhouden.Server.Tests;

public sealed class TestdatabaseTests
{
    [Fact]
    public async Task Opruimen_lukt_ook_als_er_nog_een_verbinding_openstaat()
    {
        var server = Environment.GetEnvironmentVariable("BOEKERHOUDEN_TEST_DB") ?? "Host=localhost;Username=boekerhouden;Password=boekerhouden-dev";
        var naam = $"boekerhouden_test_{Guid.NewGuid():N}";
        await Testdatabase.Maak(server, naam);
        await using var open = new NpgsqlConnection(new NpgsqlConnectionStringBuilder(server) { Database = naam }.ConnectionString);
        await open.OpenAsync();

        await Testdatabase.RuimOp(server, naam);

        await using var opnieuw = new NpgsqlConnection(new NpgsqlConnectionStringBuilder(server) { Database = naam, Pooling = false }.ConnectionString);
        var fout = await Assert.ThrowsAsync<PostgresException>(() => opnieuw.OpenAsync());
        Assert.Equal(PostgresErrorCodes.InvalidCatalogName, fout.SqlState);
    }
}
