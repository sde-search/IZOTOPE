#!/bin/bash
# Публикует Izotope.Server и перезапускает его на порту 7777.
# Postgres и TigerBeetle берутся уже запущенными контейнерами, иначе — docker compose.
set -euo pipefail

ROOT="$(cd "$(dirname "$0")/.." && pwd)"
PUBLISH_DIR="${IZOTOPE_PUBLISH_DIR:-$HOME/izotope-7777}"
PORT=7777
PIDFILE="$PUBLISH_DIR/server.pid"
LOG="$PUBLISH_DIR/server.log"

if docker ps --format '{{.Names}}' | grep -qx izotope-postgres \
   && docker ps --format '{{.Names}}' | grep -qx izotope-tigerbeetle; then
  echo "[IZOTOPE] Контейнеры данных уже запущены."
else
  echo "[IZOTOPE] Запуск docker compose..."
  docker compose -f "$ROOT/docker-compose.yml" up -d
fi

mkdir -p "$PUBLISH_DIR"
dotnet publish "$ROOT/src/Izotope.Server/Izotope.Server.csproj" -c Release -o "$PUBLISH_DIR"

if [ -f "$PIDFILE" ]; then
  old="$(cat "$PIDFILE" || true)"
  if [ -n "${old}" ] && kill -0 "$old" 2>/dev/null; then
    kill "$old" || true
    for _ in 1 2 3 4 5; do
      kill -0 "$old" 2>/dev/null || break
      sleep 1
    done
    kill -9 "$old" 2>/dev/null || true
  fi
fi

cd "$PUBLISH_DIR"
DOTNET_HOSTBUILDER__RELOADCONFIGONCHANGE=false \
DOTNET_USE_POLLING_FILE_WATCHER=1 \
ASPNETCORE_URLS="http://0.0.0.0:${PORT}" \
nohup dotnet Izotope.Server.dll >"$LOG" 2>&1 &
echo $! >"$PIDFILE"

for _ in $(seq 1 30); do
  if curl -sf "http://127.0.0.1:${PORT}/api/world/overview" >/dev/null; then
    echo "[IZOTOPE] Сервер слушает порт ${PORT}."
    exit 0
  fi
  sleep 1
done

echo "[IZOTOPE] Сервер не ответил на порту ${PORT}." >&2
tail -n 40 "$LOG" >&2 || true
exit 1
