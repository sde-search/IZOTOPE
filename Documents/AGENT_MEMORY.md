# Память агента: текущее состояние IZOTOPE

**Обновлено:** 2026-12-17. Ветка `feature/cursor-postgres-ledger`: Postgres-леджер реализован. Следующая задача сессии — MCP конструктора, код ещё не написан.
**Назначение:** короткая карта, чтобы не перечитывать проект. Подробности — в `AGENTS.md`, `docs/`, `Documents/plans/`.

## Следующая задача сессии — сделать (`[Добавлено 2026-12-17]`)

Если текущая ветка `feature/cursor-postgres-ledger` и оператор не дал другую команду, первая работа — MCP конструктора для слабой модели.

- Читать и выполнять `Documents/plans/2026-12-17_12-42_mcp_constructor_for_small_llm.md`. Другие планы не начинать, пока эта задача не закрыта или оператор её не отменил.
- Куда: существующий `mcp/` (`server.py`, клиент, `README.md`, `AGENT_PLAYBOOK.md`). Порт конструктора `5180`, переменная `IZOTOPE_CONSTRUCTORS_URL`. Игровой порт MCP не менять.
- Инструменты `izotope_lab_*`: чтение механик/веществ/свойств/чертежей, превью, сохранение свойства и чертежа. Неизвестный ключ механики — отказ, файл не писать. Доля < 1% — чертёж не сохранять. `Idempotency-Key` ставит Python.
- Не создавать класс `IMechanic` из конструктора. Нет ключа в `GET /api/dev/mechanics` — стоп, это работа агента с кодом в `Features/Mechanics/`.
- Не второй MCP, не Lua/JS в тике, не запись рецептов и осей, не `POST /api/blueprints/install`, не коммит `Data/*.json` без указания. В `main` не вливать.

## Ветка Postgres-леджера (`[Добавлено 2026-12-17]`)

- Имя: `feature/cursor-postgres-ledger`. Не вливать в `main` и не тащить её коммиты в другие ветки.
- Зачем: боевая машина — AMD Phenom II X4 945, Debian 13, 7.8 ГиБ RAM. Официальный TigerBeetle собран под `x86_64_v3+aes` (AVX2, SSE4.2, AES-NI). Этого набора нет, плюс реплике нужно от 6 ГиБ. Клиентская `.so` на этом CPU тоже может упасть.
- На этой ветке источник правды о квантах — таблицы леджера в PostgreSQL. На всех остальных ветках запрет авторитативных балансов в Postgres остаётся, пакет `tigerbeetle` не удалять.
- Не ослаблять законы: целые кванты (`UInt128` в ядре, в SQL — `NUMERIC(39,0)`), остаток деления в `ENTROPY_SINK`, цепочка проводок = одна SQL-транзакция, в минус только `BIG_BANG` и чеканка, id перевода детерминированный. `Izotope.Core` не зависит от леджера.
- Спека: `docs/postgres_ledger.md`. План: `Documents/plans/2026-12-17_12-09_postgres_ledger_branch.md`.
- `[Устарело 2026-12-17]` Внедрение пошагово: `PostgresLedgerService` реализует `ILedgerService`; вызовы переведены на интерфейс.
- `[Добавлено 2026-12-17]` Реализовано: `SchemaInitializer` создаёт `ledger_accounts` и `ledger_transfers` (`NUMERIC(39,0)`); `PostgresLedgerService` (одна SQL-транзакция на пачку, блокировки по `account_id`, идемпотентность `transfer_id`, системные/игровые счета); DI сервера и `Genesis` на `ILedgerService`; тесты `PostgresLedgerServiceTests`; пакет `tigerbeetle` и `TigerBeetleLedgerService` удалены; `docker-compose` — только postgres; скрипты и ярлыки рабочего стола обновлены. План: `Documents/plans/2026-12-17_12-30_postgres_ledger_implementation.md`.
- Возврат: на новом сервере с AVX2 и AES-NI снова брать ветку, где леджер — TigerBeetle. Эту ветку в `main` не вливать. `git checkout` не переносит кванты: сыгранный мир либо рождается генезисом заново, либо переносится только после сверки сумм по каждому `LedgerId`.
`[Устарело 2026-12-14]` Запись от 11 декабря ниже про «скорость только в превью» и «бак/топливо ещё не сделаны» больше не действует. Актуальные пробелы — в конце файла.

