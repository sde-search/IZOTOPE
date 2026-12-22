using Npgsql;

namespace Izotope.Genesis;

/// <summary>
/// Полный сброс игровых данных перед пересборкой мира из админки:
/// леджер, сущности, игроки, события, волны, исследованные сектора.
/// Настройки и справочники (custom_blueprints, world_metadata) не удаляются.
/// </summary>
public static class GenesisReset
{
    public static async Task RunAsync(string connectionString)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(connectionString);
        await using var conn = new NpgsqlConnection(connectionString);
        await conn.OpenAsync();
        const string sql = """
            TRUNCATE TABLE
                ledger_transfers,
                ledger_accounts,
                signal_waves,
                pending_echoes,
                explored_sectors,
                world_events,
                mechanic_records,
                civilization_profiles,
                turn_phase_log,
                ship_antenna,
                ship_navigation,
                player_events,
                player_discovered_entities,
                world_entities,
                players
            RESTART IDENTITY;
            UPDATE world_state
            SET current_turn = 0, next_entity_id = 0, next_tick_utc = NULL,
                sim_seconds = 0, orbit_last_hour = 0, orbit_last_step_sec = 0, tick_open = FALSE
            WHERE id = 1;
            """;
        await using var cmd = new NpgsqlCommand(sql, conn);
        await cmd.ExecuteNonQueryAsync();
    }
}
