#!/usr/bin/env bash
# Установка локальных git-хуков IZOTOPE в текущий клон.
# Запускать после клонирования: bash scripts/git/install-hooks.sh
set -euo pipefail

ROOT=$(git rev-parse --show-toplevel)
SRC="$ROOT/scripts/git/hooks/prepare-commit-msg"
HOOKS_DIR=$(git -C "$ROOT" rev-parse --git-path hooks)
if [[ "$HOOKS_DIR" != /* ]]; then
    HOOKS_DIR="$ROOT/$HOOKS_DIR"
fi

if [[ ! -f "$SRC" ]]; then
    echo "[hooks] Не найден исходный хук: $SRC" >&2
    exit 1
fi

mkdir -p "$HOOKS_DIR"
cp -f "$SRC" "$HOOKS_DIR/prepare-commit-msg"
chmod +x "$HOOKS_DIR/prepare-commit-msg"
echo "[hooks] Установлен: $HOOKS_DIR/prepare-commit-msg"
