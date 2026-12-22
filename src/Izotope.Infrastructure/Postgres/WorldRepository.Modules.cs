using Izotope.Core.Storage;
using Npgsql;

namespace Izotope.Infrastructure.Postgres;

/// <summary>Запросы прикреплённых к кораблю ShipModule (parent_entity_id).</summary>
public sealed partial class WorldRepository
{
    public async Task<IReadOnlyList<WorldEntityRecord>> GetMountedModulesAsync(
        long parentEntityId,
        CancellationToken ct = default)
    {
        var map = await GetMountedModulesByParentsAsync([parentEntityId], ct);
        return map.TryGetValue(parentEntityId, out var modules) ? modules : [];
    }

    public async Task<IReadOnlyDictionary<long, IReadOnlyList<WorldEntityRecord>>> GetMountedModulesByParentsAsync(
        IReadOnlyCollection<long> parentIds,
        CancellationToken ct = default)
    {
        var ids = parentIds.Where(id => id > 0).Distinct().ToArray();
        var result = new Dictionary<long, IReadOnlyList<WorldEntityRecord>>();
        if (ids.Length == 0)
            return result;

        await using var conn = new NpgsqlConnection(_connectionString);
        await conn.OpenAsync(ct);
        const string sql = """
            SELECT id, template_name, display_name, x, y, slots::text, parent_entity_id,
                   blueprint_id, properties::text, state::text, controller_player_id
            FROM world_entities
            WHERE parent_entity_id = ANY(@ids) AND template_name = 'ShipModule'
            ORDER BY parent_entity_id, id
            """;
        await using var cmd = new NpgsqlCommand(sql, conn);
        cmd.Parameters.AddWithValue("ids", ids);
        await using var reader = await cmd.ExecuteReaderAsync(ct);
        var grouped = new Dictionary<long, List<WorldEntityRecord>>();
        while (await reader.ReadAsync(ct))
        {
            var parentId = reader.GetInt64(6);
            if (!grouped.TryGetValue(parentId, out var list))
            {
                list = [];
                grouped[parentId] = list;
            }
            list.Add(new WorldEntityRecord
            {
                Id = reader.GetInt64(0),
                TemplateName = reader.GetString(1),
                DisplayName = reader.GetString(2),
                X = reader.GetInt64(3),
                Y = reader.GetInt64(4),
                SlotsJson = reader.GetString(5),
                ParentEntityId = parentId,
                BlueprintId = reader.IsDBNull(7) ? null : reader.GetString(7),
                Properties = ReadProperties(reader.GetString(8)),
                State = reader.GetString(9),
                ControllerPlayerId = reader.IsDBNull(10) ? null : reader.GetInt64(10),
            });
        }

        foreach (var (parentId, list) in grouped)
            result[parentId] = list;
        return result;
    }

    public async Task<bool> SetParentAndCoordsAsync(
        long entityId,
        long? parentEntityId,
        long x,
        long y,
        CancellationToken ct = default)
    {
        await using var conn = new NpgsqlConnection(_connectionString);
        await conn.OpenAsync(ct);
        const string sql = """
            UPDATE world_entities
            SET parent_entity_id = @parent, x = @x, y = @y
            WHERE id = @id AND template_name = 'ShipModule'
            """;
        await using var cmd = new NpgsqlCommand(sql, conn);
        cmd.Parameters.Add(new NpgsqlParameter("parent", NpgsqlTypes.NpgsqlDbType.Bigint)
        {
            Value = parentEntityId.HasValue ? parentEntityId.Value : DBNull.Value,
        });
        cmd.Parameters.AddWithValue("x", x);
        cmd.Parameters.AddWithValue("y", y);
        cmd.Parameters.AddWithValue("id", entityId);
        return await cmd.ExecuteNonQueryAsync(ct) > 0;
    }

    public async Task<IReadOnlyList<long>> SyncMountedModuleCoordsAsync(
        long parentEntityId,
        long x,
        long y,
        CancellationToken ct = default)
    {
        await using var conn = new NpgsqlConnection(_connectionString);
        await conn.OpenAsync(ct);
        const string sql = """
            UPDATE world_entities
            SET x = @x, y = @y
            WHERE parent_entity_id = @parent AND template_name = 'ShipModule'
            RETURNING id
            """;
        await using var cmd = new NpgsqlCommand(sql, conn);
        cmd.Parameters.AddWithValue("parent", parentEntityId);
        cmd.Parameters.AddWithValue("x", x);
        cmd.Parameters.AddWithValue("y", y);
        await using var reader = await cmd.ExecuteReaderAsync(ct);
        var ids = new List<long>();
        while (await reader.ReadAsync(ct))
            ids.Add(reader.GetInt64(0));
        return ids;
    }
}
