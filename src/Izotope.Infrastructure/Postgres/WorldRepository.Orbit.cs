using Npgsql;

namespace Izotope.Infrastructure.Postgres;

/// <summary>Часовое обновление позиций орбит и привязанных к планетам объектов.</summary>
public sealed partial class WorldRepository
{
    /// <summary>Минимальная выборка (без slots/properties) для пересчёта орбит и якорей.</summary>
    public async Task<IReadOnlyList<WorldOrbitRow>> GetOrbitRowsAsync(CancellationToken ct = default)
    {
        await using var conn = new NpgsqlConnection(_connectionString);
        await conn.OpenAsync(ct);

        const string sql = """
            SELECT id, template_name, x, y, parent_entity_id, COALESCE(state, '{}'::jsonb)::text
            FROM world_entities
            WHERE state ? 'orbit' OR state ? 'anchor' OR template_name = 'Star'
            ORDER BY id
            """;

        await using var cmd = new NpgsqlCommand(sql, conn);
        await using var reader = await cmd.ExecuteReaderAsync(ct);
        var rows = new List<WorldOrbitRow>();
        while (await reader.ReadAsync(ct))
        {
            rows.Add(new WorldOrbitRow
            {
                Id = reader.GetInt64(0),
                TemplateName = reader.GetString(1),
                X = reader.GetInt64(2),
                Y = reader.GetInt64(3),
                ParentEntityId = reader.IsDBNull(4) ? null : reader.GetInt64(4),
                State = reader.GetString(5),
            });
        }

        return rows;
    }

    /// <summary>Лёгкая выборка позиций/состояний без slots для расчёта скоростей контактов.</summary>
    public async Task<IReadOnlyList<Izotope.Core.Storage.WorldEntityRecord>> GetMotionRowsByIdsAsync(
        IReadOnlyCollection<long> entityIds,
        CancellationToken ct = default)
    {
        var ids = entityIds.Where(id => id > 0).Distinct().ToArray();
        if (ids.Length == 0)
            return [];

        await using var conn = new NpgsqlConnection(_connectionString);
        await conn.OpenAsync(ct);
        const string sql = """
            SELECT id, template_name, x, y, COALESCE(state, '{}'::jsonb)::text
            FROM world_entities
            WHERE id = ANY(@ids)
            ORDER BY id
            """;
        await using var cmd = new NpgsqlCommand(sql, conn);
        cmd.Parameters.AddWithValue("ids", ids);
        await using var reader = await cmd.ExecuteReaderAsync(ct);
        var rows = new List<Izotope.Core.Storage.WorldEntityRecord>();
        while (await reader.ReadAsync(ct))
        {
            rows.Add(new Izotope.Core.Storage.WorldEntityRecord
            {
                Id = reader.GetInt64(0),
                TemplateName = reader.GetString(1),
                X = reader.GetInt64(2),
                Y = reader.GetInt64(3),
                State = reader.GetString(4),
            });
        }

        return rows;
    }

    /// <summary>Какие из двинувшихся сущностей уже открыты игроками (для обновления тумана войны).</summary>
    public async Task<IReadOnlyList<long>> GetDiscoveredEntityIdsAsync(
        IReadOnlyCollection<long> entityIds, CancellationToken ct = default)
    {
        var ids = entityIds.Where(id => id > 0).Distinct().ToArray();
        if (ids.Length == 0)
            return [];

        await using var conn = new NpgsqlConnection(_connectionString);
        await conn.OpenAsync(ct);
        await using var cmd = new NpgsqlCommand(
            "SELECT DISTINCT entity_id FROM player_discovered_entities WHERE entity_id = ANY(@ids)", conn);
        cmd.Parameters.AddWithValue("ids", ids);
        await using var reader = await cmd.ExecuteReaderAsync(ct);
        var result = new List<long>();
        while (await reader.ReadAsync(ct))
            result.Add(reader.GetInt64(0));
        return result;
    }

    /// <summary>
    /// Одной транзакцией: обновляет координаты двинувшихся сущностей (планет и якорей),
    /// синхронизирует target_x/target_y/target_glyph у открытых игроками объектов
    /// и запоминает завершённый игровой час орбиты.
    /// </summary>
    public async Task<int> ApplyOrbitMovesAsync(
        IReadOnlyList<(long Id, long X, long Y)> moves,
        IReadOnlyList<(long EntityId, long X, long Y, string Glyph)> discoveries,
        long completedHour,
        CancellationToken ct = default)
    {
        await using var conn = new NpgsqlConnection(_connectionString);
        await conn.OpenAsync(ct);
        await using var tx = await conn.BeginTransactionAsync(ct);
        var changed = 0;

        if (moves.Count > 0)
        {
            const string moveSql = """
                WITH moves AS (
                    SELECT * FROM unnest(@ids::bigint[], @xs::bigint[], @ys::bigint[])
                        AS m(id, x, y)
                )
                UPDATE world_entities e
                SET x = m.x, y = m.y
                FROM moves m
                WHERE e.id = m.id AND (e.x <> m.x OR e.y <> m.y)
                """;
            await using var cmd = new NpgsqlCommand(moveSql, conn, tx);
            cmd.Parameters.AddWithValue("ids", moves.Select(m => m.Id).ToArray());
            cmd.Parameters.AddWithValue("xs", moves.Select(m => m.X).ToArray());
            cmd.Parameters.AddWithValue("ys", moves.Select(m => m.Y).ToArray());
            changed = await cmd.ExecuteNonQueryAsync(ct);
        }

        if (discoveries.Count > 0)
        {
            const string discoverySql = """
                WITH positions AS (
                    SELECT * FROM unnest(
                        @dids::bigint[], @dxs::bigint[], @dys::bigint[], @glyphs::text[])
                        AS p(id, x, y, glyph)
                )
                UPDATE player_discovered_entities d
                SET target_x = p.x,
                    target_y = p.y,
                    target_glyph = p.glyph
                FROM positions p
                WHERE d.entity_id = p.id
                  AND (d.target_x <> p.x OR d.target_y <> p.y OR d.target_glyph <> p.glyph)
                """;
            await using var cmd = new NpgsqlCommand(discoverySql, conn, tx);
            cmd.Parameters.AddWithValue("dids", discoveries.Select(d => d.EntityId).ToArray());
            cmd.Parameters.AddWithValue("dxs", discoveries.Select(d => d.X).ToArray());
            cmd.Parameters.AddWithValue("dys", discoveries.Select(d => d.Y).ToArray());
            cmd.Parameters.AddWithValue("glyphs", discoveries.Select(d => d.Glyph).ToArray());
            await cmd.ExecuteNonQueryAsync(ct);
        }

        await using (var clock = new NpgsqlCommand(
            "UPDATE world_state SET orbit_last_hour = GREATEST(orbit_last_hour, @hour) WHERE id = 1",
            conn, tx))
        {
            clock.Parameters.AddWithValue("hour", Math.Max(0, completedHour));
            await clock.ExecuteNonQueryAsync(ct);
        }

        await tx.CommitAsync(ct);
        return changed;
    }
}
