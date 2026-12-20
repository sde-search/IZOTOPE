# Администрирование IZOTOPE и версионирование

**Статус 2026-12-19.** Единая админка живёт на каноническом адресе
`http://192.168.1.105:5180/admin.html` и управляет обоими окружениями `test` и
`prod`. Версия приложения — автоматическая `0.0.N` из git с коротким хэшем коммита.

## Версия

- Версия вычисляется из git: `0.0.<N>`, где `N = git rev-list --count HEAD`.
  Новый `Directory.Build.targets` (`SetIzotopeVersionFromGit`, до
  `GetAssemblyVersion`/`GetAssemblyAttributes`/`AddSourceRevisionToInformationalVersion`)
  принимает `-p:IzotopeVersion`: `^[0-9]+$` → `0.0.<N>`, `^[0-9]+\.[0-9]+\.[0-9]+$` →
  как есть, пусто/невалидно → `0.0.0`; без параметра выполняет
  `git rev-list --count HEAD` (не цифры → `0.0.0`) и ставит
  `Version`/`InformationalVersion = 0.0.N`. SDK добавляет
  `+$(SourceRevisionId)` в `InformationalVersion` (`IncludeSourceRevisionInInformationalVersion=true`
  в `Directory.Build.props`), поэтому получается `0.0.N+<полный sha>`.
- `AppVersion` (`src/Izotope.Core/Constants/AppVersion.cs`): `Number` — часть до
  `+` (fallback `0.0.0`), `Commit` — часть после `+` (полный sha, fallback `""`),
  `CommitShort` — первые 7 символов `Commit` (fallback `""`).
- `GET /api/version` (игра и конструктор) → `{ "name": "IZOTOPE",
  "version": "0.0.N", "commit": "<40 hex>", "commitShort": "<7 hex>",
  "assemblyVersion": "0.0.N.0" }`.
- `wwwroot/version.js` подключается ко всем HTML-страницам как
  `/version.js?v=20261220-version`, запрашивает `/api/version` с
  `{cache:'no-store'}` и дописывает в конец `document.body` элемент
  `div#appVersionBadge.app-version` (в потоке страницы, правый нижний край,
  без `position:fixed`/`z-index`/ссылки) с текстом `v0.0.N · abc1234`
  (`data-version`, `data-commit`). Fallback при недоступном API — `v0.0.0`.
  `[Изменено 2026-12-20]` Раньше это была фиксированная ссылка на `/admin.html`
  `v0.0.N · abc1234 · админка`, перекрывавшая текст; теперь версия — часть
  страницы и не кликабельна. На странице админки `version.js` также обновляет
  `#adminVersion` текстом `0.0.N · abc1234` (админка может перезаписать его
  данными overview).
- `admin.js`/`admin.html` (`admin.js?v=20261219-version`): заголовок
  «Версия 0.0.N · abc1234» из `data.version` + `data.commitShort`
  (fallback — `window.IZOTOPE_VERSION`/`window.IZOTOPE_COMMIT`); в панели
  окружений версии игры и конструктора показываются как `v0.0.N · abc1234`
  (из `server.version`/`server.commitShort` и
  `constructors.version`/`constructors.commitShort`).
- Версия и хэш видны на test и prod, в игре, карте, конструкторах и на
  странице админки.

### Сообщения коммитов и хук

- Версия коммита в сообщении: `[v0.0.N]` в первой строке; `N` — номер коммита,
  совпадающий с `git rev-list --count HEAD` после коммита.
- `scripts/git/hooks/prepare-commit-msg` проверяет `[vX.Y.Z]` только в первой
  непустой/некомментарной строке и дописывает ` [v0.0.N]` к ней же, остальные
  строки не меняет; если значащей строки нет (пустое сообщение/только
  комментарии) — файл не меняется. Обычный коммит: `N = count HEAD + 1`;
  amend (`$2=commit` или `GIT_REFLOG_ACTION` содержит `amend`): `N = count HEAD`.
  Ограничение: `git commit --amend -m` на неверсионированном старом коммите
  передаёт `$2=message` и даёт `count+1`; обычные новые коммиты версионируются
  и amend их пропускается.
- Установка в клон: `bash scripts/git/install-hooks.sh` (копирует в
  `.git/hooks/prepare-commit-msg`, `chmod +x`).
