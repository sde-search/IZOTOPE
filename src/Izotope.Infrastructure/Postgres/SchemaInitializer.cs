using Npgsql;

namespace Izotope.Infrastructure.Postgres;

/// <summary>
/// Автоматически создаёт таблицы при первом запуске (миграция без EF Core).
/// </summary>
public sealed class SchemaInitializer
{
    private readonly string _connectionString;

    public SchemaInitializer(string connectionString)
    {
        ArgumentNullException.ThrowIfNull(connectionString);
        _connectionString = connectionString;
    }

    /// <summary>
    /// Создаёт таблицы, если их нет.
    /// </summary>
    public async Task InitializeAsync(CancellationToken ct = default)
    {
        await using var conn = new NpgsqlConnection(_connectionString);
        await conn.OpenAsync(ct);

        const string sql = """
            CREATE TABLE IF NOT EXISTS world_entities (
                id              BIGINT PRIMARY KEY,
                template_name   TEXT        NOT NULL,
                display_name    TEXT        NOT NULL,
                x               BIGINT      NOT NULL,
                y               BIGINT      NOT NULL,
                slots           JSONB       NOT NULL DEFAULT '{}'::jsonb,
                blueprint_id    TEXT        NULL,
                properties      JSONB       NOT NULL DEFAULT '[]'::jsonb,
                state           JSONB       NOT NULL DEFAULT '{}'::jsonb
            );

            CREATE INDEX IF NOT EXISTS idx_world_entities_template
                ON world_entities (template_name);

            CREATE INDEX IF NOT EXISTS idx_world_entities_coords
                ON world_entities (x, y);

            CREATE TABLE IF NOT EXISTS players (
                id              BIGINT      PRIMARY KEY,
                display_name    TEXT        NOT NULL,
                ship_entity_id  BIGINT      NOT NULL,
                key_hash        TEXT        NOT NULL UNIQUE,
                key_prefix      TEXT        NOT NULL,
                is_active       BOOLEAN     NOT NULL DEFAULT TRUE,
                created_at      TIMESTAMPTZ NOT NULL DEFAULT NOW()
            );

            CREATE INDEX IF NOT EXISTS idx_players_key_hash
                ON players (key_hash);

            CREATE TABLE IF NOT EXISTS world_state (
                id              INT PRIMARY KEY DEFAULT 1 CHECK (id = 1),
                current_turn    BIGINT NOT NULL DEFAULT 0,
                sim_seconds     BIGINT NOT NULL DEFAULT 0,
                orbit_last_hour BIGINT NOT NULL DEFAULT 0,
                orbit_last_step_sec BIGINT NOT NULL DEFAULT 0,
                tick_open       BOOLEAN NOT NULL DEFAULT FALSE
            );

            ALTER TABLE world_state ADD COLUMN IF NOT EXISTS next_tick_utc TIMESTAMPTZ NULL;
            ALTER TABLE world_state ADD COLUMN IF NOT EXISTS next_entity_id BIGINT NOT NULL DEFAULT 0;
            ALTER TABLE world_state ADD COLUMN IF NOT EXISTS sim_seconds BIGINT NOT NULL DEFAULT 0;
            ALTER TABLE world_state ADD COLUMN IF NOT EXISTS orbit_last_hour BIGINT NOT NULL DEFAULT 0;
            ALTER TABLE world_state ADD COLUMN IF NOT EXISTS orbit_last_step_sec BIGINT NOT NULL DEFAULT 0;
            ALTER TABLE world_state ADD COLUMN IF NOT EXISTS tick_open BOOLEAN NOT NULL DEFAULT FALSE;

            INSERT INTO world_state (id, current_turn)
            VALUES (1, 0)
            ON CONFLICT (id) DO NOTHING;

            UPDATE world_state
            SET next_entity_id = GREATEST(
                next_entity_id,
                (SELECT COALESCE(MAX(id), 999) + 1 FROM world_entities))
            WHERE id = 1;

            CREATE TABLE IF NOT EXISTS ship_navigation (
                ship_entity_id  BIGINT PRIMARY KEY,
                target_x        BIGINT NOT NULL,
                target_y        BIGINT NOT NULL,
                speed           BIGINT NOT NULL DEFAULT 42
            );


            CREATE TABLE IF NOT EXISTS ship_antenna (
                ship_entity_id      BIGINT PRIMARY KEY,
                mode                TEXT   NOT NULL,
                offline_until_turn  BIGINT NOT NULL DEFAULT 0,
                offline_until_utc   TIMESTAMPTZ NULL
            );

            ALTER TABLE ship_antenna
                ADD COLUMN IF NOT EXISTS offline_until_utc TIMESTAMPTZ NULL;

            ALTER TABLE ship_navigation ADD COLUMN IF NOT EXISTS mode TEXT NOT NULL DEFAULT 'target';
            ALTER TABLE ship_navigation ADD COLUMN IF NOT EXISTS heading_deg INT NULL;
            ALTER TABLE ship_navigation ADD COLUMN IF NOT EXISTS remaining_hours BIGINT NULL;
            ALTER TABLE ship_navigation ADD COLUMN IF NOT EXISTS remaining_seconds BIGINT NULL;
            ALTER TABLE ship_navigation ADD COLUMN IF NOT EXISTS target_entity_id BIGINT NULL;

            CREATE TABLE IF NOT EXISTS explored_sectors (
                x                   BIGINT      NOT NULL,
                y                   BIGINT      NOT NULL,
                first_discovered_by BIGINT      NULL,
                discovered_turn     BIGINT      NOT NULL DEFAULT 0,
                discovered_at       TIMESTAMPTZ NOT NULL DEFAULT NOW(),
                PRIMARY KEY (x, y)
            );

            CREATE TABLE IF NOT EXISTS player_events (
                id          BIGSERIAL   PRIMARY KEY,
                player_id   BIGINT      NOT NULL,
                turn        BIGINT      NOT NULL,
                kind        TEXT        NOT NULL,
                message     TEXT        NOT NULL,
                created_at  TIMESTAMPTZ NOT NULL DEFAULT NOW()
            );

            CREATE INDEX IF NOT EXISTS idx_player_events_player_id
                ON player_events (player_id, id DESC);

            CREATE TABLE IF NOT EXISTS signal_waves (
                id               BIGSERIAL PRIMARY KEY,
                sender_ship_id   BIGINT    NOT NULL,
                sender_player_id BIGINT    NOT NULL,
                kind             TEXT      NOT NULL,
                origin_x         BIGINT    NOT NULL,
                origin_y         BIGINT    NOT NULL,
                angle_start      INT       NOT NULL,
                angle_end        INT       NOT NULL,
                speed            BIGINT    NOT NULL,
                max_radius       BIGINT    NOT NULL,
                current_radius   BIGINT    NOT NULL DEFAULT 0,
                payload          TEXT      NOT NULL DEFAULT '',
                created_turn     BIGINT    NOT NULL,
                emitted_at_utc   TIMESTAMPTZ NOT NULL DEFAULT NOW(),
                radius_remainder BIGINT    NOT NULL DEFAULT 0
            );

            ALTER TABLE signal_waves
                ADD COLUMN IF NOT EXISTS emitted_at_utc TIMESTAMPTZ NOT NULL DEFAULT NOW();
            ALTER TABLE signal_waves
                ADD COLUMN IF NOT EXISTS radius_remainder BIGINT NOT NULL DEFAULT 0;

            CREATE INDEX IF NOT EXISTS idx_signal_waves_sender_kind
                ON signal_waves (sender_ship_id, kind);

            CREATE TABLE IF NOT EXISTS pending_echoes (
                id                BIGSERIAL PRIMARY KEY,
                sender_player_id  BIGINT    NOT NULL,
                sender_ship_id    BIGINT    NOT NULL,
                target_entity_id  BIGINT    NOT NULL,
                target_x          BIGINT    NOT NULL,
                target_y          BIGINT    NOT NULL,
                target_template   TEXT      NOT NULL,
                hit_turn          BIGINT    NOT NULL,
                arrival_turn      BIGINT    NOT NULL,
                wave_id           BIGINT    NOT NULL DEFAULT 0,
                arrival_utc       TIMESTAMPTZ NULL
            );

            ALTER TABLE pending_echoes
                ADD COLUMN IF NOT EXISTS wave_id BIGINT NOT NULL DEFAULT 0;
            ALTER TABLE pending_echoes
                ADD COLUMN IF NOT EXISTS arrival_utc TIMESTAMPTZ NULL;
            ALTER TABLE pending_echoes
                ADD COLUMN IF NOT EXISTS composition_revealed BOOLEAN NOT NULL DEFAULT TRUE;

            CREATE INDEX IF NOT EXISTS idx_pending_echoes_arrival
                ON pending_echoes (arrival_turn);

            CREATE INDEX IF NOT EXISTS idx_pending_echoes_sender_arrival
                ON pending_echoes (sender_ship_id, arrival_utc);

            CREATE TABLE IF NOT EXISTS radar_echoes (
                id                       BIGSERIAL PRIMARY KEY,
                observer_entity_id       BIGINT      NOT NULL,
                observer_player_id       BIGINT      NOT NULL,
                wave_id                  BIGINT      NOT NULL,
                target_entity_id         BIGINT      NULL,
                target_glyph             TEXT        NOT NULL,
                target_x                 BIGINT      NOT NULL,
                target_y                 BIGINT      NOT NULL,
                signature_class          TEXT        NOT NULL DEFAULT 'unknown_mass',
                signal_strength_permille INT         NOT NULL DEFAULT 1000,
                detected_at_utc          TIMESTAMPTZ NOT NULL DEFAULT NOW(),
                expires_at_utc           TIMESTAMPTZ NOT NULL,
                charted                  BOOLEAN     NOT NULL DEFAULT FALSE,
                discovery_status         TEXT        NOT NULL DEFAULT 'transient'
            );

            ALTER TABLE radar_echoes
                ADD COLUMN IF NOT EXISTS charted BOOLEAN NOT NULL DEFAULT FALSE;
            ALTER TABLE radar_echoes
                ADD COLUMN IF NOT EXISTS discovery_status TEXT NOT NULL DEFAULT 'transient';

            CREATE INDEX IF NOT EXISTS idx_radar_echoes_observer_expires
                ON radar_echoes (observer_entity_id, expires_at_utc);

            -- Постоянно открытые объекты игрока (туман войны): координаты только внутри сервера.
            CREATE TABLE IF NOT EXISTS player_discovered_entities (
                player_id         BIGINT      NOT NULL,
                entity_id         BIGINT      NOT NULL,
                entity_kind       TEXT        NOT NULL,
                target_glyph      TEXT        NOT NULL,
                target_x          BIGINT      NOT NULL,
                target_y          BIGINT      NOT NULL,
                discovered_at_utc TIMESTAMPTZ NOT NULL DEFAULT NOW(),
                PRIMARY KEY (player_id, entity_id)
            );

            ALTER TABLE player_discovered_entities
                ADD COLUMN IF NOT EXISTS display_name TEXT NULL;
            ALTER TABLE player_discovered_entities
                ADD COLUMN IF NOT EXISTS composition_snapshot_json JSONB NULL;
            ALTER TABLE player_discovered_entities
                ADD COLUMN IF NOT EXISTS last_scanned_at_utc TIMESTAMPTZ NULL;
            ALTER TABLE player_discovered_entities
                ADD COLUMN IF NOT EXISTS composition_revealed BOOLEAN NOT NULL DEFAULT TRUE;

            CREATE TABLE IF NOT EXISTS sim_accumulators (
                entity_id   BIGINT      PRIMARY KEY,
                state_json  JSONB       NOT NULL DEFAULT '{}'::jsonb,
                updated_at  TIMESTAMPTZ NOT NULL DEFAULT NOW()
            );

            CREATE TABLE IF NOT EXISTS civilization_profiles (
                entity_id       BIGINT      PRIMARY KEY,
                host_entity_id  BIGINT      NOT NULL,
                kind            TEXT        NOT NULL CHECK (kind IN ('space', 'planet')),
                name            TEXT        NOT NULL,
                persona_text    TEXT        NULL,
                persona_json    JSONB       NULL,
                prompt_version  INT         NOT NULL DEFAULT 1,
                created_turn    BIGINT      NOT NULL DEFAULT 0,
                owner_player_id BIGINT      NULL,
                created_at      TIMESTAMPTZ NOT NULL DEFAULT NOW()
            );

            CREATE INDEX IF NOT EXISTS idx_civilization_profiles_host
                ON civilization_profiles (host_entity_id);

            CREATE INDEX IF NOT EXISTS idx_civilization_profiles_kind
                ON civilization_profiles (kind);

            CREATE TABLE IF NOT EXISTS world_metadata (
                key         TEXT        PRIMARY KEY,
                value_json  JSONB       NOT NULL,
                updated_at  TIMESTAMPTZ NOT NULL DEFAULT NOW()
            );

            CREATE TABLE IF NOT EXISTS idempotency_keys (
                key            TEXT        PRIMARY KEY,
                status         TEXT        NOT NULL DEFAULT 'completed',
                status_code    INT         NOT NULL,
                response_body  TEXT        NOT NULL,
                created_at     TIMESTAMPTZ NOT NULL DEFAULT NOW()
            );

            ALTER TABLE idempotency_keys ADD COLUMN IF NOT EXISTS status TEXT NOT NULL DEFAULT 'completed';

            ALTER TABLE world_entities ADD COLUMN IF NOT EXISTS parent_entity_id BIGINT NULL;
            ALTER TABLE world_entities ADD COLUMN IF NOT EXISTS blueprint_id TEXT NULL;
            ALTER TABLE world_entities ADD COLUMN IF NOT EXISTS properties JSONB NOT NULL DEFAULT '[]'::jsonb;
            ALTER TABLE world_entities ADD COLUMN IF NOT EXISTS state JSONB NOT NULL DEFAULT '{}'::jsonb;
            ALTER TABLE world_entities ADD COLUMN IF NOT EXISTS controller_player_id BIGINT NULL;

            CREATE INDEX IF NOT EXISTS idx_world_entities_parent
                ON world_entities (parent_entity_id)
                WHERE parent_entity_id IS NOT NULL;

            CREATE TABLE IF NOT EXISTS world_events (
                id          BIGSERIAL   PRIMARY KEY,
                turn        BIGINT      NOT NULL,
                kind        TEXT        NOT NULL,
                message     TEXT        NOT NULL,
                entity_id   BIGINT      NULL,
                created_at  TIMESTAMPTZ NOT NULL DEFAULT NOW()
            );

            CREATE INDEX IF NOT EXISTS idx_world_events_turn
                ON world_events (turn, id);

            CREATE TABLE IF NOT EXISTS mechanic_records (
                mechanic_key TEXT   NOT NULL,
                entity_id    BIGINT NOT NULL,
                data         JSONB  NOT NULL DEFAULT '{}'::jsonb,
                PRIMARY KEY (mechanic_key, entity_id)
            );

            CREATE TABLE IF NOT EXISTS turn_phase_log (
                turn          BIGINT      NOT NULL,
                phase_order   INT         NOT NULL,
                completed_at  TIMESTAMPTZ NOT NULL DEFAULT NOW(),
                PRIMARY KEY (turn, phase_order)
            );

            CREATE TABLE IF NOT EXISTS custom_blueprints (
                blueprint_id    TEXT        PRIMARY KEY,
                display_name    TEXT        NOT NULL,
                category        TEXT        NOT NULL,
                result_template TEXT        NOT NULL,
                graph_json      JSONB       NOT NULL,
                updated_at      TIMESTAMPTZ NOT NULL DEFAULT NOW()
            );

            CREATE TABLE IF NOT EXISTS ledger_accounts (
                account_id  NUMERIC(39,0) PRIMARY KEY,
                entity_id   BIGINT        NOT NULL,
                ledger_id   INT           NOT NULL,
                is_system   BOOLEAN       NOT NULL DEFAULT FALSE,
                debits      NUMERIC(39,0) NOT NULL DEFAULT 0,
                credits     NUMERIC(39,0) NOT NULL DEFAULT 0,
                UNIQUE (entity_id, ledger_id),
                CHECK (debits >= 0),
                CHECK (credits >= 0)
            );

            CREATE TABLE IF NOT EXISTS ledger_transfers (
                transfer_id       NUMERIC(39,0) PRIMARY KEY,
                debit_account_id  NUMERIC(39,0) NOT NULL,
                credit_account_id NUMERIC(39,0) NOT NULL,
                ledger_id         INT           NOT NULL,
                amount            NUMERIC(39,0) NOT NULL CHECK (amount > 0)
            );

            CREATE INDEX IF NOT EXISTS idx_ledger_transfers_ledger
                ON ledger_transfers (ledger_id);

            CREATE INDEX IF NOT EXISTS idx_ledger_transfers_debit
                ON ledger_transfers (debit_account_id);

            CREATE INDEX IF NOT EXISTS idx_ledger_transfers_credit
                ON ledger_transfers (credit_account_id);
            """;

        await using var cmd = new NpgsqlCommand(sql, conn);
        await cmd.ExecuteNonQueryAsync(ct);
    }
}