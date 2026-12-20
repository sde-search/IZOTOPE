using Npgsql;

namespace Izotope.Infrastructure.Postgres;

/// <summary>Чекпоинт горячих накопителей симуляции (sim_accumulators).</summary>
public sealed class SimulationAccumulatorRepository
{
    private readonly string _connectionString;

    public SimulationAccumulatorRepository(string connectionString)
    {
        ArgumentNullException.ThrowIfNull(connectionString);
        _connectionString = connectionString;
    }

    public async Task<IReadOnlyList<SimulationAccumulatorRecord>> LoadAllAsync(CancellationToken ct = default)
    {
        await using var conn = new NpgsqlConnection(_connectionString);
        await conn.OpenAsync(ct);
        const string sql = "SELECT entity_id, state_json::text, updated_at FROM sim_accumulators";
        await using var cmd = new NpgsqlCommand(sql, conn);
        var list = new List<SimulationAccumulatorRecord>();
        await using var reader = await cmd.ExecuteReaderAsync(ct);
        while (await reader.ReadAsync(ct))
        {
            list.Add(new SimulationAccumulatorRecord(
                reader.GetInt64(0),
                reader.GetString(1),
                reader.GetFieldValue<DateTimeOffset>(2)));
        }

        return list;
    }

    public async Task SaveBatchAsync(
        IReadOnlyList<SimulationAccumulatorRecord> records,
        CancellationToken ct = default)
    {
        if (records.Count == 0)
            return;
        await using var conn = new NpgsqlConnection(_connectionString);
        await conn.OpenAsync(ct);
        await using var tx = await conn.BeginTransactionAsync(ct);
        const string sql = """
            INSERT INTO sim_accumulators (entity_id, state_json, updated_at)
            VALUES (@id, @json::jsonb, @updated)
            ON CONFLICT (entity_id) DO UPDATE
            SET state_json = EXCLUDED.state_json, updated_at = EXCLUDED.updated_at
            """;
        foreach (var record in records)
        {
            await using var cmd = new NpgsqlCommand(sql, conn, tx);
            cmd.Parameters.AddWithValue("id", record.EntityId);
            cmd.Parameters.AddWithValue("json", record.StateJson);
            cmd.Parameters.AddWithValue("updated", record.UpdatedAtUtc.UtcDateTime);
            await cmd.ExecuteNonQueryAsync(ct);
        }

        await tx.CommitAsync(ct);
    }
}
