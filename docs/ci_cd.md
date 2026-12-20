# IZOTOPE — CI/CD схема

> **Правило:** prod выкатывается только побайтовой синхронизацией с test (`scripts/ci/sync-test-to-prod.sh` / workflows `Deploy production`, `Sync test to production`). Отдельная сборка `deploy.sh prod` запрещена — она даёт другие байты. После `Deploy test` синхронизировать prod и проверять пустой `diff -rq /opt/izotope/test/current/src /opt/izotope/prod/current/src`.

## Порты и окружения

| Окружение | Сервер (Izotope.Server) | Конструктор (Izotope.Constructors) |
|-----------|------------------------|-----------------------------------|
| **test**  | 7778                   | 5181                              |
| **prod**  | 7777                   | 5180                              |

## Каталоги

```
/opt/izotope/
├── test/
│   ├── current -> releases/<short_sha>     # активный релиз
│   ├── previous -> releases/<prev_short>   # предыдущий (для отката)
│   ├── deployed.sha                        # полный SHA активного релиза
│   ├── data/                               # устойчивый Data/*.json (runtime-правки)
│   ├── .agent_api_key                      # постоянный ключ AI-агента
│   └── releases/
│       └── <short_sha>/
│           ├── .agent_api_key
│           └── src/
│               ├── Izotope.Server/         # publish-результат (с symlink Data -> ../../data)
│               └── Izotope.Constructors/   # publish-результат
└── prod/  (аналогично)
```

## Базы PostgreSQL

| База | Назначение | Строка подключения |
|------|-----------|-------------------|
| `izotope_prod` | Production | `Host=127.0.0.1;Port=5432;Database=izotope_prod;Username=izotope;Password=izotope_dev` |
| `izotope_test` | Test | `Host=127.0.0.1;Port=5432;Database=izotope_test;Username=izotope;Password=izotope_dev` |

Базы **раздельные**. Никаких общих данных между test и prod.

## Env-файлы (`/etc/izotope/`, права 0600)

| `prod.env` | `ASPNETCORE_URLS=http://0.0.0.0:7777`, `IZOTOPE_CONNECTION_STRING=...prod...`, `ConnectionStrings__Izotope=...prod...`, `IZOTOPE_GLYPH_SECRET=izotope-prod-glyph-secret`
| `prod-constructors.env` | `ASPNETCORE_URLS=http://0.0.0.0:5180`
| `test.env` | `ASPNETCORE_URLS=http://0.0.0.0:7778`, `IZOTOPE_CONNECTION_STRING=...test...`, `ConnectionStrings__Izotope=...test...`, `IZOTOPE_GLYPH_SECRET=izotope-test-glyph-secret`
| `test-constructors.env` | `ASPNETCORE_URLS=http://0.0.0.0:5181`

**ВАЖНО:** Для игровых серверов env-файл должен содержать **оба** параметра:
- `ConnectionStrings__Izotope` — имеет приоритет (ASP.NET Core convention: `__` = путь в конфиге)
- `IZOTOPE_CONNECTION_STRING` — используется в коде как fallback через `Environment.GetEnvironmentVariable`
Без `ConnectionStrings__Izotope` сервер читает значение из `appsettings.json` (Database=izotope, а не izotope_test/prod).

## Systemd-сервисы (все Restart=always)

| Юнит | Порт | Env-файл |
|------|------|---------|
| `izotope-prod-server` | 7777 | `/etc/izotope/prod.env` |
| `izotope-prod-constructors` | 5180 | `/etc/izotope/prod-constructors.env` |
| `izotope-test-server` | 7778 | `/etc/izotope/test.env` |
| `izotope-test-constructors` | 5181 | `/etc/izotope/test-constructors.env` |

Все сервисы работают от пользователя `pppo`. Логи — в journald.

## CI/CD workflow-файлы

### `.gitea/workflows/deploy-test.yml`
- **Триггер:** push в `feature/cursor-postgres-ledger` или `feature/cursor-realtime-ui` (Real-Time ветка)
- Шаги: `actions/checkout@v4` → `dotnet build -c Release` → `dotnet test` (с `IZOTOPE_CONNECTION_STRING` → `izotope_test`) → UI-тесты (`cd tests/ui && npm test`) → MCP-тесты (`python3 -m unittest discover -s mcp/tests -v`, без сети) → deploy test → healthcheck test

