# Инструкции агенту по настройке CI/CD на сервере IZOTOPE

**Статус 2026-12-17.** Ветка деплоя: `feature/cursor-postgres-ledger` (PostgreSQL-леджер, TigerBeetle не используется). В `main` ничего не вливать.

`[Добавлено 2026-12-17]` Настройка выполнена: фактическая схема, runner `izotope-host:host`, workflow деплоя/отката, автозапуск и команды — в `docs/ci_cd.md` и `Documents/AGENT_MEMORY.md`.

Агент работает **на том же сервере, где живёт игровой сервер**.

## 1. Цель

Развернуть четыре постоянно работающих сервиса:

| Окружение | Сервис | Порт (рекомендуемый) | Каталог |
|---|---|---:|---|
| production | Основной игровой сервер | `7777` | `/opt/izotope/prod` |
| production | Основной конструктор | `5180` | `/opt/izotope/prod` |
| test | Тестовый игровой сервер | `7778` | `/opt/izotope/test` |
| test | Тестовый конструктор | `5181` | `/opt/izotope/test` |

Если порт занят — выбрать свободный и зафиксировать фактические порты в `docs/ci_cd.md` и env-файлах. Старый процесс/сервис, занимающий `7777`, остановить и заменить новым production-сервисом (старые данные не удалять без отдельного подтверждения).

Правило выкладки:
- **test** — автоматически обновляется после успешного пуша в `feature/cursor-postgres-ledger`;
- **prod** — только вручную через `workflow_dispatch` в Gitea, после команды оператора;
- production-выкладка должна требовать, чтобы этот же SHA уже был успешно выкачен и прошёл health-check на test.

## 2. Что сначала проверить на сервере

1. `git remote -v`, `git status`, текущую ветку; убедиться, что работаем в `feature/cursor-postgres-ledger`.
2. `systemctl status act_runner` / аналогичный сервис Gitea runner — какой пользователь, какие labels (`runs-on: self-hosted`), куда смотрит Gitea (`http://192.168.1.105:3030`).
3. `ss -ltnp`, `docker ps -a`, `systemctl list-units | grep -i izotope`, `ps aux | grep -i izotope` — что уже запущено на `7777`, `5174`, `5180`, `5432`.
4. `dotnet --info` (нужен .NET 10 SDK), `node --version`, `npm --version`.
5. Наличие/отсутствие `izotope-tigerbeetle` — на этой ветке контейнер TigerBeetle не должен запускаться; остановить и убрать его из автозапуска.
6. Проверить `.gitea/workflows/deploy.yml`: он устаревший — запускает несуществующий `scripts/deploy-7777.sh`. Его нужно заменить новыми workflow, а не оставлять сломанным.

## 3. PostgreSQL и окружения

Данные ledger-ветки живут в таблицах `ledger_accounts` и `ledger_transfers`, суммы только `NUMERIC(39,0)`. У test и prod должны быть **разные базы**, чтобы тестовая выкладка не могла затронуть production.

Рекомендуется один PostgreSQL-сервис/контейнер на `localhost:5432` с двумя базами и отдельными пользователями:
- `izotope_test` + роль `izotope_test`;
- `izotope_prod` + роль `izotope_prod`.

Не пересоздавать volume и не выполнять `docker compose down -v` в скриптах деплоя. Если существующий `izotope-postgres` уже используется, можно аккуратно создать новые базы в нём; если проще — поднять отдельный контейнер с явным именем и volume. Зафиксировать итог.

Для каждого окружения создать `/etc/izotope/*.env` с правами `0600`. Пример для test-сервера:

```env
ASPNETCORE_URLS=http://127.0.0.1:7778
ConnectionStrings__Izotope=Host=localhost;Port=5432;Database=izotope_test;Username=izotope_test;Password=CHANGE_ME
IZOTOPE_CONNECTION_STRING=Host=localhost;Port=5432;Database=izotope_test;Username=izotope_test;Password=CHANGE_ME
DOTNET_HOSTBUILDER__RELOADCONFIGONCHANGE=false
Simulation__AutoTickEnabled=true
Simulation__AllowManualTick=false
```

Для конструкторов достаточно env с `ASPNETCORE_URLS`, но лучше держать отдельные env-файлы для каждого из четырёх сервисов.

