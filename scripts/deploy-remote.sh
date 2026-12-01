#!/bin/bash
# Собирает стек на хосте раннера и публикует сервер на порту 7777.
set -euo pipefail

ROOT="$(cd "$(dirname "$0")/.." && pwd)"
cd "$ROOT"

if [ ! -S /var/run/docker.sock ]; then
  echo "[IZOTOPE] Нет /var/run/docker.sock — контейнер не сможет занять порт хоста." >&2
  id >&2 || true
  exit 1
fi

docker compose -p izotope -f docker-compose.remote.yml up -d --build

for _ in $(seq 1 40); do
  if docker run --rm --network host curlimages/curl:8.11.1 -sf "http://127.0.0.1:7777/api/world/overview" >/dev/null; then
    echo "[IZOTOPE] Сервер отвечает на порту 7777."
    exit 0
  fi
  sleep 3
done

echo "[IZOTOPE] Порт 7777 не ответил." >&2
docker compose -p izotope -f docker-compose.remote.yml logs --tail 60 >&2 || true
exit 1