### `.gitea/workflows/deploy-prod.yml`
- **Триггер:** `workflow_dispatch` (только вручную)
- **Обязательные input:** `sha` (полный 40-hex), `confirm` (должно быть `DEPLOY`)
- Шаги: проверка confirm → проверка что SHA == `/opt/izotope/test/deployed.sha` и healthcheck test зелёный → `scripts/ci/sync-test-to-prod.sh "$SHA"` (побайтовая копия test-релиза, без отдельной сборки prod) → healthcheck prod

### `.gitea/workflows/sync-prod.yml` и `scripts/ci/sync-test-to-prod.sh`
- **Триггер:** `workflow_dispatch` (`confirm=SYNC`, `sha` опционален; пусто — взять `/opt/izotope/test/deployed.sha`).
- Копирует **готовый** релиз `/opt/izotope/test/current` (`src` + `scripts`) в новый релиз prod, не пересобирая; ключи prod (`.api_key`/`.agent_api_key`) и общий `/opt/izotope/data` не трогает.
- Перед переключением и после него сверяет `sha256sum` всех файлов и symlink-цели test и prod (`diff` манифестов); любое расхождение — отказ/откат.
- Переключает `current`/`previous`/`deployed.sha`, перезапускает `izotope-prod-server` и `izotope-prod-constructors`, гоняет `healthcheck.sh prod`; при ошибке возвращает предыдущий релиз.
- Причина: отдельные `dotnet publish` на test и prod дают разные байты DLL/PDB; синхронизация гарантирует, что интерфейс и бекенд prod байт-в-байт равны test.
- Статика HTML/JS/CSS/JSON отдаётся с `Cache-Control: no-cache, must-revalidate` (`StaticFileCachePolicy`), чтобы браузер не показывал старый интерфейс после синхронизации.

### `.gitea/workflows/rollback.yml`
- **Триггер:** `workflow_dispatch` (только вручную)
- **Обязательные input:** `env` (`test` или `prod`), `confirm` (должно быть `ROLLBACK`)
- `runs-on: izotope-host` (от пользователя `pppo`)
- Шаги: проверка параметров → `bash scripts/ci/rollback.sh <env>` → вывод `deployed.sha`, `current` и `previous`
- Откат меняет `current` и `previous` местами; повторный запуск возвращает на исходный релиз.
- Запускать от shell `hermes` не нужно (у него нет прав на symlink/systemctl); только через этот workflow.

## Скрипты (`scripts/ci/`)

### `deploy.sh <test|prod> <full_sha>`
1. Определяет порты, каталоги, env-файлы по таблице
2. Источник: `GITHUB_WORKSPACE` (если CI) или git worktree из origin
3. `dotnet publish -c Release -r linux-x64 --self-contained false` для Server и Constructors
4. Общий Data-каталог `/opt/izotope/data` (миграция старого `data` с бэкапом, `IZOTOPE_SYNC_DATA=1` — из релиза)
5. Symlink: `src/Izotope.Server/Data` → `/opt/izotope/data`
6. Переносит `.agent_api_key` между релизами
7. Переключает `current`, `previous`, пишет `deployed.sha`
8. Перезапускает оба systemd-сервиса окружения
9. Healthcheck (автооткат при неудаче)
10. Prune до 3 последних релизов

### `healthcheck.sh <test|prod>`
- Проверяет `/api/world/overview` на порту сервера: `isWorldGenerated: true`, `isBalanced: true`
- Проверяет `/api/dev/mechanics` → HTTP 200 на порту конструктора
- Выход: 0 если всё OK

### `rollback.sh <test|prod>`
- Меняет местами `previous` и `current`
- Перезапускает оба сервиса
- Healthcheck после отката

## Ключи авторизации test/prod

