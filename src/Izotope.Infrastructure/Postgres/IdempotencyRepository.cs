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

    public async Task<(string Status, int StatusCode, string Body)?> TryGetAsync(string key, CancellationToken ct = default)
    {
        await using var conn = new NpgsqlConnection(_connectionString);
        await conn.OpenAsync(ct);

        const string sql = "SELECT status, status_code, response_body FROM idempotency_keys WHERE key = @key";
        await using var cmd = new NpgsqlCommand(sql, conn);
        cmd.Parameters.AddWithValue("key", key);
        await using var reader = await cmd.ExecuteReaderAsync(ct);
        if (!await reader.ReadAsync(ct))
            return null;

        return (reader.GetString(0), reader.GetInt32(1), reader.GetString(2));
    }

    /// <summary>
    /// Атомарно бронирует ключ идемпотентности до начала мутации.
    /// Возвращает true, если ключ свободен (или завис в статусе processing дольше 5 минут).
    /// </summary>
    public async Task<bool> TryReserveAsync(string key, CancellationToken ct = default)
    {
        await using var conn = new NpgsqlConnection(_connectionString);
        await conn.OpenAsync(ct);

        const string sql = """
            INSERT INTO idempotency_keys (key, status, status_code, response_body, created_at)
            VALUES (@key, 'processing', 0, '', NOW())
            ON CONFLICT (key) DO UPDATE
            SET status = 'processing',
                status_code = 0,
                response_body = '',
                created_at = NOW()
            WHERE idempotency_keys.status = 'processing'
              AND idempotency_keys.created_at < NOW() - INTERVAL '5 minutes'
            """;

        await using var cmd = new NpgsqlCommand(sql, conn);
        cmd.Parameters.AddWithValue("key", key);
        var affected = await cmd.ExecuteNonQueryAsync(ct);
        return affected == 1;
    }

    public async Task CompleteAsync(string key, int statusCode, string body, CancellationToken ct = default)
    {
        await using var conn = new NpgsqlConnection(_connectionString);
        await conn.OpenAsync(ct);

        const string sql = """
            INSERT INTO idempotency_keys (key, status, status_code, response_body)
            VALUES (@key, 'completed', @code, @body)
            ON CONFLICT (key) DO UPDATE
            SET status = 'completed',
                status_code = EXCLUDED.status_code,
                response_body = EXCLUDED.response_body
            """;

        await using var cmd = new NpgsqlCommand(sql, conn);
        cmd.Parameters.AddWithValue("key", key);
        cmd.Parameters.AddWithValue("code", statusCode);
        cmd.Parameters.AddWithValue("body", body);
        await cmd.ExecuteNonQueryAsync(ct);
    }

    public async Task ReleaseAsync(string key, CancellationToken ct = default)
    {
        await using var conn = new NpgsqlConnection(_connectionString);
        await conn.OpenAsync(ct);

        const string sql = "DELETE FROM idempotency_keys WHERE key = @key AND status = 'processing'";
        await using var cmd = new NpgsqlCommand(sql, conn);
        cmd.Parameters.AddWithValue("key", key);
        await cmd.ExecuteNonQueryAsync(ct);
    }
}
