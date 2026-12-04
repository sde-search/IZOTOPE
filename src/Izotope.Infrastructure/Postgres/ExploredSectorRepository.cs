using Npgsql;

namespace Izotope.Infrastructure.Postgres;

/// <summary>
/// Глобальный реестр исследованных секторов (общий для всех игроков Вселенной).
/// </summary>
public sealed class ExploredSectorRepository
{
    private readonly string _connectionString;

    public ExploredSectorRepository(string connectionString)
    {
        ArgumentNullException.ThrowIfNull(connectionString);
        _connectionString = connectionString;
    }

    /// <summary>
    /// Помечает точку (x, y) как исследованную. Возвращает true, если это новое открытие.
    /// </summary>
    public async Task<bool> MarkExploredAsync(
        long x, long y, long? playerId, long turn, CancellationToken ct = default)
    {
        await using var conn = new NpgsqlConnection(_connectionString);
        await conn.OpenAsync(ct);

        const string sql = """
            INSERT INTO explored_sectors (x, y, first_discovered_by, discovered_turn)
            VALUES (@x, @y, @pid, @turn)
            ON CONFLICT (x, y) DO NOTHING
            """;

        await using var cmd = new NpgsqlCommand(sql, conn);
        cmd.Parameters.AddWithValue("x", x);
        cmd.Parameters.AddWithValue("y", y);
        cmd.Parameters.AddWithValue("pid", (object?)playerId ?? DBNull.Value);
        cmd.Parameters.AddWithValue("turn", turn);

        var rows = await cmd.ExecuteNonQueryAsync(ct);
        return rows > 0;
    }

    /// <summary>
    /// Помечает пакет точек как исследованные. Возвращает количество новых открытий.
    /// </summary>
    public async Task<int> MarkManyExploredAsync(
        IReadOnlyList<(long X, long Y)> coords, long? playerId, long turn, CancellationToken ct = default)
    {
        if (coords.Count == 0) return 0;

        await using var conn = new NpgsqlConnection(_connectionString);
        await conn.OpenAsync(ct);
        await using var tx = await conn.BeginTransactionAsync(ct);

        const string sql = """
            INSERT INTO explored_sectors (x, y, first_discovered_by, discovered_turn)
            VALUES (@x, @y, @pid, @turn)
            ON CONFLICT (x, y) DO NOTHING
            """;

        var newlyDiscovered = 0;
        foreach (var (x, y) in coords)
        {
            await using var cmd = new NpgsqlCommand(sql, conn, tx);
            cmd.Parameters.AddWithValue("x", x);
            cmd.Parameters.AddWithValue("y", y);
            cmd.Parameters.AddWithValue("pid", (object?)playerId ?? DBNull.Value);
            cmd.Parameters.AddWithValue("turn", turn);
            newlyDiscovered += await cmd.ExecuteNonQueryAsync(ct);
        }

        await tx.CommitAsync(ct);
        return newlyDiscovered;
    }

    public async Task<bool> IsExploredAsync(long x, long y, CancellationToken ct = default)
    {
        await using var conn = new NpgsqlConnection(_connectionString);
        await conn.OpenAsync(ct);

        const string sql = "SELECT 1 FROM explored_sectors WHERE x = @x AND y = @y LIMIT 1";
        await using var cmd = new NpgsqlCommand(sql, conn);
        cmd.Parameters.AddWithValue("x", x);
        cmd.Parameters.AddWithValue("y", y);
        var res = await cmd.ExecuteScalarAsync(ct);
        return res != null;
    }
}
