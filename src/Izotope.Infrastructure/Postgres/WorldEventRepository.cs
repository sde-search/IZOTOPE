using System.Globalization;
using Npgsql;

namespace Izotope.Infrastructure.Postgres;

/// <summary>Журнал мировых событий (эффекты механик).</summary>
public sealed class WorldEventRepository
{
    private readonly string _connectionString;

    public WorldEventRepository(string connectionString)
    {
        _connectionString = connectionString;
    }

    /// <summary>Пишет событие и возвращает его id (для отката).</summary>
    public async Task<long> AppendWithIdAsync(
        long turn,
        string kind,
        string message,
        long? entityId,
        CancellationToken ct = default)
    {
        await using var conn = new NpgsqlConnection(_connectionString);
        await conn.OpenAsync(ct);

        const string sql = """
            INSERT INTO world_events (turn, kind, message, entity_id)
            VALUES (@turn, @kind, @message, @entity)
            RETURNING id
            """;

        await using var cmd = new NpgsqlCommand(sql, conn);
        cmd.Parameters.AddWithValue("turn", turn);
        cmd.Parameters.AddWithValue("kind", kind);
        cmd.Parameters.AddWithValue("message", message);
        cmd.Parameters.AddWithValue("entity", (object?)entityId ?? DBNull.Value);
        var result = await cmd.ExecuteScalarAsync(ct);
        return Convert.ToInt64(result, CultureInfo.InvariantCulture);
    }

    /// <summary>Пишет событие без возврата id (совместимость со старыми вызовами).</summary>
    public async Task AppendAsync(
        long turn,
        string kind,
        string message,
        long? entityId,
        CancellationToken ct = default)
    {
        await AppendWithIdAsync(turn, kind, message, entityId, ct);
    }

    /// <summary>Удаляет событие по id (откат EmitEventEffect).</summary>
    public async Task DeleteAsync(long id, CancellationToken ct = default)
    {
        await using var conn = new NpgsqlConnection(_connectionString);
        await conn.OpenAsync(ct);
        await using var cmd = new NpgsqlCommand("DELETE FROM world_events WHERE id = @id", conn);
        cmd.Parameters.AddWithValue("id", id);
        await cmd.ExecuteNonQueryAsync(ct);
    }
}
