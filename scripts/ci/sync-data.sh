#!/usr/bin/env bash
# IZOTOPE — sync-data.sh
# Явная синхронизация Data/*.json между локальным репозиторием и единым
# серверным каталогом /opt/izotope/data (его читают test/prod конструкторы и серверы).
#
# Использование:
#   bash scripts/ci/sync-data.sh push   # локальные src/Izotope.Server/Data/*.json -> сервер
#   bash scripts/ci/sync-data.sh pull   # сервер /opt/izotope/data/*.json -> локальный репозиторий
#
# Переменные окружения:
#   IZOTOPE_SERVER   (по умолчанию 192.168.1.105)
#   IZOTOPE_SSH_USER (по умолчанию pppo)
#   IZOTOPE_SSH_KEY  (по умолчанию $HOME/.ssh/HOR-DOM)
#   IZOTOPE_DATA_DIR (на сервере, по умолчанию /opt/izotope/data)
set -euo pipefail

MODE="${1:-}"
case "$MODE" in
    push|pull) ;;
    *) echo "Использование: $0 <push|pull>" >&2; exit 2 ;;
esac

ROOT="$(cd "$(dirname "${BASH_SOURCE[0]}")/../.." && pwd)"
LOCAL_DATA="$ROOT/src/Izotope.Server/Data"
SERVER="${IZOTOPE_SERVER:-192.168.1.105}"
SSH_USER="${IZOTOPE_SSH_USER:-pppo}"
SSH_KEY="${IZOTOPE_SSH_KEY:-$HOME/.ssh/HOR-DOM}"
REMOTE_DATA="${IZOTOPE_DATA_DIR:-/opt/izotope/data}"
REMOTE_BACKUPS="/opt/izotope/data.backups"
FILES=(game_properties.json lab_blueprints.json material_traits.json recipe_overrides.json substance_names.json trait_axis_names.json)

SSH=(ssh -i "$SSH_KEY" -o IdentitiesOnly=yes -o ConnectTimeout=8 "$SSH_USER@$SERVER")
SCP=(scp -i "$SSH_KEY" -o IdentitiesOnly=yes -o ConnectTimeout=8)

echo "[sync-data] режим=$MODE server=$SERVER data=$REMOTE_DATA"

if [[ "$MODE" == "push" ]]; then
    "${SSH[@]}" "mkdir -p '$REMOTE_DATA' '$REMOTE_BACKUPS'; ts=\$(date -u +%Y%m%d-%H%M%S); if [ -d '$REMOTE_DATA' ]; then cp -a '$REMOTE_DATA' '$REMOTE_BACKUPS/data.'\$ts; ls -1dt '$REMOTE_BACKUPS'/data.* 2>/dev/null | tail -n +6 | xargs -r rm -rf; fi"
    for f in "${FILES[@]}"; do
        if [[ ! -f "$LOCAL_DATA/$f" ]]; then
            echo "[sync-data] пропуск: нет $LOCAL_DATA/$f" >&2
            continue
        fi
        "${SCP[@]}" "$LOCAL_DATA/$f" "$SSH_USER@$SERVER:$REMOTE_DATA/$f"
        echo "[sync-data] -> $f"
    done
    "${SSH[@]}" "chmod 644 '$REMOTE_DATA'/*.json 2>/dev/null || true"
    echo "[sync-data] push готово. Конструкторы/серверы подхватят файлы (traits/recipes/names требуют рестарта)."
else
    mkdir -p "$LOCAL_DATA"
    "${SSH[@]}" "ts=\$(date -u +%Y%m%d-%H%M%S); mkdir -p '$REMOTE_BACKUPS'; if [ -d '$REMOTE_DATA' ]; then cp -a '$REMOTE_DATA' '$REMOTE_BACKUPS/data.'\$ts; ls -1dt '$REMOTE_BACKUPS'/data.* 2>/dev/null | tail -n +6 | xargs -r rm -rf; fi"
    for f in "${FILES[@]}"; do
        if "${SSH[@]}" "[ -f '$REMOTE_DATA/$f' ]"; then
            "${SCP[@]}" "$SSH_USER@$SERVER:$REMOTE_DATA/$f" "$LOCAL_DATA/$f"
            echo "[sync-data] <- $f"
        else
            echo "[sync-data] пропуск: на сервере нет $f" >&2
        fi
    done
    echo "[sync-data] pull готово. Проверь git diff и закоммить Data, если это эталон."
fi
