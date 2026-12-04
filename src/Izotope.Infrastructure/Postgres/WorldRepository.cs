using Npgsql;

namespace Izotope.Infrastructure.Postgres;

/// <summary>
/// Репозиторий для работы с таблицей world_entities.
/// Обеспечивает пакетную вставку через PostgreSQL COPY и чтение обзора мира.
/// </summary>
public sealed class WorldRepository
{
    private readonly string _connectionString;

    public WorldRepository(string connectionString)
    {
        ArgumentNullException.ThrowIfNull(connectionString);
        _connectionString = connectionString;
    }

    /// <summary>
    /// Пакетная вставка записей через двоичный протокол COPY.
    /// </summary>
    public async Task BulkInsertAsync(IReadOnlyList<WorldEntityRecord> records, CancellationToken ct = default)
    {
        if (records.Count == 0) return;

        await using var conn = new NpgsqlConnection(_connectionString);
        await conn.OpenAsync(ct);

        await using var writer = conn.BeginBinaryImport(
            "COPY world_entities (id, template_name, display_name, x, y, slots) FROM STDIN (FORMAT BINARY)");

        foreach (var record in records)
        {
            writer.StartRow();
            writer.Write(record.Id, NpgsqlTypes.NpgsqlDbType.Bigint);
            writer.Write(record.TemplateName, NpgsqlTypes.NpgsqlDbType.Text);
            writer.Write(record.DisplayName, NpgsqlTypes.NpgsqlDbType.Text);
            writer.Write(record.X, NpgsqlTypes.NpgsqlDbType.Bigint);
            writer.Write(record.Y, NpgsqlTypes.NpgsqlDbType.Bigint);
            writer.Write(record.SlotsJson, NpgsqlTypes.NpgsqlDbType.Jsonb);
        }

        await writer.CompleteAsync(ct);
    }

    /// <summary>
    /// Очищает все записи из world_entities.
    /// </summary>
    public async Task ClearAllAsync(CancellationToken ct = default)
    {
        await using var conn = new NpgsqlConnection(_connectionString);
        await conn.OpenAsync(ct);

        await using var cmd = new NpgsqlCommand("DELETE FROM world_entities", conn);
        await cmd.ExecuteNonQueryAsync(ct);
    }

    /// <summary>
    /// Возвращает количество сущностей по каждому шаблону.
    /// </summary>
    public async Task<IReadOnlyList<(string TemplateName, long Count)>> GetEntityCountsByTemplateAsync(
        CancellationToken ct = default)
    {
        await using var conn = new NpgsqlConnection(_connectionString);
        await conn.OpenAsync(ct);

        const string sql = """
            SELECT template_name, COUNT(*) AS cnt
            FROM world_entities
            GROUP BY template_name
            ORDER BY template_name
            """;

        await using var cmd = new NpgsqlCommand(sql, conn);
        await using var reader = await cmd.ExecuteReaderAsync(ct);

        var results = new List<(string, long)>();
        while (await reader.ReadAsync(ct))
        {
            results.Add((reader.GetString(0), reader.GetInt64(1)));
        }

        return results;
    }

    /// <summary>
    /// Возвращает общее количество сущностей в мире.
    /// </summary>
    public async Task<long> GetTotalEntityCountAsync(CancellationToken ct = default)
    {
        await using var conn = new NpgsqlConnection(_connectionString);
        await conn.OpenAsync(ct);

        await using var cmd = new NpgsqlCommand("SELECT COUNT(*) FROM world_entities", conn);
        var result = await cmd.ExecuteScalarAsync(ct);
        return result is long l ? l : 0;
    }

    /// <summary>
    /// Возвращает записи сущностей с ограничением по количеству (для веб-клиента).
    /// </summary>
    public async Task<IReadOnlyList<WorldEntityRecord>> GetEntitiesAsync(
        int limit = 200, int offset = 0, CancellationToken ct = default)
    {
        await using var conn = new NpgsqlConnection(_connectionString);
        await conn.OpenAsync(ct);

        const string sql = """
            SELECT id, template_name, display_name, x, y, slots::text
            FROM world_entities
            ORDER BY id
            LIMIT @limit OFFSET @offset
            """;

        await using var cmd = new NpgsqlCommand(sql, conn);
        cmd.Parameters.AddWithValue("limit", limit);
        cmd.Parameters.AddWithValue("offset", offset);

        await using var reader = await cmd.ExecuteReaderAsync(ct);

        var results = new List<WorldEntityRecord>();
        while (await reader.ReadAsync(ct))
        {
            results.Add(new WorldEntityRecord
            {
                Id = reader.GetInt64(0),
                TemplateName = reader.GetString(1),
                DisplayName = reader.GetString(2),
                X = reader.GetInt64(3),
                Y = reader.GetInt64(4),
                SlotsJson = reader.GetString(5)
            });
        }

        return results;
    }