Начальный генезис выполнять **только для пустой базы конкретного окружения**. Не запускать Genesis автоматически на каждом деплое production: он пересоздаёт мир и ключи. Для test — только при первом развёртывании или по явному ручному флагу сброса.

## 4. Важные особенности кода, которые нужно учесть

1. **Порт конструктора сейчас захардкожен.** В `src/Izotope.Constructors/Program.cs` есть `builder.WebHost.UseUrls("http://localhost:5180")`. Чтобы тестовый конструктор мог работать на `5181`, нужно небольшой правкой разрешить `ASPNETCORE_URLS`/`--urls` с дефолтом `http://localhost:5180` (или запускать экземпляры с изолированной сетью, но правка с URL чище). Правку делать отдельным маленьким коммитом в `feature/cursor-postgres-ledger` с записью в `AGENTS.md`.
2. **Конструктор пишет в `src/Izotope.Server/Data/*.json`** внутри своего checkout. Production-игра и production-конструктор должны работать из одного каталога окружения, чтобы конструктор писал данные, которые читает игра. При деплое не затирать runtime-правки `Data/*.json` без бэкапа: сохранять их перед переключением релиза и восстанавливать после, для test можно явно выбирать чистый вариант из коммита. Политику описать в `docs/ci_cd.md`.
3. **`Izotope.Genesis` вычисляет путь к `.api_key` от `AppContext.BaseDirectory`.** Запускать его из checkout через `dotnet run -c Release --project src/Izotope.Genesis` или проверить, куда реально пишется `.api_key`, и не потерять ключ при публикации.
4. **Сервер читает конфиг из content root.** В systemd задавать `WorkingDirectory` на каталог релиза `src/Izotope.Server` и запускать опубликованный DLL с `--contentRoot`/правильным WorkingDirectory.
5. **Gitea runner не должен сам себя перезаписывать.** Деплой-скрипт обновляет отдельные каталоги `/opt/izotope/test` и `/opt/izotope/prod`, а не `$GITHUB_WORKSPACE` runner'а.
6. Не коммитить пользовательские `Data/*.json` и секреты; env-файлы и ключи — только на сервере.

## 5. Скрипты и workflow

Создать в репозитории на ветке `feature/cursor-postgres-ledger`:

- `scripts/ci/deploy.sh <test|prod> <sha>` — обновление нужного окружения;
- `scripts/ci/healthcheck.sh <test|prod>` — проверка обоих сервисов окружения;
- `scripts/ci/rollback.sh <test|prod>` — возврат на предыдущий релиз;
- `.gitea/workflows/deploy-test.yml`;
- `.gitea/workflows/deploy-prod.yml`;
- `deploy/systemd/*.service` — шаблоны unit-файлов;
- `docs/ci_cd.md` — схема, порты, каталоги, команды, ручная выкладка, откат.

### Схема деплоя

Рекомендуемые каталоги:

```text
/opt/izotope/test/
  releases/<sha>/
  current -> releases/<sha>
  previous -> releases/<prev-sha>
  deployed.sha
/opt/izotope/prod/
  releases/<sha>/
  current -> releases/<sha>
  previous -> releases/<prev-sha>
  deployed.sha
```

`deploy.sh`:
1. Проверяет чистоту/наличие нужного SHA в репозитории (fetch из Gitea/local remote), делает новый release-каталог.
2. Для prod/test сохраняет актуальные runtime `Data/*.json` согласно выбранной политике и переносит в новый release.
3. Выполняет `dotnet publish -c Release` для `Izotope.Server` и `Izotope.Constructors` (или `dotnet build -c Release`, если так стабильнее с путями; главное — зафиксировать рабочий запуск из release-каталога).
4. Переключает `current` на новый release, пишет `deployed.sha`, перезапускает два сервиса окружения через `systemctl`.
5. Запускает `healthcheck.sh`. При ошибке автоматически переключает `current` обратно на `previous`, перезапускает сервисы и завершается с ненулевым кодом.
6. Хранит последние 3 релиза, старые чистит.

### Workflow test

```yaml
on:
  push:
    branches: [feature/cursor-postgres-ledger]
  workflow_dispatch:
```

