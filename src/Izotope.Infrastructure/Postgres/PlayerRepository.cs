using Npgsql;

namespace Izotope.Infrastructure.Postgres;

/// <summary>
/// Репозиторий для работы с таблицей players.
/// </summary>
public sealed class PlayerRepository
{
    private readonly string _connectionString;

    public PlayerRepository(string connectionString)
    {
        ArgumentNullException.ThrowIfNull(connectionString);
        _connectionString = connectionString;
    }

    /// <summary>
    /// Создаёт нового игрока. Возвращает созданную запись.
    /// </summary>
    public async Task<PlayerRecord> CreateAsync(
        long id,
        string displayName,
        long shipEntityId,
        string keyHash,
        string keyPrefix,
        CancellationToken ct = default)
    {
        await using var conn = new NpgsqlConnection(_connectionString);
        await conn.OpenAsync(ct);

        const string sql = """
            INSERT INTO players (id, display_name, ship_entity_id, key_hash, key_prefix)
            VALUES (@id, @displayName, @shipEntityId, @keyHash, @keyPrefix)
            RETURNING id, display_name, ship_entity_id, key_hash, key_prefix, is_active, created_at
            """;

        await using var cmd = new NpgsqlCommand(sql, conn);
        cmd.Parameters.AddWithValue("id", id);
        cmd.Parameters.AddWithValue("displayName", displayName);
        cmd.Parameters.AddWithValue("shipEntityId", shipEntityId);
        cmd.Parameters.AddWithValue("keyHash", keyHash);
        cmd.Parameters.AddWithValue("keyPrefix", keyPrefix);

        await using var reader = await cmd.ExecuteReaderAsync(ct);
        if (!await reader.ReadAsync(ct))
            throw new InvalidOperationException("Failed to create player");

        return ReadPlayer(reader);
    }

    /// <summary>Возвращает игрока по id (например, стартового 1001).</summary>
    public async Task<PlayerRecord?> FindByIdAsync(long id, CancellationToken ct = default)
    {
        await using var conn = new NpgsqlConnection(_connectionString);
        await conn.OpenAsync(ct);

        const string sql = """
            SELECT id, display_name, ship_entity_id, key_hash, key_prefix, is_active, created_at
            FROM players
            WHERE id = @id
            """;

        await using var cmd = new NpgsqlCommand(sql, conn);
        cmd.Parameters.AddWithValue("id", id);

        await using var reader = await cmd.ExecuteReaderAsync(ct);
        return await reader.ReadAsync(ct) ? ReadPlayer(reader) : null;
    }

    /// <summary>
    /// Ищет активного игрока по SHA-256 хешу ключа.
    /// </summary>
    public async Task<PlayerRecord?> FindActiveByKeyHashAsync(
        string keyHash, CancellationToken ct = default)
    {
        await using var conn = new NpgsqlConnection(_connectionString);
        await conn.OpenAsync(ct);

        const string sql = """
            SELECT id, display_name, ship_entity_id, key_hash, key_prefix, is_active, created_at
            FROM players
            WHERE key_hash = @keyHash AND is_active = TRUE
            """;

        await using var cmd = new NpgsqlCommand(sql, conn);
        cmd.Parameters.AddWithValue("keyHash", keyHash);

        await using var reader = await cmd.ExecuteReaderAsync(ct);
        if (!await reader.ReadAsync(ct))
            return null;

        return ReadPlayer(reader);
    }

    /// <summary>Игрок по id корабля (entity_id) — для фиксации открытий при прибытии.</summary>
    public async Task<PlayerRecord?> FindByShipEntityIdAsync(
        long shipEntityId,
        CancellationToken ct = default)
    {
        await using var conn = new NpgsqlConnection(_connectionString);
        await conn.OpenAsync(ct);

        const string sql = """
            SELECT id, display_name, ship_entity_id, key_hash, key_prefix, is_active, created_at
            FROM players
            WHERE ship_entity_id = @shipId
            LIMIT 1
            """;

        await using var cmd = new NpgsqlCommand(sql, conn);
        cmd.Parameters.AddWithValue("shipId", shipEntityId);

        await using var reader = await cmd.ExecuteReaderAsync(ct);
        return await reader.ReadAsync(ct) ? ReadPlayer(reader) : null;
    }

    /// <summary>Следующий свободный id игрока (после максимального в таблице).</summary>
    public async Task<long> GetNextIdAsync(CancellationToken ct = default)
    {
        await using var conn = new NpgsqlConnection(_connectionString);
        await conn.OpenAsync(ct);

        await using var cmd = new NpgsqlCommand("SELECT COALESCE(MAX(id), 1000) + 1 FROM players", conn);
        var result = await cmd.ExecuteScalarAsync(ct);
        return Convert.ToInt64(result);
    }

    /// <summary>
    /// Очищает таблицу players (для перегенерации мира).
    /// </summary>
    public async Task ClearAllAsync(CancellationToken ct = default)
    {
        await using var conn = new NpgsqlConnection(_connectionString);
        await conn.OpenAsync(ct);

        await using var cmd = new NpgsqlCommand("DELETE FROM players", conn);
        await cmd.ExecuteNonQueryAsync(ct);
    }

    private static PlayerRecord ReadPlayer(NpgsqlDataReader reader)
    {
        return new PlayerRecord
        {
            Id = reader.GetInt64(0),
            DisplayName = reader.GetString(1),
            ShipEntityId = reader.GetInt64(2),
            KeyHash = reader.GetString(3),
            KeyPrefix = reader.GetString(4),
            IsActive = reader.GetBoolean(5),
            CreatedAt = reader.GetDateTime(6),
        };
    }
}