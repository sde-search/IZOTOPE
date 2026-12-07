using Npgsql;

namespace Izotope.Infrastructure.Postgres;

/// <summary>
/// Таблица custom_blueprints: чертежи, собранные в лаборатории.
/// </summary>
public sealed class CustomBlueprintRepository
{
    private readonly string _connectionString;

    public CustomBlueprintRepository(string connectionString)
    {
        ArgumentNullException.ThrowIfNull(connectionString);
        _connectionString = connectionString;
    }

    public async Task<IReadOnlyList<StoredCustomBlueprint>> ListAsync(CancellationToken ct = default)
    {
        await using var conn = new NpgsqlConnection(_connectionString);
        await conn.OpenAsync(ct);
        await using var cmd = new NpgsqlCommand(
            """
            SELECT blueprint_id, display_name, category, result_template, graph_json::text
            FROM custom_blueprints
            ORDER BY updated_at DESC, blueprint_id
            """, conn);

        var rows = new List<StoredCustomBlueprint>();
        await using var reader = await cmd.ExecuteReaderAsync(ct);
        while (await reader.ReadAsync(ct))
            rows.Add(Read(reader));
        return rows;
    }

    public async Task<StoredCustomBlueprint?> FindAsync(string blueprintId, CancellationToken ct = default)
    {
        await using var conn = new NpgsqlConnection(_connectionString);
        await conn.OpenAsync(ct);
        await using var cmd = new NpgsqlCommand(
            """
            SELECT blueprint_id, display_name, category, result_template, graph_json::text
            FROM custom_blueprints
            WHERE blueprint_id = @id
            """, conn);
        cmd.Parameters.AddWithValue("id", blueprintId);
        await using var reader = await cmd.ExecuteReaderAsync(ct);
        return await reader.ReadAsync(ct) ? Read(reader) : null;
    }

    public async Task UpsertAsync(StoredCustomBlueprint row, CancellationToken ct = default)
    {
        await using var conn = new NpgsqlConnection(_connectionString);
        await conn.OpenAsync(ct);
        await using var cmd = new NpgsqlCommand(
            """
            INSERT INTO custom_blueprints
                (blueprint_id, display_name, category, result_template, graph_json, updated_at)
            VALUES (@id, @name, @category, @template, @graph::jsonb, NOW())
            ON CONFLICT (blueprint_id) DO UPDATE SET
                display_name = EXCLUDED.display_name,
                category = EXCLUDED.category,
                result_template = EXCLUDED.result_template,
                graph_json = EXCLUDED.graph_json,
                updated_at = NOW()
            """, conn);
        cmd.Parameters.AddWithValue("id", row.BlueprintId);
        cmd.Parameters.AddWithValue("name", row.DisplayName);
        cmd.Parameters.AddWithValue("category", row.Category);
        cmd.Parameters.AddWithValue("template", row.ResultTemplate);
        cmd.Parameters.AddWithValue("graph", row.GraphJson);
        await cmd.ExecuteNonQueryAsync(ct);
    }

    public async Task<bool> DeleteAsync(string blueprintId, CancellationToken ct = default)
    {
        await using var conn = new NpgsqlConnection(_connectionString);
        await conn.OpenAsync(ct);
        await using var cmd = new NpgsqlCommand(
            "DELETE FROM custom_blueprints WHERE blueprint_id = @id", conn);
        cmd.Parameters.AddWithValue("id", blueprintId);
        return await cmd.ExecuteNonQueryAsync(ct) > 0;
    }

    private static StoredCustomBlueprint Read(NpgsqlDataReader reader) => new()
    {
        BlueprintId = reader.GetString(0),
        DisplayName = reader.GetString(1),
        Category = reader.GetString(2),
        ResultTemplate = reader.GetString(3),
        GraphJson = reader.GetString(4),
    };
}
