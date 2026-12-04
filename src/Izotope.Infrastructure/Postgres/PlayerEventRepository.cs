using Npgsql;

namespace Izotope.Infrastructure.Postgres;

/// <summary>
/// Постоянный журнал событий игрока в PostgreSQL (без ограничений и автоудаления).
/// </summary>
public sealed class PlayerEventRepository
{
    private readonly string _connectionString;

    public PlayerEventRepository(string connectionString)
    {
        ArgumentNullException.ThrowIfNull(connectionString);
        _connectionString = connectionString;
    }

    public async Task AppendAsync(
        long playerId, long turn, string kind, string message, CancellationToken ct = default)
    {
        await using var conn = new NpgsqlConnection(_connectionString);
        await conn.OpenAsync(ct);

        const string sql = """
            INSERT INTO player_events (player_id, turn, kind, message)
            VALUES (@pid, @turn, @kind, @msg)
            """;

        await using var cmd = new NpgsqlCommand(sql, conn);
        cmd.Parameters.AddWithValue("pid", playerId);
        cmd.Parameters.AddWithValue("turn", turn);
        cmd.Parameters.AddWithValue("kind", kind);
        cmd.Parameters.AddWithValue("msg", message);
        await cmd.ExecuteNonQueryAsync(ct);
    }

    public async Task AppendByShipAsync(
        long shipEntityId, long turn, string kind, string message, CancellationToken ct = default)
    {
        await using var conn = new NpgsqlConnection(_connectionString);
        await conn.OpenAsync(ct);

        const string sql = """
            INSERT INTO player_events (player_id, turn, kind, message)
            SELECT id, @turn, @kind, @msg
            FROM players
            WHERE ship_entity_id = @shipId AND is_active = TRUE
            """;

        await using var cmd = new NpgsqlCommand(sql, conn);
        cmd.Parameters.AddWithValue("shipId", shipEntityId);
        cmd.Parameters.AddWithValue("turn", turn);
        cmd.Parameters.AddWithValue("kind", kind);
        cmd.Parameters.AddWithValue("msg", message);
        await cmd.ExecuteNonQueryAsync(ct);
    }

    public async Task<IReadOnlyList<PlayerEventRecord>> GetForPlayerAsync(
        long playerId, int limit = 500, CancellationToken ct = default)
    {
        await using var conn = new NpgsqlConnection(_connectionString);
        await conn.OpenAsync(ct);

        const string sql = """
            SELECT id, player_id, turn, kind, message, created_at
            FROM player_events
            WHERE player_id = @pid
            ORDER BY id DESC
            LIMIT @limit
            """;

        await using var cmd = new NpgsqlCommand(sql, conn);
        cmd.Parameters.AddWithValue("pid", playerId);
        cmd.Parameters.AddWithValue("limit", Math.Clamp(limit, 1, 2000));

        await using var reader = await cmd.ExecuteReaderAsync(ct);
        var list = new List<PlayerEventRecord>();
        while (await reader.ReadAsync(ct))
        {
            list.Add(new PlayerEventRecord
            {
                Id = reader.GetInt64(0),
                PlayerId = reader.GetInt64(1),
                Turn = reader.GetInt64(2),
                Kind = reader.GetString(3),
                Message = reader.GetString(4),
                CreatedAt = reader.GetFieldValue<DateTimeOffset>(5),
            });
        }

        return list;
    }
}
