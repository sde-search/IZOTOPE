# IZOTOPE Monitor — Android-клиент мониторинга активов

**Статус:** шаги 1–3 готовы: монитор активов `/app/mobile.html`, WebView-обёртка APK, вкладка событий `/api/events`, живой ETA-таймер и локальные Android-уведомления через JS-мост. Ветка `feature/cursor-android-monitor` (включает актуальный `feature/cursor-realtime-ui` / RT-9.5 `b92064f`).
**Назначение:** лёгкий read-only Android-клиент, который показывает активы игрока (корабли/постройки), их сектор (глиф), полёт и остаток пути, статус добычи, топливо/трюм/состав, ленту событий игрока и системные уведомления; фоновые уведомления при закрытом приложении — через внешний ntfy. Рассчитан на обычный Android и **LineageOS без Google Play Services**.

## 1. Состав

| Часть | Путь | Назначение |
|---|---|---|
| Веб-экран монитора | `src/Izotope.WebClient/mobile.html`, `src/Izotope.WebClient/src/mobile/*` | Отдельная Vite multi-page точка входа `/app/mobile.html`; не тянет Pixi, окна, TopBar и desktop-`App.tsx` |
| Стили | `src/Izotope.WebClient/src/mobile/mobile.css` | Тёмная мобильная вёрстка `mob-*`, safe-area, кнопки ≥44px, без CRT/`backdrop-filter` |
| Android-обёртка | `android/` | Нативное `Activity` с системным WebView, пакет `org.izotope.monitor`, minSdk 26, targetSdk 35 |
| Сборка APK | `scripts/build-android-apk.sh` | `aapt2`/`javac`/`d8`/`zipalign`/`apksigner` без Gradle и Capacitor |
| Краткая памятка | `android/README.md` | Быстрая сборка/установка |

Сборка WebClient: `vite.config.ts` содержит `rollupOptions.input` с `main` (`index.html`) и `mobile` (`mobile.html`), `base: '/app/'` сохранён. Выход: `src/Izotope.Server/wwwroot/app/mobile.html` + `assets/mobile-*.js/css` (~23 КБ JS / 7 КБ CSS). Desktop-клиент `/app/index.html` не затронут.

## 2. Возможности (шаг 1)

- **Вход:** автовход через `resolveSession()` (на test-сервере работает `/api/auth/dev-key`), иначе ручной ввод API-ключа (`loginWithKey`, поле `password`); выход очищает ключ.
- **Список активов** из `GET /api/mechanics/objects`: имя/тип, иконка `/api/icon/{id}`, короткий глиф сектора (`shortGlyph`), копирование полного глифа, бейдж «КОРАБЛЬ»/«ОБЪЕКТ».
- **Полёт:** статус `В ПУТИ` / `ДРЕЙФ` / `СТОЯНКА`; режим `courseMode`, цель (`targetGlyph`) или азимут (`headingDeg`), скорость `speed / maxSpeed ед./ч`, остаток пути, ETA, предупреждение дрейфа. Для летящих объектов запрашивается `GET /api/radar/polar?entityId=`; ETA считается от `estimatedArrivalUtc`/`serverUtc` с fallback `computeEtaSeconds`.
- **Добыча** (если `hasMining`): `GET /api/mechanics/mining/status?entityId=` — каналы `mining.t1/t2/t3`, вкл/выкл, покрытие, выбранное вещество, цель (короткий глиф, дистанция, в радиусе/вне), прогресс (`permille/10`), эффективная ставка (`effectiveRateMilliPerHour/1000`) и причины простоя с русскими подписями (`blockedReasons`: `disabled`, `not_covered`, `zero_rate`, `no_substance`, `no_target`, `out_of_range`, `zero_distance_factor`, `target_no_substance`, `no_destination`, `cargo_full`).
- **Расширенная карточка** (раскрывается по одной):
  - антенна: `GET /api/radar/polar` (`observer.antenna`) + `GET /api/antenna/status?entityId=` (для `offlineUntilUtc`);
  - топливо: `GET /api/ship/fuel?entityId=` (бак, `cargoProtium`, шлак, расход/сбор, масса, до дрейфа);
  - трюм: `GET /api/ship/cargo?entityId=` (`used/capacity`, переполнение, строки веществ);
  - состав: `GET /api/world/entity/{id}` — **проектный состав из слотов**, не живые балансы леджера;
  - добыча: полный список каналов из `mining/status`.
