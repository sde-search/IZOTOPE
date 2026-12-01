using Npgsql;

namespace Izotope.Infrastructure.Postgres;

/// <summary>
/// Режим антенны корабля и ход, до которого контур молчит.
/// </summary>
public sealed class AntennaRepository
{
    private readonly string _connectionString;

    public AntennaRepository(string connectionString)
    {
        ArgumentNullException.ThrowIfNull(connectionString);
        _connectionString = connectionString;
    }

    public async Task<(string Mode, long OfflineUntilTurn)> GetAsync(long shipEntityId, CancellationToken ct = default)
    {
        await using var conn = new NpgsqlConnection(_connectionString);
        await conn.OpenAsync(ct);
        await using var cmd = new NpgsqlCommand(
            "SELECT mode, offline_until_turn FROM ship_antenna WHERE ship_entity_id = @id", conn);
        cmd.Parameters.AddWithValue("id", shipEntityId);
        await using var reader = await cmd.ExecuteReaderAsync(ct);
        if (!await reader.ReadAsync(ct))
            return ("silence", 0);
        return (reader.GetString(0), reader.GetInt64(1));
    }

    public async Task SetAsync(long shipEntityId, string mode, long offlineUntilTurn, CancellationToken ct = default)
    {
        await using var conn = new NpgsqlConnection(_connectionString);
        await conn.OpenAsync(ct);
        const string sql = """
            INSERT INTO ship_antenna (ship_entity_id, mode, offline_until_turn)
            VALUES (@id, @mode, @until)
            ON CONFLICT (ship_entity_id) DO UPDATE
            SET mode = EXCLUDED.mode, offline_until_turn = EXCLUDED.offline_until_turn
            """;
        await using var cmd = new NpgsqlCommand(sql, conn);
        cmd.Parameters.AddWithValue("id", shipEntityId);
        cmd.Parameters.AddWithValue("mode", mode);
        cmd.Parameters.AddWithValue("until", offlineUntilTurn);
        await cmd.ExecuteNonQueryAsync(ct);
    }
}
