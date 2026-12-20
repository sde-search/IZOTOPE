#!/usr/bin/env bash
# IZOTOPE — sync-test-to-prod.sh
# Полная побайтовая синхронизация релиза test -> prod.
#
# Берёт УЖЕ СОБРАННЫЙ релиз /opt/izotope/test/current (src + scripts), копирует его
# в новый релиз prod, сверяет sha256-манифест всех файлов и symlink-цели, переключает
# current/previous, перезапускает prod-сервисы и проверяет healthcheck.
# Ключи prod (.api_key/.agent_api_key), базы данных и /opt/izotope/data НЕ трогает.
#
# Использование:
#   bash scripts/ci/sync-test-to-prod.sh [full_sha]
# Без аргумента берёт /opt/izotope/test/deployed.sha. Если SHA передан — он обязан
# совпадать с текущей выкладкой test. Запускать на сервере от pppo.
set -euo pipefail

TEST_BASE="/opt/izotope/test"
PROD_BASE="/opt/izotope/prod"
SHARED_DATA_DIR="${IZOTOPE_SHARED_DATA_DIR:-/opt/izotope/data}"

TEST_DEPLOYED_FILE="$TEST_BASE/deployed.sha"
PROD_DEPLOYED_FILE="$PROD_BASE/deployed.sha"
TEST_CURRENT="$TEST_BASE/current"
PROD_CURRENT="$PROD_BASE/current"
PROD_PREVIOUS="$PROD_BASE/previous"
PROD_RELEASES="$PROD_BASE/releases"

SHA="${1:-}"
if [[ -z "$SHA" ]]; then
    SHA="$(cat "$TEST_DEPLOYED_FILE" 2>/dev/null | tr -d '[:space:]')"
fi
if ! [[ "$SHA" =~ ^[0-9a-f]{40}$ ]]; then
    echo "[sync] Ошибка: SHA должен быть полным 40-hex: '$SHA'." >&2
    exit 2
fi
TEST_SHA="$(cat "$TEST_DEPLOYED_FILE" 2>/dev/null | tr -d '[:space:]')"
if [[ "$TEST_SHA" != "$SHA" ]]; then
    echo "[sync] Ошибка: test deployed.sha=$TEST_SHA, запрошен $SHA. Сначала выкатите SHA на test." >&2
    exit 1
fi

SELF_DIR="$(cd "$(dirname "$0")" && pwd)"
echo "[sync] Healthcheck test..."
bash "$SELF_DIR/healthcheck.sh" test

if [[ ! -L "$TEST_CURRENT" ]]; then
    echo "[sync] Ошибка: нет symlink $TEST_CURRENT." >&2
    exit 1
fi
TEST_REL="$(readlink -f "$TEST_CURRENT")"
if [[ -z "$TEST_REL" || ! -d "$TEST_REL/src/Izotope.Server" || ! -d "$TEST_REL/src/Izotope.Constructors" ]]; then
    echo "[sync] Ошибка: релиз test '$TEST_REL' не похож на полный." >&2
    exit 1
fi
TEST_REL_SHA="$(cat "$TEST_REL/.deployed_sha" 2>/dev/null | tr -d '[:space:]' || true)"
if [[ -n "$TEST_REL_SHA" && "$TEST_REL_SHA" != "$SHA" ]]; then
    echo "[sync] Ошибка: .deployed_sha релиза test ($TEST_REL_SHA) != $SHA." >&2
    exit 1
fi

SHORT_SHA="${SHA:0:12}"
NEW_REL="$PROD_RELEASES/$SHORT_SHA"
STAGE="$PROD_RELEASES/${SHORT_SHA}.sync.$$"
BACKUP=""
OLD_CURRENT=""
OLD_PREVIOUS=""
OLD_DEPLOYED=""
MOVED_OLD_TARGET=""

cleanup() {
    rm -rf "$STAGE" 2>/dev/null || true
}
trap cleanup EXIT

mkdir -p "$PROD_RELEASES" "$STAGE"
echo "[sync] Копирование $TEST_REL -> $STAGE (src + scripts)..."
cp -a "$TEST_REL/src" "$STAGE/src"
if [[ -d "$TEST_REL/scripts" ]]; then
    cp -a "$TEST_REL/scripts" "$STAGE/scripts"
fi

# Data — общий каталог test/prod; в релизе это symlink.
DATA_LINK="$STAGE/src/Izotope.Server/Data"
if [[ -e "$DATA_LINK" && ! -L "$DATA_LINK" ]]; then
    rm -rf "$DATA_LINK"
fi
ln -sfn "$SHARED_DATA_DIR" "$DATA_LINK"

# Ключи prod переносим из окружения prod, ключи test не копируем.
for key in .api_key .agent_api_key; do
    if [[ -f "$PROD_BASE/$key" ]]; then
        cp -a "$PROD_BASE/$key" "$STAGE/$key"
    fi
done
printf '%s\n' "$SHA" > "$STAGE/.deployed_sha"

