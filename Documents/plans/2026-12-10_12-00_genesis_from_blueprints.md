# Генезис из лабораторных чертежей: обобщённый конвейер

**Дата:** 2026-12-10 12:00 (обновлено после отказа от ярусной привязки)
**Ветка:** `feature/cursor-authoring-architecture-docs`
**Основание:** указание пользователя. Мир должен рождаться по чертежам «Звезда» и «Планета» из конструктора, но планировщик не знает типов сущностей и работает с любыми составами.

## Вход

`src/Izotope.Server/Data/lab_blueprints.json`:

- `bp_lab_n_ea6008e0` «Звезда», категория `Star`, ячейки: `2 × 1`;
- `bp_lab_n_69667b35` «Планета», категория `Planet`, ячейки: `2 × 1`, `101 × 5`, `312 × 2`.

Массы шаблонов из `genesis_config.json`: `Star 2×10^18`, `RockyPlanet 1.7×10^17`, `GasPlanet 3.5×10^17`.

## Решение

1. **Каталог чертежей в Genesis.** `LabBlueprintCatalog` читает `lab_blueprints.json` (путь из `IZOTOPE_LAB_BLUEPRINTS`, иначе `src/Izotope.Server/Data/lab_blueprints.json` от корня репозитория), парсит `StoredCustomBlueprint`/`graphJson`, берёт первый валидный `Star` и `Planet`.
2. **Состав тела.** `GenesisComposition.Build` строит `entityId → (LedgerId → UInt128)`:
   - для `Star`/`Planet` с лабораторным чертежом массы ячеек масштабируются на массу шаблона через `IntegerShareDistributor.DistributeExact`;
   - иначе берётся прежний шаблонный (`EntityCompositions`) или региональный состав.
   Тип сущности дальше нигде не участвует.
3. **Обобщённый план.** `GenesisSynthesisPlanner` получает список `(EntityId, Composition)` + среды в том же виде. Глубина вещества вычисляется из рецептов: `Depth(sub) = 0`, если рецепта нет, иначе `1 + max(Depth(inputs))`. Никаких ручных ярусов и проверок `TemplateName`.
4. **Обработка снизу вверх.** Для каждой глубины агрегируется спрос, `RecipeRegistry.PlanSynthesis` даёт точную партию, остаток уходит в `Entropy`, входы добавляются в `ToVault`/спрос следующей глубины. Поля плана:
   - `Emission` — эмиссия веществ глубины 0;
   - `ToVault` — что нужно в сейф для синтеза;
   - `MintToFreeSpace` — промежуточные вещества;
   - `MintToEntity` — итоговые доли по сущностям;
   - `Entropy` — остатки.
5. **Переводы.** `WorldGenerator` выполняет: `BIG_BANG → FREE_SPACE` по `Emission`, `MINT → FREE_SPACE` по `MintToFreeSpace`, `FREE_SPACE → VAULT` по `ToVault`, `MINT → entity` по `MintToEntity` (для глубины 0 источник — `FREE_SPACE`), `FREE_SPACE → ENTROPY_SINK` по `Entropy`. Порядок переводов не знает типов сущностей.
6. **Слоты.** `GenesisSlotPopulator` для тел с чертежом собирает `SlotNode` из `MintToEntity`: для каждого `LedgerId` сумма раскладывается по ячейкам этого вещества пропорционально весам (`DistributeExactParts`, `n{cell.Id}`). Проверка `FlattenTotalMaterials == MintToEntity`. Для тел без чертежа — прежний `CelestialBlueprintFactory`.
7. **Совместимость.** Стартовый корабль, среды и `CelestialBlueprintCatalog` для тел без lab-чертежа остаются. Стартовый протий входит в состав корабля и проходит тот же конвейер.

## Ограничения

- Свойства чертежа в `world_entities.slots` не пишутся: `SlotNode` их не хранит. Их применение в мире — отдельный шаг.
- `GenesisSlotPopulator` не валидирует lab-id через `BlueprintRegistry`; проверяется сумма масс.

## Проверка

1. `dotnet build`, `dotnet test`.
2. `docker compose ps` — PostgreSQL и TigerBeetle подняты.
3. `dotnet run --project src/Izotope.Genesis`:
   - генерация без ошибок,
   - `Conservation check: PASS`,
   - счётчики звёзд/планет совпадают с конфигом.
4. SQL: у звезды слоты содержат вещество 2, у планеты — 2/101/312; сумма масс по телу равна `MintToEntity`.
5. `Izotope.Server` + `/api/world/overview` → `isBalanced: true`; `/api/world/map` и `/map.html` показывают тела.

## Откат

Коммит до изменений фиксируется; при провале — `git reset --hard` на него и повторная генерация старого мира.

## Тесты

- `DistributeExactParts` по весам ячеек: сумма == масса.
- Произвольный состав (T0+T1+T3) проходит общий конвейер; `MintToEntity` = состав минус остатки в энтропию.
- `GenesisSlotPopulator` для lab-чертежа: слоты совпадают с `MintToEntity` по каждому `LedgerId`.
- Старый шаблонный мир строится тем же планировщиком, суммы по глубинам сходятся.
