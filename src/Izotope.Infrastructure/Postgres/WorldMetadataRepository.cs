using Npgsql;

namespace Izotope.Infrastructure.Postgres;

/// <summary>
/// Хранилище метаданных сгенерированного мира (seed, параметры спирали, массы шаблонов).
/// Позволяет серверу на проде не зависеть от файла genesis_config.json на диске.
/// </summary>
public sealed class WorldMetadataRepository
{
    private readonly string _connectionString;

    public WorldMetadataRepository(string connectionString)
    {
        ArgumentNullException.ThrowIfNull(connectionString);
        _connectionString = connectionString;
    }

    public async Task SetAsync(string key, string valueJson, CancellationToken ct = default)
    {
        await using var conn = new NpgsqlConnection(_connectionString);
        await conn.OpenAsync(ct);

        const string sql = """
            INSERT INTO world_metadata (key, value_json, updated_at)
            VALUES (@key, @val::jsonb, NOW())
            ON CONFLICT (key) DO UPDATE SET value_json = EXCLUDED.value_json, updated_at = NOW()
            """;

        await using var cmd = new NpgsqlCommand(sql, conn);
        cmd.Parameters.AddWithValue("key", key);
        cmd.Parameters.AddWithValue("val", valueJson);
        await cmd.ExecuteNonQueryAsync(ct);
    }

    public async Task<string?> GetAsync(string key, CancellationToken ct = default)
    {
        await using var conn = new NpgsqlConnection(_connectionString);
        await conn.OpenAsync(ct);

        const string sql = "SELECT value_json::text FROM world_metadata WHERE key = @key";
        await using var cmd = new NpgsqlCommand(sql, conn);
        cmd.Parameters.AddWithValue("key", key);
        var res = await cmd.ExecuteScalarAsync(ct);
        return res as string;
    }
}
