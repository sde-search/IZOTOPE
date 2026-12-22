#!/usr/bin/env bash
# Простая сборка APK-обёртки монитора IZOTOPE без Gradle и Google-зависимостей.
# Требует JDK 21 и Android SDK (platforms/android-35, build-tools/35.0.0).
# По умолчанию ищет их в $HOME/.cache/izotope-android-tools, можно переопределить:
#   IZOTOPE_ANDROID_TOOLS=/path  (внутри jdk/ и sdk/)  либо JAVA_HOME/ANDROID_HOME.
# Keystore и пароль хранятся вне git: $HOME/.izotope-android/.
set -euo pipefail

ROOT="$(cd "$(dirname "${BASH_SOURCE[0]}")/.." && pwd)"
SRC="$ROOT/android"
BUILD_DIR="${BUILD_DIR:-/tmp/opencode/izotope-android-build}"

TOOLS="${IZOTOPE_ANDROID_TOOLS:-$HOME/.cache/izotope-android-tools}"
JDK="${JAVA_HOME:-$TOOLS/jdk}"
SDK="${ANDROID_HOME:-$TOOLS/sdk}"
PLATFORM_JAR="$SDK/platforms/android-35/android.jar"
BUILD_TOOLS="$SDK/build-tools/35.0.0"

for f in "$JDK/bin/javac" "$JDK/bin/keytool" "$PLATFORM_JAR" \
         "$BUILD_TOOLS/aapt2" "$BUILD_TOOLS/d8" "$BUILD_TOOLS/zipalign" "$BUILD_TOOLS/apksigner"; do
  if [[ ! -e "$f" ]]; then
    echo "Не найден инструмент: $f" >&2
    echo "Нужны JDK 21 и Android SDK (platforms;android-35, build-tools;35.0.0)." >&2
    exit 1
  fi
done

export JAVA_HOME="$JDK"
export PATH="$JDK/bin:$PATH"

KEY_DIR="${IZOTOPE_ANDROID_KEY_DIR:-$HOME/.izotope-android}"
KEYSTORE="${IZOTOPE_ANDROID_KEYSTORE:-$KEY_DIR/izotope-monitor.keystore}"
PASS_FILE="${IZOTOPE_ANDROID_PASS_FILE:-$KEY_DIR/keystore.pass}"
KEY_ALIAS="izotope-monitor"

mkdir -p "$KEY_DIR"
chmod 700 "$KEY_DIR" 2>/dev/null || true
if [[ ! -f "$KEYSTORE" ]]; then
  echo "Создаю keystore: $KEYSTORE"
  if [[ ! -f "$PASS_FILE" ]]; then
    openssl rand -hex 16 > "$PASS_FILE"
    chmod 600 "$PASS_FILE"
  fi
  PASS="$(cat "$PASS_FILE")"
  "$JDK/bin/keytool" -genkeypair \
    -keystore "$KEYSTORE" -storepass "$PASS" -keypass "$PASS" \
    -alias "$KEY_ALIAS" -keyalg RSA -keysize 2048 -validity 10000 \
    -dname "CN=IZOTOPE Monitor, OU=Monitor, O=IZOTOPE, L=LAN, C=RU" >/dev/null 2>&1
  chmod 600 "$KEYSTORE"
fi
if [[ ! -f "$PASS_FILE" ]]; then
  echo "Нет файла пароля keystore: $PASS_FILE" >&2
  exit 1
fi
PASS="$(cat "$PASS_FILE")"

VERSION="$(git -C "$ROOT" rev-list --count HEAD 2>/dev/null || echo 0)"
VERSION_NAME="${VERSION_NAME:-0.0.$VERSION}"
VERSION_CODE="${VERSION_CODE:-$VERSION}"

APK_DIR="${IZOTOPE_APK_DIR:-$ROOT/artifacts/android}"
SAFE_VERSION="$(printf '%s' "$VERSION_NAME" | tr -c 'A-Za-z0-9._-' '_')"
OUT_APK="${OUT_APK:-$APK_DIR/izotope-monitor-${SAFE_VERSION}.apk}"
if [[ -e "$OUT_APK" && "${IZOTOPE_APK_OVERWRITE:-0}" != "1" ]]; then
  echo "APK уже существует: $OUT_APK" >&2
  echo "Версия не перезаписывается: сделай новый коммит (новый VERSION_NAME) или задай IZOTOPE_APK_OVERWRITE=1." >&2
  exit 1
fi

rm -rf "$BUILD_DIR"
mkdir -p "$BUILD_DIR/gen" "$BUILD_DIR/classes" "$BUILD_DIR/dex" "$(dirname "$OUT_APK")"

echo "Сборка ресурсов (aapt2)..."
"$BUILD_TOOLS/aapt2" compile --dir "$SRC/res" -o "$BUILD_DIR/res.zip"
"$BUILD_TOOLS/aapt2" link \
  -o "$BUILD_DIR/base.apk" \
  -I "$PLATFORM_JAR" \
  --manifest "$SRC/AndroidManifest.xml" \
  "$BUILD_DIR/res.zip" \
  --java "$BUILD_DIR/gen" \
  --min-sdk-version 26 \
  --target-sdk-version 35 \
  --version-code "$VERSION_CODE" \
  --version-name "$VERSION_NAME"

echo "Компиляция Java (javac)..."
mapfile -t JAVA_FILES < <(find "$BUILD_DIR/gen" "$SRC/src" -name '*.java' | sort)
"$JDK/bin/javac" \
  -encoding UTF-8 -source 8 -target 8 -Xlint:-options \
  -classpath "$PLATFORM_JAR" \
  -d "$BUILD_DIR/classes" \
  "${JAVA_FILES[@]}"

echo "Dex (d8)..."
mapfile -t CLASS_FILES < <(find "$BUILD_DIR/classes" -name '*.class' | sort)
"$BUILD_TOOLS/d8" --lib "$PLATFORM_JAR" --min-api 26 --output "$BUILD_DIR/dex" "${CLASS_FILES[@]}"

echo "Упаковка и выравнивание..."
cp "$BUILD_DIR/base.apk" "$BUILD_DIR/unsigned.apk"
(cd "$BUILD_DIR/dex" && zip -q -j "$BUILD_DIR/unsigned.apk" classes.dex)
"$BUILD_TOOLS/zipalign" -f -p 4 "$BUILD_DIR/unsigned.apk" "$BUILD_DIR/aligned.apk"

echo "Подпись..."
"$BUILD_TOOLS/apksigner" sign \
  --ks "$KEYSTORE" \
  --ks-key-alias "$KEY_ALIAS" \
  --ks-pass "pass:$PASS" \
  --key-pass "pass:$PASS" \
  --out "$OUT_APK" \
  "$BUILD_DIR/aligned.apk"

"$BUILD_TOOLS/apksigner" verify --print-certs "$OUT_APK" >/dev/null
echo "Готово: $OUT_APK"
echo "Версия: $VERSION_NAME ($VERSION_CODE)"
ls -lh "$OUT_APK"
