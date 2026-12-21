using Npgsql;

namespace Izotope.Infrastructure.Postgres;

public sealed partial class WorldRepository
{
    /// <summary>Пакетно читает display_name по id одним SELECT (для видимых контактов радара).</summary>
    public async Task<IReadOnlyDictionary<long, string>> GetDisplayNamesByIdsAsync(
        IReadOnlyCollection<long> ids, CancellationToken ct = default)
    {
        var requested = ids.Where(id => id > 0).Distinct().ToArray();
        var result = new Dictionary<long, string>();
        if (requested.Length == 0)
            return result;

        await using var conn = new NpgsqlConnection(_connectionString);
        await conn.OpenAsync(ct);

        const string sql = "SELECT id, display_name FROM world_entities WHERE id = ANY(@ids)";
        await using var cmd = new NpgsqlCommand(sql, conn);
        cmd.Parameters.AddWithValue("ids", requested);
        await using var reader = await cmd.ExecuteReaderAsync(ct);
        while (await reader.ReadAsync(ct))
            result[reader.GetInt64(0)] = reader.IsDBNull(1) ? string.Empty : reader.GetString(1);
        return result;
    }
}
