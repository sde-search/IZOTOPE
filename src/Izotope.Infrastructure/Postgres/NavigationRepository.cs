using Npgsql;

namespace Izotope.Infrastructure.Postgres;

/// <summary>
/// Репозиторий для навигации кораблей (ship_navigation + чтение координат).
/// </summary>
public sealed partial class NavigationRepository : INavigationRepository
{
    private readonly string _connectionString;

    public NavigationRepository(string connectionString)
    {
        ArgumentNullException.ThrowIfNull(connectionString);
        _connectionString = connectionString;
    }

    /// <summary>
    /// Задаёт курс кораблю. Если курс уже есть — выбрасывает InvalidOperationException.
    /// </summary>
    public async Task SetCourseAsync(
        long shipEntityId, long targetX, long targetY, long speed, CancellationToken ct = default) =>
        await SetCourseAsync(shipEntityId, targetX, targetY, speed, null, ct);

    /// <summary>
    /// Задаёт курс кораблю; targetEntityId — движущаяся цель (планета), координаты
    /// которой подставляются при чтении статуса/шаге. При наличии курса — исключение.
    /// </summary>
    public async Task SetCourseAsync(
        long shipEntityId,
        long targetX,
        long targetY,
        long speed,
        long? targetEntityId,
        CancellationToken ct = default)
    {
        await using var conn = new NpgsqlConnection(_connectionString);
        await conn.OpenAsync(ct);

        const string sql = """
            INSERT INTO ship_navigation (ship_entity_id, target_x, target_y, speed, mode, heading_deg, remaining_hours, target_entity_id)
            VALUES (@id, @tx, @ty, @sp, 'target', NULL, NULL, @targetEntity)
            ON CONFLICT (ship_entity_id) DO NOTHING
            """;

        await using var cmd = new NpgsqlCommand(sql, conn);
        cmd.Parameters.AddWithValue("id", shipEntityId);
        cmd.Parameters.AddWithValue("tx", targetX);
        cmd.Parameters.AddWithValue("ty", targetY);
        cmd.Parameters.AddWithValue("sp", speed);
        cmd.Parameters.AddWithValue("targetEntity", targetEntityId.HasValue ? targetEntityId.Value : DBNull.Value);

        var rows = await cmd.ExecuteNonQueryAsync(ct);
        if (rows == 0)
            throw new InvalidOperationException("Ship already has an active course");
    }

    /// <summary>
    /// Возвращает координаты корабля и активный курс (если есть).
    /// </summary>
    public async Task<(long X, long Y, long? TargetX, long? TargetY, long? Speed)?> GetStatusAsync(
        long shipEntityId, CancellationToken ct = default)
    {
        await using var conn = new NpgsqlConnection(_connectionString);
        await conn.OpenAsync(ct);

        const string sql = """
            SELECT e.x, e.y, COALESCE(t.x, n.target_x), COALESCE(t.y, n.target_y), n.speed
            FROM world_entities e
            LEFT JOIN ship_navigation n ON n.ship_entity_id = e.id
            LEFT JOIN world_entities t ON t.id = n.target_entity_id
            WHERE e.id = @id
            """;

        await using var cmd = new NpgsqlCommand(sql, conn);
        cmd.Parameters.AddWithValue("id", shipEntityId);

        await using var reader = await cmd.ExecuteReaderAsync(ct);
        if (!await reader.ReadAsync(ct))
            return null;

        var x = reader.GetInt64(0);
        var y = reader.GetInt64(1);
        var targetX = reader.IsDBNull(2) ? (long?)null : reader.GetInt64(2);
        var targetY = reader.IsDBNull(3) ? (long?)null : reader.GetInt64(3);
        var speed = reader.IsDBNull(4) ? (long?)null : reader.GetInt64(4);

        return (x, y, targetX, targetY, speed);
    }

    /// <summary>
    /// Все корабли в пути с их координатами.
    /// </summary>
    public async Task<IReadOnlyList<(long ShipId, long X, long Y, long TargetX, long TargetY, long Speed)>>
        GetActiveCoursesAsync(CancellationToken ct = default)
    {
        await using var conn = new NpgsqlConnection(_connectionString);
        await conn.OpenAsync(ct);

        const string sql = """
            SELECT e.id, e.x, e.y, COALESCE(t.x, n.target_x), COALESCE(t.y, n.target_y), n.speed
            FROM ship_navigation n
            JOIN world_entities e ON e.id = n.ship_entity_id
            LEFT JOIN world_entities t ON t.id = n.target_entity_id
            """;

        await using var cmd = new NpgsqlCommand(sql, conn);
        await using var reader = await cmd.ExecuteReaderAsync(ct);

        var results = new List<(long, long, long, long, long, long)>();
        while (await reader.ReadAsync(ct))
        {
            results.Add((
                reader.GetInt64(0),
                reader.GetInt64(1),
                reader.GetInt64(2),
                reader.GetInt64(3),
                reader.GetInt64(4),
                reader.GetInt64(5)
            ));
        }

        return results;
    }

