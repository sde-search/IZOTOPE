using Npgsql;

namespace Izotope.Infrastructure.Postgres;

/// <summary>
/// Репозиторий для таблицы world_state (текущий номер хода).
/// </summary>
public sealed class TurnStateRepository
{
    private readonly string _connectionString;

    public TurnStateRepository(string connectionString)
    {
        ArgumentNullException.ThrowIfNull(connectionString);
        _connectionString = connectionString;
    }

    /// <summary>
    /// Возвращает текущий номер хода.
    /// </summary>
    public async Task<long> GetCurrentTurnAsync(CancellationToken ct = default)
    {
        await using var conn = new NpgsqlConnection(_connectionString);
        await conn.OpenAsync(ct);

        await using var cmd = new NpgsqlCommand(
            "SELECT current_turn FROM world_state WHERE id = 1", conn);
        var result = await cmd.ExecuteScalarAsync(ct);
        return result is long l ? l : 0;
    }

    /// <summary>
    /// Атомарно инкрементирует ход на 1 и возвращает новый номер (без сдвига sim_seconds).
    /// </summary>
    public async Task<long> IncrementTurnAsync(CancellationToken ct = default)
    {
        await using var conn = new NpgsqlConnection(_connectionString);
        await conn.OpenAsync(ct);

        const string sql = """
            UPDATE world_state
            SET current_turn = current_turn + 1
            WHERE id = 1
            RETURNING current_turn
            """;

        await using var cmd = new NpgsqlCommand(sql, conn);
        var result = await cmd.ExecuteScalarAsync(ct);
        return result is long l ? l : 0;
    }

    /// <summary>
    /// Начинает новый тик или возвращает уже открытый (после аварии/рестарта):
    /// пока tick_open не сброшен CompleteTickAsync, повторный вызов не сдвигает
    /// ни current_turn, ни sim_seconds — рестарт доигрывает тот же тик.
    /// </summary>
    public async Task<(long Turn, long SimSeconds, bool Resumed)> BeginTickAsync(
        long dtSeconds, CancellationToken ct = default)
    {
        await using var conn = new NpgsqlConnection(_connectionString);
        await conn.OpenAsync(ct);

        const string advanceSql = """
            UPDATE world_state
            SET current_turn = current_turn + 1,
                sim_seconds = sim_seconds + GREATEST(@dt, 0),
                tick_open = TRUE
            WHERE id = 1 AND tick_open = FALSE
            RETURNING current_turn, sim_seconds
            """;
        await using (var cmd = new NpgsqlCommand(advanceSql, conn))
        {
            cmd.Parameters.AddWithValue("dt", Math.Max(0, dtSeconds));
            await using var reader = await cmd.ExecuteReaderAsync(ct);
            if (await reader.ReadAsync(ct))
                return (reader.GetInt64(0), reader.GetInt64(1), false);
        }

        const string openSql = "SELECT current_turn, sim_seconds FROM world_state WHERE id = 1";
        await using (var cmd = new NpgsqlCommand(openSql, conn))
        {
            await using var reader = await cmd.ExecuteReaderAsync(ct);
            if (await reader.ReadAsync(ct))
                return (reader.GetInt64(0), reader.GetInt64(1), true);
        }

        return (0, 0, false);
    }

    /// <summary>Закрывает открытый тик после успешного прохождения всех фаз.</summary>
    public async Task CompleteTickAsync(long turn, CancellationToken ct = default)
    {
        await using var conn = new NpgsqlConnection(_connectionString);
        await conn.OpenAsync(ct);

        const string sql = """
            UPDATE world_state
            SET tick_open = FALSE
            WHERE id = 1 AND current_turn = @turn
            """;
        await using var cmd = new NpgsqlCommand(sql, conn);
        cmd.Parameters.AddWithValue("turn", turn);
        await cmd.ExecuteNonQueryAsync(ct);
    }

    /// <summary>Секунды симуляции с начала мира (для орбит и dt-независимых процессов).</summary>
    public async Task<long> GetSimSecondsAsync(CancellationToken ct = default)
    {
        await using var conn = new NpgsqlConnection(_connectionString);
        await conn.OpenAsync(ct);

        await using var cmd = new NpgsqlCommand(
            "SELECT sim_seconds FROM world_state WHERE id = 1", conn);
        var result = await cmd.ExecuteScalarAsync(ct);
        return result is long l ? l : 0;
    }

    /// <summary>Последний игровой час, для которого орбиты уже материализованы в world_entities.</summary>
    public async Task<long> GetOrbitLastHourAsync(CancellationToken ct = default)
    {
        await using var conn = new NpgsqlConnection(_connectionString);
        await conn.OpenAsync(ct);

        await using var cmd = new NpgsqlCommand(
            "SELECT orbit_last_hour FROM world_state WHERE id = 1", conn);
        var result = await cmd.ExecuteScalarAsync(ct);
        return result is long l ? l : 0;
    }

    /// <summary>Последняя секунда симуляции, для которой орбиты материализованы в world_entities.</summary>
    public async Task<long> GetOrbitLastStepSecondsAsync(CancellationToken ct = default)
    {
        await using var conn = new NpgsqlConnection(_connectionString);
        await conn.OpenAsync(ct);
        await using var cmd = new NpgsqlCommand(
            "SELECT orbit_last_step_sec FROM world_state WHERE id = 1", conn);
        var result = await cmd.ExecuteScalarAsync(ct);
        return result is long l ? l : 0;
    }

    /// <summary>
    /// Возвращает сохранённое время следующего планового авто-тика (UTC), если оно задано.
    /// </summary>
    public async Task<DateTimeOffset?> GetNextTickUtcAsync(CancellationToken ct = default)
    {
        await using var conn = new NpgsqlConnection(_connectionString);
        await conn.OpenAsync(ct);

        await using var cmd = new NpgsqlCommand(
            "SELECT next_tick_utc FROM world_state WHERE id = 1", conn);
        var result = await cmd.ExecuteScalarAsync(ct);
        return result switch
        {
            DateTimeOffset dto => dto,
            DateTime dt => new DateTimeOffset(DateTime.SpecifyKind(dt, DateTimeKind.Utc)),
            _ => null,
        };
    }

    /// <summary>
    /// Сохраняет время следующего планового авто-тика (UTC), чтобы рестарт сервера не сдвигал расписание.
    /// </summary>
    public async Task SetNextTickUtcAsync(DateTimeOffset nextTickUtc, CancellationToken ct = default)
    {
        await using var conn = new NpgsqlConnection(_connectionString);
        await conn.OpenAsync(ct);

        const string sql = "UPDATE world_state SET next_tick_utc = @nextTick WHERE id = 1";
        await using var cmd = new NpgsqlCommand(sql, conn);
        cmd.Parameters.AddWithValue("nextTick", nextTickUtc.UtcDateTime);
        await cmd.ExecuteNonQueryAsync(ct);
    }

    /// <summary>
    /// Сбрасывает ход в 0 и очищает расписание авто-тика (при перегенерации мира).
    /// </summary>
    public async Task ResetTurnAsync(CancellationToken ct = default)
    {
        await using var conn = new NpgsqlConnection(_connectionString);
        await conn.OpenAsync(ct);

        await using var cmd = new NpgsqlCommand(
            "UPDATE world_state SET current_turn = 0, next_tick_utc = NULL, sim_seconds = 0, orbit_last_hour = 0, orbit_last_step_sec = 0, tick_open = FALSE WHERE id = 1", conn);
        await cmd.ExecuteNonQueryAsync(ct);
    }
}