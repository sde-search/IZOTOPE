using Izotope.Core.Constants;
using Npgsql;
using NpgsqlTypes;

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
    public Task<bool> RecordIfStaticAsync(
        long playerId,
        long entityId,
        string templateName,
        long targetX,
        long targetY,
        string targetGlyph,
        CancellationToken ct = default,
        bool compositionRevealed = true) =>
        RecordIfStaticAsync(playerId, entityId, templateName, targetX, targetY, targetGlyph,
            displayName: null, compositionSnapshotJson: null, scannedAtUtc: null, ct: ct,
            compositionRevealed: compositionRevealed);

    public async Task<bool> RecordIfStaticAsync(
        long playerId,
        long entityId,
        string templateName,
        long targetX,
        long targetY,
        string targetGlyph,
        string? displayName,
        string? compositionSnapshotJson,
        DateTimeOffset? scannedAtUtc,
        CancellationToken ct = default,
        bool compositionRevealed = true)
    {
        if (EntityTemplates.HasCapability(templateName, EntityCapabilities.CanMove))
            return false;

        await UpsertAsync(playerId, entityId, templateName, targetGlyph, targetX, targetY,
            DateTimeOffset.UtcNow, displayName, compositionSnapshotJson, scannedAtUtc, ct,
            compositionRevealed);
        return true;
    }

    public Task UpsertAsync(
        long playerId,
        long entityId,
        string entityKind,
        string targetGlyph,
        long targetX,
        long targetY,
        DateTimeOffset discoveredAtUtc,
        CancellationToken ct = default,
        bool compositionRevealed = true) =>
        UpsertAsync(playerId, entityId, entityKind, targetGlyph, targetX, targetY, discoveredAtUtc,
            displayName: null, compositionSnapshotJson: null, scannedAtUtc: null, ct: ct,
            compositionRevealed: compositionRevealed);

    public async Task UpsertAsync(
        long playerId,
        long entityId,
        string entityKind,
        string targetGlyph,
        long targetX,
        long targetY,
        DateTimeOffset discoveredAtUtc,
        string? displayName,
        string? compositionSnapshotJson,
        DateTimeOffset? scannedAtUtc,
        CancellationToken ct = default,
        bool compositionRevealed = true)
    {
        await using var conn = new NpgsqlConnection(_connectionString);
        await conn.OpenAsync(ct);

        const string sql = """
            INSERT INTO player_discovered_entities
                (player_id, entity_id, entity_kind, target_glyph, target_x, target_y,
                 discovered_at_utc, display_name, composition_snapshot_json, last_scanned_at_utc,
                 composition_revealed)
            VALUES (@playerId, @entityId, @kind, @glyph, @x, @y, @discoveredAt,
                    @displayName, @snapshot::jsonb, @lastScanned, @revealed)
            ON CONFLICT (player_id, entity_id) DO UPDATE
            SET entity_kind = EXCLUDED.entity_kind,
                target_glyph = EXCLUDED.target_glyph,
                target_x = EXCLUDED.target_x,
                target_y = EXCLUDED.target_y,
                display_name = COALESCE(EXCLUDED.display_name, player_discovered_entities.display_name),
                composition_snapshot_json = COALESCE(EXCLUDED.composition_snapshot_json, player_discovered_entities.composition_snapshot_json),
                last_scanned_at_utc = COALESCE(EXCLUDED.last_scanned_at_utc, player_discovered_entities.last_scanned_at_utc),
                composition_revealed = player_discovered_entities.composition_revealed OR EXCLUDED.composition_revealed
            """;

        await using var cmd = new NpgsqlCommand(sql, conn);
        cmd.Parameters.AddWithValue("playerId", playerId);
        cmd.Parameters.AddWithValue("entityId", entityId);
        cmd.Parameters.AddWithValue("kind", entityKind);
        cmd.Parameters.AddWithValue("glyph", targetGlyph);
        cmd.Parameters.AddWithValue("x", targetX);
        cmd.Parameters.AddWithValue("y", targetY);
        cmd.Parameters.AddWithValue("discoveredAt", discoveredAtUtc.UtcDateTime);
        cmd.Parameters.Add(new NpgsqlParameter("displayName", NpgsqlDbType.Text)
        {
            Value = (object?)displayName ?? DBNull.Value,
        });
        cmd.Parameters.Add(new NpgsqlParameter("snapshot", NpgsqlDbType.Text)
        {
            Value = (object?)compositionSnapshotJson ?? DBNull.Value,
        });
        cmd.Parameters.Add(new NpgsqlParameter("lastScanned", NpgsqlDbType.TimestampTz)
        {
            Value = scannedAtUtc.HasValue ? scannedAtUtc.Value.UtcDateTime : DBNull.Value,
        });
        cmd.Parameters.AddWithValue("revealed", compositionRevealed);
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
            SELECT player_id, entity_id, entity_kind, target_glyph, target_x, target_y,
                   discovered_at_utc, display_name, composition_snapshot_json::text, last_scanned_at_utc,
                   composition_revealed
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
            SELECT player_id, entity_id, entity_kind, target_glyph, target_x, target_y,
                   discovered_at_utc, display_name, composition_snapshot_json::text, last_scanned_at_utc,
                   composition_revealed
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
        DisplayName = reader.IsDBNull(7) ? null : reader.GetString(7),
        CompositionSnapshotJson = reader.IsDBNull(8) ? null : reader.GetString(8),
        LastScannedAtUtc = reader.IsDBNull(9) ? null : reader.GetFieldValue<DateTimeOffset>(9),
        CompositionRevealed = reader.GetBoolean(10),
    };
}
