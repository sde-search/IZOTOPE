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

    public async Task AppendAsync(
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
            """;

        await using var cmd = new NpgsqlCommand(sql, conn);
        cmd.Parameters.AddWithValue("turn", turn);
        cmd.Parameters.AddWithValue("kind", kind);
        cmd.Parameters.AddWithValue("message", message);
        cmd.Parameters.AddWithValue("entity", (object?)entityId ?? DBNull.Value);
        await cmd.ExecuteNonQueryAsync(ct);
    }
}