## Последние коммиты

- `1d8c348` — свойство = канал: свободный ключ, чистый лист, `IPropertyConsumer`, `SpeedConsumer`, `ChannelOf`, consumers/seed/clear.
- `41fd8b9` — свойство кормится содержанием ≥ 1% (доли, полезная масса, балласт).
- `7abf88a` — чертёж = ячейки с массой, плоский список, превью.
- `8f48ba5` — ctags-индекс C#+JS, `.tags` в `.gitignore`.
- Ранее: `dfd6ef4` (состав/использование в property-lab), `f01c337` (имена веществ), `b957dcb`/`ce4a468` (правила AGENTS).

## Рабочее дерево

- `src/Izotope.Server/Data/game_properties.json` — пользовательские «Старение» и «Тест111», не коммитить без указания.
- `src/Izotope.Server/Data/lab_blueprints.json` — lab-чертежи «Звезда» (`bp_lab_n_ea6008e0`) и «Планета» (`bp_lab_n_69667b35`) из мира; тоже не коммитить без указания (правки от 2026-12-10).

## Где что лежит

| Слой | Файлы | Ответственность |
|---|---|---|
| Core/Blueprints | `GameProperty` (+`Description`), `PropertyRules`, `PropertyValue`, `PropertyChannel`, `MechanicContext`, `MechanicResult`, `MechanicParameter`, `PropertyCatalog`, `BlueprintGraph.Roles` | свойство-канал, покрытие, роли чертежа |
| Core/Mechanics | `IMechanic`, `IStatefulMechanic`, `ITurnMechanic`, `ICommandMechanic`, `IAsyncCommandMechanic`, `IAsyncTurnMechanic`, `CommandField` (+`LedgerMap`), `MechanicRuntimeContext`, `MechanicCommandContext`, `MechanicEffect` + `BuildEntityEffect`, `IWorldView`, `IBlueprintView`/`BlueprintInfo`, `MechanicChannels` | контракты подключаемых механик |
| Core/Blueprints | `BlueprintGraphNode` (`UInt128 Mass`), `BlueprintGraphRules` (`Validate`, `ToSlotNode`), `BlueprintSerializer`, `SlotNode` | чертёж и экземпляр |
| Core/Simulation | `SubstanceComposition` (доли), `RecipeRegistry`, `Tier1/2/3Recipes`, `IntegerShareDistributor`, `GenesisSynthesisPlanner`-входы | физика и рецепты |
| Core/Constants | `SubstanceNames` (дефолт + override), `SubstanceLedgers`, `UInt128StringJsonConverter` | реестр 58 и сериализация |
| Genesis | `GenesisComposition`, `GenesisSynthesisPlanner`, `GenesisSlotPopulator`, `GenesisSpawner` (выбор корабля по роли), `LabBlueprintCatalog` (`FindByRole`, `ComposeAligned`) | составы, spawn, общий план, слоты |
| Infrastructure | `CustomBlueprintJson`, `Postgres/*Repository` (+`WorldEventRepository`, `MechanicRecordRepository`), `TigerBeetle/*` | хранение, леджер |
| Infrastructure/Mechanics | `IEffectHandler`, `EffectExecutor`, `EffectContext`, обработчики эффектов (`BuildEntityEffectHandler`, `BuildEntityPlanner`, `Transfer`, `SetState`, `EmitEvent`, `CreatePlayer`, `DeleteEntity`) | атомарное применение эффектов |
| Server/Features/Properties | `PropertyEndpoint`, `MechanicEndpoint`, `Mechanics/SpeedMechanic` | каналы и параметры |
| Server/Services | `MechanicRegistry`, `PropertyMechanics` (обёртка превью), `PropertyFileStore`, `WorldView`, `MechanicContextBuilder`, `BlueprintCatalogProvider` | механики, файл свойств, мир, чертежи |
| Server/Features/Blueprints | `CustomBlueprintEndpoint`, `CustomBlueprintPayload`, `BlueprintEndpoint` (install) | чертежи, превью, установка |
| Server/Features/WorldOverview | `WorldOverviewEndpoint`, `SubstanceLedgerEndpoint`, `WorldMapEndpoint`, `WorldEntityEndpoint` (+`WorldEntityCompositionMath`, `WorldEntityDetailsDto`, `EntityCompositionLineDto`), `WorldOverviewMath` | обзор мира, реестр, карта, карточка состава сущности |
| Server/Features/Mechanics | `MechanicCommandEndpoint`, `Construction/ConstructionMechanic`, `ConstructionState`, `ConstructionMath`, `ConstructionSettings` | команды и механика постройки |
| Server/Features/Materials | `MaterialTraitEndpoint`, `MaterialNameEndpoint`, `RecipeEndpoint` | traits, имена, рецепты |
| Server/Services | `PropertyFileStore`, `SubstanceNameFileStore`, `LabBlueprintFileStore`, `ShipStatsProvider` | файлы данных и ТТХ |
| wwwroot | `property-lab.*`, `property-lab-composition.js`, `blueprint-lab.*`, `material-lab.*`, `map.*` | конструкторы и карта |
| Данные | `Data/material_traits.json`, `recipe_overrides.json`, `game_properties.json`, `lab_blueprints.json`, `substance_names.json` | правки автора |
| Тесты | `tests/Izotope.Core.Tests`, `tests/ui` (jsdom, `npm test`) | ядро и поведение UI |