- У каждого окружения свои ключи: `.api_key` (игрок `1001`) и `.agent_api_key` (игрок `1002`). Хранятся в `/opt/izotope/<env>/` и копируются в каждый релиз `releases/<sha>/`.
- Genesis пишет `.api_key` в корень исходного репозитория и перезаписывает файл при следующем запуске. После запуска Genesis для конкретного окружения сразу сохранить ключ в `/opt/izotope/<env>/` (и в релизы), не копировать один ключ в test и prod.
- Если ключ потерян/нужна ротация: сгенерировать `izo_` + 32 hex (для агента `izo_agent_` + 32 hex), обновить в БД игрока `key_hash` = SHA-256 hex ключа, `key_prefix` = первые 8 символов ключа (для агента первые 14: `izo_agent_XXXX`), записать ключ в `/opt/izotope/<env>/.api_key`/`.agent_api_key` и во все `releases/<sha>/` этого окружения.
- Проверка: `GET /api/auth/dev-key` отдаёт ключ, `GET /api/auth/me` с `Authorization: Bearer <key>` → `200`; тестовые ключи выданы 2026-12-17 (test player 1001 prefix `izo_8ef2`, agent `izo_agent_0067`; prod player 1001 prefix `izo_a171`).

## Политика Data/*.json

Сервер и конструктор читают JSON-файлы из `src/Izotope.Server/Data/`. Общий
источник для test и prod — `/opt/izotope/data` (подробно — `docs/data_editing.md`).
При деплое:
- `/opt/izotope/<env>/data` — symlink на `/opt/izotope/data`; в релизе
  `src/Izotope.Server/Data` — symlink на `/opt/izotope/data`