    /// <summary>
    /// Возвращает первую запись с указанным template_name (или null, если нет).
    /// </summary>
    public async Task<WorldEntityRecord?> GetFirstByTemplateAsync(
        string templateName, CancellationToken ct = default)
    {
        await using var conn = new NpgsqlConnection(_connectionString);
        await conn.OpenAsync(ct);

        const string sql = """
            SELECT id, template_name, display_name, x, y, slots::text
            FROM world_entities
            WHERE template_name = @template
            ORDER BY id
            LIMIT 1
            """;

        await using var cmd = new NpgsqlCommand(sql, conn);
        cmd.Parameters.AddWithValue("template", templateName);

        await using var reader = await cmd.ExecuteReaderAsync(ct);

        if (await reader.ReadAsync(ct))
        {
            return new WorldEntityRecord
            {
                Id = reader.GetInt64(0),
                TemplateName = reader.GetString(1),
                DisplayName = reader.GetString(2),
                X = reader.GetInt64(3),
                Y = reader.GetInt64(4),
                SlotsJson = reader.GetString(5)
            };
        }

        return null;
    }

    /// <summary>
    /// Возвращает все сущности мира в компактном виде для технической карты.
    /// </summary>
    public async Task<IReadOnlyList<WorldMapPoint>> GetAllMapPointsAsync(CancellationToken ct = default)
    {
        await using var conn = new NpgsqlConnection(_connectionString);
        await conn.OpenAsync(ct);

        const string sql = """
            SELECT id, template_name, display_name, x, y
            FROM world_entities
            """;

        await using var cmd = new NpgsqlCommand(sql, conn);
        await using var reader = await cmd.ExecuteReaderAsync(ct);

        var results = new List<WorldMapPoint>(131_072);
        while (await reader.ReadAsync(ct))
        {
            var tpl = reader.GetString(1);
            byte kind = tpl switch
            {
                "Star" => 0,
                "RockyPlanet" => 1,
                "GasPlanet" => 2,
                "PlayerShip" => 3,
                _ => 255,
            };
            results.Add(new WorldMapPoint(
                reader.GetInt64(0),
                kind,
                reader.GetString(2),
                reader.GetInt64(3),
                reader.GetInt64(4)));
        }

        return results;
    }

    /// <summary>
    /// Возвращает все корабли игроков (id, x, y).
    /// </summary>
    public async Task<IReadOnlyList<(long Id, long X, long Y)>> GetAllPlayerShipsAsync(CancellationToken ct = default)
    {
        await using var conn = new NpgsqlConnection(_connectionString);
        await conn.OpenAsync(ct);

        const string sql = "SELECT id, x, y FROM world_entities WHERE template_name = 'PlayerShip'";
        await using var cmd = new NpgsqlCommand(sql, conn);
        await using var reader = await cmd.ExecuteReaderAsync(ct);

        var list = new List<(long, long, long)>();
        while (await reader.ReadAsync(ct))
            list.Add((reader.GetInt64(0), reader.GetInt64(1), reader.GetInt64(2)));
        return list;
    }

    /// <summary>
    /// Находит ID ближайшей звезды к точке (x, y) для честного списания звёздного ветра в TigerBeetle.
    /// </summary>
    public async Task<long?> FindNearestStarIdAsync(long x, long y, CancellationToken ct = default)
    {
        await using var conn = new NpgsqlConnection(_connectionString);
        await conn.OpenAsync(ct);

        const string sql = """
            SELECT id
            FROM world_entities
            WHERE template_name = 'Star'
            ORDER BY ((x - @x)::numeric * (x - @x)::numeric + (y - @y)::numeric * (y - @y)::numeric) ASC
            LIMIT 1
            """;

        await using var cmd = new NpgsqlCommand(sql, conn);
        cmd.Parameters.AddWithValue("x", x);
        cmd.Parameters.AddWithValue("y", y);
        var res = await cmd.ExecuteScalarAsync(ct);
        return res is long id ? id : null;
    }
}