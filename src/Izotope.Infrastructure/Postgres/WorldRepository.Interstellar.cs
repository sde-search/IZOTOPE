using Izotope.Core.Constants;
using Npgsql;

namespace Izotope.Infrastructure.Postgres;

public sealed partial class WorldRepository
{
    /// <summary>
    /// Кэшируемый список звёзд для межзвёздного сканирования (только Star; координаты остаются на сервере).
    /// </summary>
    public async Task<IReadOnlyList<RadarCandidate>> GetStarsAsync(CancellationToken ct = default)
    {
        await using var conn = new NpgsqlConnection(_connectionString);
        await conn.OpenAsync(ct);

        const string sql = """
            SELECT id, template_name, x, y, display_name
            FROM world_entities
            WHERE template_name = @star
            ORDER BY id
            """;
        await using var cmd = new NpgsqlCommand(sql, conn);
        cmd.Parameters.AddWithValue("star", EntityTemplates.Star);
        await using var reader = await cmd.ExecuteReaderAsync(ct);
        var result = new List<RadarCandidate>();
        while (await reader.ReadAsync(ct))
        {
            result.Add(new RadarCandidate(
                reader.GetInt64(0),
                reader.GetString(1),
                reader.GetInt64(2),
                reader.GetInt64(3),
                reader.IsDBNull(4) ? null : reader.GetString(4)));
        }

        return result;
    }

    /// <summary>Корабли с антенной для предупреждения scan_alert в межзвёздном режиме.</summary>
    public async Task<IReadOnlyList<RadarCandidate>> GetAntennaShipsAsync(CancellationToken ct = default)
    {
        await using var conn = new NpgsqlConnection(_connectionString);
        await conn.OpenAsync(ct);

        const string sql = """
            SELECT id, template_name, x, y, display_name
            FROM world_entities
            WHERE template_name IN (@ship, @playerShip)
            ORDER BY id
            """;
        await using var cmd = new NpgsqlCommand(sql, conn);
        cmd.Parameters.AddWithValue("ship", EntityTemplates.Ship);
        cmd.Parameters.AddWithValue("playerShip", EntityTemplates.PlayerShip);
        await using var reader = await cmd.ExecuteReaderAsync(ct);
        var result = new List<RadarCandidate>();
        while (await reader.ReadAsync(ct))
        {
            result.Add(new RadarCandidate(
                reader.GetInt64(0),
                reader.GetString(1),
                reader.GetInt64(2),
                reader.GetInt64(3),
                reader.IsDBNull(4) ? null : reader.GetString(4)));
        }

        return result;
    }
}