- `scripts/ci/deploy.sh` считает `COMMIT_COUNT=$(git -C "$SRC_DIR" rev-list --count "$SHA")`
  и передаёт во все три `dotnet publish` `-p:IzotopeVersion="0.0.$COMMIT_COUNT"`
  и `-p:SourceRevisionId="$SHA"`; если `HEAD` рабочей копии не равен деплоимому
  `SHA`, собирает временную `git -C "$REPO_ROOT" worktree add --detach "$WT" "$SHA"`
  (`REPO_ROOT` — `GITHUB_WORKSPACE` или `git rev-parse --show-toplevel`) и удаляет
  её на EXIT через `git -C "$REPO_ROOT" worktree remove --force`.

## Страница и API

Страница: единственная админка `/admin.html` на порту `5180`
(`http://192.168.1.105:5180/admin.html`). На остальных портах (7777, 7778, 5181)
`GET /admin.html` отвечает редиректом `302` на
`http://<hostname>:5180/admin.html` (порт берётся из `Request.Host.Host`, работает
и для `localhost`); middleware `AdminPageRedirect.UseSingleAdminPage()` стоит до
`UseDefaultFiles`/`UseStaticFiles` в обоих `Program.cs` (Server и Constructors).
API админки оставлено на всех портах для совместимости.
`[Изменено 2026-12-20]` Бейдж `version.js` больше не ссылка на `/admin.html`
(и не накладывается поверх контента): версия выводится частью страницы в правом
нижнем углу; переход в админку — через навигацию или прямой `/admin.html`.
CSS/JS: `/admin.css`, `/admin.js`, `/version.js`.

На странице:
- заголовок «Единая админка для TEST и PROD», канонический адрес `:5180/admin.html`;
- раздел «Сервисы» — ссылки на все 4 сервиса (prod/test игра и prod/test
  конструктор); отдельных ссылок и формулировок про «Админку TEST/PROD» нет:
  страница одна и управляет обоими окружениями;
- ключ администратора (`X-Admin-Key`) на `/admin.html` и `/logs.html` (порт 5180)
  подставляется из `GET /api/admin/auto-key`; на игровом сервере этот путь — `404`.
  Fallback — `localStorage['izo_admin_key']`;
- для test и prod: состояния systemd-юнитов, `deployed.sha`, версии игры и
  конструктора (`server.version`, `constructors.version` из `/api/version`),
  аптайм каждого сервиса (`server.uptimeSeconds`, `constructors.uptimeSeconds`
  из `systemctl show ActiveEnterTimestamp`), время последней успешной пересборки
  мира (`worldRebuiltAt`, `sinceRebuildSeconds`), кнопки
  `Старт/Стоп/Перезапуск` для игрового сервера и конструктора;
- базовые настройки мира: `stars` (1..5000), `planets` (0..20000), `seed`,
  `starMass`, `planetMass`, `starterProtium`;
- кнопка «Пересобрать мир» с подтверждением `REGENERATE` и блок статуса задачи;
- карточка «Уведомления ntfy»: статусы TEST/PROD (включены/выключены) и кнопки
  «Только TEST», «Только PROD», «Оба сервера», «Выключить всё» (активная
  подсвечивается классом `active` по текущему режиму);
- карточка «Тестовые ключи (TEST)»: поле, «Сгенерировать», «Копировать».
  `POST /api/admin/test-keys` создаёт игрока в `izotope_test` (`izo_`+32 hex,
  имя `Тест {id}`, корабль как у 1001). Prod и файлы ключей не трогает.
  Строка БД: `IZOTOPE_TEST_CONNECTION_STRING` или `/etc/izotope/test.env`.

API (мутации требуют `X-Admin-Key` или `Authorization: Bearer <admin key>` и
`Idempotency-Key`):

