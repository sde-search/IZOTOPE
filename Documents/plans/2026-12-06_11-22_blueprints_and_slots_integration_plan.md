> **Статус 2026-12-08.** История решения, не текущая очередь.
> Живой план: `Documents/plans/2026-12-08_19-39_constructors_then_laws.md`.
> Объект — экземпляр чертежа. Механика — закон по метке свойства, не класс корабля или планеты.

# Технический план интеграции системы чертежей, рекурсивных слотов и характеристик материалов

**Дата и время:** 2026-12-06 11:22  
**Основание:** `Documents/plans/2026-12-06_11-19_OPUS_architecture_and_blueprints_report.md`, `docs/substances.md`, `docs/crafts.md`, `AGENTS.md`.  
**Цель:** пошагово внедрить универсальную систему чертежей и рекурсивных слотов (без изменения фиксированного списка из 58 веществ и без ломки работающего сервера, TigerBeetle и тестов).

---

## 1. Архитектурные правила интеграции (не нарушать)

1. **Единый источник правды о массе — TigerBeetle:** `slots JSONB` в PostgreSQL описывает *структуру чертежа и распределение масс по слотам*, но любые мутации (сборка, замена модуля, разбор) сначала проходят в TigerBeetle через `TransferFlags.Linked` + `DeterministicTransferId`, и только потом обновляют `world_entities.slots`.
2. **Никаких `float`/`double`/`decimal` в `Izotope.Core`:** все характеристики материалов, массы слотов и итоговые ТТХ — строго `long` / `UInt128` (в промилле `0..1000` или `0..10_000`).
3. **1 публичный тип на файл, до 200 строк** (строго по `AGENTS.md`).
4. **Обратная совместимость:** сущности, у которых `slots` пока равен `'{}'` (старый мир до миграции), мягко фолбэчатся на дефолтные характеристики (`speed = 42`, `tank = 10_000`, `ScannerSpec.Basic`), чтобы сервер не ломался на существующей БД.

---

## 2. Форматы данных (Data-Driven JSON)

### 2.1. Характеристики 58 веществ (`src/Izotope.Core/Data/material_traits.json` или `src/Izotope.Server/Data/material_traits.json`)
Каждому `LedgerId` (`1..322`) задаётся целочисленный вектор свойств (`0..1000` промилле):

```json
{
  "201": { "density": 800, "conductivity": 150, "thermalResistance": 450, "shielding": 650, "energyOutput": 50,  "quantumFactor": 0,   "bioCompatibility": 100, "decayPower": 50 },
  "202": { "density": 350, "conductivity": 850, "thermalResistance": 300, "shielding": 300, "energyOutput": 250, "quantumFactor": 100, "bioCompatibility": 50,  "decayPower": 100 },
  "208": { "density": 400, "conductivity": 950, "thermalResistance": 700, "shielding": 400, "energyOutput": 650, "quantumFactor": 450, "bioCompatibility": 0,   "decayPower": 100 },
  "214": { "density": 300, "conductivity": 900, "thermalResistance": 500, "shielding": 550, "energyOutput": 200, "quantumFactor": 800, "bioCompatibility": 0,   "decayPower": 150 }
}
```

### 2.2. Определение чертежа (`Data/blueprints/*.json`)
Поддерживает **два вида слотов**: `material` (листовой слот вещества) и `module` (контейнерный слот для вложенного чертежа):

```json
{
  "blueprintId": "bp_ship_starter",
  "category": "Ship",
  "resultTemplate": "PlayerShip",
  "slots": [
    { "slotId": "hull",    "kind": "module", "acceptsCategory": "Hull",    "required": true },
    { "slotId": "engine",  "kind": "module", "acceptsCategory": "Engine",  "required": true },
    { "slotId": "scanner", "kind": "module", "acceptsCategory": "Scanner", "required": true },
    { "slotId": "tank",    "kind": "module", "acceptsCategory": "Tank",    "required": true },
    { "slotId": "utility", "kind": "module", "acceptsCategory": "Utility", "required": false }
  ]
}
```

