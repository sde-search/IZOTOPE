#!/usr/bin/env bash
# IZOTOPE — deploy.sh
# Раскладка релиза в окружение  <test|prod>  из указанного SHA.
# Использование:  bash scripts/ci/deploy.sh <test|prod> <full_commit_sha>
#
# Схема каталога окружения:
#   /opt/izotope/<env>/
#     releases/<short_sha>/src/Izotope.Server/     <- publish-результат игрового сервера (content root)
#     releases/<short_sha>/src/Izotope.Constructors/  <- publish-результат конструктора
#     data/                      <- устойчивый каталог Data/*.json окружения (runtime-правки живут здесь,
#                                    между релизами не теряются; в релизе src/Izotope.Server/Data -> symlink)
#     current -> releases/<short_sha>   <- активный релиз
#     previous -> releases/<prev_short> <- предыдущий релиз (для отката)
#     deployed.sha               <- полный SHA активного релиза
#     .agent_api_key             <- постоянный ключ AI-агента (переносится между релизами)
#
# Скрипт НЕ трогает базу: из env-файла окружения берутся только URL сервера.
# Ровер runner'а сам себя не перезаписывает — раскладка происходит в /opt/izotope.
set -u

ENV_NAME="${1:-}"
SHA="${2:-}"

if [[ "$ENV_NAME" != "test" && "$ENV_NAME" != "prod" ]]; then
    echo "[deploy] Ошибка: первый аргумент должен быть 'test' или 'prod'." >&2
    exit 2
fi
if [[ -z "$SHA" ]]; then
    echo "[deploy] Ошибка: второй аргумент — полный SHA commit (42 hex символа)." >&2
    exit 2
fi
if ! [[ "$SHA" =~ ^[0-9a-f]{40}$ ]]; then
    echo "[deploy] Ошибка: '$SHA' не похож на полный SHA-1 (40 hex)." >&2
    exit 2
fi

# --- Конфигурация окружений ------------------------------------------------
# Формат строки (совпадает с порядком переменных в read ниже):
#   server_port|ctor_port|base_dir|server_env|ctor_env|db_name|server_unit|ctor_unit|env_name
ENV_CONFIG=$(
cat <<'EOF'
7778|5181|/opt/izotope/test|/etc/izotope/test.env|/etc/izotope/test-constructors.env|izotope_test|izotope-test-server|izotope-test-constructors|test
7777|5180|/opt/izotope/prod|/etc/izotope/prod.env|/etc/izotope/prod-constructors.env|izotope_prod|izotope-prod-server|izotope-prod-constructors|prod
EOF
)
IFS='|' read -r P_SERVER_PORT P_CTOR_PORT BASE_DIR SERVER_ENV CTOR_ENV DB_NAME SERVER_UNIT CTOR_UNIT _ \
    <<<"$(grep -E "\\|${ENV_NAME}\$" <<<"$ENV_CONFIG" | head -1)"

RELEASE_DIR="$BASE_DIR/releases"
CURRENT_LINK="$BASE_DIR/current"
PREVIOUS_LINK="$BASE_DIR/previous"
DEPLOYED_FILE="$BASE_DIR/deployed.sha"
DATA_DIR="$BASE_DIR/data"
SHARED_DATA_DIR="${IZOTOPE_SHARED_DATA_DIR:-/opt/izotope/data}"
SHORT_SHA="${SHA:0:12}"
NEW_REL="$RELEASE_DIR/$SHORT_SHA"
KEEP_RELEASES=3

echo "[deploy] Окружение: $ENV_NAME (server:$P_SERVER_PORT, constructors:$P_CTOR_PORT)"
echo "[deploy] SHA: $SHA  ->  $NEW_REL"