| Метод | Путь | Назначение |
|---|---|---|
| GET | `/api/version` | публичная версия |
| GET | `/api/admin/auto-key` | авто-выдача ключа только на конструкторе (5180/5181); на игре `404` |
| GET | `/api/admin/overview` | корень: `version`/`commit`/`commitShort`; по test/prod статусы, версии с `commitShort`, SHA, настройки, задача и `notifications: { enabled, fileExists }` |
| PUT | `/api/admin/settings/{env}` | сохранить настройки мира `test`/`prod` |
| PUT | `/api/admin/notifications` | `{test: bool, prod: bool}` — переключатели ntfy-уведомлений test/prod без рестарта |
| POST | `/api/admin/service/{env}/{server\|constructors}/{start\|stop\|restart}` | управление юнитом через `systemctl --no-block` |
| POST | `/api/admin/world/{env}/regenerate` | `{confirm:"REGENERATE", settings?}` — запуск `izotope-world-regen@<env>.service` |
| POST | `/api/admin/test-keys` | новый тестовый игрок в `izotope_test`; ответ `{playerId, displayName, shipEntityId, apiKey, keyPrefix}` |

`IZOTOPE_ADMIN_KEY` задаётся в `/etc/izotope/{test,prod}.env` и
`{test,prod}-constructors.env` (один ключ для всех 4 сервисов). Если переменная
не задана — админ-API отвечает `503`.

## Уведомления ntfy

- `PUT /api/admin/notifications` (X-Admin-Key + Idempotency-Key) принимает
  `{ "test": bool, "prod": bool }`; если хотя бы одно поле не задано — `400`.
  Сохраняет оба окружения и возвращает `{ ok, test, prod, message }`. Если
  запись второго файла не удалась, прежнее значение первого восстанавливается,
  ответ — `400 { error }`.
- Файл настроек: `/opt/izotope/<env>/notifications.json` с содержимым
  `{ "enabled": true }`. Нет файла или он битый — уведомления включены.
  `NotificationSettingsStore` (`Izotope.Server/Services`) пишет атомарно
  (`.tmp` + `File.Move(overwrite: true)`); `NtfyNotificationService` проверяет
  файл текущего `IZOTOPE_ENV` при каждой отправке, поэтому переключение
  действует без перезапуска сервера. Глобальный `Notifications:Enabled=false`
  по-прежнему отключает отправку целиком.
- В `GET /api/admin/overview` у каждого окружения есть блок
  `notifications: { enabled, fileExists }`.
- В `Documents/plans/2026-12-17_22-25_admin_notification_switches.md` —
  исходный план.

## Страница логов `/logs.html`

Единая страница просмотра операционных логов TEST/PROD: канонический адрес
`http://192.168.1.105:5180/logs.html`. На остальных портах (`7777`, `7778`, `5181`)
`GET /logs.html` отвечает редиректом `302` на `http://<hostname>:5180/logs.html`
(`AdminPageRedirect` перенаправляет оба пути: `/admin.html` и `/logs.html`; на 5180
отдаётся статика). На технических страницах (`admin.html`, `flow.html`,
`constructors.html`, `material-lab.html`, `property-lab.html`, `blueprint-lab.html`,
`index.html`, `map.html`, `substances.html`, `blueprints.html`) в навигации есть
ссылка «Логи» на `/logs.html`.

Страница (`wwwroot/logs.html`, `logs.js`, `logs.css` + стили `admin.css`):
- тот же доступ, что у админки на `:5180`: ключ `X-Admin-Key` из
  `GET /api/admin/auto-key` (fallback — `localStorage['izo_admin_key']`), поле ключа
  остаётся для ручного ввода;
- выбор источника, число строк (100/200/500/1000/2000), кнопка «Обновить»,
  чекбокс «Автообновление (5 с)», статус/ошибка, счётчик строк, вывод в `<pre>`
  с сохранением переносов и ссылка «Админка»;
- заголовок «IZOTOPE · Логи», подзаголовок «Единая страница логов TEST/PROD».

API (оба требуют `X-Admin-Key` или `Authorization: Bearer <admin key>`; без
`IZOTOPE_ADMIN_KEY` — `503`, без/с неверным ключом — `401`):

| Метод | Путь | Назначение |
|---|---|---|
| GET | `/api/admin/logs/sources` | `{ sources: [{ id, title, kind, env, unit, exists }] }` |
| GET | `/api/admin/logs?source=<id>&lines=<N>` | `{ source, title, lines: string[], count, linesLimit, truncated, error }` |

Источники — жёсткий whitelist в коде (`AdminLogsService`), из запроса принимается
только `id`; произвольные unit/пути запрещены, неизвестный `source` → `400 { error }`.
`lines` — целое `1..2000` (по умолчанию `200`, значения вне диапазона зажимаются,
нецелое → `400`). Источники:

