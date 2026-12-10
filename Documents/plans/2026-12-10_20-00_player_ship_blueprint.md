# Респ корабля игрока по чертежу

**Дата:** 2026-12-10 20:00
**Ветка:** `feature/cursor-authoring-architecture-docs`
**Основание:** указание пользователя. Корабль игрока должен рождаться по лабораторному чертежу, с составом, свойствами и соблюдением сохранения.

## Сейчас

`GenesisSpawner` жёстко создаёт корабль из `bp_ship_starter` через `StarterShipBlueprintFactory`, с `Properties = []`. Чертёж `bp_lab_n_193784f4` «Корабль игрока» не используется.

## Решение

1. `genesis_config.json` → `playerShip`:
   ```json
   { "spawnRadius": 50000, "blueprintId": "bp_lab_n_193784f4", "mass": "5000000" }
   ```
   Если `blueprintId` пуст — `bp_ship_starter` (совместимость). Если `mass` пуст — сумма масс ячеек чертежа, для стартера — 5 000 000.
2. `GenesisSpawner`:
   - берёт чертёж из lab-каталога или встроенного реестра;
   - категория должна быть `Ship`;
   - состав = ячейки чертежа, отмасштабированные на `mass` (`DistributeExact`);
   - `blueprint_id` = выбранный, `properties` = id свойств графа, `template_name = Ship`;
   - координаты — прежние (около центра, `spawnRadius`);
   - стартовый протий больше не добавляется отдельно: он должен быть в составе чертежа (если нужен — ячейка в чертеже).
3. `GenesisComposition`/`GenesisSynthesisPlanner`/`GenesisSlotPopulator`:
   - корабль участвует как обычная сущность: состав → рецепты → эмиссия;
   - слоты собираются из ячеек чертежа и `MintToEntity`;
   - масса корабля входит в эмиссию, сохранение проверяется.
4. `players[1001].ship_entity_id` указывает на этот корабль; карта/обзор берут его из `players`.
5. Если чертёж невалиден или категория не `Ship` — Genesis останавливается с понятной ошибкой.

## Проверка

1. `dotnet build`, `dotnet test`.
2. Сброс TigerBeetle (эмиссия изменится) и `Izotope.Genesis`:
   - `Conservation check: PASS`;
   - у корабля `blueprint_id = bp_lab_n_193784f4`, `properties = ["prop_n_9aa7e69e"]`;
   - состав в `slots` = 214/210/316, сумма = `mass`.
3. Сервер: `/api/world/overview` → `isBalanced: true`, корабль из `players[1001]`;
   `/api/world/map` → корабль с `blueprintId`.
4. `GET /api/ship/blueprint` отдаёт слоты корабля.

## Тесты

- Конфиг без `blueprintId` → стартер, поведение прежнее.
- Конфиг с lab-чертежом → `blueprint_id`, `properties`, состав масштабирован, сумма = `mass`.
- Корабль входит в план эмиссии (`MintToEntity`), слоты совпадают.
- Невалидный/не Ship чертёж → ошибка.

## Не входит

- Стройка базы (следующий шаг): домен `space`/`Base`, компоненты 311.

## Уточнение: роли вместо жёсткого `blueprintId` (2026-12-10)

> `[Устарело 2026-12-10]` Жёсткая привязка `playerShip.blueprintId` к `bp_lab_n_193784f4` отменена: респ выбирается по роли чертежа.

- `BlueprintGraph.Roles` — необязательный список ролей (`roles` в JSON), до 10, формат `^[a-z0-9_.-]{1,40}$`, без дублей. Старые графы без `roles` читаются с пустым списком.
- `LabBlueprintRequest`/payload/`CustomBlueprintEndpoint`/`GET /api/dev/blueprints`/`GET /api/blueprints` принимают и отдают роли.
- `/blueprint-lab.html`: необязательное поле «Роли» (через запятую, подсказка `player_start`, `builder`, `base`). Пустое значение сохраняется как `[]`.
- `genesis_config.json` → `playerShip.role = "player_start"`, `blueprintId = ""`.
- Приоритет: явный `blueprintId` (dev) → первый Ship-чертёж с ролью → `bp_ship_starter`, если роль пустая. Роль с 0 или 2+ совпадениями — остановка Genesis.
- Состав/свойства/масса/слоты — как в исходном решении; количества выровнены по партиям рецептов, сумма слотов равна `mass`.

## Факт реализации (2026-12-10)

- **Роли:** `BlueprintGraph.Roles` + `CustomBlueprintJson` (`roles`), валидация `BlueprintGraphRules.Validate` (формат/лимит/дубли, пустой список допустим); роли в request, payload, `/api/dev/blueprints`, `/api/blueprints`; UI-поле `bpRoles`.
- **Genesis:** `GenesisConfig.PlayerShip` = `SpawnRadius` + `Role` + `BlueprintId` + `Mass`; `LabBlueprintCatalog.FindByRole`; `GenesisSpawner` выбирает по приоритету explicit id → role (ровно один Ship) → стартер. Стартовый протий отдельно для lab-корабля не добавляется.
- **Композиция:** `LabBlueprintCatalog.ComposeAligned` выравнивает количество каждого вещества по партии рецепта и разносит остаток, чтобы `MintToEntity` и слоты точно совпали с `mass`. Для Ship используется в `GenesisComposition`.
- **Проверки:** `dotnet build` — 0 ошибок; `dotnet test` — 262/262; `npm test` — 62/62.
- **Сухой прогон без БД:** без роли в `lab_blueprints.json` Genesis ожидаемо падает «нет Ship-чертежа с ролью player_start»; с ролью на `bp_lab_n_193784f4` — `template=Ship`, `blueprint=bp_lab_n_193784f4`, `properties=prop_n_9aa7e69e`, состав `214=4128300, 210=402700, 316=469000`, сумма `5 000 000`, слоты совпадают.
- **Genesis не запускался**, `game_properties.json`/`lab_blueprints.json` не менялись.
