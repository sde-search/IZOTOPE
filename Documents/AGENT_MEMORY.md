# Память агента: текущее состояние IZOTOPE

**Обновлено:** 2026-12-09, ветка `feature/cursor-authoring-architecture-docs`.
**Назначение:** короткая карта, чтобы не перечитывать проект. Подробности — в `AGENTS.md`, `docs/`, `Documents/plans/`.

## Последние коммиты

- `41fd8b9` — свойство кормится содержанием ≥ 1% (доли, полезная масса, балласт).
- `7abf88a` — чертёж = ячейки с массой, плоский список, превью.
- `8f48ba5` — ctags-индекс C#+JS, `.tags` в `.gitignore`.
- Ранее: `dfd6ef4` (состав/использование в property-lab), `f01c337` (имена веществ), `b957dcb`/`ce4a468` (правила AGENTS).

## Незакоммичено (на момент записи)

- Модель **свойство = канал**: свободный ключ `Reader`, чистый лист, `PropertyCatalog.Examples`, `IPropertyConsumer`, `SpeedConsumer`, `ChannelOf`, `GET /api/dev/consumers`, seed/clear. Ждёт ревью/коммита. План: `Documents/plans/2026-12-09_20-00_property_channels.md`.
- `src/Izotope.Server/Data/game_properties.json` — пользовательские «Старение» и «Тест111», не коммитить без указания.

## Где что лежит

| Слой | Файлы | Ответственность |
|---|---|---|
| Core/Blueprints | `GameProperty`, `PropertyRules`, `PropertyValue`, `PropertyChannel`, `IPropertyConsumer`, `PropertyCatalog` | свойство-канал, покрытие, полезная масса |
| Core/Blueprints | `BlueprintGraphNode` (`UInt128 Mass`), `BlueprintGraphRules` (`Validate`, `ToSlotNode`), `BlueprintSerializer`, `SlotNode` | чертёж и экземпляр |
| Core/Simulation | `SubstanceComposition` (доли), `RecipeRegistry`, `Tier1/2/3Recipes`, `FuelPhysics`, `ScannerPhysics` | физика и рецепты |
| Core/Constants | `SubstanceNames` (дефолт + override), `SubstanceLedgers`, `UInt128StringJsonConverter` | реестр 58 и сериализация |
| Infrastructure | `CustomBlueprintJson`, `Postgres/*Repository`, `TigerBeetle/*` | хранение, леджер |
| Server/Features/Properties | `PropertyEndpoint`, `ConsumerEndpoint`, `Consumers/SpeedConsumer`, `PropertyConsumers` | каналы и потребители |
| Server/Features/Blueprints | `CustomBlueprintEndpoint`, `CustomBlueprintPayload`, `BlueprintEndpoint` (install) | чертежи, превью, установка |
| Server/Features/Materials | `MaterialTraitEndpoint`, `MaterialNameEndpoint`, `RecipeEndpoint` | traits, имена, рецепты |
| Server/Services | `PropertyFileStore`, `SubstanceNameFileStore`, `LabBlueprintFileStore`, `ShipStatsProvider` | файлы данных и ТТХ |
| wwwroot | `property-lab.*`, `property-lab-composition.js`, `blueprint-lab.*`, `material-lab.*`, `map.*` | конструкторы и карта |
| Данные | `Data/material_traits.json`, `recipe_overrides.json`, `game_properties.json`, `lab_blueprints.json`, `substance_names.json` | правки автора |
| Тесты | `tests/Izotope.Core.Tests`, `tests/ui` (jsdom, `npm test`) | ядро и поведение UI |

## Текущие правила механик

- Вещество в ячейке: `Label + LedgerId + UInt128 Mass` (в JSON строкой). Все ячейки обязательны, `0 < Mass ≤ 10^30`.
- Чертёж — плоский список; `Links` читаются и игнорируются.
- Свойство = канал: `Id + Title + Substances + Reader`. Ключ свободный `^[a-z0-9_.-]{1,40}$` или пусто.
- Ячейка кормит свойство, если вещество содержит цель с долей ≥ 1% (`SharePermille ≥ 10`, шкала 1000).
- Полезная масса = `Σ масса × доля / 1000`; остаток — балласт, входит в общую массу.
- `CellShare` — максимум доли по веществам свойства (не сумма).
- Потребители: `speed` (`42 × efficiency / 1000`, кламп 1..420). Другие — по мере написания.
- Имена веществ: `T{tier}_{slug}{NN}`, правится хвост после `T{n}_`, файл `Data/substance_names.json`.

## Что работает / что заглушка

**Работает:** конструкторы веществ/свойств/чертежей на 5180; состав и «где используется»; ручные имена; доли и покрытие; превью чертежа (масса, щит, жизнеобеспечение, каналы); файл перечитывается по mtime.

**Заглушки/пробелы:**
- `POST /api/blueprints/install` пишет только `blueprintId`, `applied: false`; массы ячеек не материализуются, переводов в TigerBeetle нет.
- Канал `speed` считается в превью, в полёте не применяется.
- Статы по ролям `engine`/`tank`/`scanner`/`hull` — легаси; плоские ячейки их не задают, скорость в старом расчёте = 42.
- Мир рождается из шаблонов (`EntityCoordinateGenerator`, `GenesisSlotPopulator`); `CelestialBlueprintCatalog` — второй реестр, лаборатория его не правит.
- `PropertyFileStore` читает файл при старте; игровой сервер видит новые свойства после рестарта.
- `CustomBlueprintEndpoint` > 200 строк, серверный payload без тестов.

## Проверки

```
dotnet build
dotnet test                 # 205 на момент записи
cd tests/ui && npm test     # 52 на момент записи
```

Индекс символов: `grep -P '^Имя\t' .tags`; пересборка:
`ctags -R --fields=+n --languages=C#,JavaScript --exclude=.git --exclude=node_modules --exclude=bin --exclude=obj -f .tags .`

Конструкторы: `http://localhost:5180` (`DOTNET_HOSTBUILDER__RELOADCONFIGONCHANGE=false ASPNETCORE_URLS=http://localhost:5180 dotnet run --project src/Izotope.Constructors --no-launch-profile`).

## Ближайшие шаги

1. Закоммитить каналы после ревью.
2. Закон/потребитель `speed` для живого объекта — после материализации ячеек (постройка с `TransferFlags.Linked` и сверкой с TigerBeetle).
3. По одному потребители `tank`, `scanner`, `cargo`, `shield`, `bio` — тот же механизм, без хардкода в конструкторе.
4. Свести `CelestialBlueprintCatalog` и лабораторные чертежи; рождение мира из чертежей.
