using Npgsql;

namespace Izotope.Infrastructure.Postgres;

/// <summary>Хранилище пришедших эхо радара с TTL (radar_echoes).</summary>
public sealed class RadarEchoRepository
{
    private readonly string _connectionString;

    public RadarEchoRepository(string connectionString)
    {
        ArgumentNullException.ThrowIfNull(connectionString);
        _connectionString = connectionString;
    }

    public async Task<long> AddAsync(RadarEchoRecord echo, CancellationToken ct = default)
    {
        await using var conn = new NpgsqlConnection(_connectionString);
        await conn.OpenAsync(ct);

        const string sql = """
            INSERT INTO radar_echoes
                (observer_entity_id, observer_player_id, wave_id, target_entity_id,
                 target_glyph, target_x, target_y, signature_class, signal_strength_permille,
                 detected_at_utc, expires_at_utc, charted, discovery_status)
            VALUES
                (@observerEntity, @observerPlayer, @waveId, @targetEntity,
                 @targetGlyph, @targetX, @targetY, @signatureClass, @strength,
                 @detectedAt, @expiresAt, @charted, @discoveryStatus)
            RETURNING id
            """;

        await using var cmd = new NpgsqlCommand(sql, conn);
        cmd.Parameters.AddWithValue("observerEntity", echo.ObserverEntityId);
        cmd.Parameters.AddWithValue("observerPlayer", echo.ObserverPlayerId);
        cmd.Parameters.AddWithValue("waveId", echo.WaveId);
        cmd.Parameters.AddWithValue("targetEntity",
            echo.TargetEntityId.HasValue ? echo.TargetEntityId.Value : DBNull.Value);
        cmd.Parameters.AddWithValue("targetGlyph", echo.TargetGlyph);
        cmd.Parameters.AddWithValue("targetX", echo.TargetX);
        cmd.Parameters.AddWithValue("targetY", echo.TargetY);
        cmd.Parameters.AddWithValue("signatureClass", echo.SignatureClass);
        cmd.Parameters.AddWithValue("strength", echo.SignalStrengthPermille);
        cmd.Parameters.AddWithValue("detectedAt", echo.DetectedAtUtc.UtcDateTime);
        cmd.Parameters.AddWithValue("expiresAt", echo.ExpiresAtUtc.UtcDateTime);
        cmd.Parameters.AddWithValue("charted", echo.Charted);
        cmd.Parameters.AddWithValue("discoveryStatus",
            string.IsNullOrWhiteSpace(echo.DiscoveryStatus) ? "transient" : echo.DiscoveryStatus);

        var result = await cmd.ExecuteScalarAsync(ct);
        return result is long id ? id : 0;
    }

    public async Task<IReadOnlyList<RadarEchoRecord>> GetActiveForObserverAsync(
        long observerEntityId,
        CancellationToken ct = default)
    {
        await using var conn = new NpgsqlConnection(_connectionString);
        await conn.OpenAsync(ct);

        const string sql = """
            SELECT id, observer_entity_id, observer_player_id, wave_id, target_entity_id,
                   target_glyph, target_x, target_y, signature_class, signal_strength_permille,
                   detected_at_utc, expires_at_utc, charted, discovery_status
            FROM radar_echoes
            WHERE observer_entity_id = @observerEntityId
              AND expires_at_utc > NOW()
            ORDER BY detected_at_utc DESC, id DESC
            """;

        await using var cmd = new NpgsqlCommand(sql, conn);
        cmd.Parameters.AddWithValue("observerEntityId", observerEntityId);

        var list = new List<RadarEchoRecord>();
        await using var reader = await cmd.ExecuteReaderAsync(ct);
        while (await reader.ReadAsync(ct))
        {
            list.Add(new RadarEchoRecord
            {
                Id = reader.GetInt64(0),
                ObserverEntityId = reader.GetInt64(1),
                ObserverPlayerId = reader.GetInt64(2),
                WaveId = reader.GetInt64(3),
                TargetEntityId = reader.IsDBNull(4) ? null : reader.GetInt64(4),
                TargetGlyph = reader.GetString(5),
                TargetX = reader.GetInt64(6),
                TargetY = reader.GetInt64(7),
                SignatureClass = reader.GetString(8),
                SignalStrengthPermille = reader.GetInt32(9),
                DetectedAtUtc = reader.GetFieldValue<DateTimeOffset>(10),
                ExpiresAtUtc = reader.GetFieldValue<DateTimeOffset>(11),
                Charted = reader.GetBoolean(12),
                DiscoveryStatus = reader.GetString(13),
            });
        }

        return list;
    }

    public async Task<int> DeleteExpiredAsync(CancellationToken ct = default)
    {
        await using var conn = new NpgsqlConnection(_connectionString);
        await conn.OpenAsync(ct);

        await using var cmd = new NpgsqlCommand(
            "DELETE FROM radar_echoes WHERE expires_at_utc <= NOW()", conn);
        return await cmd.ExecuteNonQueryAsync(ct);
    }
}
