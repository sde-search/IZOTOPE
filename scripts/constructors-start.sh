#!/bin/bash
# IZOTOPE — запуск конструкторов веществ, свойств и чертежей.
# Использование: ./scripts/constructors-start.sh

set -uo pipefail

REPO_DIR="$(cd "$(dirname "$0")/.." && pwd)"
PORT=5180
URL="http://localhost:${PORT}/"

cd "$REPO_DIR"

if lsof -i ":$PORT" &>/dev/null; then
    echo "[IZOTOPE] Конструкторы уже запущены: $URL"
    echo "[IZOTOPE] Перезапускаю, чтобы подхватить свежую сборку и правки."
    "$REPO_DIR/scripts/constructors-stop.sh" || true
    sleep 1
fi

echo "[IZOTOPE] Запуск конструкторов: $URL"
echo "[IZOTOPE] Вещества, свойства и чертежи пишутся в файлы и подхватываются при старте сервера."
echo "[IZOTOPE] Остановка: ярлык «Остановить конструкторы» или Ctrl+C"
echo ""

if command -v xdg-open &>/dev/null; then
    (sleep 4 && xdg-open "$URL" 2>/dev/null) &
fi

DOTNET_HOSTBUILDER__RELOADCONFIGONCHANGE=false \
ASPNETCORE_URLS="http://localhost:${PORT}" \
dotnet run --project "$REPO_DIR/src/Izotope.Constructors" --no-launch-profile

echo ""
echo "[IZOTOPE] Конструкторы остановлены."
