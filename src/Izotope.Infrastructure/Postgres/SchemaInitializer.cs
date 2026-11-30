using Npgsql;

namespace Izotope.Infrastructure.Postgres;

/// <summary>
/// Автоматически создаёт таблицы при первом запуске (миграция без EF Core).
/// </summary>
public sealed class SchemaInitializer
{
    private readonly string _connectionString;

    public SchemaInitializer(string connectionString)
    {
        ArgumentNullException.ThrowIfNull(connectionString);
        _connectionString = connectionString;
    }

    /// <summary>
    /// Создаёт таблицу world_entities, если её нет.
    /// </summary>
    public async Task InitializeAsync(CancellationToken ct = default)
    {
        await using var conn = new NpgsqlConnection(_connectionString);
        await conn.OpenAsync(ct);

        const string sql = """
            CREATE TABLE IF NOT EXISTS world_entities (
                id              BIGINT PRIMARY KEY,
                template_name   TEXT        NOT NULL,
                display_name    TEXT        NOT NULL,
                x               BIGINT      NOT NULL,
                y               BIGINT      NOT NULL,
                slots           JSONB       NOT NULL DEFAULT '{}'::jsonb
            );

            CREATE INDEX IF NOT EXISTS idx_world_entities_template
                ON world_entities (template_name);

            CREATE INDEX IF NOT EXISTS idx_world_entities_coords
                ON world_entities (x, y);
            """;

        await using var cmd = new NpgsqlCommand(sql, conn);
        await cmd.ExecuteNonQueryAsync(ct);
    }
}