- **Обновление:** автоопрос каждые **4 с**, только пока экран видим (`visibilitychange`/`document.hidden`); кнопка «ОБНОВИТЬ»; защита от наложения запросов; ошибки не стирают последние успешные данные и показывают баннер со временем последнего успеха; `401` (включая вспомогательные запросы) останавливает опрос и показывает «ВОЙТИ ЗАНОВО».
- **Живой ETA:** отдельный секундный таймер (`useNowTick`, пауза при скрытом экране) пересчитывает остаток до прибытия из `estimatedArrivalUtc`/`serverUtc` и времени получения снимка радара (`radarFetchedAt`) без дополнительных запросов к серверу; ETA на карточке обновляется каждую секунду.
- **Вкладка «СОБЫТИЯ»:** `GET /api/events?limit=50` в общем цикле опроса — список событий игрока (время, `kind`, `message`, `turn`), пустое состояние, ошибка не стирает прошлые события; бейдж непрочитанных на нижней навигации сбрасывается при открытии вкладки. Максимальный `id` хранится в `localStorage['izo_mobile_last_event_id']`; при первом запуске без сохранённого id задаётся baseline без уведомлений, далее новые события (`id > lastSeen`) вызывают `window.IZOTOPE_ANDROID.notifyEvent(title, body)`.
- **Системные уведомления Android:** JS-мост `androidBridge.ts` → `MainActivity.NativeBridge.notifyEvent`; канал `izotope_events` («События IZOTOPE»), `POST_NOTIFICATIONS` для Android 13+, уникальный id на событие, `BigTextStyle`, клик открывает приложение. Работают, пока WebView получает события (приложение открыто или при возврате из фона с догрузкой `/api/events`); при полностью закрытом приложении используются уведомления ntfy.
- **Форматы:** все `UInt128`-строки обрабатываются через `BigInt` (`formatUInt128`, `formatExact`, `parseBigInt`) без `Number()` на больших значениях; сырые `x/y` не используются — только глифы.

Клиент **ничего не изменяет** в игре: только аутентификация и GET-запросы.

## 3. Сетевые контракты (read-only)

| Метод | Путь | Авторизация | Примечание |
|---|---|---|---|
| GET | `/api/auth/dev-key` | нет | Только при `Auth:AutoLogin=true` (test); отдаёт общий ключ сервера |
| GET | `/api/auth/me` | Bearer | Проверка ключа, `playerId`, `shipEntityId`, `displayName`, `keyPrefix` |
| GET | `/api/mechanics/objects` | Bearer | Список своих сущностей: `glyph`, `inTransit`, `courseMode`, `hasMining`, `hasCargo`, `hasSpeed`, `mechanics[]` |
| GET | `/api/radar/polar?entityId=` | Bearer | `observer` (глиф, полёт, ETA, остаток, скорость, дрейф, антенна), контакты/волны/эхо |
| GET | `/api/antenna/status?entityId=` | Bearer | Режим/онлайн, `offlineUntilTurn`, `offlineUntilUtc` |
| GET | `/api/ship/fuel?entityId=` | Bearer | Бак, `cargoProtium`, шлак, расход/сбор, масса |
| GET | `/api/ship/cargo?entityId=` | Bearer | Трюм и строки веществ |
| GET | `/api/world/entity/{id}` | нет | Публичная карточка: глиф, масса, проектный состав `composition[]` |
| GET | `/api/mechanics/mining/status?entityId=` | Bearer | Каналы добычи и причины простоя |
| GET | `/api/events?limit=50` | Bearer | Журнал событий игрока: `id`, `turn`, `kind`, `message`, `createdAt` (новые сверху); источник вкладки «СОБЫТИЯ» и локальных уведомлений |

Серверные API, БД и `Data/*.json` в рамках Android-шага не менялись.

## 4. Android-обёртка

