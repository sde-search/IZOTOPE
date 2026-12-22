using Izotope.Core.Storage;
using Npgsql;

namespace Izotope.Infrastructure.Postgres;

/// <summary>Посадка/взлёт: state["landed"], state["anchor"] и координаты/смонтированные модули.</summary>
public sealed partial class WorldRepository
{
    /// <summary>Атомарно переводит корабль в точку планеты, пишет state["landed"] и anchor (0,0), двигает модули.</summary>
    public async Task<IReadOnlyList<long>> SetLandedWithCoordsAsync(
        long entityId,
        long planetId,
        long x,
        long y,
        CancellationToken ct = default)
    {
        await using var conn = new NpgsqlConnection(_connectionString);
        await conn.OpenAsync(ct);
        await using var tx = await conn.BeginTransactionAsync(ct);

        const string shipSql = """
            UPDATE world_entities
            SET x = @x,
                y = @y,
                state = jsonb_set(
                    jsonb_set(
                        COALESCE(state, '{}'::jsonb),
                        ARRAY['anchor'],
                        jsonb_build_object('entityId', @planetId, 'dx', 0, 'dy', 0),
                        true),
                    ARRAY['landed'],
                    jsonb_build_object('planetId', @planetId),
                    true)
            WHERE id = @id
            """;
        await using (var ship = new NpgsqlCommand(shipSql, conn, tx))
        {
            ship.Parameters.AddWithValue("x", x);
            ship.Parameters.AddWithValue("y", y);
            ship.Parameters.AddWithValue("planetId", planetId);
            ship.Parameters.AddWithValue("id", entityId);
            await ship.ExecuteNonQueryAsync(ct);
        }

        var moduleIds = new List<long>();
        const string modulesSql = """
            UPDATE world_entities
            SET x = @x, y = @y
            WHERE parent_entity_id = @parent AND template_name = 'ShipModule'
            RETURNING id
            """;
        await using (var modules = new NpgsqlCommand(modulesSql, conn, tx))
        {
            modules.Parameters.AddWithValue("x", x);
            modules.Parameters.AddWithValue("y", y);
            modules.Parameters.AddWithValue("parent", entityId);
            await using var reader = await modules.ExecuteReaderAsync(ct);
            while (await reader.ReadAsync(ct))
                moduleIds.Add(reader.GetInt64(0));
        }

        await tx.CommitAsync(ct);
        return moduleIds;
    }

    /// <summary>Удаляет state["landed"], оставляя anchor и остальные ключи состояния.</summary>
    public async Task ClearLandedAsync(long entityId, CancellationToken ct = default)
    {
        await using var conn = new NpgsqlConnection(_connectionString);
        await conn.OpenAsync(ct);
        await using var cmd = new NpgsqlCommand(
            "UPDATE world_entities SET state = COALESCE(state, '{}'::jsonb) - 'landed' WHERE id = @id",
            conn);
        cmd.Parameters.AddWithValue("id", entityId);
        await cmd.ExecuteNonQueryAsync(ct);
    }

    /// <summary>Ближайшая планета в пределах радиуса (Евклидово расстояние).</summary>
    public async Task<WorldEntityRecord?> FindNearbyPlanetAsync(
        long x,
        long y,
        long radius,
        CancellationToken ct = default)
    {
        var nearest = await FindNearestPlanetsInOrbitAsync([(1, x, y)], Math.Max(0, radius), ct);
        return nearest.TryGetValue(1, out var hit)
            ? await GetEntityWithSlotsAsync(hit.PlanetId, ct)
            : null;
    }

    /// <summary>
    /// Пакетный поиск ближайшей планеты в радиусе для набора точек (один SQL, без N+1).
    /// Возвращает ownerId → (planetId, displayName).
    /// </summary>
    public async Task<IReadOnlyDictionary<long, (long PlanetId, string? Name)>> FindNearestPlanetsInOrbitAsync(
        IReadOnlyList<(long Id, long X, long Y)> points,
        long radius,
        CancellationToken ct = default)
    {
        var source = points.Where(point => point.Id > 0).ToArray();
        var result = new Dictionary<long, (long PlanetId, string? Name)>();
        if (source.Length == 0 || radius < 0)
            return result;

        await using var conn = new NpgsqlConnection(_connectionString);
        await conn.OpenAsync(ct);
        const string sql = """
            WITH pts AS (
                SELECT * FROM unnest(@ids::bigint[], @xs::bigint[], @ys::bigint[]) AS p(id, x, y)
            ), candidates AS (
                SELECT p.id AS owner_id,
                       e.id AS planet_id,
                       e.display_name,
                       ((e.x::numeric - p.x::numeric) * (e.x::numeric - p.x::numeric)
                        + (e.y::numeric - p.y::numeric) * (e.y::numeric - p.y::numeric)) AS dist_sq
                FROM pts p
                JOIN world_entities e
                  ON e.template_name IN ('Planet', 'RockyPlanet', 'GasPlanet')
                 AND e.id <> p.id
                 AND e.x BETWEEN p.x - @radius AND p.x + @radius
                 AND e.y BETWEEN p.y - @radius AND p.y + @radius
                WHERE ((e.x::numeric - p.x::numeric) * (e.x::numeric - p.x::numeric)
                     + (e.y::numeric - p.y::numeric) * (e.y::numeric - p.y::numeric))
                      <= (@radius::numeric * @radius::numeric)
            )
            SELECT DISTINCT ON (owner_id) owner_id, planet_id, display_name
            FROM candidates
            ORDER BY owner_id, dist_sq ASC, planet_id ASC
            """;
        await using var cmd = new NpgsqlCommand(sql, conn);
        cmd.Parameters.AddWithValue("ids", source.Select(point => point.Id).ToArray());
        cmd.Parameters.AddWithValue("xs", source.Select(point => point.X).ToArray());
        cmd.Parameters.AddWithValue("ys", source.Select(point => point.Y).ToArray());
        cmd.Parameters.AddWithValue("radius", radius);
        await using var reader = await cmd.ExecuteReaderAsync(ct);
        while (await reader.ReadAsync(ct))
        {
            var ownerId = reader.GetInt64(0);
            var planetId = reader.GetInt64(1);
            var name = reader.IsDBNull(2) ? null : reader.GetString(2);
            result[ownerId] = (planetId, string.IsNullOrWhiteSpace(name) ? null : name.Trim());
        }

        return result;
    }
}