# --- 0. Где источник: локальный remote Gitea или уже checkout-рабочая папка ----
# Деплой-скрипт запускается из runner (GITHUB_WORKSPACE) либо с сервера.
# Для publish нужен полный рабочий checkout нужного SHA. Реализация:
#   * если GITHUB_WORKSPACE задан — там уже checkout нужного коммита,
#     публикуем прямо из него;
#   * иначе используем локальный git-remote и свежую `git worktree` в TMP.
CLEANUP_WT=""
REPO_ROOT=""
cleanup_wt() {
    if [[ -n "$CLEANUP_WT" ]]; then
        if [[ -n "$REPO_ROOT" ]]; then
            git -C "$REPO_ROOT" worktree remove --force "$CLEANUP_WT" >/dev/null 2>&1 || true
        fi
        rm -rf "$CLEANUP_WT"
    fi
}
trap cleanup_wt EXIT

if [[ -n "${GITHUB_WORKSPACE:-}" && -d "$GITHUB_WORKSPACE/.git" ]]; then
    REPO_ROOT="$GITHUB_WORKSPACE"
    echo "[deploy] Источник: GITHUB_WORKSPACE=$GITHUB_WORKSPACE"
    # Публикуем ровно указанный SHA: если HEAD не совпадает — временная worktree.
    WS_SHA=$(git -C "$REPO_ROOT" rev-parse --verify -q "$SHA" 2>/dev/null)
    if [[ -z "$WS_SHA" ]]; then
        echo "[deploy] Ошибка: SHA $SHA не найден в GITHUB_WORKSPACE." >&2
        exit 1
    fi
    WS_HEAD=$(git -C "$REPO_ROOT" rev-parse HEAD 2>/dev/null)
    if [[ "$WS_HEAD" == "$SHA" ]]; then
        SRC_DIR="$GITHUB_WORKSPACE"
    else
        echo "[deploy] HEAD ($WS_HEAD) != $SHA — создаём временную worktree в TMPDIR."
        WT=$(mktemp -d "${TMPDIR:-/tmp}/izotope-wt.XXXXXX")
        CLEANUP_WT="$WT"
        if ! git -C "$REPO_ROOT" worktree add --detach "$WT" "$SHA" >/dev/null 2>&1; then
            echo "[deploy] Ошибка: не удалось создать worktree на $SHA." >&2
            exit 1
        fi
        SRC_DIR="$WT"
    fi
else
    # локальный remote (origin) на 192.168.1.105:3030 — erve@runner/server
    REPO_ROOT=$(git rev-parse --show-toplevel 2>/dev/null || pwd)
    ORIGIN_URL=$(git -C "$REPO_ROOT" remote get-url origin 2>/dev/null)
    echo "[deploy] Источник: локальный remote '$ORIGIN_URL', git worktree в TMPDIR."
    # Работаем из отдельной временной worktree, чтобы не трогать runner workspace
    WT=$(mktemp -d "${TMPDIR:-/tmp}/izotope-wt.XXXXXX")
    CLEANUP_WT="$WT"
    git -C "$REPO_ROOT" worktree add --detach "$WT" "$SHA" 2>/dev/null || { git -C "$REPO_ROOT" worktree add "$WT" 2>/dev/null; }
    SRC_DIR="$WT"
fi

if [[ ! -d "$SRC_DIR" ]]; then
    echo "[deploy] Ошибка: не удалось получить рабочий checkout SHA $SHA." >&2
    exit 1
fi
if [[ ! -f "$SRC_DIR/SpaceSim.slnx" && ! -d "$SRC_DIR/src/Izotope.Server" ]]; then
    echo "[deploy] Ошибка: '$SRC_DIR' не похож на корень репозитория IZOTOPE." >&2
    exit 1
fi

# --- 1. Новый релиз и publish ------------------------------------------------
COMMIT_COUNT=$(git -C "$SRC_DIR" rev-list --count "$SHA" 2>/dev/null || echo 0)
[[ "$COMMIT_COUNT" =~ ^[0-9]+$ ]] || COMMIT_COUNT=0
VERSION="0.0.$COMMIT_COUNT"
echo "[deploy] Версия: $VERSION (commit $SHA)"
mkdir -p "$NEW_REL"

