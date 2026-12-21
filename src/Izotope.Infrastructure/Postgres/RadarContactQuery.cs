using Npgsql;

namespace Izotope.Infrastructure.Postgres;

/// <summary>
/// Кандидаты радара по индексу (x, y): квадрат вокруг корабля, затем точный радиус в памяти.
/// CandidateCap отсекает слишком плотный квадрат, не сканируя всю галактику.
/// </summary>
public sealed class RadarContactQuery
{
    private readonly string _connectionString;

    public RadarContactQuery(string connectionString)
    {
        ArgumentNullException.ThrowIfNull(connectionString);
        _connectionString = connectionString;
    }

    public async Task<IReadOnlyList<RadarCandidate>> FindInBoxAsync(
        long originX,
        long originY,
        long radius,
        long excludeEntityId,
        int candidateCap,
        CancellationToken ct = default)
    {
        var minX = originX < long.MinValue + radius ? long.MinValue : originX - radius;
        var maxX = originX > long.MaxValue - radius ? long.MaxValue : originX + radius;
        var minY = originY < long.MinValue + radius ? long.MinValue : originY - radius;
        var maxY = originY > long.MaxValue - radius ? long.MaxValue : originY + radius;

        await using var conn = new NpgsqlConnection(_connectionString);
        await conn.OpenAsync(ct);

        const string sql = """
            SELECT id, template_name, display_name, x, y
            FROM world_entities
            WHERE x BETWEEN @minX AND @maxX
              AND y BETWEEN @minY AND @maxY
              AND id <> @self
            LIMIT @cap
            """;

        await using var cmd = new NpgsqlCommand(sql, conn);
        cmd.Parameters.AddWithValue("minX", minX);
        cmd.Parameters.AddWithValue("maxX", maxX);
        cmd.Parameters.AddWithValue("minY", minY);
        cmd.Parameters.AddWithValue("maxY", maxY);
        cmd.Parameters.AddWithValue("self", excludeEntityId);
        cmd.Parameters.AddWithValue("cap", candidateCap);

        await using var reader = await cmd.ExecuteReaderAsync(ct);
        var rows = new List<RadarCandidate>();
        while (await reader.ReadAsync(ct))
        {
            rows.Add(new RadarCandidate(
                reader.GetInt64(0),
                reader.GetString(1),
                reader.GetInt64(3),
                reader.GetInt64(4),
                reader.IsDBNull(2) ? null : reader.GetString(2)));
        }

        return rows;
    }
}
