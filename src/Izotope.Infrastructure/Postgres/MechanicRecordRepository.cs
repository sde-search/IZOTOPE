using Npgsql;

namespace Izotope.Infrastructure.Postgres;

/// <summary>Приватные данные механик: JSON по ключу механики и сущности.</summary>
public sealed class MechanicRecordRepository : Izotope.Core.Mechanics.IMechanicRecordStore
{
    private readonly string _connectionString;

    public MechanicRecordRepository(string connectionString)
    {
        _connectionString = connectionString;
    }

    public async Task<string?> GetAsync(
        string mechanicKey,
        Izotope.Core.Constants.EntityId entity,
        CancellationToken ct = default)
    {
        await using var conn = new NpgsqlConnection(_connectionString);
        await conn.OpenAsync(ct);

        const string sql = """
            SELECT data::text
            FROM mechanic_records
            WHERE mechanic_key = @key AND entity_id = @entity
            """;

        await using var cmd = new NpgsqlCommand(sql, conn);
        cmd.Parameters.AddWithValue("key", mechanicKey);
        cmd.Parameters.AddWithValue("entity", checked((long)entity.Value));
        var result = await cmd.ExecuteScalarAsync(ct);
        return result as string;
    }

    public async Task SetAsync(
        string mechanicKey,
        Izotope.Core.Constants.EntityId entity,
        string json,
        CancellationToken ct = default)
    {
        await using var conn = new NpgsqlConnection(_connectionString);
        await conn.OpenAsync(ct);

        const string sql = """
            INSERT INTO mechanic_records (mechanic_key, entity_id, data)
            VALUES (@key, @entity, @json::jsonb)
            ON CONFLICT (mechanic_key, entity_id)
            DO UPDATE SET data = EXCLUDED.data
            """;

        await using var cmd = new NpgsqlCommand(sql, conn);
        cmd.Parameters.AddWithValue("key", mechanicKey);
        cmd.Parameters.AddWithValue("entity", checked((long)entity.Value));
        cmd.Parameters.AddWithValue("json", json);
        await cmd.ExecuteNonQueryAsync(ct);
    }
}
