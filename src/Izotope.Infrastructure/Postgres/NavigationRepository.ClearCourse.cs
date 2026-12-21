using Npgsql;

namespace Izotope.Infrastructure.Postgres;

public sealed partial class NavigationRepository
{
    /// <summary>Снимает активный курс корабля. Возвращает true, если курс был удалён.</summary>
    public async Task<bool> ClearCourseAsync(long shipEntityId, CancellationToken ct = default)
    {
        await using var conn = new NpgsqlConnection(_connectionString);
        await conn.OpenAsync(ct);

        await using var cmd = new NpgsqlCommand(
            "DELETE FROM ship_navigation WHERE ship_entity_id = @id", conn);
        cmd.Parameters.AddWithValue("id", shipEntityId);
        return await cmd.ExecuteNonQueryAsync(ct) > 0;
    }
}