    /// <summary>
    /// Обновляет координаты корабля и (если arrived == true) удаляет активный курс.
    /// </summary>
    public async Task UpdateShipPositionAsync(
        long shipEntityId, long newX, long newY, bool arrived, CancellationToken ct = default)
    {
        await using var conn = new NpgsqlConnection(_connectionString);
        await conn.OpenAsync(ct);

        await using var tx = await conn.BeginTransactionAsync(ct);

        // Обновляем координаты
        await using (var cmd = new NpgsqlCommand(
            "UPDATE world_entities SET x = @x, y = @y WHERE id = @id", conn, tx))
        {
            cmd.Parameters.AddWithValue("x", newX);
            cmd.Parameters.AddWithValue("y", newY);
            cmd.Parameters.AddWithValue("id", shipEntityId);
            await cmd.ExecuteNonQueryAsync(ct);
        }

        // Если прибыли — удаляем курс
        if (arrived)
        {
            await using (var cmd = new NpgsqlCommand(
                "DELETE FROM ship_navigation WHERE ship_entity_id = @id", conn, tx))
            {
                cmd.Parameters.AddWithValue("id", shipEntityId);
                await cmd.ExecuteNonQueryAsync(ct);
            }
        }

        await tx.CommitAsync(ct);
    }

    /// <summary>
    /// Очищает таблицу ship_navigation (при перегенерации мира).
    /// </summary>
    public async Task ClearAllAsync(CancellationToken ct = default)
    {
        await using var conn = new NpgsqlConnection(_connectionString);
        await conn.OpenAsync(ct);

        await using var cmd = new NpgsqlCommand("DELETE FROM ship_navigation", conn);
        await cmd.ExecuteNonQueryAsync(ct);
    }

    /// <summary>
    /// Задаёт курс по азимуту 0..359° на заданное число часов (без кнопки «Стоп»).
    /// </summary>
    public async Task SetHeadingCourseAsync(
        long shipEntityId, int headingDeg, long hours, long speed, CancellationToken ct = default)
    {
        var normalizedDeg = ((headingDeg % 360) + 360) % 360;
        await using var conn = new NpgsqlConnection(_connectionString);
        await conn.OpenAsync(ct);

        const string sql = """
            INSERT INTO ship_navigation (ship_entity_id, target_x, target_y, speed, mode, heading_deg, remaining_hours, remaining_seconds)
            VALUES (@id, 0, 0, @sp, 'heading', @deg, @hours, @seconds)
            ON CONFLICT (ship_entity_id) DO NOTHING
            """;

        await using var cmd = new NpgsqlCommand(sql, conn);
        cmd.Parameters.AddWithValue("id", shipEntityId);
        cmd.Parameters.AddWithValue("sp", speed);
        cmd.Parameters.AddWithValue("deg", normalizedDeg);
        cmd.Parameters.AddWithValue("hours", hours);
        cmd.Parameters.AddWithValue("seconds", hours * 3600L);

        var rows = await cmd.ExecuteNonQueryAsync(ct);
        if (rows == 0)
            throw new InvalidOperationException("Ship already has an active course");
    }

    /// <summary>
    /// Возвращает расширенный статус корабля (включая mode, heading_deg, remaining_hours).
    /// </summary>
    public async Task<ActiveCourseRecord?> GetFullStatusAsync(long shipEntityId, CancellationToken ct = default)
    {
        await using var conn = new NpgsqlConnection(_connectionString);
        await conn.OpenAsync(ct);

        const string sql = """
            SELECT e.id, e.x, e.y,
                   COALESCE(t.x, n.target_x), COALESCE(t.y, n.target_y),
                   n.speed, n.mode, n.heading_deg, n.remaining_hours, n.remaining_seconds,
                   n.target_entity_id
            FROM world_entities e
            LEFT JOIN ship_navigation n ON n.ship_entity_id = e.id
            LEFT JOIN world_entities t ON t.id = n.target_entity_id
            WHERE e.id = @id
            """;

        await using var cmd = new NpgsqlCommand(sql, conn);
        cmd.Parameters.AddWithValue("id", shipEntityId);

        await using var reader = await cmd.ExecuteReaderAsync(ct);
        if (!await reader.ReadAsync(ct))
            return null;

        var hasCourse = !reader.IsDBNull(6);
        return new ActiveCourseRecord
        {
            ShipId = reader.GetInt64(0),
            X = reader.GetInt64(1),
            Y = reader.GetInt64(2),
            TargetX = reader.IsDBNull(3) ? 0 : reader.GetInt64(3),
            TargetY = reader.IsDBNull(4) ? 0 : reader.GetInt64(4),
            Speed = reader.IsDBNull(5) ? 42 : reader.GetInt64(5),
            Mode = hasCourse ? reader.GetString(6) : "idle",
            HeadingDeg = reader.IsDBNull(7) ? null : reader.GetInt32(7),
            RemainingHours = reader.IsDBNull(8) ? null : reader.GetInt64(8),
            RemainingSeconds = reader.IsDBNull(9) ? null : reader.GetInt64(9),
            TargetEntityId = reader.IsDBNull(10) ? null : reader.GetInt64(10),
        };
    }

