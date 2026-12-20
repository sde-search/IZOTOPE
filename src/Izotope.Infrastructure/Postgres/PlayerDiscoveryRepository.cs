using Izotope.Core.Constants;
using Npgsql;

namespace Izotope.Infrastructure.Postgres;

/// <summary>
/// Постоянный туман войны: открытые игроком статические объекты (player_discovered_entities).
/// Чужие подвижные корабли сюда не попадают.
/// </summary>
public sealed class PlayerDiscoveryRepository
{
    private readonly string _connectionString;

    public PlayerDiscoveryRepository(string connectionString)
    {
        ArgumentNullException.ThrowIfNull(connectionString);
        _connectionString = connectionString;
    }

    /// <summary>
    /// Записывает открытый объект, если он статический (не подвижный корабль).
    /// Возвращает true, если объект закреплён за игроком.
    /// </summary>
    public async Task<bool> RecordIfStaticAsync(
        long playerId,
        long entityId,
        string templateName,
        long targetX,
        long targetY,
        string targetGlyph,
        CancellationToken ct = default)
    {
        if (EntityTemplates.HasCapability(templateName, EntityCapabilities.CanMove))
            return false;

        await UpsertAsync(playerId, entityId, templateName, targetGlyph, targetX, targetY,
            DateTimeOffset.UtcNow, ct);
        return true;
    }

    public async Task UpsertAsync(
        long playerId,
        long entityId,
        string entityKind,
        string targetGlyph,
        long targetX,
        long targetY,
        DateTimeOffset discoveredAtUtc,
        CancellationToken ct = default)
    {
        await using var conn = new NpgsqlConnection(_connectionString);
        await conn.OpenAsync(ct);

        const string sql = """
            INSERT INTO player_discovered_entities
                (player_id, entity_id, entity_kind, target_glyph, target_x, target_y, discovered_at_utc)
            VALUES (@playerId, @entityId, @kind, @glyph, @x, @y, @discoveredAt)
            ON CONFLICT (player_id, entity_id) DO UPDATE
            SET entity_kind = EXCLUDED.entity_kind,
                target_glyph = EXCLUDED.target_glyph,
                target_x = EXCLUDED.target_x,
                target_y = EXCLUDED.target_y
            """;

        await using var cmd = new NpgsqlCommand(sql, conn);
        cmd.Parameters.AddWithValue("playerId", playerId);
        cmd.Parameters.AddWithValue("entityId", entityId);
        cmd.Parameters.AddWithValue("kind", entityKind);
        cmd.Parameters.AddWithValue("glyph", targetGlyph);
        cmd.Parameters.AddWithValue("x", targetX);
        cmd.Parameters.AddWithValue("y", targetY);
        cmd.Parameters.AddWithValue("discoveredAt", discoveredAtUtc.UtcDateTime);
        await cmd.ExecuteNonQueryAsync(ct);
    }

    public async Task<PlayerDiscoveredEntityRecord?> GetAsync(
        long playerId,
        long entityId,
        CancellationToken ct = default)
    {
        await using var conn = new NpgsqlConnection(_connectionString);
        await conn.OpenAsync(ct);

        const string sql = """
            SELECT player_id, entity_id, entity_kind, target_glyph, target_x, target_y, discovered_at_utc
            FROM player_discovered_entities
            WHERE player_id = @playerId AND entity_id = @entityId
            """;

        await using var cmd = new NpgsqlCommand(sql, conn);
        cmd.Parameters.AddWithValue("playerId", playerId);
        cmd.Parameters.AddWithValue("entityId", entityId);

        await using var reader = await cmd.ExecuteReaderAsync(ct);
        return await reader.ReadAsync(ct) ? Read(reader) : null;
    }

    public async Task<IReadOnlyList<PlayerDiscoveredEntityRecord>> GetForPlayerAsync(
        long playerId,
        CancellationToken ct = default)
    {
        await using var conn = new NpgsqlConnection(_connectionString);
        await conn.OpenAsync(ct);

        const string sql = """
            SELECT player_id, entity_id, entity_kind, target_glyph, target_x, target_y, discovered_at_utc
            FROM player_discovered_entities
            WHERE player_id = @playerId
            ORDER BY discovered_at_utc, entity_id
            """;

        await using var cmd = new NpgsqlCommand(sql, conn);
        cmd.Parameters.AddWithValue("playerId", playerId);

        await using var reader = await cmd.ExecuteReaderAsync(ct);
        var list = new List<PlayerDiscoveredEntityRecord>();
        while (await reader.ReadAsync(ct))
            list.Add(Read(reader));
        return list;
    }

    private static PlayerDiscoveredEntityRecord Read(NpgsqlDataReader reader) => new()
    {
        PlayerId = reader.GetInt64(0),
        EntityId = reader.GetInt64(1),
        EntityKind = reader.GetString(2),
        TargetGlyph = reader.GetString(3),
        TargetX = reader.GetInt64(4),
        TargetY = reader.GetInt64(5),
        DiscoveredAtUtc = reader.GetFieldValue<DateTimeOffset>(6),
    };
}
