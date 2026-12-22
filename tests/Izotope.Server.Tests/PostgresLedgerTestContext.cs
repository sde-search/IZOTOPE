using Izotope.Core.Constants;
using Izotope.Core.Storage;
using Izotope.Infrastructure.Postgres;
using Npgsql;

namespace Izotope.Server.Tests;

internal sealed class PostgresLedgerTestContext : IAsyncDisposable
{
    private const string DefaultConnectionString =
        "Host=localhost;Port=5432;Database=izotope;Username=izotope;Password=izotope_dev";

    public required string BaseConnectionString { get; init; }
    public required string Schema { get; init; }
    public required string ConnectionString { get; init; }
    public required ILedgerService Ledger { get; init; }

    /// <summary>Возвращает null, если PostgreSQL недоступен (тесты интеграционные).</summary>
    public static async Task<PostgresLedgerTestContext?> TryCreateAsync()
    {
        var baseCs = Environment.GetEnvironmentVariable("IZOTOPE_CONNECTION_STRING");
        if (string.IsNullOrWhiteSpace(baseCs))
            baseCs = DefaultConnectionString;

        try
        {
            await using var probe = new NpgsqlConnection(baseCs);
            await probe.OpenAsync();
        }
        catch (Exception)
        {
            return null;
        }

        var schema = "ledger_test_" + Guid.NewGuid().ToString("N");
        await using (var conn = new NpgsqlConnection(baseCs))
        {
            await conn.OpenAsync();
            await using var cmd = new NpgsqlCommand($"CREATE SCHEMA \"{schema}\"", conn);
            await cmd.ExecuteNonQueryAsync();
        }

        var builder = new NpgsqlConnectionStringBuilder(baseCs) { SearchPath = schema };
        var connectionString = builder.ConnectionString;

        await new SchemaInitializer(connectionString).InitializeAsync();
        var ledger = new PostgresLedgerService(connectionString);

        return new PostgresLedgerTestContext
        {
            BaseConnectionString = baseCs,
            Schema = schema,
            ConnectionString = connectionString,
            Ledger = ledger,
        };
    }

    public async Task<long> CountTransfersAsync()
    {
        await using var conn = new NpgsqlConnection(ConnectionString);
        await conn.OpenAsync();
        await using var cmd = new NpgsqlCommand("SELECT COUNT(*)::bigint FROM ledger_transfers", conn);
        var result = await cmd.ExecuteScalarAsync();
        return Convert.ToInt64(result);
    }

    public async Task<IReadOnlyDictionary<int, (UInt128 Debits, UInt128 Credits)>> QueryLedgerSumsAsync()
    {
        await using var conn = new NpgsqlConnection(ConnectionString);
        await conn.OpenAsync();
        await using var cmd = new NpgsqlCommand(
            """
            SELECT ledger_id, SUM(debits)::text, SUM(credits)::text
            FROM ledger_accounts
            GROUP BY ledger_id
            ORDER BY ledger_id
            """, conn);

        var result = new Dictionary<int, (UInt128 Debits, UInt128 Credits)>();
        await using var reader = await cmd.ExecuteReaderAsync();
        while (await reader.ReadAsync())
        {
            var ledgerId = reader.GetInt32(0);
            result[ledgerId] = (
                UInt128.Parse(reader.GetString(1)),
                UInt128.Parse(reader.GetString(2)));
        }

        return result;
    }

    public async ValueTask DisposeAsync()
    {
        await Ledger.DisposeAsync();
        await using var conn = new NpgsqlConnection(BaseConnectionString);
        await conn.OpenAsync();
        await using var cmd = new NpgsqlCommand($"DROP SCHEMA IF EXISTS \"{Schema}\" CASCADE", conn);
        await cmd.ExecuteNonQueryAsync();
    }
}
