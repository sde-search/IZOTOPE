# Администрирование IZOTOPE и версионирование

**Статус 2026-12-17.** Админка доступна на каждом из четырёх сервисов и управляет
обоими окружениями `test` и `prod`. Версия приложения — `1`.

## Версия

- Единая точка: `Directory.Build.props` (`<Version>1</Version>`,
  `<InformationalVersion>1</InformationalVersion>`) и `AppVersion.Number = "1"`
  (`src/Izotope.Core/Constants/AppVersion.cs`).
- `GET /api/version` (игра и конструктор) → `{ "name": "IZOTOPE", "version": "1",
  "assemblyVersion": "1.0.0.0" }`.
- `wwwroot/version.js` подключается ко всем HTML-страницам, запрашивает
  `/api/version` и показывает в правом нижнем углу бейдж `v1 · админка`
  (ссылка на `/admin.html`). Fallback при недоступном API — `v1`.
- Версия видна на test и prod, в игре, карте, конструкторах и на странице админки.

## Страница и API

Страница: `/admin.html` (на любом из портов 7777/7778/5180/5181).
CSS/JS: `/admin.css`, `/admin.js`, `/version.js`.

На странице:
- ссылки на все 4 сервиса (prod/test игра и prod/test конструктор) и обе админки;
- ключ администратора (`X-Admin-Key`) подставляется автоматически из
  `GET /api/admin/auto-key` (пока проект рабочий; fallback — `localStorage['izo_admin_key']`);
- для test и prod: состояния systemd-юнитов, `deployed.sha`, версии игры и
  конструктора (`server.version`, `constructors.version` из `/api/version`),
  аптайм каждого сервиса (`server.uptimeSeconds`, `constructors.uptimeSeconds`
  из `systemctl show ActiveEnterTimestamp`), время последней успешной пересборки
  мира (`worldRebuiltAt`, `sinceRebuildSeconds`), кнопки
  `Старт/Стоп/Перезапуск` для игрового сервера и конструктора;
- базовые настройки мира: `stars` (1..5000), `planets` (0..20000), `seed`,
  `starMass`, `planetMass`, `starterProtium`;
- кнопка «Пересобрать мир» с подтверждением `REGENERATE` и блок статуса задачи.

API (мутации требуют `X-Admin-Key` или `Authorization: Bearer <admin key>` и
`Idempotency-Key`):

| Метод | Путь | Назначение |
|---|---|---|
| GET | `/api/version` | публичная версия |
| GET | `/api/admin/auto-key` | авто-выдача ключа админки для страницы `/admin.html` |
| GET | `/api/admin/overview` | статусы, SHA, настройки и задача по test/prod |
| PUT | `/api/admin/settings/{env}` | сохранить настройки мира `test`/`prod` |
| POST | `/api/admin/service/{env}/{server\|constructors}/{start\|stop\|restart}` | управление юнитом через `systemctl --no-block` |
| POST | `/api/admin/world/{env}/regenerate` | `{confirm:"REGENERATE", settings?}` — запуск `izotope-world-regen@<env>.service` |

`IZOTOPE_ADMIN_KEY` задаётся в `/etc/izotope/{test,prod}.env` и
`{test,prod}-constructors.env` (один ключ для всех 4 сервисов). Если переменная
не задана — админ-API отвечает `503`.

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