Пример вложенного чертежа модуля (`bp_scanner_modular.json`):
```json
{
  "blueprintId": "bp_scanner_modular",
  "category": "Scanner",
  "resultTemplate": "ShipModule",
  "slots": [
    { "slotId": "logic",       "kind": "material", "allowedLedgers": [202, 104], "minMass": "50000",  "maxMass": "500000",  "required": true },
    { "slotId": "optics",      "kind": "material", "allowedLedgers": [214, 104], "minMass": "0",      "maxMass": "500000",  "required": false },
    { "slotId": "accelerator", "kind": "material", "allowedLedgers": [208, 112, 7, 8], "minMass": "0", "maxMass": "10000000", "required": false }
  ]
}
```

### 2.3. Живой экземпляр в `world_entities.slots` (`JSONB`)
Хранит рекурсивное дерево слотов (макс. глубина валидации = `4`, защита от бесконечной рекурсии):

```json
{
  "blueprintId": "bp_ship_starter",
  "children": {
    "hull": {
      "blueprintId": "bp_hull_standard",
      "materials": { "frame": { "ledgerId": 201, "mass": "3500000" } }
    },
    "scanner": {
      "blueprintId": "bp_scanner_modular",
      "materials": {
        "logic":  { "ledgerId": 202, "mass": "1000000" },
        "optics": { "ledgerId": 214, "mass": "50000" }
      }
    }
  }
}
```

*(Для съёмных модулей, которые можно снять в трюм или продать, дополнительно используется колонка `world_entities.parent_entity_id BIGINT NULL`, и в узле указывается `"childEntityId": 128001`.)*

---

## 3. Структура новых классов и файлов по проектам

### Этап 1. Чистое ядро (`src/Izotope.Core/Blueprints/`) — 0 зависимостей от БД
1. `MaterialTraits.cs` (`readonly record struct` — 8 целочисленных свойств).
2. `MaterialTraitRegistry.cs` (словарь `LedgerId → MaterialTraits`, загружается из JSON или встроенных констант).
3. `SlotKind.cs` (`enum`: `Material`, `Module`) и `BlueprintSlotDef.cs` (описание слота в чертеже).
4. `BlueprintDefinition.cs` + `BlueprintRegistry.cs` (реестр чертежей, валидация отсутствия циклов).
5. `SlotNode.cs` (рекурсивный узел живого экземпляра: `BlueprintId`, `Materials`, `Children`, `ChildEntityId`).
6. `BlueprintValidator.cs` — чистая проверка:
   - все обязательные слоты заполнены;
   - вещества разрешены `allowedLedgers` и попадают в `[minMass..maxMass]`;
   - глубина вложенности `<= 4`;
   - метод `FlattenTotalMaterials(SlotNode)` — рекурсивно суммирует все кванты по `LedgerId` для сверки с TigerBeetle!
7. `EntityComputedStats.cs` — агрегированные ТТХ сущности (`TotalMass`, `MaxSpeed`, `TankCapacity`, `ScannerSpec`, `FuelDeltaPermille`, `RefineryTier`, `ShieldRating`).
8. `IEntityStatContributor.cs` — интерфейс расширяемого контрибьютора:
   ```csharp
   public interface IEntityStatContributor
   {
       void Apply(SlotNode root, MaterialTraitRegistry traits, EntityComputedStatsBuilder stats);
   }
   ```
9. Реализации контрибьюторов (каждый в своём файле, ≤ 100 строк):
   - `MassAndPropulsionContributor.cs` (общая масса + тяга двигателя → `MaxSpeed`, убирает хардкод `42`).
   - `TankCapacityContributor.cs` (ёмкость бака от материалов слота `tank`, убирает хардкод `10_000`).
   - `ScannerSpecContributor.cs` (собирает `ScannerSpec` из материалов слота `scanner`, убирает `[STUB] ScannerSpec.Basic`).
   - `FuelModifierContributor.cs` (вклад изоляции/двигателя в `FuelDeltaPermille`).
10. `EntityStatsCalculator.cs` — обходит дерево слотов и прогоняет все `IEntityStatContributor`.

### Этап 2. Инфраструктура и БД (`src/Izotope.Infrastructure/`)
1. **Миграция схемы (`SchemaInitializer.cs`):**
   - `ALTER TABLE world_entities ADD COLUMN IF NOT EXISTS parent_entity_id BIGINT NULL;`
   - `CREATE INDEX IF NOT EXISTS idx_world_entities_parent ON world_entities (parent_entity_id) WHERE parent_entity_id IS NOT NULL;`
   - Таблица `turn_phase_log (turn BIGINT, phase_order INT, completed_at TIMESTAMPTZ, PRIMARY KEY (turn, phase_order))` для идемпотентности фаз тика при падении питания.
