#!/usr/bin/env bash
# IZOTOPE — healthcheck.sh
# Проверка здоровья окружения  <test|prod>:
#   * игровой сервер :777X/api/world/overview   — JSON, isWorldGenerated && isBalanced == true
#   * конструктор    :518X/api/dev/mechanics    — HTTP 200 (дев-эндпоинт механик)
# Использование:  bash scripts/ci/healthcheck.sh <test|prod>
#
# Выход: 0 — все проверки прошли; 1 — окружение/сервис недоступен или overубит.
set -u

ENV_NAME="${1:-}"
if [[ "$ENV_NAME" != "test" && "$ENV_NAME" != "prod" ]]; then
    echo "[health] Ошибка: первый аргумент должен быть 'test' или 'prod'." >&2
    exit 2
fi

# --- Портовая таблица окружений ----------------------------------------------
case "$ENV_NAME" in
    test) SERVER_PORT=7778; CTOR_PORT=5181 ;;
    prod) SERVER_PORT=7777; CTOR_PORT=5180 ;;
esac

SERVER_BASE="http://127.0.0.1:${SERVER_PORT}"
CTOR_BASE="http://127.0.0.1:${CTOR_PORT}"

FAILED=0

check_overview() {
    # Проверка игрового сервера: JSON с isWorldGenerated и isBalanced.
    local url="$1" port="$2"
    local resp
    resp=$(curl -s --max-time 10 "$url/api/world/overview")
    if [[ -z "$resp" ]]; then
        echo "[health] ${ENV_NAME}: NO response from $url/api/world/overview" >&2
        FAILED=1
        return 1
    fi
    # isWorldGenerated / isBalanced в JSON (case-sensitive в самом JSON)
    # isBalanced внутри conservationSummary, проверяем оба уровня
    if ! grep -q '"isWorldGenerated":[[:space:]]*true' <<<"$resp"; then
        echo "[health] ${ENV_NAME}: world IS NOT READY (isWorldGenerated != true)" >&2
        echo "[health]   $resp" >&2
        FAILED=1
        return 1
    fi
    if ! grep -q '"isBalanced":[[:space:]]*true' <<<"$resp"; then
        echo "[health] ${ENV_NAME}: world IS NOT BALANCED (isBalanced != true)" >&2
        echo "[health]   $resp" >&2
        FAILED=1
        return 1
    fi
    # Есть conservationSummary и сущности
    if ! grep -q 'conservationSummary' <<<"$resp"; then
        echo "[health] ${ENV_NAME}: warning: no conservationSummary in overview" >&2
    fi
    echo "[health] ${ENV_NAME}: server ($port) OK — world generated & balanced"
    return 0
}

check_constructor() {
    local url="$1" port="$2"
    # -w только http_code, /api/dev/mechanics — 200 при готовности
    local code
    code=$(curl -s -o /dev/null --max-time 10 -w '%{http_code}' "$url/api/dev/mechanics")
    if [[ "$code" != "200" ]]; then
        echo "[health] ${ENV_NAME}: constructor ($port) /api/dev/mechanics -> HTTP $code (expected 200)" >&2
        FAILED=1
        return 1
    fi
    echo "[health] ${ENV_NAME}: constructor ($port) OK — /api/dev/mechanics -> 200"
    return 0
}

check_app() {
    local url="$1" port="$2"
    local code
    code=$(curl -s -o /dev/null --max-time 10 -w '%{http_code}' "$url/app/index.html")
    if [[ "$code" != "200" ]]; then
        echo "[health] ${ENV_NAME}: server ($port) /app/index.html -> HTTP $code (expected 200)" >&2
        FAILED=1
        return 1
    fi
    echo "[health] ${ENV_NAME}: server ($port) OK — /app/index.html -> 200"
    return 0
}

check_overview  "$SERVER_BASE" "$SERVER_PORT"
check_app       "$SERVER_BASE" "$SERVER_PORT"
check_constructor "$CTOR_BASE" "$CTOR_PORT"

if [[ $FAILED -ne 0 ]]; then
    echo "[health] ${ENV_NAME}: FAILED" >&2
    exit 1
fi
echo "[health] ${ENV_NAME}: ALL OK"
exit 0