# Память агента: текущее состояние IZOTOPE

**Обновлено:** 2026-12-10, ветка `feature/cursor-authoring-architecture-docs`.
**Назначение:** короткая карта, чтобы не перечитывать проект. Подробности — в `AGENTS.md`, `docs/`, `Documents/plans/`.

## Последние коммиты

- `1d8c348` — свойство = канал: свободный ключ, чистый лист, `IPropertyConsumer`, `SpeedConsumer`, `ChannelOf`, consumers/seed/clear.
- `41fd8b9` — свойство кормится содержанием ≥ 1% (доли, полезная масса, балласт).
- `7abf88a` — чертёж = ячейки с массой, плоский список, превью.
- `8f48ba5` — ctags-индекс C#+JS, `.tags` в `.gitignore`.
- Ранее: `dfd6ef4` (состав/использование в property-lab), `f01c337` (имена веществ), `b957dcb`/`ce4a468` (правила AGENTS).

## Рабочее дерево

- `src/Izotope.Server/Data/game_properties.json` — пользовательские «Старение» и «Тест111», не коммитить без указания.

## Где что лежит

| Слой | Файлы | Ответственность |
|---|---|---|
| Core/Blueprints | `GameProperty` (+`Description`), `PropertyRules`, `PropertyValue`, `PropertyChannel`, `MechanicContext`, `MechanicResult`, `MechanicParameter`, `PropertyCatalog` | свойство-канал, покрытие, превью |
| Core/Mechanics | `IMechanic`, `IStatefulMechanic`, `ITurnMechanic`, `ICommandMechanic`, `CommandField`, `MechanicRuntimeContext`, `MechanicCommandContext`, `MechanicEffect` + 5 эффектов, `IWorldView` | контракты подключаемых механик |
| Core/Blueprints | `BlueprintGraphNode` (`UInt128 Mass`), `BlueprintGraphRules` (`Validate`, `ToSlotNode`), `BlueprintSerializer`, `SlotNode` | чертёж и экземпляр |
| Core/Simulation | `SubstanceComposition` (доли), `RecipeRegistry`, `Tier1/2/3Recipes`, `IntegerShareDistributor`, `GenesisSynthesisPlanner`-входы | физика и рецепты |
| Core/Constants | `SubstanceNames` (дефолт + override), `SubstanceLedgers`, `UInt128StringJsonConverter` | реестр 58 и сериализация |
| Genesis | `GenesisComposition`, `GenesisSynthesisPlanner`, `GenesisSlotPopulator`, `GenesisSpawner`, `LabBlueprintCatalog` | составы, spawn, общий план, слоты |
| Infrastructure | `CustomBlueprintJson`, `Postgres/*Repository` (+`WorldEventRepository`, `MechanicRecordRepository`), `TigerBeetle/*` | хранение, леджер |
| Infrastructure/Mechanics | `IEffectHandler`, `EffectExecutor`, `EffectContext`, 5 обработчиков эффектов | атомарное применение эффектов |
| Server/Features/Properties | `PropertyEndpoint`, `MechanicEndpoint`, `Mechanics/SpeedMechanic` | каналы и параметры |
| Server/Services | `MechanicRegistry`, `PropertyMechanics` (обёртка превью), `PropertyFileStore`, `WorldView`, `MechanicContextBuilder` | механики, файл свойств, мир |
| Server/Features/Blueprints | `CustomBlueprintEndpoint`, `CustomBlueprintPayload`, `BlueprintEndpoint` (install) | чертежи, превью, установка |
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
- Ячейка кормит свойство, если вещество содержит цель с долей ≥ 1% (`SharePermille ≥ 10`, шкала 1000).
- Полезная масса = `Σ масса × доля / 1000`; остаток — балласт, входит в общую массу.
- `CellShare` — максимум доли по веществам свойства (не сумма).
- Свойство хранит параметры механики (`params`); `PropertyRules` проверяет имена `^[a-z0-9_]{1,32}$`, значения ≤64 и схему.
- Механика: `speed` (`base=42`, `min=1`, `max=420`, `base × efficiency / 1000`, кламп, 0 без покрытия; `base≥0`, `min≥0`, `max≥min`). Другие — по мере написания.
- Все свойства одного ключа обязаны иметь одинаковые эффективные `params`; иначе `400`. `MechanicRegistry` и `PropertyMechanics` (обёртка) лежат в `Server/Services`.
- Механика может быть `IStatefulMechanic` (состояние JSONB в `world_entities.state` по ключу), `ITurnMechanic` (`OnTick` на тике, `MechanicTurnPhase`, `Order=400`) и `ICommandMechanic` (`CommandSchema`, `POST /api/mechanics/{key}/execute`).
- Механика только возвращает `MechanicEffect` (`Transfer/SetState/DeleteEntity/EmitEvent/CreatePlayer`); мир меняет `EffectExecutor` + обработчики, переводы `TransferFlags.Linked`, при ошибке — откат применённого.
- События механик идут в `world_events` (не `player_events`); приватные данные — `mechanic_records` (`IMechanicRecordStore`).
- `GameProperty.Description` (≤1000) — напоминание автору, в расчётах не участвует; правится в `/property-lab.html`, видно в `/blueprint-lab.html`.
- Имена веществ: `T{tier}_{slug}{NN}`, правится хвост после `T{n}_`, файл `Data/substance_names.json`.

