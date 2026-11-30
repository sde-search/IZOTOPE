using Npgsql;

namespace Izotope.Infrastructure.Postgres;

/// <summary>
/// Репозиторий для таблицы world_state (текущий номер хода).
/// </summary>
public sealed class TurnStateRepository
{
    private readonly string _connectionString;

    public TurnStateRepository(string connectionString)
    {
        ArgumentNullException.ThrowIfNull(connectionString);
        _connectionString = connectionString;
    }

    /// <summary>
    /// Возвращает текущий номер хода.
    /// </summary>
    public async Task<long> GetCurrentTurnAsync(CancellationToken ct = default)
    {
        await using var conn = new NpgsqlConnection(_connectionString);
        await conn.OpenAsync(ct);

        await using var cmd = new NpgsqlCommand(
            "SELECT current_turn FROM world_state WHERE id = 1", conn);
        var result = await cmd.ExecuteScalarAsync(ct);
        return result is long l ? l : 0;
    }

    /// <summary>
    /// Атомарно инкрементирует ход на 1 и возвращает новый номер.
    /// </summary>
    public async Task<long> IncrementTurnAsync(CancellationToken ct = default)
    {
        await using var conn = new NpgsqlConnection(_connectionString);
        await conn.OpenAsync(ct);

        const string sql = """
            UPDATE world_state
            SET current_turn = current_turn + 1
            WHERE id = 1
            RETURNING current_turn
            """;

        await using var cmd = new NpgsqlCommand(sql, conn);
        var result = await cmd.ExecuteScalarAsync(ct);
        return result is long l ? l : 0;
    }

    /// <summary>
    /// Сбрасывает ход в 0 (при перегенерации мира).
    /// </summary>
    public async Task ResetTurnAsync(CancellationToken ct = default)
    {
        await using var conn = new NpgsqlConnection(_connectionString);
        await conn.OpenAsync(ct);

        await using var cmd = new NpgsqlCommand(
            "UPDATE world_state SET current_turn = 0 WHERE id = 1", conn);
        await cmd.ExecuteNonQueryAsync(ct);
    }
}