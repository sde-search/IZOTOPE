#!/bin/bash
# IZOTOPE — Запуск сервера разработки Izotope.Server
# Использование: ./scripts/start-server.sh

set -uo pipefail

REPO_DIR="$(cd "$(dirname "$0")/.." && pwd)"
SERVER_PORT=5174
SERVER_NAME="Izotope.Server"
API_KEY_FILE="$REPO_DIR/.api_key"

cd "$REPO_DIR"

# 1. Проверка, не запущен ли уже сервер
if lsof -i ":$SERVER_PORT" &>/dev/null; then
    echo "[IZOTOPE] Сервер $SERVER_NAME уже запущен на порту $SERVER_PORT."
    if [ -f "$API_KEY_FILE" ]; then
        echo "[IZOTOPE] Ключ доступа: $(cat "$API_KEY_FILE")"
    fi
    if command -v xdg-open &>/dev/null; then
        xdg-open "http://localhost:$SERVER_PORT" 2>/dev/null &
    fi
    exit 0
fi

# 2. Проверка Docker-контейнеров
echo "[IZOTOPE] Проверка Docker-контейнеров..."

check_container() {
    local name="$1"
    if docker ps --format "{{.Names}}" 2>/dev/null | grep -qx "$name"; then
        echo "[IZOTOPE]   ✓ Контейнер $name запущен"
        return 0
    else
        echo "[IZOTOPE]   ✗ Контейнер $name НЕ запущен"
        return 1
    fi
}

CONTAINERS_OK=true
check_container "izotope-postgres" || CONTAINERS_OK=false
check_container "izotope-tigerbeetle" || CONTAINERS_OK=false

if [ "$CONTAINERS_OK" = false ]; then
    echo ""
    echo "[IZOTOPE] Запустите контейнеры: cd $REPO_DIR && docker compose up -d"
    exit 1
fi

# 3. Проверка Dotnet сборки
BUILD_DIR="$REPO_DIR/src/Izotope.Server/bin/Debug/net10.0"
if [ ! -d "$BUILD_DIR" ] && ! dotnet build --no-restore 2>/dev/null; then
    dotnet build
fi

# 4. Показываем ключ, если сохранён
if [ -f "$API_KEY_FILE" ]; then
    echo "[IZOTOPE] Ключ доступа: $(cat "$API_KEY_FILE")"
else
    echo "[IZOTOPE] Ключ доступа не найден. Запустите Genesis: dotnet run --project src/Izotope.Genesis"
fi

# 5. Запуск
BIND_URL="${ASPNETCORE_URLS:-http://+:5174}"
echo "[IZOTOPE] Запуск $SERVER_NAME на $BIND_URL"
echo "[IZOTOPE] Для остановки нажмите Ctrl+C"
echo ""

(sleep 4 && xdg-open "http://localhost:$SERVER_PORT" 2>/dev/null) &

DOTNET_HOSTBUILDER__RELOADCONFIGONCHANGE=false \
ASPNETCORE_URLS="$BIND_URL" \
dotnet run --project "$REPO_DIR/src/Izotope.Server" --no-launch-profile

echo ""
echo "[IZOTOPE] Сервер остановлен."