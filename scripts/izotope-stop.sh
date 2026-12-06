#!/bin/bash
# IZOTOPE — Остановка сервера и полная очистка всех данных
# Использование: ./scripts/izotope-stop.sh
set -euo pipefail

REPO_DIR="$(cd "$(dirname "$0")/.." && pwd)"
SERVER_PORT=5174

cd "$REPO_DIR"

echo "╔══════════════════════════════════════════════════╗"
echo "║   IZOTOPE — Остановка и полная очистка данных   ║"
echo "╚══════════════════════════════════════════════════╝"

# 1. Останавливаем сервер
if lsof -i ":$SERVER_PORT" &>/dev/null; then
    echo "[IZOTOPE] Останавливаю сервер на порту $SERVER_PORT..."
    SERVER_PID=$(lsof -ti ":$SERVER_PORT" 2>/dev/null)
    if [ -n "$SERVER_PID" ]; then
        kill "$SERVER_PID" 2>/dev/null || true
        sleep 2
        # Если процесс не умер — принудительно
        if kill -0 "$SERVER_PID" 2>/dev/null; then
            kill -9 "$SERVER_PID" 2>/dev/null || true
        fi
        echo "[IZOTOPE]   ✓ Сервер остановлен"
    fi
else
    echo "[IZOTOPE]   Сервер не запущен"
fi

# 2. Удаляем ключ доступа (чтобы при перегенерации создался новый)
if [ -f "$REPO_DIR/.api_key" ]; then
    rm -f "$REPO_DIR/.api_key"
    echo "[IZOTOPE]   ✓ Ключ доступа удалён"
fi

# 3. Останавливаем Docker-контейнеры и удаляем volumes (полная очистка данных)
echo "[IZOTOPE] Останавливаю контейнеры и удаляю volumes (БД, TigerBeetle)..."
docker compose down -v 2>/dev/null || true

# Проверяем, что контейнеры действительно остановлены
if docker ps --format "{{.Names}}" 2>/dev/null | grep -q "izotope-"; then
    echo "[IZOTOPE]   Принудительная остановка..."
    docker compose down --remove-orphans 2>/dev/null || true
fi

echo ""
echo "[IZOTOPE]   ✓ PostgreSQL data (pgdata) удалён"
echo "[IZOTOPE]   ✓ TigerBeetle data (tbdata) удалён"
echo ""
echo "╔══════════════════════════════════════════════════╗"
echo "║   Система полностью очищена.                     ║"
echo "║   Чтобы запустить заново:                        ║"
echo "║     ./scripts/izotope-start.sh                   ║"
echo "╚══════════════════════════════════════════════════╝"