    /// <summary>
    /// Все активные курсы с режимом ('target' или 'heading').
    /// </summary>
    public async Task<IReadOnlyList<ActiveCourseRecord>> GetActiveCourseDetailsAsync(CancellationToken ct = default)
    {
        await using var conn = new NpgsqlConnection(_connectionString);
        await conn.OpenAsync(ct);

        const string sql = """
            SELECT e.id, e.x, e.y,
                   COALESCE(t.x, n.target_x), COALESCE(t.y, n.target_y),
                   n.speed, n.mode, n.heading_deg, n.remaining_hours, n.remaining_seconds,
                   n.target_entity_id
            FROM ship_navigation n
            JOIN world_entities e ON e.id = n.ship_entity_id
            LEFT JOIN world_entities t ON t.id = n.target_entity_id
            """;

        await using var cmd = new NpgsqlCommand(sql, conn);
        await using var reader = await cmd.ExecuteReaderAsync(ct);

        var results = new List<ActiveCourseRecord>();
        while (await reader.ReadAsync(ct))
        {
            results.Add(new ActiveCourseRecord
            {
                ShipId = reader.GetInt64(0),
                X = reader.GetInt64(1),
                Y = reader.GetInt64(2),
                TargetX = reader.GetInt64(3),
                TargetY = reader.GetInt64(4),
                Speed = reader.GetInt64(5),
                Mode = reader.GetString(6),
                HeadingDeg = reader.IsDBNull(7) ? null : reader.GetInt32(7),
                RemainingHours = reader.IsDBNull(8) ? null : reader.GetInt64(8),
                RemainingSeconds = reader.IsDBNull(9) ? null : reader.GetInt64(9),
                TargetEntityId = reader.IsDBNull(10) ? null : reader.GetInt64(10),
            });
        }

        return results;
    }

    /// <summary>Пакетно читает режимы курса (id → mode) одним SELECT без N+1.</summary>
    public async Task<IReadOnlyDictionary<long, string>> GetCourseModesAsync(
        IReadOnlyCollection<long> shipIds, CancellationToken ct = default)
    {
        var ids = shipIds.Where(id => id > 0).Distinct().ToArray();
        var result = new Dictionary<long, string>();
        if (ids.Length == 0)
            return result;

        await using var conn = new NpgsqlConnection(_connectionString);
        await conn.OpenAsync(ct);

        const string sql = "SELECT ship_entity_id, mode FROM ship_navigation WHERE ship_entity_id = ANY(@ids)";
        await using var cmd = new NpgsqlCommand(sql, conn);
        cmd.Parameters.AddWithValue("ids", ids);
        await using var reader = await cmd.ExecuteReaderAsync(ct);
        while (await reader.ReadAsync(ct))
            result[reader.GetInt64(0)] = reader.GetString(1);
        return result;
    }

    /// <summary>
    /// Обновляет координаты корабля и оставшиеся часы (для режима heading) или закрывает курс при прибытии.
    /// </summary>
    public Task UpdateShipStepAsync(
        long shipEntityId, long newX, long newY, bool arrived, long? nextRemainingHours, CancellationToken ct = default) =>
        UpdateShipStepAsync(shipEntityId, newX, newY, arrived, nextRemainingHours, null, ct);

    public async Task UpdateShipStepAsync(
        long shipEntityId,
        long newX,
        long newY,
        bool arrived,
        long? nextRemainingHours,
        long? nextRemainingSeconds,
        CancellationToken ct = default)
    {
        await using var conn = new NpgsqlConnection(_connectionString);
        await conn.OpenAsync(ct);
        await using var tx = await conn.BeginTransactionAsync(ct);

        await using (var cmd = new NpgsqlCommand(
            "UPDATE world_entities SET x = @x, y = @y WHERE id = @id", conn, tx))
        {
            cmd.Parameters.AddWithValue("x", newX);
            cmd.Parameters.AddWithValue("y", newY);
            cmd.Parameters.AddWithValue("id", shipEntityId);
            await cmd.ExecuteNonQueryAsync(ct);
        }

        if (arrived)
        {
            await using var cmd = new NpgsqlCommand(
                "DELETE FROM ship_navigation WHERE ship_entity_id = @id", conn, tx);
            cmd.Parameters.AddWithValue("id", shipEntityId);
            await cmd.ExecuteNonQueryAsync(ct);
        }
        else if (nextRemainingHours.HasValue || nextRemainingSeconds.HasValue)
        {
            await using var cmd = new NpgsqlCommand(
                "UPDATE ship_navigation SET remaining_hours = COALESCE(@rem, remaining_hours), remaining_seconds = COALESCE(@sec, remaining_seconds) WHERE ship_entity_id = @id", conn, tx);
            cmd.Parameters.AddWithValue("rem", nextRemainingHours.HasValue ? nextRemainingHours.Value : DBNull.Value);
            cmd.Parameters.AddWithValue("sec", nextRemainingSeconds.HasValue ? nextRemainingSeconds.Value : DBNull.Value);
            cmd.Parameters.AddWithValue("id", shipEntityId);
            await cmd.ExecuteNonQueryAsync(ct);
        }

        await tx.CommitAsync(ct);
    }
}