- **Пакет:** `org.izotope.monitor`, приложение «IZOTOPE Активы».
- **Манифест:** `minSdk 26`, `targetSdk 35`, `INTERNET`, `POST_NOTIFICATIONS` (Android 13+), `android:usesCleartextTraffic="true"` (HTTP в LAN), `allowBackup="false"`, тема `Theme.Material.NoActionBar`, `windowSoftInputMode="adjustResize"`.
- **`MainActivity.java`:**
  - системный `WebView` на весь экран, тёмный фон `#07090c`;
  - `setJavaScriptEnabled(true)`, `setDomStorageEnabled(true)`, `setDatabaseEnabled(true)` — DOM storage нужен для `localStorage['izo_api_key']`;
  - `setAllowFileAccess(false)`, `setMixedContentMode(MIXED_CONTENT_NEVER_ALLOW)`, зум выключен (страница адаптивная);
  - `START_URL = "http://192.168.1.105:7778/app/mobile.html"` (test-сервер); при необходимости prod/другого адреса поменять константу и пересобрать APK;
  - канал уведомлений `izotope_events`, запрос `POST_NOTIFICATIONS` на Android 13+, JS-мост `window.IZOTOPE_ANDROID.notifyEvent(title, body)` → локальное уведомление (`Notification.Builder`, `BigTextStyle`, `PendingIntent` на `MainActivity`, уникальные id, обрезка title/body, безопасная обработка `SecurityException`/`RuntimeException`); при отказе в разрешении уведомления тихо пропускаются;
  - сохранение/восстановление состояния WebView при повороте, кнопка «Назад» — история WebView, затем выход; `onDestroy` уничтожает WebView.
- **Зависимостей от Google Play Services / FCM / Capacitor / Gradle нет.** Системный WebView на LineageOS должен быть современным (Chromium WebView с поддержкой `BigInt`/ES2022); при проблемах обновить Android System WebView из F-Droid/Lineage.
- Иконка — `android/res/drawable/ic_launcher.png` (32×32, взята из `/api/icon/-101`).

## 5. Сборка APK

### Что нужно

- JDK 21 (полный, с `javac`/`keytool`).
- Android SDK: `platforms;android-35`, `build-tools;35.0.0` (есть `aapt2`, `d8`, `zipalign`, `apksigner`).
- На машине разработки инструменты лежат в `$HOME/.cache/izotope-android-tools/{jdk,sdk}` (в репозиторий не входят; ~780 МБ).
- Сеть нужна только для первичной установки JDK/SDK; сама сборка офлайн.

### Команда

```bash
bash scripts/build-android-apk.sh
```

Результат по умолчанию: `artifacts/android/izotope-monitor-<version>.apk` (папка `/artifacts/` в `.gitignore`, в git APK не попадает). Имя содержит версию (`0.0.<git rev-list --count HEAD>`), поэтому разные версии не перезаписывают друг друга; если файл с такой версией уже есть, скрипт остановится с ошибкой — для осознанной пересборки задай `IZOTOPE_APK_OVERWRITE=1` или новый `VERSION_NAME`. Каталог можно переопределить `IZOTOPE_APK_DIR`, путь файла — `OUT_APK`; `$HOME/izotope-monitor.apk` скрипт больше не перезаписывает (при необходимости копию можно сделать вручную).

Переменные окружения скрипта:

- `IZOTOPE_ANDROID_TOOLS` — общий каталог с `jdk/` и `sdk/` (альтернатива — `JAVA_HOME`/`ANDROID_HOME`);
- `BUILD_DIR` — временный каталог сборки;
- `IZOTOPE_APK_DIR` — каталог версионированных APK (по умолчанию `<repo>/artifacts/android`);
- `OUT_APK` — явный путь итогового APK;
- `IZOTOPE_APK_OVERWRITE=1` — разрешить перезапись существующего файла версии;
- `VERSION_NAME`, `VERSION_CODE` — по умолчанию `0.0.<git rev-list --count HEAD>`.

### Автоматическая сборка и публикация в Gitea Releases (CI/CD)

Workflow `.gitea/workflows/android-release.yml` запускается автоматически на **push в ветку `feature/cursor-android-monitor`** (и вручную `workflow_dispatch`):

