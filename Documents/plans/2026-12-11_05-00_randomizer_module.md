# Модуль случайных значений: RandomSpec

**Дата:** 2026-12-11 05:00
**Ветка:** `feature/cursor-authoring-architecture-docs`
**Основание:** указание пользователя. Рандом нужен не только планетам: состав, свойства, механики, генезис.

## Модель

- `RandomSpec` — JSON-описание: правило + параметры.
  ```json
  { "rule": "range", "min": "100", "max": "500", "step": "10" }
  { "rule": "weighted", "values": [{ "value": "100", "weight": "1" }] }
  { "rule": "choice", "values": ["100", "200"] }
  ```
- `IRandomRule` — код правила (`Key`, схема параметров, `Roll(seed)`), целые числа.
- `IRandomizer.Roll(spec, seed)` — единая точка.
- Seed детерминированный: `Hash(worldSeed, entityId, blueprintId, fieldKey, slotId)`; один объект — одно значение.
- Результат фиксируется: состав — в `slots`, свойства — в `state`/разрешённых параметрах.

## Этап 1. Модуль

- Core: `RandomSpec`, `RandomRuleKind`/`IRandomRule`, `Randomizer`, `RandomSeed`, `RandomContext`.
- Правила `range`, `weighted`, `choice` (позже `spread`).
- Валидация: min ≤ max, step > 0, веса > 0, значения целые.
- Тесты: детерминизм, границы, шаг, веса, один seed → одно значение.

## Этап 2. Чертежи

- `BlueprintGraphNode.RandomMass` (JSON `randomMass`); `Mass` остаётся для фиксированной.
- Валидация: либо `Mass > 0`, либо валидный `RandomMass`.
- `CustomBlueprintJson` — round-trip.
- Genesis: для каждого экземпляра бросок веса по `RandomMass` (seed из entityId/blueprint/cell), затем точная раскладка целевой массы.
- Превью: `sampleMass` + `randomMass` в ячейках; 3 примера экземпляров по запросу.
- UI `blueprint-lab`: переключатель «фиксированная/случайная», правило, min/max/step, полоса, «ещё бросок».

## Этап 3. Свойства

- Числовой параметр механики может быть `RandomSpec` (JSON-строка).
- `PropertyRules.ValidateParameters`: принимает число или `RandomSpec`.
- Механики получают `IRandomizer`/seed в контексте; `Speed`, `Construction`, `Cargo` разрешают параметры через seed сущности.
- UI `property-lab`: у числового параметра — «случайно», поля диапазона, пример.
- Калькулятор скорости принимает seed/спеку.

## Этап 4. Стройка и карта

- `construction/plan` при случайной цели показывает конкретный бросок для заказа.
- Карта уже показывает фактический состав; добавить метку «варьируется» в карточке чертежа.

## Готово, когда

- Один чертёж планеты даёт разные составы у экземпляров.
- В конструкторе видно правило, диапазон и предпросмотр.
- Свойства с числовым параметром могут задавать диапазон.
- Тесты: `dotnet build`, `dotnet test`, `npm test`.

## Факт этапов 1–2 (2026-12-11)

- **Модуль:** `RandomSpec`/`RandomValue` + JSON-конвертер (range/weighted/choice), `IRandomRule`, `RandomRules`, `Randomizer`, `RandomSeed`, `RandomContext`. Целые числа, детерминированный seed, валидация диапазона/шага/весов.
- **Чертежи:** `BlueprintGraphNode.RandomMass` (JSON `randomMass`); валидация `Mass > 0` или валидный random (min/max/step/weights, max ≤ 10^30); round-trip; `ToDefinition` отдаёт min/max из spec; `ToSlotNode` для random берёт min.
- **Genesis:** `LabBlueprintCatalog.Compose/ComposeAligned` бросают массу ячейки по seed `(worldSeed, entityId, blueprintId, cellId)`, затем раскладывают целевую массу; один entity/seed стабилен, разные entity различаются.
- **Превью/API:** у ячейки `randomMass` и `sampleMass`; `GET /api/dev/blueprints/{id}/samples?count=3&seed=...` возвращает примеры (cells/totalMass/byLedger).
- **UI:** переключатель «случайная масса», правило, min/max/step или `значение:вес`, бейдж «разброс», кнопка «ещё бросок» через samples, сохранение `randomMass`.
- **Тесты:** 303 ядра, 81 UI. Этап 3 (свойства) не начат.

## Факт этапа 3 (2026-12-11)

- `IRandomizer`/`Randomizer.Default`, `RandomParameter.TryParse/ResolveNumber`; `PropertyRules.ValidateParameters` принимает Number как число или валидный `RandomSpec`.
- `MechanicContext`/`MechanicRuntimeContext`/`MechanicCommandContext` несут `Randomizer` и `Seed`; seed сущности — `entityId`, превью — от id чертежа.
- `SpeedSettings.From(..., random, seed)`, `ConstructionSettings.From(..., random, seed)`, `CargoCapacity` разрешают random-параметры; `ShipStatsProvider` и механики передают seed.
- `POST /api/dev/mechanics/speed/calc` принимает `seed` и random-параметры.
- UI `/property-lab.html`: у Number-параметра чекбокс «случайно», правило, диапазон/значения, пример и подсказка «У каждого экземпляра своё значение»; сохранение пишет JSON-строку. Превью чертежа показывает `parameterSamples` (диапазон) для random.
- Тесты: 307 ядра, 82 UI. Этап 4 не начат.
