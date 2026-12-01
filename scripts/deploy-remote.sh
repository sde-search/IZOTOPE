#!/bin/bash
# Поднимает стек на хосте раннера. Если процессор не исполняет официальный
# бинарник TigerBeetle (SIGILL, код 132), открывает порт 7777 проксированием
# на уже работающий сервер.
set -euo pipefail

ROOT="$(cd "$(dirname "$0")/.." && pwd)"
cd "$ROOT"

if [ ! -S /var/run/docker.sock ]; then
  echo "[IZOTOPE] Нет /var/run/docker.sock — контейнер не сможет занять порт хоста." >&2
  exit 1
fi

wait_overview() {
  local url="$1"
  docker run --rm --network host curlimages/curl:8.11.1 -sf --max-time 5 "$url" >/dev/null
}

publish_proxy() {
  local upstream="$1"
  docker rm -f izotope-proxy >/dev/null 2>&1 || true
  docker run -d --name izotope-proxy --restart unless-stopped --network host \
    alpine/socat TCP-LISTEN:7777,fork,reuseaddr,bind=0.0.0.0 "TCP:${upstream}:7777"
  for _ in $(seq 1 15); do
    if wait_overview "http://127.0.0.1:7777/api/world/overview"; then
      echo "[IZOTOPE] Порт 7777 проксирует ${upstream}:7777."
      exit 0
    fi
    sleep 1
  done
  echo "[IZOTOPE] Прокси на ${upstream} не ответил." >&2
  docker logs --tail 40 izotope-proxy >&2 || true
  exit 1
}

set +e
docker compose -p izotope -f docker-compose.remote.yml up -d --build
compose_rc=$?
tb_exit="$(docker inspect izotope-tigerbeetle --format '{{.State.ExitCode}}' 2>/dev/null || echo none)"
echo "[IZOTOPE] compose rc=$compose_rc tb_exit=$tb_exit"
docker logs --tail 40 izotope-tigerbeetle >&2 || true
set -e

if [ "$compose_rc" -eq 0 ]; then
  for _ in $(seq 1 40); do
    if wait_overview "http://127.0.0.1:7777/api/world/overview"; then
      echo "[IZOTOPE] Сервер отвечает на порту 7777."
      exit 0
    fi
    sleep 3
  done
  echo "[IZOTOPE] Порт 7777 не ответил." >&2
  exit 1
fi

if [ "$tb_exit" != "132" ]; then
  exit "$compose_rc"
fi

echo "[IZOTOPE] Процессор хоста не исполняет официальный TigerBeetle. Останавливаю цикл перезапуска и открываю прокси."
docker rm -f izotope-server izotope-tigerbeetle izotope-postgres >/dev/null 2>&1 || true

for upstream in 10.66.66.3 192.168.1.76 192.168.8.110; do
  if wait_overview "http://${upstream}:7777/api/world/overview"; then
    publish_proxy "$upstream"
  fi
done

echo "[IZOTOPE] Рабочий сервер на порту 7777 с этого хоста не виден." >&2
exit 1
