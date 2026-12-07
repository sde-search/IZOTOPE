#!/bin/bash
# IZOTOPE — остановка конструкторов на порту 5180.
# Игровой сервер на порту 5174 не трогает.

set -uo pipefail

PORT=5180

if ! lsof -i ":$PORT" &>/dev/null; then
    echo "[IZOTOPE] Конструкторы не запущены."
    exit 0
fi

echo "[IZOTOPE] Останавливаю конструкторы на порту $PORT"
mapfile -t pids < <(lsof -t -i ":$PORT" | sort -u)
for pid in "${pids[@]}"; do
    parent=$(ps -o ppid= -p "$pid" 2>/dev/null | tr -d ' ')
    if [ -n "$parent" ] && ps -o args= -p "$parent" 2>/dev/null | grep -q 'Izotope.Constructors'; then
        kill "$parent" 2>/dev/null || true
    fi
    kill "$pid" 2>/dev/null || true
done

sleep 1
if lsof -i ":$PORT" &>/dev/null; then
    for pid in "${pids[@]}"; do
        kill -9 "$pid" 2>/dev/null || true
    done
fi

if lsof -i ":$PORT" &>/dev/null; then
    echo "[IZOTOPE] Порт $PORT всё ещё занят."
    exit 1
fi

echo "[IZOTOPE] Конструкторы остановлены."