1. `actions/checkout@v4` с `fetch-depth: 0` (нужен полный счётчик коммитов для версии).
2. Runner `izotope-host` считает версию `0.0.<git rev-list --count HEAD>`, собирает APK командой `bash scripts/build-android-apk.sh` в `artifacts/android/izotope-monitor-<version>.apk`.
3. `scripts/publish-android-apk.sh` с `secrets.GITHUB_TOKEN` создаёт (или переиспользует) релиз `android-v<version>` с `target_commitish = GITHUB_SHA` и загружает APK-ассет; повторный запуск для того же коммита идемпотентен.
4. Страница релиза: `http://192.168.1.105:3030/enot/IZOTOPE/releases/tag/android-v<version>`; ассет `izotope-monitor-<version>.apk` доступен для скачивания.

Что должно быть на host-runner вне git (установлено на `192.168.1.105`):

- `~/.cache/izotope-android-tools/{jdk,sdk}` — JDK 21 + Android SDK (`platforms;android-35`, `build-tools;35.0.0`), ~783 МБ;
- `~/.izotope-android/izotope-monitor.keystore` и `~/.izotope-android/keystore.pass` (chmod 600) — тот же keystore, что и для локальных APK, иначе обновления не установятся поверх существующего приложения;
- на сервере уже есть `zip`, `unzip`, `openssl`, `python3`, `curl`.

Локальная сборка (`bash scripts/build-android-apk.sh`) по-прежнему пишет версионированный APK в `artifacts/android/` (gitignored) и не перезаписывает существующую версию. Ручная публикация готового APK с токеном:

```bash
GITEA_TOKEN=... bash scripts/publish-android-apk.sh artifacts/android/izotope-monitor-0.0.315.apk android-v0.0.315
```

(`GITEA_URL` по умолчанию `http://192.168.1.105:3030`, `GITEA_REPO` — `enot/IZOTOPE`; токен в git не хранить). Проверено на теге `android-v0.0.315`: workflow `Android APK release` создал релиз и загрузил ассет; после перевода workflow на автозапуск по push каждый новый коммит ветки получает свой релиз `android-v<version>`.

Раньше использовавшаяся ручная схема «скопировать APK в `/opt/izotope/android/` и запушить тег `android-v*`» больше не нужна для релиза (workflow сам собирает APK из исходников); старые файлы в `/opt/izotope/android/` оставлены как архив.

Keystore и пароль создаются один раз вне git:

- `$HOME/.izotope-android/izotope-monitor.keystore` (RSA 2048, alias `izotope-monitor`);
- `$HOME/.izotope-android/keystore.pass` (0600).

Эти файлы нужно сохранять: без того же keystore новый APK не установится поверх старого. В git keystore и пароль не коммитятся.

### Проверка APK

```bash
TOOLS="$HOME/.cache/izotope-android-tools"
export JAVA_HOME="$TOOLS/jdk"; export PATH="$JAVA_HOME/bin:$PATH"
"$TOOLS/sdk/build-tools/35.0.0/aapt2" dump badging /home/pppo/izotope-monitor.apk | head
"$TOOLS/sdk/build-tools/35.0.0/apksigner" verify --verbose --print-certs /home/pppo/izotope-monitor.apk
```

Собранный APK: `org.izotope.monitor`, ~13 КБ, подпись v2/v3, `minSdk 26`, `targetSdk 35`, разрешения `INTERNET` и `POST_NOTIFICATIONS`.

## 6. Установка на LineageOS без Google

1. Включить на телефоне «Установка из неизвестных источников» для файлового менеджера/браузера.
2. Передать версионированный `artifacts/android/izotope-monitor-<version>.apk` (или скачать APK из Gitea Releases) на телефон (USB/MTP, `scp`, KDE Connect, локальный HTTP-сервер) или установить по ADB:
   ```bash
   ~/.local/android-platform-tools/adb install -r artifacts/android/izotope-monitor-0.0.315.apk
   ```
3. Открыть «IZOTOPE Активы». На test-сервере автовход сработает через `/api/auth/dev-key`; иначе ввести API-ключ игрока.
4. Для уведомлений в фоне (шаги 3–4) понадобится приложение **ntfy** из F-Droid: оно не использует Google-сервисы и умеет подписаться на топик.

## 7. Безопасность и ограничения