manifest() {
    local root="$1"
    (
        cd "$root"
        {
            find src scripts -type f -print0 2>/dev/null \
                | sort -z \
                | xargs -0 -r sha256sum
            find src scripts -type l -printf 'SYMLINK %p -> %l\n' 2>/dev/null | sort
        }
    )
}

echo "[sync] Сверка sha256 всех файлов и symlink-целей..."
manifest "$TEST_REL" > "$STAGE/.manifest.test"
manifest "$STAGE" > "$STAGE/.manifest.prod"
if ! cmp -s "$STAGE/.manifest.test" "$STAGE/.manifest.prod"; then
    echo "[sync] Ошибка: копия не совпадает с test байт-в-байт:" >&2
    diff -u "$STAGE/.manifest.test" "$STAGE/.manifest.prod" | head -80 >&2 || true
    exit 1
fi
rm -f "$STAGE/.manifest.test" "$STAGE/.manifest.prod"
echo "[sync] Копия совпадает с test байт-в-байт."

# --- Переключение релиза (как в deploy.sh, но без пересборки) -----------------
OLD_CURRENT="$(readlink "$PROD_CURRENT" 2>/dev/null || true)"
OLD_PREVIOUS="$(readlink "$PROD_PREVIOUS" 2>/dev/null || true)"
OLD_DEPLOYED="$(cat "$PROD_DEPLOYED_FILE" 2>/dev/null || true)"

if [[ -e "$NEW_REL" ]]; then
    BACKUP="${NEW_REL}.sync-backup.$$"
    mv "$NEW_REL" "$BACKUP"
    MOVED_OLD_TARGET="$BACKUP"
fi
mv "$STAGE" "$NEW_REL"
trap - EXIT

if [[ -n "$OLD_CURRENT" && -d "$OLD_CURRENT" && "$OLD_CURRENT" != "$NEW_REL" ]]; then
    ln -sfn "$OLD_CURRENT" "$PROD_PREVIOUS"
fi
ln -sfn "$NEW_REL" "$PROD_CURRENT"
printf '%s\n' "$SHA" > "$PROD_DEPLOYED_FILE"
echo "[sync] current -> $NEW_REL"
echo "[sync] deployed.sha = $SHA"

restart_and_wait() {
    local unit="$1" port="$2" timeout=30 waited=0
    echo "[sync]   systemctl restart $unit"
    systemctl restart "$unit.service"
    while [[ $waited -lt $timeout ]]; do
        if curl -sf -o /dev/null "http://127.0.0.1:$port/api/dev/mechanics" 2>/dev/null; then
            return 0
        fi
        sleep 1
        waited=$((waited + 1))
    done
    echo "[sync] Таймаут: $unit не открыл порт $port за ${timeout}c." >&2
    return 1
}

rollback_prod() {
    echo "[sync] Откат prod на $OLD_CURRENT..." >&2
    if [[ -n "$OLD_CURRENT" && -d "$OLD_CURRENT" ]]; then
        ln -sfn "$OLD_CURRENT" "$PROD_CURRENT"
    fi
    if [[ -n "$OLD_PREVIOUS" && -d "$OLD_PREVIOUS" ]]; then
        ln -sfn "$OLD_PREVIOUS" "$PROD_PREVIOUS"
    fi
    if [[ -n "$OLD_DEPLOYED" ]]; then
        printf '%s\n' "$OLD_DEPLOYED" > "$PROD_DEPLOYED_FILE"
    fi
    if [[ -n "$MOVED_OLD_TARGET" && -d "$MOVED_OLD_TARGET" && ! -e "$NEW_REL" ]]; then
        mv "$MOVED_OLD_TARGET" "$NEW_REL"
    fi
    restart_and_wait izotope-prod-server 7777 || true
    restart_and_wait izotope-prod-constructors 5180 || true
}

if ! restart_and_wait izotope-prod-server 7777 \
   || ! restart_and_wait izotope-prod-constructors 5180; then
    rollback_prod
    exit 1
fi

if ! bash "$SELF_DIR/healthcheck.sh" prod; then
    rollback_prod
    exit 1
fi

# Финальная проверка: текущий prod-релиз байт-в-байт равен test-релизу.
echo "[sync] Финальная побайтовая сверка test/current == prod/current..."
PROD_REL="$(readlink -f "$PROD_CURRENT")"
if ! diff <(manifest "$TEST_REL") <(manifest "$PROD_REL") >/dev/null 2>&1; then
    echo "[sync] Ошибка: после переключения manifest prod отличается от test!" >&2
    diff -u <(manifest "$TEST_REL") <(manifest "$PROD_REL") | head -80 >&2 || true
    rollback_prod
    exit 1
fi

if [[ -n "$MOVED_OLD_TARGET" && -d "$MOVED_OLD_TARGET" ]]; then
    rm -rf "$MOVED_OLD_TARGET"
fi
echo "[sync] OK: prod=$SHA ($SHORT_SHA), байт-в-байт с test, healthcheck prod OK."
exit 0
