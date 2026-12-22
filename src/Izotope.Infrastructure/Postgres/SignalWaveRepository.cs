using Npgsql;

namespace Izotope.Infrastructure.Postgres;

/// <summary>
/// Репозиторий активных волн (signal_waves) и отражённого эха сканера (pending_echoes).
/// </summary>
public sealed partial class SignalWaveRepository
{
    private readonly string _connectionString;

    public SignalWaveRepository(string connectionString)
    {
        ArgumentNullException.ThrowIfNull(connectionString);
        _connectionString = connectionString;
    }

    public async Task<long> CreateWaveAsync(SignalWaveRecord wave, CancellationToken ct = default)
    {
        await using var conn = new NpgsqlConnection(_connectionString);
        await conn.OpenAsync(ct);

        const string sql = """
            INSERT INTO signal_waves
                (sender_ship_id, sender_player_id, kind, origin_x, origin_y,
                 angle_start, angle_end, speed, max_radius, current_radius, payload,
                 created_turn, emitted_at_utc, radius_remainder)
            VALUES
                (@ship, @player, @kind, @ox, @oy, @a1, @a2, @sp, @maxR, 0, @payload,
                 @turn, @emitted, @radiusRem)
            RETURNING id
            """;

        await using var cmd = new NpgsqlCommand(sql, conn);
        cmd.Parameters.AddWithValue("ship", wave.SenderShipId);
        cmd.Parameters.AddWithValue("player", wave.SenderPlayerId);
        cmd.Parameters.AddWithValue("kind", wave.Kind);
        cmd.Parameters.AddWithValue("ox", wave.OriginX);
        cmd.Parameters.AddWithValue("oy", wave.OriginY);
        cmd.Parameters.AddWithValue("a1", wave.AngleStart);
        cmd.Parameters.AddWithValue("a2", wave.AngleEnd);
        cmd.Parameters.AddWithValue("sp", wave.Speed);
        cmd.Parameters.AddWithValue("maxR", wave.MaxRadius);
        cmd.Parameters.AddWithValue("payload", wave.Payload);
        cmd.Parameters.AddWithValue("turn", wave.CreatedTurn);
        cmd.Parameters.AddWithValue("emitted", wave.EmittedAtUtc.UtcDateTime);
        cmd.Parameters.AddWithValue("radiusRem", wave.RadiusRemainder);

        var res = await cmd.ExecuteScalarAsync(ct);
        return res is long id ? id : 0;
    }

    public async Task<IReadOnlyList<SignalWaveRecord>> GetActiveWavesAsync(CancellationToken ct = default)
    {
        await using var conn = new NpgsqlConnection(_connectionString);
        await conn.OpenAsync(ct);

        const string sql = """
            SELECT id, sender_ship_id, sender_player_id, kind, origin_x, origin_y,
                   angle_start, angle_end, speed, max_radius, current_radius, payload,
                   created_turn, emitted_at_utc, radius_remainder
            FROM signal_waves
            ORDER BY id
            """;

        await using var cmd = new NpgsqlCommand(sql, conn);
        await using var reader = await cmd.ExecuteReaderAsync(ct);
        var list = new List<SignalWaveRecord>();
        while (await reader.ReadAsync(ct))
        {
            list.Add(new SignalWaveRecord
            {
                Id = reader.GetInt64(0),
                SenderShipId = reader.GetInt64(1),
                SenderPlayerId = reader.GetInt64(2),
                Kind = reader.GetString(3),
                OriginX = reader.GetInt64(4),
                OriginY = reader.GetInt64(5),
                AngleStart = reader.GetInt32(6),
                AngleEnd = reader.GetInt32(7),
                Speed = reader.GetInt64(8),
                MaxRadius = reader.GetInt64(9),
                CurrentRadius = reader.GetInt64(10),
                Payload = reader.GetString(11),
                CreatedTurn = reader.GetInt64(12),
                EmittedAtUtc = reader.GetFieldValue<DateTimeOffset>(13),
                RadiusRemainder = reader.GetInt64(14),
            });
        }
        return list;
    }

