using Npgsql;

namespace Izotope.Infrastructure.Postgres;

public sealed partial class NavigationRepository
{
    /// <summary>
    /// Пакетно читает полные курсы по набору id одним SELECT (без N+1).
    /// Сырые координаты остаются на сервере и не сериализуются в API.
    /// </summary>
    public async Task<IReadOnlyDictionary<long, ActiveCourseRecord>> GetDetailsByShipIdsAsync(
        IReadOnlyCollection<long> shipIds, CancellationToken ct = default)
    {
        var ids = shipIds.Where(id => id > 0).Distinct().ToArray();
        var result = new Dictionary<long, ActiveCourseRecord>();
        if (ids.Length == 0)
            return result;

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
            WHERE n.ship_entity_id = ANY(@ids)
            """;

        await using var cmd = new NpgsqlCommand(sql, conn);
        cmd.Parameters.AddWithValue("ids", ids);
        await using var reader = await cmd.ExecuteReaderAsync(ct);
        while (await reader.ReadAsync(ct))
        {
            var record = new ActiveCourseRecord
            {
                ShipId = reader.GetInt64(0),
                X = reader.GetInt64(1),
                Y = reader.GetInt64(2),
                TargetX = reader.IsDBNull(3) ? 0 : reader.GetInt64(3),
                TargetY = reader.IsDBNull(4) ? 0 : reader.GetInt64(4),
                Speed = reader.IsDBNull(5) ? 0 : reader.GetInt64(5),
                Mode = reader.IsDBNull(6) ? "idle" : reader.GetString(6),
                HeadingDeg = reader.IsDBNull(7) ? null : reader.GetInt32(7),
                RemainingHours = reader.IsDBNull(8) ? null : reader.GetInt64(8),
                RemainingSeconds = reader.IsDBNull(9) ? null : reader.GetInt64(9),
                TargetEntityId = reader.IsDBNull(10) ? null : reader.GetInt64(10),
            };
            result[record.ShipId] = record;
        }

        return result;
    }
}