Шаги:
- checkout;
- `dotnet build`;
- тесты: `IZOTOPE_CONNECTION_STRING=<test DB> dotnet test` (интеграционные тесты ledger создают временные схемы в test-базе; пользователь test-базы должен уметь `CREATE SCHEMA`);
- UI-тесты: `cd tests/ui && npm install && npm test` (если node/npm установлены; не пропускать молча, если уже было в проекте);
- `bash scripts/ci/deploy.sh test $GITHUB_SHA`.

### Workflow production

Только ручной запуск:

```yaml
on:
  workflow_dispatch:
    inputs:
      sha:
        description: "SHA из test, который выкатываем в production"
        required: true
        default: ""
      confirm:
        description: "Напиши DEPLOY"
        required: true
```

Обязательно:
- не запускаться на `push`;
- проверять `confirm == DEPLOY`;
- проверять, что `/opt/izotope/test/deployed.sha` равен запрошенному SHA и test-healthcheck зелёный; иначе ошибка «сначала выкатите и проверьте на test»;
- запускать `deploy.sh prod <sha>`;
- после деплоя обновлять `deployed.sha` и делать healthcheck production.

Оператор после команды запускает workflow в Gitea UI (или через API), указывая SHA, который уже проверен на тесте.

## 6. Systemd, порты, доступ

Создать четыре systemd-юнита (User=`pppo` или отдельный пользователь, `Restart=always`, `RestartSec=5`, `EnvironmentFile=/etc/izotope/...`, логи в journald):

- `izotope-prod-server.service` — `7777`;
- `izotope-prod-constructors.service` — `5180`;
- `izotope-test-server.service` — `7778`;
- `izotope-test-constructors.service` — `5181`.

Если у сервера есть nginx/обратный прокси — проверить существующую конфигурацию и направить production-домен/порт на `7777`, а test держать доступным только для внутренней проверки или отдельным путём/доменом. Не ломать существующие чужие сайты на сервере.

Для перезапуска из workflow выдать runner-пользователю минимальные права через `/etc/sudoers.d/izotope-ci`: только `NOPASSWD` на `systemctl restart|status` и `journalctl` для этих четырёх юнитов (точные пути `systemctl` проверить через `command -v`).

## 7. Проверка после настройки

Агент обязан подтвердить фактами:

1. `dotnet build` и `dotnet test` зелёные; UI-тесты прогнаны отдельно.
2. Все 4 сервиса `active (running)`, слушают заданные порты.
3. Проверка игровых серверов:

```bash
curl -s http://127.0.0.1:7777/api/world/overview
curl -s http://127.0.0.1:7778/api/world/overview
```

Оба ответа: `isWorldGenerated: true`, `isBalanced: true`, есть `conservationSummary`, сущности и координаты корабля.

4. Проверка конструкторов:

```bash
curl -s -o /dev/null -w '%{http_code}\n' http://127.0.0.1:5180/api/dev/mechanics
curl -s -o /dev/null -w '%{http_code}\n' http://127.0.0.1:5181/api/dev/mechanics
```

Ожидается `200`.

5. Тестовая выкладка: коммит/пуш в `feature/cursor-postgres-ledger` поднимает test workflow, `/opt/izotope/test/deployed.sha` обновляется, production остаётся на прежнем SHA.
6. Production-выкладка: запуск `deploy-prod` с SHA test проходит, healthcheck зелёный; запуск с SHA, которого нет на test, отклоняется.
7. Откат: проверить `rollback.sh` или аварийный сценарий на test/prod без потери БД.
8. Убедиться, что контейнер/процесс TigerBeetle не запущен, старый `deploy.yml` не пытается запускать несуществующий скрипт, а новые workflow и скрипты закоммичены в `feature/cursor-postgres-ledger` с записью в `AGENTS.md` и запушены в оба remote (`origin` и `local`), без слияния в `main`.

## 8. Чего нельзя делать

- Не вливать ветку в `main` и не менять production автоматически на push.
- Не деплоить production без успешного test того же SHA.
- Не удалять и не пересоздавать production-базу/volume без явной команды оператора.
- Не запускать Genesis на production при каждом деплое.
- Не коммитить `Data/*.json` с сервера и пароли в репозиторий.
- Не оставлять рабочий `deploy.yml` со ссылкой на удалённый `deploy-7777.sh`.
- Не использовать общую базу для test и prod.