- journal (journalctl без shell через `ArgumentList`, таймаут 8 с, флаг `-q`,
  `-u <unit> -n N --no-pager -o short-iso`): `test-server` (`izotope-test-server`),
  `prod-server` (`izotope-prod-server`), `test-constructors`
  (`izotope-test-constructors`), `prod-constructors` (`izotope-prod-constructors`),
  `runner` (`izotope-act-runner`), `test-regen`
  (`izotope-world-regen@test.service`), `prod-regen`
  (`izotope-world-regen@prod.service`);
- файлы (читается только хвост, не более 2 МБ, файл не найден → `error`, не `500`):
  `test-admin-regen-log`, `prod-admin-regen-log`
  (`/opt/izotope/<env>/admin_regen.log`), `test-admin-job`, `prod-admin-job`
  (`/opt/izotope/<env>/admin_job.json`).

Ошибки чтения (нет прав, нет файла, таймаут journalctl) возвращаются в поле
`error` с кодом `200`, строки при этом пустые; ключи админа не логируются и не
отдаются. Приложение своих файловых логов не пишет — основной источник journald.

## Пересборка мира

- `POST /api/admin/world/{env}/regenerate` сохраняет настройки в
  `/opt/izotope/<env>/world_settings.json` и запускает
  `systemctl --no-block start izotope-world-regen@<env>.service` (oneshot, от `pppo`,
  `EnvironmentFile=/etc/izotope/<env>.env`; политка-правило pppo разрешает юниты
  `izotope-*`).
- `scripts/ci/regenerate-world.sh <env>`:
  1. останавливает `izotope-<env>-server`;
  2. запускает `Izotope.Genesis` с `IZOTOPE_RESET_WORLD=1`,
     `IZOTOPE_WORLD_SETTINGS=/opt/izotope/<env>/world_settings.json`,
     `IZOTOPE_KEY_DIR=/opt/izotope/<env>`;
  3. `GenesisReset` очищает ledger, сущности, игроков, события, волны, эхо,
     исследованные сектора, навигацию/антенну и `world_state` (справочники и
     `custom_blueprints` остаются);
  4. Genesis создаёт новый мир и новые ключи `.api_key`/`.agent_api_key`;
     скрипт копирует ключи во все релизы окружения;
  5. поднимает игровой сервер, ждёт `isWorldGenerated:true` и
     `conservationSummary.isBalanced:true`;
  6. пишет статус в `/opt/izotope/<env>/admin_job.json`, журнал —
     `/opt/izotope/<env>/admin_regen.log`.
- `deploy.sh` публикует `Izotope.Genesis` в `releases/<short>/src/Izotope.Genesis`,
  копирует `Data/genesis_config.json` и `scripts/ci` в каждый релиз.

## Установка на сервере

```bash
# env-файлы: IZOTOPE_ENV=test|prod, IZOTOPE_ADMIN_KEY=... (общий ключ)
# ключ для оператора: /opt/izotope/admin.key (0600 pppo)
sudo cp deploy/systemd/izotope-world-regen@.service /etc/systemd/system/
sudo systemctl daemon-reload
```

## Запись Data-файлов

Файлы `src/Izotope.Server/Data/*.json` правятся только через конструктор
(порты 5180/5181). Игровой сервер отклоняет мутации `/api/dev/*` ответом `403`
(`DevWriteGuard`), разрешая чтение и read-only превью/калькулятор. Подробности —
`docs/data_editing.md`.


## Генерация тестовых ключей: строка подключения (`[Исправлено 2026-12-20]`)

`POST /api/admin/test-keys` работает на конструкторе (5180/5181) и пишет только в `izotope_test`.
Строка подключения берётся из `IZOTOPE_TEST_CONNECTION_STRING`, затем из `/etc/izotope/test.env`
(если файл читаем), затем из `/opt/izotope/test/test-db.env` — читаемой копии 0600 (pppo), которую
обновляет `scripts/ci/deploy.sh` из env test-сервера. Нечитаемый `/etc/izotope/test.env` больше не
даёт HTTP 500: при отсутствии строки или ошибке test-БД API отвечает `503` JSON с текстом ошибки.
