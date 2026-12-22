using Npgsql;

namespace Izotope.Infrastructure.Postgres;

/// <summary>Публичные сброшенные контейнеры: снятие владельца/родителя и маркер state["cargo.container"].</summary>
public sealed partial class WorldRepository
{
    public async Task<bool> ReleaseAsPublicContainerAsync(
        long entityId,
        long x,
        long y,
        string containerStateJson,
        CancellationToken ct = default)
    {
        await using var conn = new NpgsqlConnection(_connectionString);
        await conn.OpenAsync(ct);

        const string sql = """
            UPDATE world_entities
            SET parent_entity_id = NULL,
                controller_player_id = NULL,
                x = @x,
                y = @y,
                state = COALESCE(state, '{}'::jsonb) || jsonb_build_object(@key, @state::jsonb)
            WHERE id = @id AND template_name = 'ShipModule'
            """;
        await using var cmd = new NpgsqlCommand(sql, conn);
        cmd.Parameters.AddWithValue("x", x);
        cmd.Parameters.AddWithValue("y", y);
        cmd.Parameters.AddWithValue("key", "cargo.container");
        cmd.Parameters.AddWithValue("state", containerStateJson);
        cmd.Parameters.AddWithValue("id", entityId);
        return await cmd.ExecuteNonQueryAsync(ct) > 0;
    }
}
