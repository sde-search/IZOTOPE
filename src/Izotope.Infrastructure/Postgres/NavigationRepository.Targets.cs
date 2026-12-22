using Izotope.Core.Simulation;
using Npgsql;

namespace Izotope.Infrastructure.Postgres;

public sealed partial class NavigationRepository
{
    /// <summary>
    /// При движении планеты пересчитывает цель и параметры курса для кораблей
    /// с ship_navigation.target_entity_id = planetId (все в одной транзакции).
    /// </summary>
    public async Task<int> RetargetCoursesAsync(
        IReadOnlyDictionary<long, (long X, long Y)> targetPositions,
        CancellationToken ct = default)
    {
        if (targetPositions.Count == 0)
            return 0;

        await using var conn = new NpgsqlConnection(_connectionString);
        await conn.OpenAsync(ct);
        await using var tx = await conn.BeginTransactionAsync(ct);

        const string selectSql = """
            SELECT n.ship_entity_id, s.x, s.y, n.target_entity_id, n.speed
            FROM ship_navigation n
            JOIN world_entities s ON s.id = n.ship_entity_id
            WHERE n.mode = 'target'
              AND n.target_entity_id = ANY(@ids)
            """;
        var rows = new List<(long ShipId, long ShipX, long ShipY, long TargetId, long Speed)>();
        await using (var select = new NpgsqlCommand(selectSql, conn, tx))
        {
            select.Parameters.AddWithValue("ids", targetPositions.Keys.ToArray());
            await using var reader = await select.ExecuteReaderAsync(ct);
            while (await reader.ReadAsync(ct))
                rows.Add((reader.GetInt64(0), reader.GetInt64(1), reader.GetInt64(2),
                    reader.GetInt64(3), reader.IsDBNull(4) ? 1 : Math.Max(1, reader.GetInt64(4))));
        }

        var updated = 0;
        foreach (var (shipId, shipX, shipY, targetId, speed) in rows)
        {
            if (!targetPositions.TryGetValue(targetId, out var target))
                continue;
            var (txCoord, tyCoord) = target;
            var distance = IntegerMath.Sqrt(WaveGeometry.DistSq(shipX, shipY, txCoord, tyCoord));
            var distLong = distance > (UInt128)long.MaxValue ? long.MaxValue : (long)distance;
            var heading = WaveGeometry.ApproximateBearingDeg(shipX, shipY, txCoord, tyCoord);
            var remainingHours = speed > 0 ? (distLong + speed - 1) / speed : 0L;
            var scaled = distance * (UInt128)3600 + (UInt128)(speed - 1);
            var secondsBig = speed > 0 ? scaled / (UInt128)speed : UInt128.Zero;
            var remainingSeconds = secondsBig > (UInt128)long.MaxValue
                ? long.MaxValue
                : (long)secondsBig;
            await using var upd = new NpgsqlCommand(
                """
                UPDATE ship_navigation
                SET target_x = @tx, target_y = @ty, heading_deg = @hd,
                    remaining_hours = @rh, remaining_seconds = @rs
                WHERE ship_entity_id = @id
                """, conn, tx);
            upd.Parameters.AddWithValue("tx", txCoord);
            upd.Parameters.AddWithValue("ty", tyCoord);
            upd.Parameters.AddWithValue("hd", heading);
            upd.Parameters.AddWithValue("rh", remainingHours);
            upd.Parameters.AddWithValue("rs", remainingSeconds);
            upd.Parameters.AddWithValue("id", shipId);
            updated += await upd.ExecuteNonQueryAsync(ct);
        }

        await tx.CommitAsync(ct);
        return updated;
    }
}