if [[ -f "$SRC_DIR/src/Izotope.WebClient/package.json" ]]; then
    echo "[deploy] Сборка WebClient (Vite/TS) -> src/Izotope.Server/wwwroot/app ..."
    if ! (cd "$SRC_DIR/src/Izotope.WebClient" && npm ci --no-audit --no-fund && npm run build); then
        echo "[deploy] Ошибка: сборка WebClient (src/Izotope.WebClient) не удалась." >&2
        exit 1
    fi
    if [[ ! -f "$SRC_DIR/src/Izotope.Server/wwwroot/app/index.html" ]]; then
        echo "[deploy] Ошибка: после сборки WebClient нет src/Izotope.Server/wwwroot/app/index.html." >&2
        exit 1
    fi
    if ! compgen -G "$SRC_DIR/src/Izotope.Server/wwwroot/app/assets/*.js" >/dev/null; then
        echo "[deploy] Ошибка: после сборки WebClient нет JS-ассетов в wwwroot/app/assets." >&2
        exit 1
    fi
fi

echo "[deploy] dotnet publish (linux-x64, self-contained=false, Release)..."

echo "[deploy]   Izotope.Server -> $NEW_REL/src/Izotope.Server"
dotnet publish "$SRC_DIR/src/Izotope.Server/Izotope.Server.csproj" \
    -c Release \
    -r linux-x64 \
    --self-contained false \
    -p:PublishSingleFile=false \
    -p:IzotopeVersion="$VERSION" \
    -p:SourceRevisionId="$SHA" \
    -o "$NEW_REL/src/Izotope.Server"
if [[ $? -ne 0 ]]; then
    echo "[deploy] Ошибка: publish Izotope.Server." >&2
    exit 1
fi
if [[ ! -f "$NEW_REL/src/Izotope.Server/wwwroot/app/index.html" ]] \
    || ! compgen -G "$NEW_REL/src/Izotope.Server/wwwroot/app/assets/*.js" >/dev/null; then
    echo "[deploy] Ошибка: publish Izotope.Server не включил wwwroot/app/index.html и assets/*.js." >&2
    exit 1
fi

echo "[deploy]   Izotope.Constructors -> $NEW_REL/src/Izotope.Constructors"
dotnet publish "$SRC_DIR/src/Izotope.Constructors/Izotope.Constructors.csproj" \
    -c Release \
    -r linux-x64 \
    --self-contained false \
    -p:PublishSingleFile=false \
    -p:IzotopeVersion="$VERSION" \
    -p:SourceRevisionId="$SHA" \
    -o "$NEW_REL/src/Izotope.Constructors"
if [[ $? -ne 0 ]]; then
    echo "[deploy] Ошибка: publish Izotope.Constructors." >&2
    exit 1
fi

echo "[deploy]   Izotope.Genesis -> $NEW_REL/src/Izotope.Genesis"
dotnet publish "$SRC_DIR/src/Izotope.Genesis/Izotope.Genesis.csproj" \
    -c Release \
    -r linux-x64 \
    --self-contained false \
    -p:PublishSingleFile=false \
    -p:IzotopeVersion="$VERSION" \
    -p:SourceRevisionId="$SHA" \
    -o "$NEW_REL/src/Izotope.Genesis"
if [[ $? -ne 0 ]]; then
    echo "[deploy] Ошибка: publish Izotope.Genesis." >&2
    exit 1
fi
mkdir -p "$NEW_REL/src/Izotope.Genesis/Data"
cp -f "$SRC_DIR/src/Izotope.Genesis/Data/genesis_config.json" "$NEW_REL/src/Izotope.Genesis/Data/genesis_config.json"
mkdir -p "$NEW_REL/scripts"
cp -a "$SRC_DIR/scripts/ci" "$NEW_REL/scripts/ci"
chmod +x "$NEW_REL/scripts/ci/"*.sh

