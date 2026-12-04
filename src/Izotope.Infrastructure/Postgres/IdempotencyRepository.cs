using Npgsql;

namespace Izotope.Infrastructure.Postgres;

/// <summary>
/// Персистентное хранилище ключей идемпотентности (переживает перезапуск сервера).
/// </summary>
public sealed class IdempotencyRepository
{
    private readonly string _connectionString;

    public IdempotencyRepository(string connectionString)
    {
        ArgumentNullException.ThrowIfNull(connectionString);
        _connectionString = connectionString;
    }

    public async Task<(int StatusCode, string Body)?> TryGetAsync(string key, CancellationToken ct = default)
    {
        await using var conn = new NpgsqlConnection(_connectionString);
        await conn.OpenAsync(ct);

        const string sql = "SELECT status_code, response_body FROM idempotency_keys WHERE key = @key";
        await using var cmd = new NpgsqlCommand(sql, conn);
        cmd.Parameters.AddWithValue("key", key);
        await using var reader = await cmd.ExecuteReaderAsync(ct);
        if (!await reader.ReadAsync(ct))
            return null;

        return (reader.GetInt32(0), reader.GetString(1));
    }

    public async Task SaveAsync(string key, int statusCode, string body, CancellationToken ct = default)
    {
        await using var conn = new NpgsqlConnection(_connectionString);
        await conn.OpenAsync(ct);

        const string sql = """
            INSERT INTO idempotency_keys (key, status_code, response_body)
            VALUES (@key, @code, @body)
            ON CONFLICT (key) DO NOTHING
            """;

        await using var cmd = new NpgsqlCommand(sql, conn);
        cmd.Parameters.AddWithValue("key", key);
        cmd.Parameters.AddWithValue("code", statusCode);
        cmd.Parameters.AddWithValue("body", body);
        await cmd.ExecuteNonQueryAsync(ct);
    }
}
