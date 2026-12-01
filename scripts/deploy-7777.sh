#!/bin/bash
# Публикует Izotope.Server и перезапускает пользовательскую службу на порту 7777.
# Служба живёт вне задания CI, поэтому процесс остаётся после завершения workflow.
set -euo pipefail

ROOT="$(cd "$(dirname "$0")/.." && pwd)"
PUBLISH_DIR="${IZOTOPE_PUBLISH_DIR:-$HOME/izotope-7777}"
PORT=7777
UNIT_NAME="izotope-7777.service"
UNIT_DST="${XDG_CONFIG_HOME:-$HOME/.config}/systemd/user/$UNIT_NAME"

if docker ps --format '{{.Names}}' | grep -qx izotope-postgres \
   && docker ps --format '{{.Names}}' | grep -qx izotope-tigerbeetle; then
  echo "[IZOTOPE] Контейнеры данных уже запущены."
else
  echo "[IZOTOPE] Запуск docker compose..."
  docker compose -f "$ROOT/docker-compose.yml" up -d
fi

mkdir -p "$PUBLISH_DIR" "$(dirname "$UNIT_DST")"
install -m 644 "$ROOT/scripts/izotope-7777.service" "$UNIT_DST"
systemctl --user daemon-reload
systemctl --user stop "$UNIT_NAME" || true

dotnet publish "$ROOT/src/Izotope.Server/Izotope.Server.csproj" -c Release -o "$PUBLISH_DIR"
if [ -f "$ROOT/.api_key" ]; then
  install -m 600 "$ROOT/.api_key" "$PUBLISH_DIR/.api_key"
fi

systemctl --user enable --now "$UNIT_NAME"

for _ in $(seq 1 30); do
  if curl -sf "http://127.0.0.1:${PORT}/api/world/overview" >/dev/null; then
    echo "[IZOTOPE] Сервер слушает порт ${PORT}."
    exit 0
  fi
  sleep 1
done

echo "[IZOTOPE] Сервер не ответил на порту ${PORT}." >&2
systemctl --user --no-pager --full status "$UNIT_NAME" >&2 || true
journalctl --user -u "$UNIT_NAME" -n 40 --no-pager >&2 || true
exit 1
