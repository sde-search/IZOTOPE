# Редактирование Data и единый источник

**Статус 2026-12-18.** `Data/*.json` (`game_properties.json`, `lab_blueprints.json`,
`material_traits.json`, `recipe_overrides.json`, `substance_names.json`,
`trait_axis_names.json`; `civilizations.json` — `[Добавлено 2026-12-22]`, issue #114) — единый контент для test и prod.

## Где лежит эталон

- **На сервере:** `/opt/izotope/data` — единый каталог.
  - `/opt/izotope/test/data` → symlink на `/opt/izotope/data`;
  - `/opt/izotope/prod/data` → symlink на `/opt/izotope/data`;
  - в каждом релизе `src/Izotope.Server/Data` → symlink на `/opt/izotope/data`.
- **Локально в репозитории:** `src/Izotope.Server/Data` — исходный набор/черновик
  для коммита. Он не связан с сервером автоматически.

## Кто и как пишет

- **Писать может только конструктор:** `http://192.168.1.105:5180/` (prod-конструктор)
  или `http://192.168.1.105:5181/` (test-конструктор).
- **Игровой сервер** (`7777`/`7778`) отдаёт только чтение `/api/dev/*`; мутирующие
  `POST`/`PUT`/`PATCH`/`DELETE` на `/api/dev/*` отклоняются `403`
  (`Запись в Data доступна только через конструктор (порты 5180/5181).`).
  Исключения — read-only `POST /api/dev/blueprints/preview` и
  `POST /api/dev/mechanics/speed/calc`.
- Все файловые хранилища (`PropertyFileStore`, `LabBlueprintFileStore`,
  `MaterialTraitFileStore`, `RecipeFileStore`, `SubstanceNameFileStore`,
  `TraitAxisNameFileStore`, `CivilizationLabFileStore` — `[Добавлено 2026-12-22]`,
  issue #114) перечитывают файл по `LastWriteTimeUtc + Length`
  и пишут атомарно (временный файл + `File.Move`), поэтому сохранение из
  конструктора подхватывается другими процессами без рестарта и без затирания
  чужих свежих записей.

## Синхронизация с локальным репозиторием

```bash
# локальные Data -> сервер /opt/izotope/data (с бэкапом)
bash scripts/ci/sync-data.sh push

# сервер /opt/izotope/data -> локальные Data
bash scripts/ci/sync-data.sh pull
```

Переменные: `IZOTOPE_SERVER` (по умолчанию `192.168.1.105`), `IZOTOPE_SSH_USER`
(`pppo`), `IZOTOPE_SSH_KEY` (`~/.ssh/HOR-DOM`), `IZOTOPE_DATA_DIR`
(`/opt/izotope/data`). Перед push/pull на сервере создаётся бэкап в
`/opt/izotope/data.backups/data.<UTC-время>`; хранятся последние 5 копий.

## Деплой

- `scripts/ci/deploy.sh` использует `/opt/izotope/data` как общий каталог
  (`IZOTOPE_SHARED_DATA_DIR`), а `$BASE_DIR/data` — symlink на него. При первой
  миграции старый каталог сохраняется в `data.backup.<время>`.
- По умолчанию deploy **не перезаписывает** существующие файлы в общем каталоге
  (runtime-правки из конструктора сохраняются). Отсутствующие файлы берутся из
  релиза.
- `IZOTOPE_SYNC_DATA=1 bash scripts/ci/deploy.sh <env> <sha>` — перезаписать
  `Data/*.json` из релиза (git как эталон).
- `Izotope.Genesis`/`regenerate-world.sh` читают тот же общий каталог через
  symlink релиза.

## Локальный конструктор с серверным Data (SSHFS)

```bash
mkdir -p ~/mnt/izotope-data
sshfs -i ~/.ssh/HOR-DOM pppo@192.168.1.105:/opt/izotope/data ~/mnt/izotope-data
# затем запускать локальный конструктор с CONTENT_ROOT, где Data -> ~/mnt/izotope-data
```

Проще открывать серверный конструктор `http://192.168.1.105:5180/` — он уже
пишет в `/opt/izotope/data`. Dev-эндпоинты конструктора не имеют авторизации:
доступ должен быть только из доверенной сети/VPN.

## Когда изменения применяются

| Что | Когда видно |
|---|---|
| Свойства, чертежи | Сразу после сохранения (перечитывание по mtime) |
| Цивилизации (`Data/civilizations.json`, `/civilization-lab.html`) | Сразу после сохранения (перечитывание по mtime); в Genesis/LLM каталог пока не подключён (issue #114) |
| Traits, рецепты, имена веществ, имена осей | Сразу после сохранения в конструкторе и перечитывания в других процессах (mtime); если процесс не перечитывает — после его рестарта |
| Существующие сущности мира | Не пересчитываются: нужна пересборка мира (`REGENERATE`) или новая постройка |
| Genesis/новый мир | При следующем запуске Genesis/пересборке мира |

Перед пересборкой мира после правок `lab_blueprints.json`/`game_properties.json`
убедись, что данные согласованы с кодом (например, масса топлива в чертеже
не больше `tank.capacity`).

## RandomSubstance и выбор чертежей категории (`[Добавлено 2026-12-22]`, issue #113)

- У ячейки чертежа, кроме `randomMass`, есть необязательный `randomSubstance`:
  `{ "rule": "choice" | "weighted", "options": [{ "ledgerId": 104, "weight": "3" }] }`.
  Это случайный выбор вещества по тирам (например, «или T2 A, или T3 B») независимо
  от случайной массы; `ledgerId` узла остаётся базовым/fallback. Вес > 0, дубли
  `ledgerId` запрещены, только вещества из 58. Seed выбора — поле `substance`
  (`worldSeed, entityId, blueprintId, cellId`).
- `GET /api/dev/blueprints/{id}/samples` возвращает в `cells[]` фактически выбранные
  `ledgerId`, `name`, `tier`; превью — `randomSubstance`, `sampleLedgerId`,
  `sampleSubstanceName`, `sampleTier`, `shares` по sample-веществу.
  Конструктор `http://192.168.1.105:5181/blueprint-lab.html` (и `5180`) показывает
  тумблер «случайное вещество», правило `Выбор вещества`/`Вещества с весами` и список
  вариантов по тирам; MCP `izotope_lab_preview_blueprint`/`save_blueprint` принимает
  `nodes[].random_mass` и `nodes[].random_substance`.
- `spawn[].blueprintId` может быть `"category:Star"` или `"category:Planet"`:
  `GenesisSpawner` выбирает экземпляр из всех lab-чертежей категории детерминированно
  (`seed`), с весами редкости по среднему тиру: T1=1, T2=3, T3=6 (10% / 30% / 60%
  для планет). Явный `bp_lab_*` в `spawn` продолжает выбирать один чертёж.
- Созданы через `5181`: 8 звёзд (`Звезда 1`…`Звезда 8`, ядро — `101` Protium,
  корона/примеси — два T1-вещества с `randomMass` и `randomSubstance`) и 3 планеты:
  `Газовая планета` (T3), `Горная планета` (T2), `Металлическая планета` (T1) —
  все ячейки с `randomMass` + `randomSubstance`, без чистых T0.

## Бэкапы

- `/opt/izotope/data.backups/` — бэкапы при миграции и `sync-data.sh`;
- при ручных экспериментах делай `cp -a /opt/izotope/data /opt/izotope/data.backups/data.$(date -u +%Y%m%d-%H%M%S)`.
