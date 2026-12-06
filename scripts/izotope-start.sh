#!/bin/bash
# IZOTOPE — Полный перезапуск: Docker → Genesis (галактика с нуля) → Сервер
# Использование: ./scripts/izotope-start.sh
set -euo pipefail

REPO_DIR="$(cd "$(dirname "$0")/.." && pwd)"
SERVER_PORT=5174
API_KEY_FILE="$REPO_DIR/.api_key"

cd "$REPO_DIR"

echo "╔══════════════════════════════════════════════════╗"
echo "║   IZOTOPE — Запуск с полной перегенерацией      ║"
echo "╚══════════════════════════════════════════════════╝"

# 1. Останавливаем сервер, если запущен
if lsof -i ":$SERVER_PORT" &>/dev/null; then
    echo "[IZOTOPE] Останавливаю текущий сервер..."
    # Ищем PID процесса, слушающего порт
    SERVER_PID=$(lsof -ti ":$SERVER_PORT" 2>/dev/null)
    if [ -n "$SERVER_PID" ]; then
        kill "$SERVER_PID" 2>/dev/null || true
        sleep 2
    fi
fi

# 2. Останавливаем контейнеры и удаляем volumes
echo "[IZOTOPE] Останавливаю Docker-контейнеры и очищаю данные..."
docker compose down -v 2>/dev/null || true
sleep 1

# 3. Запускаем контейнеры с нуля
echo "[IZOTOPE] Запускаю Docker-контейнеры..."
docker compose up -d
echo "[IZOTOPE] Ожидаю готовности PostgreSQL..."
for i in $(seq 1 30); do
    if docker exec izotope-postgres pg_isready -U izotope &>/dev/null; then
        echo "[IZOTOPE]   ✓ PostgreSQL готов"
        break
    fi
    sleep 1
done
echo "[IZOTOPE] Ожидаю готовности TigerBeetle..."
for i in $(seq 1 30); do
    if docker exec izotope-tigerbeetle nc -z 127.0.0.1 3000 &>/dev/null; then
        echo "[IZOTOPE]   ✓ TigerBeetle готов"
        break
    fi
    sleep 1
done

# 4. Сборка проекта
echo "[IZOTOPE] Сборка проекта..."
dotnet build --no-restore 2>/dev/null || dotnet build

# 5. Запуск Genesis (полная перегенерация галактики)
echo ""
echo "[IZOTOPE] === Запуск Genesis (генерация галактики) ==="
dotnet run --project "$REPO_DIR/src/Izotope.Genesis"

# 6. Проверка ключа доступа
if [ -f "$API_KEY_FILE" ]; then
    echo ""
    echo "[IZOTOPE] Ключ доступа: $(cat "$API_KEY_FILE")"
else
    echo "[IZOTOPE] ВНИМАНИЕ: ключ доступа не найден!"
fi

# 7. Запуск сервера
echo ""
echo "[IZOTOPE] === Запуск Izotope.Server на порту $SERVER_PORT ==="
echo "[IZOTOPE] Для остановки используйте: ./scripts/izotope-stop.sh"
echo ""

DOTNET_HOSTBUILDER__RELOADCONFIGONCHANGE=false \
ASPNETCORE_URLS="http://+:${SERVER_PORT}" \
dotnet run --project "$REPO_DIR/src/Izotope.Server" --no-launch-profile

echo ""
echo "[IZOTOPE] Сервер остановлен."