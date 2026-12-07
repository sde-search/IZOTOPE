using Npgsql;

namespace Izotope.Infrastructure.Postgres;

/// <summary>
/// Журнал завершённых фаз часового хода (`turn_phase_log`).
/// Строка пишется только после успешного выполнения фазы.
/// </summary>
public sealed class TurnPhaseLogRepository
{
    private readonly string _connectionString;

    public TurnPhaseLogRepository(string connectionString)
    {
        ArgumentNullException.ThrowIfNull(connectionString);
        _connectionString = connectionString;
    }

    public async Task<IReadOnlySet<int>> GetCompletedOrdersAsync(long turn, CancellationToken ct = default)
    {
        await using var conn = new NpgsqlConnection(_connectionString);
        await conn.OpenAsync(ct);

        await using var cmd = new NpgsqlCommand(
            "SELECT phase_order FROM turn_phase_log WHERE turn = @turn", conn);
        cmd.Parameters.AddWithValue("turn", turn);

        var orders = new HashSet<int>();
        await using var reader = await cmd.ExecuteReaderAsync(ct);
        while (await reader.ReadAsync(ct))
            orders.Add(reader.GetInt32(0));

        return orders;
    }

    public async Task MarkCompletedAsync(long turn, int phaseOrder, CancellationToken ct = default)
    {
        await using var conn = new NpgsqlConnection(_connectionString);
        await conn.OpenAsync(ct);

        const string sql = """
            INSERT INTO turn_phase_log (turn, phase_order)
            VALUES (@turn, @order)
            ON CONFLICT DO NOTHING
            """;

        await using var cmd = new NpgsqlCommand(sql, conn);
        cmd.Parameters.AddWithValue("turn", turn);
        cmd.Parameters.AddWithValue("order", phaseOrder);
        await cmd.ExecuteNonQueryAsync(ct);
    }
}