## Текущие правила механик

- Вещество в ячейке: `Label + LedgerId + UInt128 Mass` (в JSON строкой). Все ячейки обязательны, `0 < Mass ≤ 10^30`.
- Чертёж — плоский список; `Links` читаются и игнорируются.
- Свойство = канал: `Id + Title + Substances + Reader + Parameters`. Ключ свободный `^[a-z0-9_.-]{1,40}$` или пусто.
- `world_entities` хранит `blueprint_id` и `properties` (id свойств); `spawn` в `genesis_config.json` создаёт экземпляры по lab-чертежам.
- Чертёж хранит необязательные `roles` (`player_start`, `builder`, `base`; формат `^[a-z0-9_.-]{1,40}$`, ≤10, без дублей); пусто — допустимо.
- Корабль игрока: `playerShip.blueprintId` (dev) → `playerShip.role` (ровно один Ship, иначе Genesis стоп) → `bp_ship_starter`; `mass` масштабирует ячейки, `ComposeAligned` выравнивает по партиям рецептов, слоты сходятся с массой.
- Ячейка кормит свойство, если вещество содержит цель с долей ≥ 1% (`FeedSharePermille`, шкала 1000). Шлак (216) рецепт сохраняет, но долю канала даёт 0.
- Масса ячеек живого объекта кладётся одним методом `EntityCellPlacement`: стройка из трюма, генезис из общего леджера. Слоты — `n{id ячейки}`.
- Полезная масса = `Σ масса × доля / 1000`; остаток — балласт, входит в общую массу.
- `CellShare` — максимум доли по веществам свойства (не сумма).
- Свойство хранит параметры механики (`params`); `PropertyRules` проверяет имена `^[a-z0-9_]{1,32}$`, значения ≤64 и схему.
- Механика: `speed` (`base=42`, `min=1`, `max=420`, `base × efficiency / 1000`, кламп, 0 без покрытия; `base≥0`, `min≥0`, `max≥min`). Другие — по мере написания.
- Все свойства одного ключа обязаны иметь одинаковые эффективные `params`; иначе `400`. `MechanicRegistry` и `PropertyMechanics` (обёртка) лежат в `Server/Services`.
- Механика может быть `IStatefulMechanic` (состояние JSONB в `world_entities.state` по ключу), `ITurnMechanic` (`OnTick` на тике, `MechanicTurnPhase`, `Order=400`) и `ICommandMechanic` (`CommandSchema`, `POST /api/mechanics/{key}/execute`).
- Механика только возвращает `MechanicEffect` (`Transfer/SetState/DeleteEntity/EmitEvent/CreatePlayer`); мир меняет `EffectExecutor` + обработчики, переводы `TransferFlags.Linked`, при ошибке — откат применённого.
- События механик идут в `world_events` (не `player_events`); приватные данные — `mechanic_records` (`IMechanicRecordStore`).
- `GameProperty.Description` (≤1000) — напоминание автору, в расчётах не участвует; правится в `/property-lab.html`, видно в `/blueprint-lab.html`.
- `/blueprint-lab.html`: подключение свойства автоматически добавляет недостающие ячейки под его вещества (`mass: "1"`, до `MAX_CELLS = 48`, без дублей).
- `ui-components.js|css` и `docs/ui_contract.md`: `UI_ICONS`, `uiStat`, `uiButton`, `speedUnit/speedIcon`; мостик показывает скорость всегда; `MovementAndFuelPhase` берёт актуальный `MaxSpeed` каждый тик.
- Карточка сущности: `GET /api/world/entity/{id}` (публичный) → `id/name/templateName/blueprintId/parentEntityId/x/y/totalMass/composition[{ledgerId,name,amount}]/properties`; `id` и `UInt128` строками; пустые слоты → `composition: []`, `totalMass: "0"`, неизвестный id → `404`. `/map.html`: выбор точки догружает состав (`state.entityCache`), `compositionHtml`, «Проложить курс» рядом.
- `/construction.html` + `construction.js`: план (`/api/mechanics/construction/plan`), статус очереди, таблица минимум/есть/хватает, увеличение массы, кнопка «Построить»; API пригодно для Unity.
- material-lab: ползунки без связей, числовые окна, бюджет 1000/рецепта, блокировка сохранения при превышении.
- Параметры: `unit`/`optionLabels` в `MechanicParameter` и `CommandField`; единицы в property-lab/construction/blueprint/map/material-lab.
- `fuel.economy`: `PermilleFuelModifier`, `FuelEconomyMechanic`; `ShipFuelProfile` (FuelSettings + модификаторы + масса/груз).
- `fuel`: `FuelSettings`/`FuelMath` (burn/receive/harvest/pulse/ledger/radius), `FuelMechanic`, `ShipFuelSettingsProvider`, `FindNearestStarAsync`; `MechanicParameterKind.Ledger`.
- `tank`: `TankCapacity` (default 10000, число/random, максимум), `TankMechanic`, `ShipStatsProvider` клампит топливо; `prop_n_f7e8cc0d` → tank/50000.
- `aging`: `lifetime_ticks` (тики), state `{lifetime,progress,expired}`, тик +1, одно событие; `prop_n_ca009e77` переведён в reader=aging.
- Свойства: Number-параметр может быть числом или JSON `RandomSpec`; редактор random в blueprint/property lab компактный, с русскими подписями и строками значений; `IRandomizer`/`Seed` в контекстах, `SpeedSettings`/`ConstructionSettings`/`CargoCapacity` разрешают random; UI property-lab — «случайно».
- Чертежи: `BlueprintGraphNode.RandomMass` (`range`/`weighted`/`choice`), seed `(worldSeed, entityId, blueprintId, cellId)`; Genesis бросает массу, samples API, UI «случайная масса»; этап 3 (свойства) не начат.
- `speed`: закон `SpeedMath` (base/min/max, reference_mass, mass_mode total/dry/withoutCargo, curve ratio/amount/sqrt, useful_factor, cargo_penalty); `ShipStatsProvider` применяет его к кораблю, иначе 42; калькулятор `POST /api/dev/mechanics/speed/calc`; в `/property-lab.html` блок «Проверить скорость».
- `cargo`: `capacity` (default 1000), команды `put`/`take` (`action`, `substance`, `amount`), один `TransferEffect`; `IWorldView.GetBalancesAsync` — 58 веществ; `GET /api/ship/cargo` — `capacitySource` (`property`/`hull`).
- `construction`: параметры `domain` (`space`/`ground`), `tick_unit` (`hour`/`day`), `rate`, `queue`, `radius`; команда `blueprintId` + `components` (JSON `LedgerId → количество`) + `targetEntityId`; `space: Ship/Base`, `ground: Base`; ячейки — минимум (`ValidateMinimum`), больше того же вещества разрешено и меняет массу/ТТХ, чужие запрещены; перед заказом проверяется баланс (`SourceEntity`/строитель); очередь в `state.construction.orders`; прогресс `rate × (1000 + efficiency(construction.speed) − efficiency(construction.slow)) / 1000`; `day` — раз в 24 хода.
- `BuildEntityEffect` создаёт запись и переводит компоненты со строителя; id — `world_state.next_entity_id`; `Base` — категория чертежа и шаблон сущности.
- Имена веществ: `T{tier}_{slug}{NN}`, правится хвост после `T{n}_`, файл `Data/substance_names.json`.

