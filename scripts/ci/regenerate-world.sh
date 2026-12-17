#!/usr/bin/env bash
# IZOTOPE — пересборка мира окружения test/prod по настройкам из админки.
# Запускается systemd-юнитом izotope-world-regen@<env>.service от pppo:
#   EnvironmentFile=/etc/izotope/<env>.env уже содержит строки подключения.
#   Останавливает игру, сбрасывает БД, запускает Genesis с world_settings.json,
#   переносит новые ключи во все релизы, поднимает игру и проверяет healthcheck.
set -u
umask 077

ENV_NAME="${1:-}"
if [[ "$ENV_NAME" != "test" && "$ENV_NAME" != "prod" ]]; then
    echo "Ошибка: аргумент должен быть test или prod" >&2
    exit 2
fi

BASE_DIR="/opt/izotope/$ENV_NAME"
JOB_FILE="$BASE_DIR/admin_job.json"
LOG_FILE="$BASE_DIR/admin_regen.log"
WORLD_SETTINGS="$BASE_DIR/world_settings.json"
SERVER_UNIT="izotope-$ENV_NAME-server"
if [[ "$ENV_NAME" == "test" ]]; then SERVER_PORT=7778; else SERVER_PORT=7777; fi
STARTED_AT="$(date -u +%Y-%m-%dT%H:%M:%SZ)"

write_job() {
    local state="$1" step="$2" message="$3"
    python3 - "$JOB_FILE" "$state" "$step" "$message" "$STARTED_AT" <<'PY'
import datetime, json, sys
path, state, step, message, started = sys.argv[1:6]
data = {
    "state": state,
    "step": step,
    "message": message,
    "startedAt": started,
    "finishedAt": None if state in ("running", "queued") else datetime.datetime.now(datetime.timezone.utc).strftime("%Y-%m-%dT%H:%M:%SZ"),
}
with open(path, "w", encoding="utf-8") as f:
    json.dump(data, f, ensure_ascii=False, indent=2)
PY
}

REL_DIR="$(readlink -f "$BASE_DIR/current" 2>/dev/null || true)"
if [[ -z "$REL_DIR" || ! -d "$REL_DIR" ]]; then
    write_job failed "check-release" "Не найден активный релиз $BASE_DIR/current"
    exit 1
fi
GENESIS_DIR="$REL_DIR/src/Izotope.Genesis"
GENESIS_CFG="$GENESIS_DIR/Data/genesis_config.json"
if [[ ! -f "$GENESIS_DIR/Izotope.Genesis.dll" || ! -f "$GENESIS_CFG" ]]; then
    write_job failed "check-genesis" "В релизе нет Izotope.Genesis или Data/genesis_config.json"
    exit 1
fi

: > "$LOG_FILE"
write_job running "stopping-server" "Остановка игрового сервера $SERVER_UNIT..."
if ! systemctl stop "$SERVER_UNIT"; then
    write_job failed "stopping-server" "Не удалось остановить $SERVER_UNIT — пересборка отменена, данные не тронуты."
    exit 1
fi
for _ in $(seq 1 20); do
    state="$(systemctl is-active "$SERVER_UNIT" 2>/dev/null || true)"
    [[ "$state" != "active" && "$state" != "activating" && "$state" != "deactivating" ]] && break
    sleep 1
done
if [[ "$(systemctl is-active "$SERVER_UNIT" 2>/dev/null || true)" == "active" ]]; then
    write_job failed "stopping-server" "$SERVER_UNIT всё ещё активен — пересборка отменена, данные не тронуты."
    exit 1
fi

write_job running "reset-world" "Сброс леджера и сущностей, запуск Genesis..."
export IZOTOPE_KEY_DIR="$BASE_DIR"
export IZOTOPE_WORLD_SETTINGS="$WORLD_SETTINGS"
export IZOTOPE_RESET_WORLD=1
if [[ -z "${IZOTOPE_CONNECTION_STRING:-}" ]]; then
    echo "Ошибка: IZOTOPE_CONNECTION_STRING не задан в /etc/izotope/$ENV_NAME.env" >> "$LOG_FILE"
    write_job failed "reset-world" "Не задана строка подключения IZOTOPE_CONNECTION_STRING"
    systemctl start "$SERVER_UNIT" || true
    exit 1
fi

dotnet "$GENESIS_DIR/Izotope.Genesis.dll" "$GENESIS_CFG" >> "$LOG_FILE" 2>&1
GENESIS_RC=$?
if [[ $GENESIS_RC -ne 0 ]]; then
    write_job failed "genesis-failed" "Genesis завершился с ошибкой (код $GENESIS_RC). Сервер оставлен остановленным; журнал: $LOG_FILE"
    exit $GENESIS_RC
fi

# Новые ключи игрока/агента должны быть видны и в текущем, и в предыдущих релизах
# (чтобы откат не сломал авторизацию).
for release in "$BASE_DIR"/releases/*; do
    [[ -d "$release" ]] || continue
    [[ -f "$BASE_DIR/.api_key" ]] && cp -f "$BASE_DIR/.api_key" "$release/.api_key"
    [[ -f "$BASE_DIR/.agent_api_key" ]] && cp -f "$BASE_DIR/.agent_api_key" "$release/.agent_api_key"
done

write_job running "starting-server" "Запуск игрового сервера и healthcheck..."
systemctl start "$SERVER_UNIT" || true
READY=0
for _ in $(seq 1 60); do
    if curl -sf --max-time 3 "http://127.0.0.1:$SERVER_PORT/api/world/overview" \
        | python3 -c 'import json,sys; d=json.load(sys.stdin); c=d.get("conservationSummary") or {}; raise SystemExit(0 if d.get("isWorldGenerated") and c.get("isBalanced") else 1)' 2>/dev/null; then
        READY=1
        break
    fi
    sleep 1
done

if [[ $READY -ne 1 ]]; then
    write_job failed "healthcheck" "Игровой сервер не прошёл healthcheck за 60 с. Журнал: $LOG_FILE"
    exit 1
fi

write_job success "done" "Мир пересобран: Genesis PASS, healthcheck OK. Журнал: $LOG_FILE"
exit 0
