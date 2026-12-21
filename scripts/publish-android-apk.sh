#!/usr/bin/env bash
# Публикация APK в Gitea Releases (идемпотентно: существующий релиз/ассет не дублируется).
# Использование: GITEA_TOKEN=<token> bash scripts/publish-android-apk.sh <apk> [tag]
# GITEA_URL (default http://192.168.1.105:3030), GITEA_REPO (default enot/IZOTOPE).
set -euo pipefail

APK="${1:-}"
TAG_ARG="${2:-}"
if [[ -z "$APK" || ! -f "$APK" ]]; then
  echo "Использование: GITEA_TOKEN=... $0 <apk> [tag]" >&2
  exit 2
fi

TOKEN="${GITEA_TOKEN:-${GITHUB_TOKEN:-}}"
if [[ -z "$TOKEN" ]]; then
  echo "Нужен GITEA_TOKEN (или GITHUB_TOKEN) для Gitea API." >&2
  exit 2
fi

BASE="${GITEA_URL:-http://192.168.1.105:3030}"
BASE="${BASE%/}"
REPO="${GITEA_REPO:-enot/IZOTOPE}"
FILE_NAME="$(basename "$APK")"

VERSION="${GITEA_RELEASE_VERSION:-}"
if [[ -z "$VERSION" ]]; then
  if [[ "$FILE_NAME" =~ ^izotope-monitor-(.+)\.apk$ ]]; then
    VERSION="${BASH_REMATCH[1]}"
  else
    VERSION="0.0.$(git rev-list --count HEAD 2>/dev/null || echo 0)"
  fi
fi
TAG="${TAG_ARG:-${GITEA_RELEASE_TAG:-android-v$VERSION}}"
TITLE="${GITEA_RELEASE_NAME:-IZOTOPE Monitor $VERSION}"
BODY="${GITEA_RELEASE_BODY:-APK монитора активов IZOTOPE (WebView, без Google-сервисов).}"

TMP_DIR="$(mktemp -d "${TMPDIR:-/tmp}/izo-release.XXXXXX")"
trap 'rm -rf "$TMP_DIR"' EXIT

api_call() {
  local method="$1" path="$2" out="$3"
  shift 3
  curl -sS -o "$out" -w '%{http_code}' -X "$method" \
    -H "Authorization: token $TOKEN" \
    -H "Accept: application/json" \
    "$@" \
    "$BASE$path"
}

json_get() {
  python3 -c 'import json,sys; d=json.load(open(sys.argv[1])); print(eval(sys.argv[2], {"d": d, "any": any, "str": str}))' "$1" "$2"
}

# 1. Найти релиз по тегу или создать.
code="$(api_call GET "/api/v1/repos/$REPO/releases/tags/$TAG" "$TMP_DIR/release.json" || true)"
if [[ "$code" == "200" ]]; then
  release_id="$(json_get "$TMP_DIR/release.json" 'd["id"]')"
elif [[ "$code" == "404" ]]; then
  python3 - "$TMP_DIR/payload.json" "$TAG" "$TITLE" "$BODY" "${GITEA_RELEASE_TARGET:-${GITHUB_SHA:-}}" <<'PY'
import json, sys
out, tag, title, body, target = sys.argv[1:6]
payload = {"tag_name": tag, "name": title, "body": body, "draft": False, "prerelease": False}
if target:
    payload["target_commitish"] = target
with open(out, "w", encoding="utf-8") as f:
    json.dump(payload, f)
PY
  code="$(api_call POST "/api/v1/repos/$REPO/releases" "$TMP_DIR/release.json" \
    -H 'Content-Type: application/json' --data-binary "@$TMP_DIR/payload.json" || true)"
  if [[ "$code" != "200" && "$code" != "201" ]]; then
    echo "Не удалось создать релиз $TAG (HTTP $code):" >&2
    cat "$TMP_DIR/release.json" >&2; echo
    exit 1
  fi
  release_id="$(json_get "$TMP_DIR/release.json" 'd["id"]')"
else
  echo "Ошибка запроса релиза $TAG (HTTP $code):" >&2
  cat "$TMP_DIR/release.json" >&2; echo
  exit 1
fi

# 2. Проверить, нет ли уже такого ассета.
code="$(api_call GET "/api/v1/repos/$REPO/releases/$release_id" "$TMP_DIR/release.json" || true)"
if [[ "$code" != "200" ]]; then
  echo "Не удалось прочитать релиз #$release_id (HTTP $code):" >&2
  cat "$TMP_DIR/release.json" >&2; echo
  exit 1
fi
existing="$(python3 - "$TMP_DIR/release.json" "$FILE_NAME" <<'PY'
import json, sys
data = json.load(open(sys.argv[1]))
name = sys.argv[2]
for asset in data.get("assets") or []:
    if asset.get("name") == name:
        print(asset.get("browser_download_url") or "")
        break
PY
)"
if [[ -n "$existing" ]]; then
  echo "Ассет уже опубликован: $existing"
  exit 0
fi

# 3. Загрузить ассет.
code="$(api_call POST "/api/v1/repos/$REPO/releases/$release_id/assets?name=$FILE_NAME" \
  "$TMP_DIR/asset.json" -F "attachment=@$APK" || true)"
if [[ "$code" != "200" && "$code" != "201" ]]; then
  echo "Не удалось загрузить ассет $FILE_NAME (HTTP $code):" >&2
  cat "$TMP_DIR/asset.json" >&2; echo
  exit 1
fi
asset_url="$(json_get "$TMP_DIR/asset.json" 'd.get("browser_download_url", "")')"
echo "Релиз: $BASE/$REPO/releases/tag/$TAG"
if [[ -n "$asset_url" ]]; then
  echo "APK: $asset_url"
fi
