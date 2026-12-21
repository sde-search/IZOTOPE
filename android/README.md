# IZOTOPE Monitor — минимальный Android WebView-клиент

Подробная документация: [`docs/android_monitor.md`](../docs/android_monitor.md).

Лёгкая обёртка вокруг `/app/mobile.html` без Capacitor, Gradle и Google-сервисов
(подходит для LineageOS и де-гугленных прошивок). Приложение открывает страницу
`http://192.168.1.105:7778/app/mobile.html` (test) в системном WebView.

## Что внутри

- `AndroidManifest.xml` — одно Activity, `INTERNET`, `POST_NOTIFICATIONS`, `usesCleartextTraffic="true"`, minSdk 26, targetSdk 35.
- `src/org/izotope/monitor/MainActivity.java` — WebView с JavaScript и DOM storage
  (нужен для `localStorage` API-ключа), тёмный фон, сохранение состояния, кнопка «Назад»;
  канал уведомлений `izotope_events` и JS-мост `IZOTOPE_ANDROID.notifyEvent(title, body)` → системное уведомление (Android 13+ спросит разрешение).
- `res/` — имя приложения и иконка.
- `scripts/build-android-apk.sh` — сборка и подпись APK через `aapt2`, `javac`, `d8`, `zipalign`, `apksigner`.
- Веб-часть (`/app/mobile.html`): активы/полёт/ETA/добыча + вкладка «СОБЫТИЯ» (`/api/events`) и живой секундный ETA; новые события при открытом приложении приходят как системные уведомления.

## Сборка

Нужны JDK 21 и Android SDK (`platforms;android-35`, `build-tools;35.0.0`).
Скрипт ищет их в `$HOME/.cache/izotope-android-tools/{jdk,sdk}`
(можно задать `IZOTOPE_ANDROID_TOOLS`, `JAVA_HOME`, `ANDROID_HOME`).

```bash
bash scripts/build-android-apk.sh
```

По умолчанию APK появится в `artifacts/android/izotope-monitor-<version>.apk`
(папка `artifacts/` в `.gitignore`; версия в имени, существующий файл не перезаписывается без `IZOTOPE_APK_OVERWRITE=1`).
Keystore и пароль создаются один раз в `$HOME/.izotope-android/` (вне git).
Переменные: `IZOTOPE_APK_DIR`, `OUT_APK`, `BUILD_DIR`, `VERSION_NAME`, `VERSION_CODE`, `IZOTOPE_APK_OVERWRITE`.

## Публикация в Gitea Releases

1. Скопировать APK на сервер в `/opt/izotope/android/izotope-monitor-<version>.apk`.
2. Поставить и запушить тег `android-v<version>` в Gitea (`local`).
3. Workflow `.gitea/workflows/android-release.yml` создаст релиз `android-v<version>` и прикрепит APK (идемпотентно, через `scripts/publish-android-apk.sh` и `secrets.GITHUB_TOKEN`).
4. Ручной вариант: `GITEA_TOKEN=... bash scripts/publish-android-apk.sh <apk> android-v<version>`.

Ссылка на релиз: `http://192.168.1.105:3030/enot/IZOTOPE/releases/tag/android-v<version>`.

## Установка на LineageOS

1. Включить «Установка из неизвестных источников» для файлового менеджера/браузера.
2. Передать APK на телефон (`adb install -r izotope-monitor.apk` или скачать по ссылке).
3. Запустить приложение; на test-сервере сработает автовход через `/api/auth/dev-key`,
   иначе ввести API-ключ игрока.

Приложение не использует Google Play Services / FCM. Уведомления в фоне планируются
через внешнее приложение ntfy (F-Droid) на персональный топик — шаги 3–4.