- Runtime-правки сохраняются между релизами; существующие файлы deploy не перезаписывает
- При первом деплое/миграции отсутствующие Data/*.json копируются из коммита;
  старый каталог окружения сохраняется в `data.backup.<ts>`
- `IZOTOPE_SYNC_DATA=1` — перезаписать общий Data из релиза (git как эталон)
- Писать Data может только конструктор (`5180`/`5181`); игровой сервер отклоняет
  мутации `/api/dev/*` (`403`, `DevWriteGuard`)
- Локально↔сервер: `bash scripts/ci/sync-data.sh push|pull` (с бэкапом)
- `Data/*.json` **не коммитятся** и не удаляются при деплое

## Первичное развёртывание (Genesis)

При первом запуске пустой базы:
```bash
# test
IZOTOPE_CONNECTION_STRING="Host=127.0.0.1;Port=5432;Database=izotope_test;Username=izotope;Password=izotope_dev" \
  dotnet run --project src/Izotope.Genesis

# prod
IZOTOPE_CONNECTION_STRING="Host=127.0.0.1;Port=5432;Database=izotope_prod;Username=izotope;Password=izotope_dev" \
  dotnet run --project src/Izotope.Genesis
```

После генерации:
- Появляется `.api_key` (ключ игрока) и `.agent_api_key` (ключ AI-агента) в корне репозитория
- При деплое `.agent_api_key` копируется в `/opt/izotope/<env>/` автоматически
- `.api_key` нужен для ручного входа — сохраняется отдельно

На последующих деплоях Genesis **не запускается** — мир уже есть.

## Фактическое состояние

Генезис выполнен для обеих баз:
- **test** (izotope_test): ключи в `/opt/izotope/test/.api_key` и `.agent_api_key`
- **prod** (izotope_prod): ключи в `/opt/izotope/prod/.api_key` и `.agent_api_key`

При деплое deploy.sh переносит `.api_key` и `.agent_api_key` из `BASE_DIR` в новый релиз автоматически.

## Polkit-правило

`/etc/polkit-1/rules.d/50-izotope.rules` — пользователь `pppo` может рестартить любой `izotope-*` systemd-юнит без пароля.

## Файл .deployed_sha в релизе

Каждый релиз содержит файл `.deployed_sha` с полным 40-символьным SHA. При откате rollback.sh читает его из previous-релиза для корректной записи `deployed.sha`.

## Автозапуск и восстановление после сбоев

- Все четыре сервиса (`izotope-test-server`, `izotope-test-constructors`,
  `izotope-prod-server`, `izotope-prod-constructors`) — systemd-юниты с
  `Restart=always`, `RestartSec=5`, `StartLimitIntervalSec=0` (бесконечные
  перезапуски при падении) и `WantedBy=multi-user.target` (включены в
  автозагрузку).
- Игровые серверы (test/prod) имеют `After=network-online.target docker.service`
  и `Wants=... docker.service`: после перезагрузки они ждут Docker, а если
  PostgreSQL ещё не принял соединения — процесс падает и systemd перезапускает
  его каждые 5 секунд до успешного старта.
- `izotope-act-runner.service` (host-runner, label `izotope-host:host`) —
  `Restart=always`, `RestartSec=5`, `StartLimitIntervalSec=0`, enabled.
- Docker-сервис `docker.service` enabled; контейнеры:
  - `izotope-postgres` — `restart=always` (PostgreSQL test+prod);
  - `gitea` — `restart=always`;
  - `gitea-runner` (Docker-runner, не используется для IZOTOPE) — `restart=always`.
- Шаблоны systemd-юнитов лежат в `deploy/systemd/` (включая
  `izotope-act-runner.service`).

Проверка автозагрузки:

```bash
systemctl is-enabled izotope-act-runner izotope-test-server \
  izotope-test-constructors izotope-prod-server izotope-prod-constructors
# все должны быть enabled
systemctl is-active ...   # все active
# Docker-контейнеры
docker inspect -f '{{.Name}} {{.HostConfig.RestartPolicy.Name}}' izotope-postgres gitea gitea-runner
```

## Админка и версия

- `/admin.html` на любом из 4 портов: ссылки на test/prod игру и конструктор,
  stop/start/restart игрового сервера и конструктора, настройки мира (звёзды,
  планеты, seed, массы, стартовый протий), пересборка мира. Подробности —
  `docs/admin.md`.
- API: `GET /api/version` публичный; `/api/admin/*` требует `X-Admin-Key`
  (`IZOTOPE_ADMIN_KEY` в env) и `Idempotency-Key` на мутациях.
- Пересборка мира на сервере: юнит `izotope-world-regen@.service` +
  `scripts/ci/regenerate-world.sh`, публикация Genesis и скриптов добавлена в
  `deploy.sh`; в `/etc/izotope/*.env` добавлены `IZOTOPE_ENV` и
  `IZOTOPE_ADMIN_KEY`.
- Версия `1` (`Directory.Build.props` + `AppVersion.Number`) заменена на
  авто-версию `0.0.<N>` из git с хэшем коммита:
  - `Directory.Build.targets` `SetIzotopeVersionFromGit` →
    `InformationalVersion = 0.0.N+<sha>` (N = `git rev-list --count HEAD`,
    fallback `0.0.0`); `-p:IzotopeVersion` принимает `N` → `0.0.N` или `X.Y.Z`
    как есть, пусто/невалидно → `0.0.0`; `AppVersion.Number`/`Commit`/`CommitShort`.
  - `GET /api/version` → `{ name, version, commit, commitShort, assemblyVersion }`;
    `/api/admin/overview` отдаёт `version` + `commit`/`commitShort`, у
    окружений `server`/`constructors` — `version` + `commitShort`.
  - `version.js` (в 13 HTML как `version.js?v=20261219-version`) показывает бейдж
    `v0.0.N · abc1234 · админка`, fallback `v0.0.0 · админка`; `admin.js` —
    версии игры/конструктора с коротким хэшем.
  - `scripts/ci/deploy.sh`: `COMMIT_COUNT=$(git -C "$SRC_DIR" rev-list --count "$SHA")`,
    во все три `dotnet publish` (`Server`, `Constructors`, `Genesis`) передаются
    `-p:IzotopeVersion="0.0.$COMMIT_COUNT"` и `-p:SourceRevisionId="$SHA"`; если
    `HEAD` workspace не равен `$SHA`, собирается временная worktree через
    `git -C "$REPO_ROOT" worktree add --detach` (`REPO_ROOT` — `GITHUB_WORKSPACE`
    в runner-ветке или `git rev-parse --show-toplevel`), cleanup — `git -C "$REPO_ROOT"
    worktree remove --force` на EXIT.
  - Хук `scripts/git/hooks/prepare-commit-msg`: проверяет `[vX.Y.Z]` только в
    первой непустой/некомментарной строке и дописывает к ней ` [v0.0.N]`;
    остальные строки не меняет; пустое сообщение/только комментарии — файл не
    меняется; обычный коммит `N = HEAD + 1`, amend (`$2=commit` или
    `GIT_REFLOG_ACTION` содержит `amend`) — `N = HEAD`; ограничение:
    `--amend -m` на неверсионированном старом коммите даёт `HEAD+1`
    (`$2=message`), обычные новые коммиты версионируются и amend их
    пропускается. Установка — `bash scripts/git/install-hooks.sh`.

## Рабочий процесс и готовые команды

1. Перед правками синхронизировать клон: `git fetch local --prune`; локальные
   `src/Izotope.Server/Data/*.json` не коммитить (при необходимости stash).
2. Разработка → `dotnet build`, `dotnet test` (356), при UI-изменениях
   `cd tests/ui && npm test` (107) → запись в `AGENTS.md` в том же коммите →
   commit → push в `origin` и `local`.
3. Push в `feature/cursor-postgres-ledger` автоматически запускает `Deploy test`
   (Gitea Actions). Дождаться `success`, проверить test-ссылки/healthcheck.
4. Production — только по команде оператора: запустить вручную workflow
   `Deploy production` с `sha` = содержимое `/opt/izotope/test/deployed.sha` и
   `confirm=DEPLOY`. Workflow сам проверит соответствие test-SHA и healthcheck.
5. При откате — workflow `Rollback` (`env=test|prod`, `confirm=ROLLBACK`); он
   выполняется на host-runner от `pppo`, поэтому работает корректно.

Gitea API (basic auth оператора; пароли в git не хранить):

```bash
# последние прогоны
curl -sS -u "$GITEA_AUTH" \
  http://192.168.1.105:3030/api/v1/repos/enot/IZOTOPE/actions/runs?limit=5
# prod (после команды оператора; SHA — полный 40-hex из test/deployed.sha)
curl -sS -u "$GITEA_AUTH" -X POST -H 'Content-Type: application/json' \
  http://192.168.1.105:3030/api/v1/repos/enot/IZOTOPE/actions/workflows/deploy-prod.yml/dispatches \
  -d '{"ref":"feature/cursor-postgres-ledger","inputs":{"sha":"<SHA>","confirm":"DEPLOY"}}'
# rollback
curl -sS -u "$GITEA_AUTH" -X POST -H 'Content-Type: application/json' \
  http://192.168.1.105:3030/api/v1/repos/enot/IZOTOPE/actions/workflows/rollback.yml/dispatches \
  -d '{"ref":"feature/cursor-postgres-ledger","inputs":{"env":"test","confirm":"ROLLBACK"}}'
```

Текущее состояние на 2026-12-17: test — последний успешный `Deploy test`;
prod на `145cf5f46eddda8b5d249d6cee4ff9a9bb5e6ff8` (обновляется только после
команды оператора); все 4 сервиса и `izotope-act-runner` active; автозапуск
включён (`systemctl is-enabled ...` → enabled).

## Ручное управление

```bash
# Статус сервисов
systemctl status izotope-prod-server izotope-prod-constructors izotope-test-server izotope-test-constructors

# Логи
journalctl -u izotope-prod-server -n 50 --no-pager
journalctl -u izotope-test-server -f

# Откат — через Gitea Actions workflow Rollback (env=test|prod, confirm=ROLLBACK)
# Локальный вызов возможен только от пользователя pppo, владеющего /opt/izotope:
# bash scripts/ci/rollback.sh test

# Проверка здоровья
bash scripts/ci/healthcheck.sh test
bash scripts/ci/healthcheck.sh prod
```

## Известные правки кода

- `src/Izotope.Constructors/Program.cs`: порт задаётся через `ASPNETCORE_URLS` с дефолтом `http://localhost:5180` — фикс в ветке `feature/cursor-postgres-ledger`.
- Genesis использует `../..` относительные пути для `.api_key` — при деплое ключ переносится скриптом `deploy.sh`.
- Env игровых серверов обязан содержать и `ConnectionStrings__Izotope`, и `IZOTOPE_CONNECTION_STRING` (см. раздел Env-файлы).

## Runner

- **Рабочий runner IZOTOPE:** `izotope-act-runner.service` на хосте (не в Docker), пользователь `pppo`, `ExecStart=/usr/local/bin/act_runner daemon --config /opt/gitea/izotope-host-runner/config.yaml`, label `izotope-host:host`.
- В workflow используется `runs-on: izotope-host`.
- Docker-runner `gitea-runner` (id=2) для IZOTOPE не используется: его label ведёт в отдельный контейнер ubuntu-latest без `/opt/izotope` и прав хоста.
- Каталог runner'а: `/opt/gitea/izotope-host-runner/` (`.runner`, `config.yaml`).
