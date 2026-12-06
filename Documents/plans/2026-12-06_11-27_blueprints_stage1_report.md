# Отчёт по Этапу 1: Ядро чертежей, рекурсивных слотов и характеристик 58 веществ

**Дата и время:** 2026-12-06 11:27  
**План:** `Documents/plans/2026-12-06_11-22_blueprints_and_slots_integration_plan.md` (Этап 1).

---

## 1. Что реализовано (`src/Izotope.Core/Blueprints/`)

Соблюдены все архитектурные правила: **1 публичный тип на файл**, **≤ 200 строк**, **0 `float`/`double`/`decimal`**, **0 зависимостей от БД и Web**.

1. **Характеристики всех 58 веществ:**
   - `MaterialTraits.cs` — целочисленный вектор из 8 свойств (`Density`, `Conductivity`, `ThermalResistance`, `Shielding`, `EnergyOutput`, `QuantumFactor`, `BioCompatibility`, `DecayPower`, шкала `0..1000`).
   - `MaterialTraitRegistry.cs` — для Яруса 0 заданы 8 эталонных осей; для всех 50 составных веществ (Ярусы 1–3) свойства вычисляются детерминированно из точного состава прекурсоров (`RecipeRegistry.GetExactBatch`) с поддержкой точечных переопределений (`Override`).
2. **Модель чертежей и рекурсивных слотов:**
   - `SlotKind.cs` (`Material`, `Module`), `BlueprintSlotDef.cs`, `BlueprintDefinition.cs`, `BlueprintRegistry.cs` (базовые чертежи `bp_ship_starter`, `bp_hull_standard`, `bp_engine_protium`, `bp_scanner_modular`, `bp_tank_standard`, `bp_lifesupport_basic` + расширяемый `Register`).
   - `MaterialFill.cs`, `SlotNode.cs` (поддержка рекурсивных `Children` и опциональной ссылки `ChildEntityId` для съёмных модулей).
   - `StarterShipBlueprintFactory.cs` — канонический стартовый корабль на ровно `5 000 000` квантов (`3.5M Bullder + 1M Circuit + 0.5M Vita`), совпадающий с `genesis_config.json` и TigerBeetle.
3. **Валидация и сверка массы:**
   - `BlueprintValidator.cs` + `BlueprintValidationResult.cs` — проверка обязательных слотов, категорий, разрешённых веществ, диапазонов `[MinMass..MaxMass]`, лимита глубины `<= 4`, плюс `FlattenTotalMaterials(SlotNode)` для сверки с TigerBeetle.
4. **Конвейер расчёта ТТХ (`IEntityStatContributor`):**
   - `EntityComputedStats.cs`, `EntityComputedStatsBuilder.cs`, `IEntityStatContributor.cs`, `EntityStatsCalculator.cs`.
   - Реализованы 4 независимых контрибьютора:
     - `MassAndPropulsionContributor.cs` (масса, `MaxSpeed`, `ShieldRating`, `BioSupportRating`);
     - `TankCapacityContributor.cs` (`TankCapacity` от стенок бака и `Shielding`);
     - `ScannerSpecContributor.cs` (сборка `ScannerSpec` из материалов слота `scanner`);
     - `FuelEfficiencyContributor.cs` (экономия топлива от `ThermalResistance` термоизоляции двигателя).

---

## 2. Проверка

- `dotnet build` — 0 ошибок, 0 предупреждений.
- `dotnet test` — **117 / 117 тестов пройдено** (включая новые `BlueprintCoreTests` и архитектурные тесты `NoFloatDoubleDecimalTests`, `NoForbiddenReferencesTests`, `FeatureIsolationTests`).
- **Следующий шаг (Этап 2 + 3):** сериализация `SlotNode` в `world_entities.slots (JSONB)`, колонка `parent_entity_id`, таблица `turn_phase_log` и наполнение `slots` стартовых кораблей в `Izotope.Genesis`.
