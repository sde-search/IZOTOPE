using Npgsql;

namespace Izotope.Infrastructure.Postgres;

public sealed partial class SignalWaveRepository
{
    /// <summary>
    /// Активный скан корабля: волна scan_pulse и/или недоставленные pending_echoes.
    /// Для легаси pending без arrival_utc срок считается по arrival_turn и текущему ходу.
    /// Возвращает сводку без координат.
    /// </summary>
    public async Task<ActiveScanInfo> GetActiveScanAsync(
        long senderShipId,
        DateTimeOffset nowUtc,
        long currentTurn = 0,
        int tickIntervalSeconds = 3600,
        CancellationToken ct = default)
    {
        await using var conn = new NpgsqlConnection(_connectionString);
        await conn.OpenAsync(ct);

        long? waveId = null;
        string? kind = null;
        int? angleStart = null;
        int? angleEnd = null;
        long? currentRadius = null;
        long? maxRadius = null;
        DateTimeOffset? waveExpires = null;

        const string waveSql = """
            SELECT id, kind, angle_start, angle_end, current_radius, max_radius, speed
            FROM signal_waves
            WHERE sender_ship_id = @ship AND kind IN ('scan_pulse', 'interstellar_scan')
            ORDER BY id
            LIMIT 1
            """;
        await using (var waveCmd = new NpgsqlCommand(waveSql, conn))
        {
            waveCmd.Parameters.AddWithValue("ship", senderShipId);
            await using var reader = await waveCmd.ExecuteReaderAsync(ct);
            if (await reader.ReadAsync(ct))
            {
                waveId = reader.GetInt64(0);
                kind = reader.GetString(1);
                angleStart = reader.GetInt32(2);
                angleEnd = reader.GetInt32(3);
                currentRadius = reader.GetInt64(4);
                maxRadius = reader.GetInt64(5);
                var speed = Math.Max(1L, reader.GetInt64(6));
                var remaining = Math.Max(0L, maxRadius.Value - currentRadius.Value) * 3600.0 / speed;
                waveExpires = nowUtc.AddSeconds(remaining);
            }
        }

        var pendingCount = 0;
        long? pendingWaveId = null;
        DateTimeOffset? pendingExpires = null;
        const string pendingSql = """
            SELECT COUNT(*)::int,
                   MIN(wave_id),
                   MAX(arrival_utc) FILTER (WHERE arrival_utc IS NOT NULL),
                   MAX(arrival_turn) FILTER (WHERE arrival_utc IS NULL)
            FROM pending_echoes
            WHERE sender_ship_id = @ship
            """;
        await using (var pendingCmd = new NpgsqlCommand(pendingSql, conn))
        {
            pendingCmd.Parameters.AddWithValue("ship", senderShipId);
            await using var reader = await pendingCmd.ExecuteReaderAsync(ct);
            if (await reader.ReadAsync(ct))
            {
                pendingCount = reader.GetInt32(0);
                if (!reader.IsDBNull(1))
                {
                    var wid = reader.GetInt64(1);
                    if (wid > 0)
                        pendingWaveId = wid;
                }
                if (!reader.IsDBNull(2))
                    pendingExpires = reader.GetFieldValue<DateTimeOffset>(2);

                if (!reader.IsDBNull(3))
                {
                    var maxTurn = reader.GetInt64(3);
                    var interval = Math.Max(1, tickIntervalSeconds);
                    var legacyExpires = maxTurn > currentTurn
                        ? nowUtc.AddSeconds((maxTurn - currentTurn) * (long)interval)
                        : nowUtc;
                    if (!pendingExpires.HasValue || legacyExpires > pendingExpires.Value)
                        pendingExpires = legacyExpires;
                }
            }
        }

        DateTimeOffset? expiresAtUtc;
        if (waveExpires.HasValue && pendingExpires.HasValue)
            expiresAtUtc = waveExpires.Value >= pendingExpires.Value ? waveExpires : pendingExpires;
        else
            expiresAtUtc = waveExpires ?? pendingExpires;

        return new ActiveScanInfo
        {
            Active = waveId.HasValue || pendingCount > 0,
            WaveId = waveId ?? pendingWaveId,
            Kind = kind,
            AngleStart = angleStart,
            AngleEnd = angleEnd,
            CurrentRadius = currentRadius,
            MaxRadius = maxRadius,
            ExpiresAtUtc = expiresAtUtc,
            PendingEchoes = pendingCount,
        };
    }
}