## Что работает / что заглушка

`[Устарело 2026-12-14]` Список ниже от 11 декабря сужал механики до превью скорости. Актуальный список — следующий.

**Работает (сверено с кодом 2026-12-14):** конструкторы на 5180; свойство = вещества + ключ + параметры; доля ≥ 1% (`SubstanceComposition`); генезис из лабораторных чертежей и роль `player_start`; `ShipStatsProvider` применяет `SpeedMath`, если есть ключ `speed`; механики `speed`, `cargo`, `tank`, `fuel`, `fuel.economy`, `aging`, `construction`; тик механик — `MechanicTurnPhase`; `PropertyFileStore` перечитывает файл по mtime.

**Заглушки/пробелы:**
- `POST /api/blueprints/install` пишет только `blueprintId`, `applied: false`; массы ячеек в слоты корабля не переводятся, TigerBeetle при установке не трогается.
- Пример `scanner` есть в `PropertyCatalog.Examples`, класса `IMechanic` с ключом `scanner` нет. Сканер корабля остаётся на `ScannerSpecContributor`.
- Без свойства `speed` полёт идёт старым `MassAndPropulsionContributor` и может остаться на 42. Плоские лабораторные ячейки роли `engine`/`hull` не задают, оси их не читают (`docs/trait_axes.md`).
- `ITurnPhase` регистрируется в `Program.cs` и нигде не вызывается (`ResolveOrderedTurnPhases` без потребителей).
- `BlueprintObjectStats` для объекта без массы всё ещё рисует скорость, щит, бак и расход из осей.