## Что работает / что заглушка

**Работает:** конструкторы веществ/свойств/чертежей на 5180; состав и «где используется»; ручные имена; доли и покрытие; превью чертежа (масса, щит, жизнеобеспечение, каналы); генезис из `GenesisComposition`/`GenesisSynthesisPlanner` (звёзды и планеты по lab-чертежам); файл перечитывается по mtime.

**Заглушки/пробелы:**
- `POST /api/blueprints/install` пишет только `blueprintId`, `applied: false`; массы ячеек не материализуются, переводов в TigerBeetle нет.
- Механики считаются в превью; каркас тика и команд готов (`MechanicTurnPhase`, `POST /api/mechanics/{key}/execute`), но конкретных механик, кроме `speed`, нет; командных механик нет — `execute` отдаёт `404`.
- Статы по ролям `engine`/`tank`/`scanner`/`hull` — легаси; плоские ячейки их не задают, скорость в старом расчёте = 42.
- Координаты тел даёт `EntityCoordinateGenerator`; звёзды/планеты с lab-чертежом получают слоты из `MintToEntity`, остальные — старый `CelestialBlueprintCatalog`.
- `PropertyFileStore` читает файл при старте; игровой сервер видит новые свойства после рестарта.
- Серверный payload без тестов; `CustomBlueprintPayload`/`CustomBlueprintPropertyPayload` разделены.

## Проверки

```
dotnet build
dotnet test                 # 236 на момент записи
cd tests/ui && npm test     # 58 на момент записи
```

Индекс символов: `grep -P '^Имя\t' .tags`; пересборка:
`ctags -R --fields=+n --languages=C#,JavaScript --exclude=.git --exclude=node_modules --exclude=bin --exclude=obj -f .tags .`

Конструкторы: `http://localhost:5180` (`DOTNET_HOSTBUILDER__RELOADCONFIGONCHANGE=false ASPNETCORE_URLS=http://localhost:5180 dotnet run --project src/Izotope.Constructors --no-launch-profile`).

## Ближайшие шаги

1. Материализовать ячейки чертежа в TigerBeetle (`TransferFlags.Linked`, сверка сумм) — тогда канал заработает в полёте.
2. Механики `tank`, `scanner`, `cargo`, `shield`, `bio` — тот же контракт `IMechanic` (+`ITurnMechanic`/`ICommandMechanic` при необходимости).
3. Свести `CelestialBlueprintCatalog` и лабораторные чертежи; рождение мира из чертежей.
4. Кэш долей 58×58 и тесты серверного payload (P2 из ревью).