# --- 2. Единый Data-каталог (runtime-правки живут между релизами) ------------
# Сервер и конструктор читают Data через src/Izotope.Server/Data.
# Единый источник для test/prod: $SHARED_DATA_DIR; $BASE_DIR/data — symlink на него.
# При первой миграции старый каталог окружения сохраняется в data.backup.<ts>,
# а отсутствующие в общем каталоге файлы копируются из него.
mkdir -p "$SHARED_DATA_DIR"
if [[ -L "$DATA_DIR" ]]; then
    if [[ "$(readlink "$DATA_DIR")" != "$SHARED_DATA_DIR" ]]; then
        rm -f "$DATA_DIR"
        ln -sfn "$SHARED_DATA_DIR" "$DATA_DIR"
    fi
elif [[ -d "$DATA_DIR" ]]; then
    BACKUP_DIR="$BASE_DIR/data.backup.$(date -u +%Y%m%d-%H%M%S)"
    cp -a "$DATA_DIR" "$BACKUP_DIR"
    for f in game_properties.json lab_blueprints.json material_traits.json \
             recipe_overrides.json substance_names.json trait_axis_names.json; do
        if [[ -f "$DATA_DIR/$f" && ! -f "$SHARED_DATA_DIR/$f" ]]; then
            cp -a "$DATA_DIR/$f" "$SHARED_DATA_DIR/$f"
        fi
    done
    rm -rf "$DATA_DIR"
    ln -sfn "$SHARED_DATA_DIR" "$DATA_DIR"
    echo "[deploy]   data -> $SHARED_DATA_DIR (backup: $BACKUP_DIR)"
elif [[ ! -e "$DATA_DIR" ]]; then
    ln -sfn "$SHARED_DATA_DIR" "$DATA_DIR"
fi

# По умолчанию seed только отсутствующих файлов (runtime-правки сохраняются).
# IZOTOPE_SYNC_DATA=1 — перезаписать Data из релиза (git как эталон).
if [[ "${IZOTOPE_SYNC_DATA:-0}" == "1" ]]; then
    for f in game_properties.json lab_blueprints.json material_traits.json \
             recipe_overrides.json substance_names.json trait_axis_names.json; do
        if [[ -f "$SRC_DIR/src/Izotope.Server/Data/$f" ]]; then
            cp -a "$SRC_DIR/src/Izotope.Server/Data/$f" "$SHARED_DATA_DIR/$f"
            echo "[deploy]   sync Data/$f из релиза (IZOTOPE_SYNC_DATA=1)"
        fi
    done
else
    for f in game_properties.json lab_blueprints.json material_traits.json \
             recipe_overrides.json substance_names.json trait_axis_names.json; do
        if [[ -f "$SRC_DIR/src/Izotope.Server/Data/$f" && ! -f "$SHARED_DATA_DIR/$f" ]]; then
            cp -a "$SRC_DIR/src/Izotope.Server/Data/$f" "$SHARED_DATA_DIR/$f"
            echo "[deploy]   seed Data/$f (первый релиз)"
        fi
    done
fi

# Конструктор пишет в src/Izotope.Server/Data/*.json — эта каталог и должна
# стать symlink. Publish не создаёт Data/ для Server (JSON не часть csproj content).
SERVER_DATA_LINK="$NEW_REL/src/Izotope.Server/Data"
rm -rf "$SERVER_DATA_LINK"
ln -sfn "$SHARED_DATA_DIR" "$SERVER_DATA_LINK"
echo "[deploy]   src/Izotope.Server/Data -> $SHARED_DATA_DIR"

# .agent_api_key: постоянный ключ агента переносим между релизами окружения.
if [[ -f "$BASE_DIR/.agent_api_key" ]]; then
    cp -a "$BASE_DIR/.agent_api_key" "$NEW_REL/.agent_api_key"
elif [[ -f "$SRC_DIR/.agent_api_key" ]]; then
    cp -a "$SRC_DIR/.agent_api_key" "$NEW_REL/.agent_api_key"
