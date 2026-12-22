using Npgsql;
using NpgsqlTypes;

namespace Izotope.Infrastructure.Postgres;

/// <summary>
/// Репозиторий профилей NPC-цивилизаций (таблица civilization_profiles).
/// </summary>
// Issue #83: хранение профилей NPC-цивилизаций (таблица civilization_profiles, NPC-1).
public sealed class CivilizationProfileRepository
{
    private readonly string _connectionString;

    public CivilizationProfileRepository(string connectionString)
    {
        ArgumentNullException.ThrowIfNull(connectionString);
        _connectionString = connectionString;
    }

    // Issue #83: пакетный upsert профилей по entity_id.
    public async Task SaveBatchAsync(
        IReadOnlyList<CivilizationProfileRecord> profiles,
        CancellationToken ct = default)
    {
        if (profiles.Count == 0)
            return;

        await using var conn = new NpgsqlConnection(_connectionString);
        await conn.OpenAsync(ct);
        await using var tx = await conn.BeginTransactionAsync(ct);

        const string sql = """
            INSERT INTO civilization_profiles
                (entity_id, host_entity_id, kind, name, persona_text, persona_json,
                 prompt_version, created_turn, owner_player_id)
            VALUES (@entityId, @hostEntityId, @kind, @name, @personaText, @personaJson::jsonb,
                    @promptVersion, @createdTurn, @ownerPlayerId)
            ON CONFLICT (entity_id) DO UPDATE
            SET host_entity_id = EXCLUDED.host_entity_id,
                kind = EXCLUDED.kind,
                name = EXCLUDED.name,
                persona_text = EXCLUDED.persona_text,
                persona_json = EXCLUDED.persona_json,
                prompt_version = EXCLUDED.prompt_version,
                created_turn = EXCLUDED.created_turn,
                owner_player_id = EXCLUDED.owner_player_id
            """;

        await using var cmd = new NpgsqlCommand(sql, conn, tx);
        var pEntityId = cmd.Parameters.Add("entityId", NpgsqlDbType.Bigint);
        var pHostEntityId = cmd.Parameters.Add("hostEntityId", NpgsqlDbType.Bigint);
        var pKind = cmd.Parameters.Add("kind", NpgsqlDbType.Text);
        var pName = cmd.Parameters.Add("name", NpgsqlDbType.Text);
        var pPersonaText = cmd.Parameters.Add("personaText", NpgsqlDbType.Text);
        var pPersonaJson = cmd.Parameters.Add("personaJson", NpgsqlDbType.Text);
        var pPromptVersion = cmd.Parameters.Add("promptVersion", NpgsqlDbType.Integer);
        var pCreatedTurn = cmd.Parameters.Add("createdTurn", NpgsqlDbType.Bigint);
        var pOwnerPlayerId = cmd.Parameters.Add("ownerPlayerId", NpgsqlDbType.Bigint);

        foreach (var profile in profiles)
        {
            pEntityId.Value = profile.EntityId;
            pHostEntityId.Value = profile.HostEntityId;
            pKind.Value = profile.Kind;
            pName.Value = profile.Name;
            pPersonaText.Value = (object?)profile.PersonaText ?? DBNull.Value;
            pPersonaJson.Value = (object?)profile.PersonaJson ?? DBNull.Value;
            pPromptVersion.Value = profile.PromptVersion;
            pCreatedTurn.Value = profile.CreatedTurn;
            pOwnerPlayerId.Value = (object?)profile.OwnerPlayerId ?? DBNull.Value;
            await cmd.ExecuteNonQueryAsync(ct);
        }

        await tx.CommitAsync(ct);
    }

    public async Task<IReadOnlyList<CivilizationProfileRecord>> GetAllAsync(
        CancellationToken ct = default)
    {
        await using var conn = new NpgsqlConnection(_connectionString);
        await conn.OpenAsync(ct);

        const string sql = """
            SELECT entity_id, host_entity_id, kind, name, persona_text, persona_json::text,
                   prompt_version, created_turn, owner_player_id, created_at
            FROM civilization_profiles
            ORDER BY entity_id
            """;

        await using var cmd = new NpgsqlCommand(sql, conn);
        await using var reader = await cmd.ExecuteReaderAsync(ct);
        var list = new List<CivilizationProfileRecord>();
        while (await reader.ReadAsync(ct))
            list.Add(Read(reader));
        return list;
    }

    public async Task<CivilizationProfileRecord?> GetByEntityIdAsync(
        long entityId,
        CancellationToken ct = default)
    {
        await using var conn = new NpgsqlConnection(_connectionString);
        await conn.OpenAsync(ct);

        const string sql = """
            SELECT entity_id, host_entity_id, kind, name, persona_text, persona_json::text,
                   prompt_version, created_turn, owner_player_id, created_at
            FROM civilization_profiles
            WHERE entity_id = @entityId
            """;

        await using var cmd = new NpgsqlCommand(sql, conn);
        cmd.Parameters.AddWithValue("entityId", entityId);

        await using var reader = await cmd.ExecuteReaderAsync(ct);
        return await reader.ReadAsync(ct) ? Read(reader) : null;
    }

    public async Task ClearAllAsync(CancellationToken ct = default)
    {
        await using var conn = new NpgsqlConnection(_connectionString);
        await conn.OpenAsync(ct);

        await using var cmd = new NpgsqlCommand("DELETE FROM civilization_profiles", conn);
        await cmd.ExecuteNonQueryAsync(ct);
    }

    private static CivilizationProfileRecord Read(NpgsqlDataReader reader) => new()
    {
        EntityId = reader.GetInt64(0),
        HostEntityId = reader.GetInt64(1),
        Kind = reader.GetString(2),
        Name = reader.GetString(3),
        PersonaText = reader.IsDBNull(4) ? null : reader.GetString(4),
        PersonaJson = reader.IsDBNull(5) ? null : reader.GetString(5),
        PromptVersion = reader.GetInt32(6),
        CreatedTurn = reader.GetInt64(7),
        OwnerPlayerId = reader.IsDBNull(8) ? null : reader.GetInt64(8),
        CreatedAt = reader.GetDateTime(9),
    };
}