## Проверки

```
dotnet build
dotnet test                 # 333 на момент записи; на ветке postgres-ledger — 356 (включая PostgresLedgerServiceTests)
cd tests/ui && npm test     # 101 на момент записи
```

Индекс символов: `grep -P '^Имя\t' .tags`; пересборка:
`ctags -R --fields=+n --languages=C#,JavaScript --exclude=.git --exclude=node_modules --exclude=bin --exclude=obj -f .tags .`

Конструкторы: `http://localhost:5180` (`DOTNET_HOSTBUILDER__RELOADCONFIGONCHANGE=false ASPNETCORE_URLS=http://localhost:5180 dotnet run --project src/Izotope.Constructors --no-launch-profile`).

## Ближайшие шаги

`[Добавлено 2026-12-17]` Первым на этой ветке — MCP конструктора, план `Documents/plans/2026-12-17_12-42_mcp_constructor_for_small_llm.md`. Пункты ниже не отменяют эту задачу.

`[Устарело 2026-12-14]` Пункты про бак, трюм, топливо и рождение мира из чертежей сделаны. Очередь теперь такая:

1. `POST /api/blueprints/install` по-прежнему `applied: false`. Раскладка ячеек уже общая (`EntityCellPlacement`); установка на живой корабль этим методом ещё не переводит кванты.
2. Либо написать `IMechanic` для `scanner`, либо убрать пример, чтобы ключ без закона не выглядел готовым.
3. Не подключать новые законы к пустому `ITurnPhase`. Дверь — `ITurnMechanic`.
4. Кэш долей 58×58, если расчёт содержания станет узким местом.