    public Task AdvanceOrDeleteWaveAsync(
        long waveId,
        long nextRadius,
        long maxRadius,
        CancellationToken ct = default) =>
        AdvanceOrDeleteWaveAsync(waveId, nextRadius, maxRadius, 0, ct);

    public async Task AdvanceOrDeleteWaveAsync(
        long waveId,
        long nextRadius,
        long maxRadius,
        long radiusRemainder,
        CancellationToken ct = default)
    {
        await using var conn = new NpgsqlConnection(_connectionString);
        await conn.OpenAsync(ct);

        if (nextRadius >= maxRadius)
        {
            await using var del = new NpgsqlCommand("DELETE FROM signal_waves WHERE id = @id", conn);
            del.Parameters.AddWithValue("id", waveId);
            await del.ExecuteNonQueryAsync(ct);
        }
        else
        {
            await using var upd = new NpgsqlCommand(
                "UPDATE signal_waves SET current_radius = @r, radius_remainder = @rem WHERE id = @id", conn);
            upd.Parameters.AddWithValue("r", nextRadius);
            upd.Parameters.AddWithValue("rem", radiusRemainder);
            upd.Parameters.AddWithValue("id", waveId);
            await upd.ExecuteNonQueryAsync(ct);
        }
    }

    public async Task AddPendingEchoAsync(PendingEchoRecord echo, CancellationToken ct = default)
    {
        await using var conn = new NpgsqlConnection(_connectionString);
        await conn.OpenAsync(ct);

        const string sql = """
            INSERT INTO pending_echoes
                (sender_player_id, sender_ship_id, target_entity_id, target_x, target_y,
                 target_template, hit_turn, arrival_turn, wave_id, arrival_utc, composition_revealed)
            VALUES
                (@pid, @sid, @tid, @tx, @ty, @tpl, @hit, @arr, @wid, @arrUtc, @revealed)
            """;

        await using var cmd = new NpgsqlCommand(sql, conn);
        cmd.Parameters.AddWithValue("pid", echo.SenderPlayerId);
        cmd.Parameters.AddWithValue("sid", echo.SenderShipId);
        cmd.Parameters.AddWithValue("tid", echo.TargetEntityId);
        cmd.Parameters.AddWithValue("tx", echo.TargetX);
        cmd.Parameters.AddWithValue("ty", echo.TargetY);
        cmd.Parameters.AddWithValue("tpl", echo.TargetTemplate);
        cmd.Parameters.AddWithValue("hit", echo.HitTurn);
        cmd.Parameters.AddWithValue("arr", echo.ArrivalTurn);
        cmd.Parameters.AddWithValue("wid", echo.WaveId);
        cmd.Parameters.AddWithValue("arrUtc",
            echo.ArrivalUtc.HasValue ? echo.ArrivalUtc.Value.UtcDateTime : DBNull.Value);
        cmd.Parameters.AddWithValue("revealed", echo.CompositionRevealed);
        await cmd.ExecuteNonQueryAsync(ct);
    }

    public Task<IReadOnlyList<PendingEchoRecord>> PopArrivedEchoesAsync(
        long currentTurn, CancellationToken ct = default) =>
        PopArrivedEchoesAsync(currentTurn, DateTimeOffset.UtcNow, ct);