else
    echo "[deploy]   ВАЖНО: в окружении нет .agent_api_key."
    echo "[deploy]   Первый генезис выполняется вручную (см. docs/ci_cd.md) — пропускаем."
fi

# .api_key: ключ авто-входа игрока тоже переносим между релизами, чтобы
# Auth:AutoLogin продолжал работать после переключения релизов.
if [[ -f "$BASE_DIR/.api_key" ]]; then
    cp -a "$BASE_DIR/.api_key" "$NEW_REL/.api_key"
elif [[ -f "$SRC_DIR/.api_key" ]]; then
    cp -a "$SRC_DIR/.api_key" "$NEW_REL/.api_key"
else
    echo "[deploy]   ВАЖНО: в окружении нет .api_key."
    echo "[deploy]   Первый генезис выполняется вручную (см. docs/ci_cd.md) — пропускаем."
fi

# --- 2b. Читаемая строка подключения к test-БД для админки на конструкторе ---
# /etc/izotope/test.env — root 0600 и процессу pppo недоступен; кладём копию
# в /opt/izotope/test/test-db.env (0600, владелец pppo), её читает TestEnvConnectionString.
TEST_DB_ENV="/opt/izotope/test/test-db.env"
TEST_CS=""
TEST_PID=$(systemctl show -p MainPID --value izotope-test-server 2>/dev/null || true)
if [[ -n "$TEST_PID" && "$TEST_PID" != "0" && -r "/proc/$TEST_PID/environ" ]]; then
    TEST_CS=$(tr '\0' '\n' < "/proc/$TEST_PID/environ" | sed -n 's/^ConnectionStrings__Izotope=//p' | head -1)
    if [[ -z "$TEST_CS" ]]; then
        TEST_CS=$(tr '\0' '\n' < "/proc/$TEST_PID/environ" | sed -n 's/^IZOTOPE_CONNECTION_STRING=//p' | head -1)
    fi
fi
if [[ -z "$TEST_CS" && -f "$TEST_DB_ENV" ]]; then
    TEST_CS=$(sed -n 's/^ConnectionStrings__Izotope=//p' "$TEST_DB_ENV" | head -1)
fi
if [[ -z "$TEST_CS" && -f "$SRC_DIR/src/Izotope.Server/appsettings.json" ]]; then
    TEST_CS=$(python3 -c 'import json,sys; d=json.load(open(sys.argv[1],encoding="utf-8")); cs=(d.get("ConnectionStrings") or {}).get("Izotope",""); print(cs.replace("Database=izotope;","Database=izotope_test;"))' "$SRC_DIR/src/Izotope.Server/appsettings.json")
fi
if [[ -n "$TEST_CS" ]]; then
    mkdir -p /opt/izotope/test
    (umask 077; printf 'ConnectionStrings__Izotope=%s\n' "$TEST_CS" > "$TEST_DB_ENV")
    chmod 600 "$TEST_DB_ENV"
    echo "[deploy]   test-db.env обновлён: $TEST_DB_ENV"
fi

# --- 3. Переключение релиза --------------------------------------------------
DEPLOYED_OLD=""
if [[ -f "$DEPLOYED_FILE" ]]; then
    DEPLOYED_OLD=$(cat "$DEPLOYED_FILE")
    DEPLOYED_SHORT_OLD="${DEPLOYED_OLD:0:12}"
fi

# текущий release -> previous
if [[ -L "$CURRENT_LINK" ]]; then
    CURRENT_TARGET=$(readlink "$CURRENT_LINK")
    if [[ -n "$CURRENT_TARGET" && -d "$CURRENT_TARGET" ]]; then
        ln -sfn "$CURRENT_TARGET" "$PREVIOUS_LINK"
        echo "[deploy]   previous -> $CURRENT_TARGET"
    fi
fi

