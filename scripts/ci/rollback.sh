#!/usr/bin/env bash
# IZOTOPE — rollback.sh
# Откат окружения  <test|prod>  на предыдущий релиз (previous -> current).
# Использование:  bash scripts/ci/rollback.sh <test|prod>
#
# Базу и Data/*.json НЕ трогает: runtime-правки хранятся в едином
# /opt/izotope/data (symlink из /opt/izotope/<env>/data) и survive между релизами.
set -u

ENV_NAME="${1:-}"
if [[ "$ENV_NAME" != "test" && "$ENV_NAME" != "prod" ]]; then
    echo "[rollback] Ошибка: первый аргумент должен быть 'test' или 'prod'." >&2
    exit 2
fi

case "$ENV_NAME" in
    test) SERVER_UNIT="izotope-test-server"; CTOR_UNIT="izotope-test-constructors" ;;
    prod) SERVER_UNIT="izotope-prod-server"; CTOR_UNIT="izotope-prod-constructors" ;;
esac

BASE_DIR="/opt/izotope/$ENV_NAME"
CURRENT_LINK="$BASE_DIR/current"
PREVIOUS_LINK="$BASE_DIR/previous"
DEPLOYED_FILE="$BASE_DIR/deployed.sha"

if [[ ! -L "$PREVIOUS_LINK" ]]; then
    echo "[rollback] ${ENV_NAME}: нет previous релиза — откат невозможен." >&2
    exit 1
fi

PREV_TARGET=$(readlink "$PREVIOUS_LINK")
if [[ -z "$PREV_TARGET" || ! -d "$PREV_TARGET" ]]; then
    echo "[rollback] ${ENV_NAME}: previous '$PREV_TARGET' не существует." >&2
    exit 1
fi

echo "[rollback] ${ENV_NAME}: current -> $PREV_TARGET"

# Запоминаем новый previous (тот релиз, с которого откатываемся).
CUR_TARGET=""
if [[ -L "$CURRENT_LINK" ]]; then
    CUR_TARGET=$(readlink "$CURRENT_LINK")
fi

ln -sfn "$PREV_TARGET" "$CURRENT_LINK"
if [[ -n "$CUR_TARGET" && -d "$CUR_TARGET" ]]; then
    ln -sfn "$CUR_TARGET" "$PREVIOUS_LINK"
fi

# deployed.sha = полный SHA откаченного релиза. Читаем из файла релиза.
PREV_DEPLOYED_SHA=""
if [[ -f "$PREV_TARGET/.deployed_sha" ]]; then
    PREV_DEPLOYED_SHA=$(cat "$PREV_TARGET/.deployed_sha")
    printf '%s\n' "$PREV_DEPLOYED_SHA" > "$DEPLOYED_FILE"
    echo "[rollback]   deployed.sha = $PREV_DEPLOYED_SHA"
else
    # fallback: short-имя каталога (неполный SHA — не даст пройти deploy-prod.yml)
    PREV_SHA=$(basename "$PREV_TARGET")
    printf '%s\n' "$PREV_SHA" > "$DEPLOYED_FILE"
    echo "[rollback]   deployed.sha = $PREV_SHA (short — deploy-prod не пройдёт!)" >&2
fi

restart_and_wait() {
    local unit="$1" port="$2" timeout=30
    if systemctl list-unit-files "$unit.service" >/dev/null 2>&1; then
        echo "[rollback]   systemctl restart $unit"
        systemctl restart "$unit.service" || return 1
        local waited=0
        while [[ $waited -lt $timeout ]]; do
            if curl -sf -o /dev/null "http://127.0.0.1:$port/api/dev/mechanics" 2>/dev/null; then
                return 0
            fi
            sleep 1
            waited=$((waited + 1))
        done
        echo "[rollback] Таймаут: $unit не открыл порт $port за ${timeout}c." >&2
        return 1
    else
        echo "[rollback]   юнит $unit не найден — перезапуск пропускаем."
    fi
    return 0
}

# Определяем порты для healthcheck
case "$ENV_NAME" in
    test) P_SERVER_PORT=7778; P_CTOR_PORT=5181 ;;
    prod) P_SERVER_PORT=7777; P_CTOR_PORT=5180 ;;
esac

restart_and_wait "$SERVER_UNIT" "$P_SERVER_PORT" || { echo "[rollback] Ошибка restart $SERVER_UNIT." >&2; exit 1; }
restart_and_wait "$CTOR_UNIT" "$P_CTOR_PORT" || { echo "[rollback] Ошибка restart $CTOR_UNIT." >&2; exit 1; }

# Healthcheck после отката.
if command -v bash >/dev/null 2>&1; then
    SELF_DIR="$(cd "$(dirname "$0")" && pwd)"
    if ! bash "$SELF_DIR/healthcheck.sh" "$ENV_NAME" >/tmp/izotope-rb.log 2>&1; then
        echo "[rollback] ВАЖНО: healthcheck после отката не прошёл:" >&2
        cat /tmp/izotope-rb.log >&2
        exit 1
    fi
    echo "[rollback]   healthcheck после отката OK."
fi

echo "[rollback] ${ENV_NAME}: откат завершён на $PREV_TARGET"
exit 0