- Приложение работает по **HTTP** (cleartext) в LAN/VPN; трафик и API-ключ не шифруются. Не открывать порт игры в интернет без HTTPS-прокси/VPN.
- `Auth:AutoLogin=true` и `/api/auth/dev-key` отдают общий ключ test-игрока; для prod-сборки/внешнего доступа автовход нужно отключить и вводить персональный ключ.
- API-ключ хранится в `localStorage` WebView (не в Android Keystore); `X-Admin-Key` приложением не используется.
- Приложение только читает данные; команд (курс, добыча, стройка, крафт) в нём нет.
- Текущая сборка привязана к test-URL `http://192.168.1.105:7778/app/mobile.html`; для prod нужна отдельная сборка/замена `START_URL`.
- APK пока не собирается в CI: сборка локальная через `scripts/build-android-apk.sh`; публикация APK в Gitea Releases — тегом `android-v<version>` через workflow `.gitea/workflows/android-release.yml` после копирования файла в `/opt/izotope/android/` на сервере (либо вручную `scripts/publish-android-apk.sh` с `GITEA_TOKEN`).
- Локальная папка `artifacts/android/` с версиями APK добавлена в `.gitignore` (`/artifacts/`) и в git не попадает; один и тот же файл версии не перезаписывается без `IZOTOPE_APK_OVERWRITE=1`.
- Push-уведомления при **закрытом** приложении внутри APK не встроены: локальные системные уведомления работают, пока WebView получает `/api/events` (приложение открыто или при возврате из фона). Для фона используется внешнее приложение ntfy (F-Droid): шаг 4 — персональный топик на сервере (`izotope-p-<token>` + endpoint токена), затем шаг 5 — агрегат `/api/mobile/assets` и лента событий мира. До шага 4 сервер шлёт ntfy в общий топик `izotope`.
- При проблемах: 404 на `/app/mobile.html` — не завершился `Deploy test` или неверный URL; белый экран — недоступен сервер/старый WebView; не сохраняется вход — проверь DOM storage/очисти данные приложения.

## 8. Проверки

- WebClient: `npm test` на Node v24.21.0 — **139/139** (29 файлов; тесты мобильного монитора: модель/форматирование, `AssetCard`, `MonitorApp`, `monitorFetch`, вкладка событий, уведомления, живой ETA), `npm run build` — OK. Системный Node v20.19.2 падает на `undici` до запуска тестов.
- `dotnet build` — 0 ошибок, `dotnet test --no-build` — **877/877**.
- APK: `bash scripts/build-android-apk.sh` — OK (~13 КБ), `aapt2 dump badging` подтверждает `INTERNET` + `POST_NOTIFICATIONS`, `apksigner verify` — OK; ручная проверка на LineageOS без Google-сервисов — работает (подтверждено оператором).
- Test-сервер после деплоя ветки: `/app/mobile.html` → `200 text/html`, `/api/version` показывает SHA актуального коммита ветки (обновляется после каждого пуша).

## 9. Связанные файлы кода (шаг 3)

- `src/Izotope.WebClient/src/mobile/EventsPanel.tsx` — лента событий игрока.
- `src/Izotope.WebClient/src/mobile/androidBridge.ts` — безопасный вызов `window.IZOTOPE_ANDROID.notifyEvent`.
- `src/Izotope.WebClient/src/mobile/useNowTick.ts` — секундный тик для ETA.
- `src/Izotope.WebClient/src/mobile/useMonitor.ts` — опрос `api.events(50)`, baseline/новые события, `unreadEvents`, `markEventsRead`.
- `android/src/org/izotope/monitor/MainActivity.java` — канал уведомлений, разрешение, `@JavascriptInterface NativeBridge`.
- `android/AndroidManifest.xml` — `POST_NOTIFICATIONS`.

## 10. Следующие шаги

1. **Шаг 4:** персональный ntfy-топик на сервере (`izotope-p-<token>` + endpoint выдачи токена по Bearer), отправка 4 текущих событий (отправка в путь, 10% топлива, остановка, прибытие), показ токена в приложении для внешнего ntfy.
2. **Шаг 5:** `GET /api/mobile/assets` (объекты + observer + mining одним ответом), снижение числа запросов; отдельным этапом — события мира.
3. При необходимости нативных плагинов (clipboard/haptics/локальные уведомления из фона) — переход на Capacitor или расширение JS-моста в `MainActivity`.