ln -sfn "$NEW_REL" "$CURRENT_LINK"
printf '%s\n' "$SHA" > "$DEPLOYED_FILE"
printf '%s\n' "$SHA" > "$NEW_REL/.deployed_sha"   # полный SHA релиза (для rollback)
echo "[deploy]   current -> $NEW_REL"
echo "[deploy]   deployed.sha = $SHA"

# --- 4. Перезапуск двух сервисов окружения -----------------------------------
restart_and_wait() {
    local unit="$1" port="$2" timeout=30
    if systemctl is-system-running >/dev/null 2>&1 \
       || systemctl list-unit-files "$unit.service" >/dev/null 2>&1; then
        echo "[deploy]   systemctl restart $unit"
        systemctl restart "$unit.service" || {
            echo "[deploy] Ошибка: systemctl restart $unit" >&2; return 1; }
        # Ждём пока порт откроется
        local waited=0
        while [[ $waited -lt $timeout ]]; do
            if curl -sf -o /dev/null "http://127.0.0.1:$port/api/dev/mechanics" 2>/dev/null; then
                return 0
            fi
            sleep 1
            waited=$((waited + 1))
        done
        echo "[deploy] Таймаут: $unit не открыл порт $port за ${timeout}c." >&2
        return 1
    else
        echo "[deploy]   юнит $unit не найден — перезапуск пропускаем."
    fi
    return 0
}

restart_and_wait "$SERVER_UNIT" "$P_SERVER_PORT" || { echo "[deploy] Не удалось запустить $SERVER_UNIT." >&2; exit 1; }
restart_and_wait "$CTOR_UNIT" "$P_CTOR_PORT" || { echo "[deploy] Не удалось запустить $CTOR_UNIT." >&2; exit 1; }

# --- 5. Healthcheck и автооткат ------------------------------------------------
echo "[deploy] Healthcheck..."
if ! bash "$SRC_DIR/scripts/ci/healthcheck.sh" "$ENV_NAME" >/tmp/izotope-hc.log 2>&1; then
    echo "[deploy] Healthcheck failed. Log:"
    cat /tmp/izotope-hc.log
    echo "[deploy] Автооткат на $PREVIOUS_LINK"
    if [[ -L "$PREVIOUS_LINK" ]]; then
        PREV_TARGET=$(readlink "$PREVIOUS_LINK")
        if [[ -n "$PREV_TARGET" && -d "$PREV_TARGET" ]]; then
            ln -sfn "$PREV_TARGET" "$CURRENT_LINK"
            if [[ -n "$DEPLOYED_OLD" ]]; then
                printf '%s\n' "$DEPLOYED_OLD" > "$DEPLOYED_FILE"
            fi
            if ! restart_and_wait "$SERVER_UNIT" "$P_SERVER_PORT" \
                || ! restart_and_wait "$CTOR_UNIT" "$P_CTOR_PORT"; then
                echo "[deploy] Ошибка отката: не удалось перезапустить сервисы." >&2
            fi
            echo "[deploy] Откат завершён: current -> $PREV_TARGET"
        fi
    fi
    exit 1
fi
echo "[deploy] Healthcheck OK."

# --- 6. Очистка: держим последние $KEEP_RELEASES релизов ----------------------
mapfile -t ALL_RELS < <(find "$RELEASE_DIR" -mindepth 1 -maxdepth 1 -type d | sort)
TOTAL=${#ALL_RELS[@]}
while [[ $TOTAL -gt $KEEP_RELEASES ]]; do
    OLDEST="${ALL_RELS[0]}"
    if [[ "$OLDEST" == "$(readlink "$CURRENT_LINK")" || "$OLDEST" == "$(readlink "$PREVIOUS_LINK")" ]]; then
        break
    fi
    echo "[deploy]   prune $OLDEST"
    rm -rf "$OLDEST"
    ALL_RELS=("${ALL_RELS[@]:1}")
    TOTAL=${#ALL_RELS[@]}
done

echo "[deploy] ${ENV_NAME} Деплой OK: $SHA"
exit 0