2. `WorldRepository.cs` — методы `UpdateSlotsAsync(long entityId, string slotsJson)` и `GetEntityWithSlotsAsync(long entityId)`.
3. `BlueprintSerializer.cs` — JSON-сериализация/десериализация `SlotNode` с `UInt128` строго как строки.

### Этап 3. Интеграция в `Izotope.Genesis`
- При генерации стартовых кораблей (`Starter #1001` и `AI-Agent #1002`) заполнять `SlotsJson` валидным деревом `bp_ship_starter` (корпус `Bullder`, логика/сканер `Circuit`, жизнеобеспечение `Vita`), строго совпадающим с их балансами в TigerBeetle!

### Этап 4. Интеграция в `Izotope.Server` (без ломки старых эндпоинтов)
1. **Авторегистрация `IEntityStatContributor`** из сборок при старте (`Program.cs`).
2. **Новый вертикальный срез `Features/Blueprints/`:**
   - `GET /api/blueprints` — каталог доступных чертежей и их слотов.
   - `GET /api/ship/blueprint` — дерево слотов текущего корабля + вычисленные `EntityComputedStats` (реальная скорость, ёмкость бака, `ScannerSpec`).
   - `POST /api/blueprints/install` (`Idempotency-Key`, Bearer) — установка/замена модуля или материала в слот корабля:
     1. Валидация чертежа и слота в `Izotope.Core` (`BlueprintValidator`).
     2. Расчёт разницы материалов (`added` vs `removed`).
     3. **Шаг TigerBeetle (первым!):** единый `TransferFlags.Linked` батч с `DeterministicTransferId("bp:install:{playerId}:{idem}")` (перевод нужных материалов из трюма/склада на сущность, возврат снятых обратно в трюм).
     4. **Шаг PostgreSQL (вторым!):** атомарное обновление `world_entities.slots`.
     5. Запись события в `player_events`.
3. **Замена хардкода в существующих фичах:**
   - `GlyphEndpoint` / `NavigationEndpoint`: брать `speed` из `EntityStatsCalculator` (фолбэк `42`, если `slots == "{}"`).
   - `FuelEndpoint` / `FuelTurnHandler`: брать `tankCapacity` и модификаторы расхода из `EntityStatsCalculator` (фолбэк `10_000`).
   - `SignalEndpoint`: брать `ScannerSpec` из `EntityStatsCalculator` (фолбэк `ScannerSpec.Basic`).

---

## 4. Как будет добавляться новый модуль в будущем (тест на расширяемость)

После завершения интеграции добавление, например, **Расщепителя** или **Клонилки** займёт 3 изолированных шага без правки ядра корабля:
1. Положить новый JSON-файл чертежа `Data/blueprints/bp_clone_vat.json`.
2. Добавить 1 класс `CloneVatStatContributor : IEntityStatContributor` (подхватится в DI автоматически).
3. Добавить 1 вертикальный срез `Features/Cloning/` и 1 фазу `CloneMaturationPhase : IServerTurnPhase` (подхватится в `TurnProcessor` автоматически).

---

## 5. План тестирования и проверки

1. **Юнит-тесты (`Izotope.Core.Tests/BlueprintTests.cs`):**
   - Проверка валидации обязательных слотов, границ `[minMass..maxMass]` и запрета циклов/глубины `> 4`.
   - Проверка инварианта `FlattenTotalMaterials(root) == sum(TigerBeetle балансов)` для стартового корабля.
   - Проверка `EntityStatsCalculator`: добавление `QuantumLens` / `Xenium` в слот сканера реально увеличивает `SignalSpeed` и дальность; утяжеление корпуса `ArmorPlate` снижает `MaxSpeed`; увеличение слота `Tank` увеличивает `TankCapacity`.
   - Архитектурные тесты `NoFloatDoubleDecimalTests` и `FeatureIsolationTests` остаются зелёными.
2. **Живой прогон:**
   - `dotnet build && dotnet test` → 0 ошибок.
   - Миграция живой БД (`parent_entity_id`, `turn_phase_log`), проверка `GET /api/blueprints`, `GET /api/ship/blueprint`, `POST /api/blueprints/install` с повторным `Idempotency-Key` и сверка баланса в TigerBeetle.
