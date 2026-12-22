using System.Text.Json;
using Izotope.Core.Constants;
using Izotope.Core.Storage;
using Npgsql;

namespace Izotope.Infrastructure.Postgres;

/// <summary>
/// Репозиторий для работы с таблицей world_entities.
/// Обеспечивает пакетную вставку через PostgreSQL COPY и чтение обзора мира.
/// </summary>
public sealed partial class WorldRepository : IWorldRepository, IMechanicEntityStore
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

        await using (var writer = conn.BeginBinaryImport(
            "COPY world_entities (id, template_name, display_name, x, y, slots, blueprint_id, properties, state, parent_entity_id, controller_player_id) " +
            "FROM STDIN (FORMAT BINARY)"))
        {
            foreach (var record in records)
            {
                writer.StartRow();
                writer.Write(record.Id, NpgsqlTypes.NpgsqlDbType.Bigint);
                writer.Write(record.TemplateName, NpgsqlTypes.NpgsqlDbType.Text);
                writer.Write(record.DisplayName, NpgsqlTypes.NpgsqlDbType.Text);
                writer.Write(record.X, NpgsqlTypes.NpgsqlDbType.Bigint);
                writer.Write(record.Y, NpgsqlTypes.NpgsqlDbType.Bigint);
                writer.Write(record.SlotsJson, NpgsqlTypes.NpgsqlDbType.Jsonb);
                if (record.BlueprintId == null)
                    writer.WriteNull();
                else
                    writer.Write(record.BlueprintId, NpgsqlTypes.NpgsqlDbType.Text);
                writer.Write(SerializeProperties(record.Properties), NpgsqlTypes.NpgsqlDbType.Jsonb);
                writer.Write(record.State, NpgsqlTypes.NpgsqlDbType.Jsonb);
                if (record.ParentEntityId == null)
                    writer.WriteNull();
                else
                    writer.Write(record.ParentEntityId.Value, NpgsqlTypes.NpgsqlDbType.Bigint);
                if (record.ControllerPlayerId == null)
                    writer.WriteNull();
                else
                    writer.Write(record.ControllerPlayerId.Value, NpgsqlTypes.NpgsqlDbType.Bigint);
            }

            await writer.CompleteAsync(ct);
        }

        // Issue #83: после Genesis (BulkInsert) next_entity_id должен быть выше max(id),
        // иначе AllocateEntityIdAsync выдаст занятый id (например, для NPC-цивилизаций).
        await using var stateCmd = new NpgsqlCommand(
            """
            UPDATE world_state
            SET next_entity_id = GREATEST(
                next_entity_id,
                (SELECT COALESCE(MAX(id), 999) + 1 FROM world_entities))
            WHERE id = 1
            """, conn);
        await stateCmd.ExecuteNonQueryAsync(ct);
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
            SELECT id, template_name, display_name, x, y, slots::text, blueprint_id, properties::text, state::text, controller_player_id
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
                SlotsJson = reader.GetString(5),
                BlueprintId = reader.IsDBNull(6) ? null : reader.GetString(6),
                Properties = ReadProperties(reader.GetString(7)),
                State = reader.GetString(8),
                ControllerPlayerId = reader.IsDBNull(9) ? null : reader.GetInt64(9),
            });
        }

        return results;
    }

    /// <summary>
    /// Возвращает корабль игрока и все сущности под его управлением (controller_player_id).
    /// </summary>
    public async Task<IReadOnlyList<WorldEntityRecord>> GetOwnedEntitiesAsync(
        long playerId, long shipId, CancellationToken ct = default)
    {
        await using var conn = new NpgsqlConnection(_connectionString);
        await conn.OpenAsync(ct);

        const string sql = """
            SELECT id, template_name, display_name, x, y, slots::text, blueprint_id, properties::text, state::text, parent_entity_id, controller_player_id
            FROM world_entities
            WHERE id = @shipId OR controller_player_id = @playerId
            ORDER BY CASE WHEN id = @shipId THEN 0 ELSE 1 END, id
            """;

        await using var cmd = new NpgsqlCommand(sql, conn);
        cmd.Parameters.AddWithValue("playerId", playerId);
        cmd.Parameters.AddWithValue("shipId", shipId);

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
                SlotsJson = reader.GetString(5),
                BlueprintId = reader.IsDBNull(6) ? null : reader.GetString(6),
                Properties = ReadProperties(reader.GetString(7)),
                State = reader.GetString(8),
                ParentEntityId = reader.IsDBNull(9) ? null : reader.GetInt64(9),
                ControllerPlayerId = reader.IsDBNull(10) ? null : reader.GetInt64(10),
            });
        }

        return results;
    }

    /// <summary>
    /// Возвращает все записи мира (для агрегатов обзора).
    /// </summary>
    public async Task<IReadOnlyList<WorldEntityRecord>> GetAllEntitiesAsync(CancellationToken ct = default)
    {
        await using var conn = new NpgsqlConnection(_connectionString);
        await conn.OpenAsync(ct);

        const string sql = """
            SELECT id, template_name, display_name, x, y, slots::text, blueprint_id, properties::text, state::text, controller_player_id
            FROM world_entities
            ORDER BY id
            """;

        await using var cmd = new NpgsqlCommand(sql, conn);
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
                SlotsJson = reader.GetString(5),
                BlueprintId = reader.IsDBNull(6) ? null : reader.GetString(6),
                Properties = ReadProperties(reader.GetString(7)),
                State = reader.GetString(8),
                ControllerPlayerId = reader.IsDBNull(9) ? null : reader.GetInt64(9),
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
            SELECT id, template_name, display_name, x, y, slots::text, blueprint_id, properties::text, state::text, controller_player_id
            FROM world_entities
            WHERE template_name = @template
               OR (@template = 'PlayerShip' AND template_name = 'Ship')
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
                SlotsJson = reader.GetString(5),
                BlueprintId = reader.IsDBNull(6) ? null : reader.GetString(6),
                Properties = ReadProperties(reader.GetString(7)),
                State = reader.GetString(8),
                ControllerPlayerId = reader.IsDBNull(9) ? null : reader.GetInt64(9),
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
            SELECT id, template_name, display_name, x, y, blueprint_id
            FROM world_entities
            """;

        await using var cmd = new NpgsqlCommand(sql, conn);
        await using var reader = await cmd.ExecuteReaderAsync(ct);

        var results = new List<WorldMapPoint>(131_072);
        while (await reader.ReadAsync(ct))
        {
            var tpl = reader.GetString(1);
            results.Add(new WorldMapPoint(
                reader.GetInt64(0),
                EntityTemplates.GetMapKind(tpl),
                reader.GetString(2),
                reader.GetInt64(3),
                reader.GetInt64(4),
                reader.IsDBNull(5) ? null : reader.GetString(5)));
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

        const string sql = "SELECT id, x, y FROM world_entities WHERE template_name IN ('PlayerShip', 'Ship')";
        await using var cmd = new NpgsqlCommand(sql, conn);
        await using var reader = await cmd.ExecuteReaderAsync(ct);

        var list = new List<(long, long, long)>();
        while (await reader.ReadAsync(ct))
            list.Add((reader.GetInt64(0), reader.GetInt64(1), reader.GetInt64(2)));
        return list;
    }

    /// <summary>
    /// Находит ID ближайшей звезды к точке (x, y) с использованием индекса idx_world_entities_coords
    /// (расширяющийся квадрат 100k → 350k → 1.2M, полный скан только в крайнем войде).
    /// </summary>
    public async Task<long?> FindNearestStarIdAsync(long x, long y, CancellationToken ct = default)
    {
        await using var conn = new NpgsqlConnection(_connectionString);
        await conn.OpenAsync(ct);

        long[] radii = [100_000L, 350_000L, 1_200_000L];
        const string boxSql = """
            SELECT id
            FROM world_entities
            WHERE template_name = @tpl
              AND x BETWEEN @minX AND @maxX
              AND y BETWEEN @minY AND @maxY
            ORDER BY ((x - @x)::numeric * (x - @x)::numeric + (y - @y)::numeric * (y - @y)::numeric) ASC
            LIMIT 1
            """;

        foreach (var r in radii)
        {
            await using var cmd = new NpgsqlCommand(boxSql, conn);
            cmd.Parameters.AddWithValue("tpl", EntityTemplates.Star);
            cmd.Parameters.AddWithValue("minX", x - r);
            cmd.Parameters.AddWithValue("maxX", x + r);
            cmd.Parameters.AddWithValue("minY", y - r);
            cmd.Parameters.AddWithValue("maxY", y + r);
            cmd.Parameters.AddWithValue("x", x);
            cmd.Parameters.AddWithValue("y", y);
            var res = await cmd.ExecuteScalarAsync(ct);
            if (res is long foundId)
                return foundId;
        }

        const string fallbackSql = """
            SELECT id
            FROM world_entities
            WHERE template_name = @tpl
            ORDER BY ((x - @x)::numeric * (x - @x)::numeric + (y - @y)::numeric * (y - @y)::numeric) ASC
            LIMIT 1
            """;

        await using var fb = new NpgsqlCommand(fallbackSql, conn);
        fb.Parameters.AddWithValue("tpl", EntityTemplates.Star);
        fb.Parameters.AddWithValue("x", x);
        fb.Parameters.AddWithValue("y", y);
        var fbRes = await fb.ExecuteScalarAsync(ct);
        return fbRes is long id ? id : null;
    }

    /// <summary>
    /// Ближайшая звезда с квадратом расстояния (целые числа). Используется радиусом сбора топлива.
    /// </summary>
    public async Task<(long Id, long DistanceSquared)?> FindNearestStarAsync(
        long x,
        long y,
        CancellationToken ct = default)
    {
        await using var conn = new NpgsqlConnection(_connectionString);
        await conn.OpenAsync(ct);

        long[] radii = [100_000L, 350_000L, 1_200_000L];
        const string boxSql = """
            SELECT id,
                   ((x - @x)::numeric * (x - @x)::numeric + (y - @y)::numeric * (y - @y)::numeric)::bigint AS dist
            FROM world_entities
            WHERE template_name = @tpl
              AND x BETWEEN @minX AND @maxX
              AND y BETWEEN @minY AND @maxY
            ORDER BY dist ASC
            LIMIT 1
            """;

        foreach (var r in radii)
        {
            await using var cmd = new NpgsqlCommand(boxSql, conn);
            cmd.Parameters.AddWithValue("tpl", EntityTemplates.Star);
            cmd.Parameters.AddWithValue("minX", x - r);
            cmd.Parameters.AddWithValue("maxX", x + r);
            cmd.Parameters.AddWithValue("minY", y - r);
            cmd.Parameters.AddWithValue("maxY", y + r);
            cmd.Parameters.AddWithValue("x", x);
            cmd.Parameters.AddWithValue("y", y);
            await using var reader = await cmd.ExecuteReaderAsync(ct);
            if (await reader.ReadAsync(ct))
                return (reader.GetInt64(0), reader.GetInt64(1));
        }

        const string fallbackSql = """
            SELECT id,
                   ((x - @x)::numeric * (x - @x)::numeric + (y - @y)::numeric * (y - @y)::numeric)::bigint AS dist
            FROM world_entities
            WHERE template_name = @tpl
            ORDER BY dist ASC
            LIMIT 1
            """;

        await using var fb = new NpgsqlCommand(fallbackSql, conn);
        fb.Parameters.AddWithValue("tpl", EntityTemplates.Star);
        fb.Parameters.AddWithValue("x", x);
        fb.Parameters.AddWithValue("y", y);
        await using var fbReader = await fb.ExecuteReaderAsync(ct);
        return await fbReader.ReadAsync(ct)
            ? (fbReader.GetInt64(0), fbReader.GetInt64(1))
            : null;
    }

    /// <summary>ID основного корабля активного игрока-владельца.</summary>
    public async Task<long?> FindPlayerShipIdAsync(
        long controllerPlayerId,
        CancellationToken ct = default)
    {
        await using var conn = new NpgsqlConnection(_connectionString);
        await conn.OpenAsync(ct);

        const string sql = """
            SELECT ship_entity_id
            FROM players
            WHERE id = @id AND is_active = TRUE
            LIMIT 1
            """;

        await using var cmd = new NpgsqlCommand(sql, conn);
        cmd.Parameters.AddWithValue("id", controllerPlayerId);
        var result = await cmd.ExecuteScalarAsync(ct);
        return result is long shipId ? shipId : null;
    }

    /// <summary>
    /// Возвращает сущность по ID вместе с деревом слотов (slots::text) и parent_entity_id.
    /// </summary>
    public async Task<WorldEntityRecord?> GetEntityWithSlotsAsync(long entityId, CancellationToken ct = default)
    {
        await using var conn = new NpgsqlConnection(_connectionString);
        await conn.OpenAsync(ct);

        const string sql = """
            SELECT id, template_name, display_name, x, y, slots::text, parent_entity_id, blueprint_id, properties::text, state::text, controller_player_id
            FROM world_entities
            WHERE id = @id
            """;

        await using var cmd = new NpgsqlCommand(sql, conn);
        cmd.Parameters.AddWithValue("id", entityId);

        await using var reader = await cmd.ExecuteReaderAsync(ct);
        if (!await reader.ReadAsync(ct))
            return null;

        return new WorldEntityRecord
        {
            Id = reader.GetInt64(0),
            TemplateName = reader.GetString(1),
            DisplayName = reader.GetString(2),
            X = reader.GetInt64(3),
            Y = reader.GetInt64(4),
            SlotsJson = reader.GetString(5),
            ParentEntityId = reader.IsDBNull(6) ? null : reader.GetInt64(6),
            BlueprintId = reader.IsDBNull(7) ? null : reader.GetString(7),
            Properties = ReadProperties(reader.GetString(8)),
            State = reader.GetString(9),
            ControllerPlayerId = reader.IsDBNull(10) ? null : reader.GetInt64(10),
        };
    }

    /// <summary>Пакетно читает сущности по списку id (для aging-only Active Set одним запросом).</summary>
    public async Task<IReadOnlyList<WorldEntityRecord>> GetEntitiesWithSlotsByIdsAsync(
        IReadOnlyCollection<long> ids, CancellationToken ct = default)
    {
        var requested = ids.Where(id => id > 0).Distinct().ToArray();
        if (requested.Length == 0)
            return [];
        await using var conn = new NpgsqlConnection(_connectionString);
        await conn.OpenAsync(ct);
        const string sql = """
            SELECT id, template_name, display_name, x, y, slots::text, parent_entity_id, blueprint_id, properties::text, state::text, controller_player_id
            FROM world_entities
            WHERE id = ANY(@ids)
            """;
        await using var cmd = new NpgsqlCommand(sql, conn);
        cmd.Parameters.AddWithValue("ids", requested);
        await using var reader = await cmd.ExecuteReaderAsync(ct);
        var results = new List<WorldEntityRecord>(requested.Length);
        while (await reader.ReadAsync(ct))
        {
            results.Add(new WorldEntityRecord
            {
                Id = reader.GetInt64(0),
                TemplateName = reader.GetString(1),
                DisplayName = reader.GetString(2),
                X = reader.GetInt64(3),
                Y = reader.GetInt64(4),
                SlotsJson = reader.GetString(5),
                ParentEntityId = reader.IsDBNull(6) ? null : reader.GetInt64(6),
                BlueprintId = reader.IsDBNull(7) ? null : reader.GetString(7),
                Properties = ReadProperties(reader.GetString(8)),
                State = reader.GetString(9),
                ControllerPlayerId = reader.IsDBNull(10) ? null : reader.GetInt64(10),
            });
        }
        return results;
    }

    /// <summary>Все сущности, у которых подключены свойства-механики.</summary>
    public async Task<IReadOnlyList<WorldEntityRecord>> GetEntitiesWithPropertiesAsync(
        CancellationToken ct = default)
    {
        var all = await GetAllEntitiesAsync(ct);
        return all.Where(entity => entity.Properties.Count > 0).ToList();
    }

    /// <summary>Записывает состояние одной механики в JSONB-объект state.</summary>
    public async Task UpdateMechanicStateAsync(
        long entityId, string mechanicKey, string json, CancellationToken ct = default)
    {
        await using var conn = new NpgsqlConnection(_connectionString);
        await conn.OpenAsync(ct);

        const string sql = """
            UPDATE world_entities
            SET state = jsonb_set(COALESCE(state, '{}'::jsonb), ARRAY[@key], @json::jsonb, true)
            WHERE id = @id
            """;

        await using var cmd = new NpgsqlCommand(sql, conn);
        cmd.Parameters.AddWithValue("id", entityId);
        cmd.Parameters.AddWithValue("key", mechanicKey);
        cmd.Parameters.AddWithValue("json", json);
        await cmd.ExecuteNonQueryAsync(ct);
    }

    /// <summary>Атомарно обновляет несколько ключей механик в world_entities.state одним UPDATE.</summary>
    public async Task UpdateMechanicStatesAsync(
        long entityId, IReadOnlyDictionary<string, string> states, CancellationToken ct = default)
    {
        if (states.Count == 0)
            return;

        await using var conn = new NpgsqlConnection(_connectionString);
        await conn.OpenAsync(ct);

        var patch = "{" + string.Join(",", states.Select(pair =>
            JsonSerializer.Serialize(pair.Key) + ":" + pair.Value)) + "}";
        const string sql = """
            UPDATE world_entities
            SET state = COALESCE(state, '{}'::jsonb) || @patch::jsonb
            WHERE id = @id
            """;

        await using var cmd = new NpgsqlCommand(sql, conn);
        cmd.Parameters.AddWithValue("id", entityId);
        cmd.Parameters.AddWithValue("patch", patch);
        await cmd.ExecuteNonQueryAsync(ct);
    }

    /// <summary>Читает JSON одного ключа механики из world_entities.state; "{}" если ключа нет.</summary>
    public async Task<string> GetMechanicStateAsync(
        long entityId, string mechanicKey, CancellationToken ct = default)
    {
        await using var conn = new NpgsqlConnection(_connectionString);
        await conn.OpenAsync(ct);

        const string sql = """
            SELECT COALESCE(state -> @key, '{}'::jsonb)::text
            FROM world_entities
            WHERE id = @id
            """;

        await using var cmd = new NpgsqlCommand(sql, conn);
        cmd.Parameters.AddWithValue("id", entityId);
        cmd.Parameters.AddWithValue("key", mechanicKey);
        var result = await cmd.ExecuteScalarAsync(ct);
        return result as string ?? "{}";
    }

    public async Task<bool> DeleteEntityAsync(long entityId, CancellationToken ct = default)
    {
        await using var conn = new NpgsqlConnection(_connectionString);
        await conn.OpenAsync(ct);
        await using var cmd = new NpgsqlCommand("DELETE FROM world_entities WHERE id = @id", conn);
        cmd.Parameters.AddWithValue("id", entityId);
        return await cmd.ExecuteNonQueryAsync(ct) > 0;
    }

    /// <summary>Выделяет следующий id сущности из world_state (монотонно, переживает перезапуск).</summary>
    public async Task<long> AllocateEntityIdAsync(CancellationToken ct = default)
    {
        await using var conn = new NpgsqlConnection(_connectionString);
        await conn.OpenAsync(ct);

        const string sql = """
            UPDATE world_state
            SET next_entity_id = next_entity_id + 1
            WHERE id = 1
            RETURNING next_entity_id - 1
            """;

        await using var cmd = new NpgsqlCommand(sql, conn);
        var result = await cmd.ExecuteScalarAsync(ct);
        return result is long value
            ? value
            : throw new InvalidOperationException("world_state.next_entity_id не настроен.");
    }

    /// <summary>
    /// SQL-ускорение поиска цели добычи. Вызывается из WorldView как IMiningTargetLookup,
    /// не из общего IWorldView.
    /// </summary>
    public async Task<WorldEntityRecord?> FindNearestAllowedTargetAsync(
        long minerId,
        long x,
        long y,
        long radius,
        string targetFilter,
        long? minerControllerId,
        LedgerId? substance = null,
        CancellationToken ct = default)
    {
        await using var conn = new NpgsqlConnection(_connectionString);
        await conn.OpenAsync(ct);

        var filter = (targetFilter ?? "").Trim().ToLowerInvariant();
        var targetSql = filter switch
        {
            "star" => "AND template_name = 'Star'",
            "planet" => "AND template_name IN ('Planet', 'RockyPlanet', 'GasPlanet')",
            _ => "",
        };
        var radiusSql = radius > 0
            ? "AND x BETWEEN @minX AND @maxX AND y BETWEEN @minY AND @maxY"
            : "";
        var substanceSql = substance.HasValue
            ? """
              AND EXISTS (
                SELECT 1 FROM ledger_accounts la
                WHERE la.entity_id = world_entities.id
                  AND la.ledger_id = @substance
                  AND la.credits > la.debits)
              """
            : "";

        var sql = $"""
            SELECT id, template_name, display_name, x, y, slots::text, blueprint_id, properties::text, state::text, controller_player_id
            FROM world_entities
            WHERE id <> @minerId
              AND template_name NOT IN ('PlayerShip', 'Ship', 'Civilization')
              {targetSql}
              AND (
                template_name IN ('Star', 'Planet', 'RockyPlanet', 'GasPlanet')
                OR controller_player_id IS NULL
                OR (@minerController IS NOT NULL AND controller_player_id = @minerController)
              )
              {radiusSql}
              {substanceSql}
            ORDER BY ((x::numeric - @x) * (x::numeric - @x) + (y::numeric - @y) * (y::numeric - @y)) ASC, id ASC
            LIMIT 1
            """;

        await using var cmd = new NpgsqlCommand(sql, conn);
        cmd.Parameters.AddWithValue("minerId", minerId);
        cmd.Parameters.AddWithValue("x", x);
        cmd.Parameters.AddWithValue("y", y);
        cmd.Parameters.Add(new NpgsqlParameter("minerController", NpgsqlTypes.NpgsqlDbType.Bigint)
        {
            Value = minerControllerId.HasValue ? minerControllerId.Value : DBNull.Value,
        });
        if (substance.HasValue)
        {
            cmd.Parameters.Add(new NpgsqlParameter("substance", NpgsqlTypes.NpgsqlDbType.Integer)
            {
                Value = checked((int)substance.Value.Value),
            });
        }
        if (radius > 0)
        {
            cmd.Parameters.AddWithValue("minX", ClampToLong((Int128)x - radius));
            cmd.Parameters.AddWithValue("maxX", ClampToLong((Int128)x + radius));
            cmd.Parameters.AddWithValue("minY", ClampToLong((Int128)y - radius));
            cmd.Parameters.AddWithValue("maxY", ClampToLong((Int128)y + radius));
        }

        await using var reader = await cmd.ExecuteReaderAsync(ct);
        if (!await reader.ReadAsync(ct))
            return null;

        return new WorldEntityRecord
        {
            Id = reader.GetInt64(0),
            TemplateName = reader.GetString(1),
            DisplayName = reader.GetString(2),
            X = reader.GetInt64(3),
            Y = reader.GetInt64(4),
            SlotsJson = reader.GetString(5),
            BlueprintId = reader.IsDBNull(6) ? null : reader.GetString(6),
            Properties = ReadProperties(reader.GetString(7)),
            State = reader.GetString(8),
            ControllerPlayerId = reader.IsDBNull(9) ? null : reader.GetInt64(9),
        };
    }

    /// <summary>Есть ли сущности с parent_entity_id = entityId.</summary>
    public async Task<bool> HasChildrenAsync(long entityId, CancellationToken ct = default)
    {
        await using var conn = new NpgsqlConnection(_connectionString);
        await conn.OpenAsync(ct);

        const string sql = """
            SELECT EXISTS (
                SELECT 1 FROM world_entities
                WHERE parent_entity_id = @id
                   OR state -> 'anchor' ->> 'entityId' = @idText
            )
            """;

        await using var cmd = new NpgsqlCommand(sql, conn);
        cmd.Parameters.AddWithValue("id", entityId);
        cmd.Parameters.AddWithValue("idText", entityId.ToString(System.Globalization.CultureInfo.InvariantCulture));
        return await cmd.ExecuteScalarAsync(ct) is true;
    }

    private static long ClampToLong(Int128 value) =>
        value < long.MinValue ? long.MinValue
        : value > long.MaxValue ? long.MaxValue
        : (long)value;

    /// <summary>Ближайшие сущности в квадрате (для IWorldView механик).</summary>
    public async Task<IReadOnlyList<WorldEntityRecord>> FindNearbyAsync(
        long x, long y, long radius, int limit, CancellationToken ct = default)
    {
        await using var conn = new NpgsqlConnection(_connectionString);
        await conn.OpenAsync(ct);

        const string sql = """
            SELECT id, template_name, display_name, x, y, slots::text, blueprint_id, properties::text, state::text, controller_player_id
            FROM world_entities
            WHERE x BETWEEN @minX AND @maxX
              AND y BETWEEN @minY AND @maxY
            ORDER BY ((x - @x)::numeric * (x - @x)::numeric + (y - @y)::numeric * (y - @y)::numeric) ASC
            LIMIT @limit
            """;

        await using var cmd = new NpgsqlCommand(sql, conn);
        cmd.Parameters.AddWithValue("x", x);
        cmd.Parameters.AddWithValue("y", y);
        cmd.Parameters.AddWithValue("minX", x - radius);
        cmd.Parameters.AddWithValue("maxX", x + radius);
        cmd.Parameters.AddWithValue("minY", y - radius);
        cmd.Parameters.AddWithValue("maxY", y + radius);
        cmd.Parameters.AddWithValue("limit", limit);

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
                SlotsJson = reader.GetString(5),
                BlueprintId = reader.IsDBNull(6) ? null : reader.GetString(6),
                Properties = ReadProperties(reader.GetString(7)),
                State = reader.GetString(8),
                ControllerPlayerId = reader.IsDBNull(9) ? null : reader.GetInt64(9),
            });
        }

        return results;
    }

    /// <summary>Сущности точно в точке (x, y) без усечения лимитом (для проверки коллизий результата).</summary>
    public async Task<IReadOnlyList<WorldEntityRecord>> FindAtAsync(
        long x, long y, CancellationToken ct = default)
    {
        await using var conn = new NpgsqlConnection(_connectionString);
        await conn.OpenAsync(ct);

        const string sql = """
            SELECT id, template_name, display_name, x, y, slots::text, blueprint_id, properties::text, state::text, controller_player_id
            FROM world_entities
            WHERE x = @x AND y = @y
            ORDER BY id
            """;

        await using var cmd = new NpgsqlCommand(sql, conn);
        cmd.Parameters.AddWithValue("x", x);
        cmd.Parameters.AddWithValue("y", y);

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
                SlotsJson = reader.GetString(5),
                BlueprintId = reader.IsDBNull(6) ? null : reader.GetString(6),
                Properties = ReadProperties(reader.GetString(7)),
                State = reader.GetString(8),
                ControllerPlayerId = reader.IsDBNull(9) ? null : reader.GetInt64(9),
            });
        }

        return results;
    }

    /// <summary>
    /// Атомарно обновляет дерево слотов (JSONB) у сущности.
    /// </summary>
    public async Task UpdateSlotsAsync(long entityId, string slotsJson, CancellationToken ct = default)
    {
        await using var conn = new NpgsqlConnection(_connectionString);
        await conn.OpenAsync(ct);

        const string sql = """
            UPDATE world_entities
            SET slots = @slots::jsonb
            WHERE id = @id
            """;

        await using var cmd = new NpgsqlCommand(sql, conn);
        cmd.Parameters.AddWithValue("id", entityId);
        cmd.Parameters.AddWithValue("slots", slotsJson);
        await cmd.ExecuteNonQueryAsync(ct);
    }

    internal static string SerializeProperties(IReadOnlyList<string> properties) =>
        JsonSerializer.Serialize(properties);

    internal static IReadOnlyList<string> ReadProperties(string json) =>
        string.IsNullOrWhiteSpace(json)
            ? []
            : JsonSerializer.Deserialize<List<string>>(json) ?? [];

    /// <summary>
    /// Имя шаблона сущности. Нужно, чтобы иконка совпала с видом на карте.
    /// </summary>
    public async Task<string?> GetTemplateNameAsync(long entityId, CancellationToken ct = default)
    {
        await using var conn = new NpgsqlConnection(_connectionString);
        await conn.OpenAsync(ct);

        await using var cmd = new NpgsqlCommand(
            "SELECT template_name FROM world_entities WHERE id = @id", conn);
        cmd.Parameters.AddWithValue("id", entityId);
        var result = await cmd.ExecuteScalarAsync(ct);
        return result as string;
    }
}