    public async Task<IReadOnlyList<PendingEchoRecord>> PopArrivedEchoesAsync(
        long currentTurn, DateTimeOffset nowUtc, CancellationToken ct = default)
    {
        await using var conn = new NpgsqlConnection(_connectionString);
        await conn.OpenAsync(ct);

        const string sql = """
            DELETE FROM pending_echoes
            WHERE (arrival_utc IS NOT NULL AND arrival_utc <= @now)
               OR (arrival_utc IS NULL AND arrival_turn <= @turn)
            RETURNING id, sender_player_id, sender_ship_id, target_entity_id,
                      target_x, target_y, target_template, hit_turn, arrival_turn, wave_id, arrival_utc,
                      composition_revealed
            """;

        await using var cmd = new NpgsqlCommand(sql, conn);
        cmd.Parameters.AddWithValue("turn", currentTurn);
        cmd.Parameters.AddWithValue("now", nowUtc.UtcDateTime);
        await using var reader = await cmd.ExecuteReaderAsync(ct);

        var list = new List<PendingEchoRecord>();
        while (await reader.ReadAsync(ct))
        {
            list.Add(new PendingEchoRecord
            {
                Id = reader.GetInt64(0),
                SenderPlayerId = reader.GetInt64(1),
                SenderShipId = reader.GetInt64(2),
                TargetEntityId = reader.GetInt64(3),
                TargetX = reader.GetInt64(4),
                TargetY = reader.GetInt64(5),
                TargetTemplate = reader.GetString(6),
                HitTurn = reader.GetInt64(7),
                ArrivalTurn = reader.GetInt64(8),
                WaveId = reader.GetInt64(9),
                ArrivalUtc = reader.IsDBNull(10) ? null : reader.GetFieldValue<DateTimeOffset>(10),
                CompositionRevealed = reader.GetBoolean(11),
            });
        }
        return list;
    }

    /// <summary>Есть ли активные волны или уже прибывшие (готовые к обработке) pending_echoes — один запрос.</summary>
    public async Task<bool> HasPendingWorkAsync(
        long currentTurn, DateTimeOffset nowUtc, CancellationToken ct = default)
    {
        await using var conn = new NpgsqlConnection(_connectionString);
        await conn.OpenAsync(ct);
        const string sql = """
            SELECT EXISTS(SELECT 1 FROM signal_waves)
                OR EXISTS(
                    SELECT 1 FROM pending_echoes
                    WHERE (arrival_utc IS NOT NULL AND arrival_utc <= @now)
                       OR (arrival_utc IS NULL AND arrival_turn <= @turn))
            """;
        await using var cmd = new NpgsqlCommand(sql, conn);
        cmd.Parameters.AddWithValue("turn", currentTurn);
        cmd.Parameters.AddWithValue("now", nowUtc.UtcDateTime);
        return (bool)(await cmd.ExecuteScalarAsync(ct) ?? false);
    }

    /// <summary>Один батч-запрос: удалить завершившиеся волны и обновить радиус/остаток остальных.</summary>
    public async Task ApplyWaveStepsAsync(
        IReadOnlyList<WaveStep> steps, CancellationToken ct = default)
    {
        if (steps.Count == 0)
            return;
        await using var conn = new NpgsqlConnection(_connectionString);
        await conn.OpenAsync(ct);
        const string sql = """
            WITH updates AS (
                SELECT * FROM unnest(
                    @ids::bigint[], @radii::bigint[], @maxradii::bigint[], @rems::bigint[])
                    AS t(id, radius, max_radius, rem)
            ), deleted AS (
                DELETE FROM signal_waves w
                USING updates u
                WHERE w.id = u.id AND u.radius >= u.max_radius
            )
            UPDATE signal_waves w
            SET current_radius = u.radius, radius_remainder = u.rem
            FROM updates u
            WHERE w.id = u.id AND u.radius < u.max_radius
            """;
        await using var cmd = new NpgsqlCommand(sql, conn);
        cmd.Parameters.AddWithValue("ids", steps.Select(s => s.Id).ToArray());
        cmd.Parameters.AddWithValue("radii", steps.Select(s => s.NextRadius).ToArray());
        cmd.Parameters.AddWithValue("maxradii", steps.Select(s => s.MaxRadius).ToArray());
        cmd.Parameters.AddWithValue("rems", steps.Select(s => s.NextRemainder).ToArray());
        await cmd.ExecuteNonQueryAsync(ct);
    }

    /// <summary>Шаг обновления волны для батч-сохранения.</summary>
    public readonly record struct WaveStep(long Id, long NextRadius, long MaxRadius, long NextRemainder);
}
