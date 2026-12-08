> **Статус 2026-12-08.** История решения, не текущая очередь.
> Живой план: `Documents/plans/2026-12-08_19-39_constructors_then_laws.md`.
> Объект — экземпляр чертежа. Механика — закон по метке свойства, не класс корабля или планеты.

# План: Чертежи Звезды и Планеты + Этапы 2 и 3 интеграции слотов

**Дата и время:** 2026-12-06 11:41  
**Основание:** `Documents/plans/2026-12-06_11-22_blueprints_and_slots_integration_plan.md`, `Documents/plans/2026-12-06_11-27_blueprints_stage1_report.md`, `AGENTS.md`.  
**Цель:** ввести базовые чертежи Звезды (`bp_star_basic`) и единый базовый чертёж Планеты (`bp_planet_basic`) со слоями-модулями (Ядро + Оболочка), реализовать сериализацию и миграцию БД (Этап 2) и перевести `Izotope.Genesis` на генерацию звёзд, планет и стартовых кораблей по чертежам (Этап 3).

---

## 1. Изменения по проектам

### 1.1. `src/Izotope.Core/Blueprints/` (чертежи небесных тел)
- **Создать `CelestialBlueprintCatalog.cs`** (1 публичный тип, ≤ 150 строк):
  - `bp_star_basic` (`Category = "Star"`, `ResultTemplate = "Star"`):
    - `core` (`StarCore` → `bp_star_core_basic`): `fusion` (`SolarCore 301`, обязательный), `remnant` (`DwarfAsh 304`, опциональный).
    - `shell` (`StarShell` → `bp_star_shell_basic`): `corona` (`CoronaPlasma 302`, обязательный), `crust` (`MagnetarCrust 303`, опциональный).
  - `bp_planet_basic` (`Category = "Planet"`, `ResultTemplate = "Planet"` — общий для `RockyPlanet` и `GasPlanet`):
    - `core` (`PlanetCore` → `bp_planet_core_basic`): `mantle` (`BasaltRegolith 305` / `DeepCoreSlurry 314`, обязательный), `veins` (`IronVeins 306` / `MetallicHydrogen 313`, опц.), `isotopes` (`RadShale 308`, опц.).
    - `shell` (`PlanetShell` → `bp_planet_shell_basic`): `surface` (`SilicateSand 307` / `CloudGas 311`, обязательный), `atmosphere` (`Permafrost 310` / `StormAmmonia 312`, опц.), `biosphere` (`FertileSilt 309`, опц.).
- **Обновить `BlueprintRegistry.cs`:** подключить `CelestialBlueprintCatalog.RegisterAll(reg)` в `CreateDefault()`.
- **Создать `CelestialBlueprintFactory.cs`** (1 публичный тип, ≤ 150 строк):
  - `CreateStar(IReadOnlyDictionary<LedgerId, UInt128> masses) -> SlotNode`
  - `CreatePlanet(IReadOnlyDictionary<LedgerId, UInt128> masses) -> SlotNode`
  - `CreateForTemplate(string templateName, IReadOnlyDictionary<LedgerId, UInt128> masses) -> SlotNode?`
  - Гарантия: `BlueprintValidator.FlattenTotalMaterials(node)` строго равен переданным фактическим массам из TigerBeetle.

### 1.2. `src/Izotope.Infrastructure/` (Этап 2: сериализация и БД)
- **Создать `src/Izotope.Infrastructure/Blueprints/BlueprintSerializer.cs`** (1 публичный тип, ≤ 150 строк):
  - `Serialize(SlotNode node) -> string` (компактный JSON без лишних пустых полей; `UInt128` строго как строки).
  - `Deserialize(string? json) -> SlotNode?` (мягко возвращает `null` для `"{}"` или пустой строки).
- **Обновить `src/Izotope.Infrastructure/Postgres/SchemaInitializer.cs`:**
  - `ALTER TABLE world_entities ADD COLUMN IF NOT EXISTS parent_entity_id BIGINT NULL;`
  - `CREATE INDEX IF NOT EXISTS idx_world_entities_parent ON world_entities (parent_entity_id) WHERE parent_entity_id IS NOT NULL;`
  - `CREATE TABLE IF NOT EXISTS turn_phase_log (turn BIGINT NOT NULL, phase_order INT NOT NULL, completed_at TIMESTAMPTZ NOT NULL DEFAULT NOW(), PRIMARY KEY (turn, phase_order));`
- **Обновить `src/Izotope.Infrastructure/Postgres/WorldEntityRecord.cs`:** добавить `public long? ParentEntityId { get; init; }`.
- **Обновить `src/Izotope.Infrastructure/Postgres/WorldRepository.cs`:**
  - `GetEntityWithSlotsAsync(long entityId, CancellationToken ct = default)`
  - `UpdateSlotsAsync(long entityId, string slotsJson, CancellationToken ct = default)`

### 1.3. `src/Izotope.Genesis/` (Этап 3: генерация по чертежам)
- **Создать `src/Izotope.Genesis/GenesisSlotPopulator.cs`** (1 публичный тип, ≤ 100 строк):
  - По `LayeredGenesisPlan` собирает фактические массы `Tier3Recipients` для каждой звезды и планеты, строит `SlotNode` через `CelestialBlueprintFactory` (и `StarterShipBlueprintFactory` для `PlayerShip`), валидирует через `BlueprintValidator.Validate`, сериализует через `BlueprintSerializer.Serialize` и возвращает список `WorldEntityRecord` с заполненным `SlotsJson`.
- **Обновить `src/Izotope.Genesis/WorldGenerator.cs`:**
  - Строит `LayeredGenesisPlan` один раз (до записи в БД), заполняет `SlotsJson` для всех звёзд, планет и стартовых кораблей через `GenesisSlotPopulator`, выполняет переводы в TigerBeetle (если передан `_ledger`) и пишет `all` с чертежами в PostgreSQL.

### 1.4. Тесты (`tests/Izotope.Core.Tests/`)
- **Создать `CelestialBlueprintTests.cs`:**
  - Валидация `bp_star_basic` и `bp_planet_basic` (для `RockyPlanet` и `GasPlanet`), в т.ч. по реальным составам `RegionalCompositionProfile` в ядре, рукаве, на окраине и в очагах.
  - Инвариант `FlattenTotalMaterials(node) == actualMasses` (закон сохранения квантов до 1 кванта).
  - Round-trip сериализация `BlueprintSerializer.Serialize` → `Deserialize` (с проверкой, что `UInt128` в JSON записаны как строки и `"{}"` возвращает `null`).
  - Проверка `GenesisSlotPopulator` на полном `LayeredGenesisPlanner.Build(...)`.

### 1.5. Проверка, живой прогон и документация
- `dotnet build` и `dotnet test` (все тесты зелёные).
- Живой прогон: `docker compose ps` → `dotnet run --project src/Izotope.Genesis` (`Conservation check: PASS`) → проверка заполненных `slots` в PostgreSQL → запуск `Izotope.Server` и `curl -s http://localhost:5174/api/world/overview` (`isWorldGenerated: true`, `isBalanced: true`) → остановка сервера.
- Актуализировать `AGENTS.md` и добавить отчёт по Этапам 2–3 в `Documents/plans/`.
- Коммит и пуш в `origin` и `local`.
