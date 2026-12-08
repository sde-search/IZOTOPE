> **Статус 2026-12-08.** История решения, не текущая очередь.
> Живой план: `Documents/plans/2026-12-08_19-39_constructors_then_laws.md`.
> Объект — экземпляр чертежа. Механика — закон по метке свойства, не класс корабля или планеты.

# План: Послойный генезис (58 веществ, 4 эпохи, целевой масштаб) + DEV-пометка тика

**Дата и время:** 2026-12-04 16:57  
**Основание:** `docs/substances.md`, `Documents/plans/layered_genesis_plan.md`, согласованная дорожная карта `Documents/plans/2026-12-04_roadmap_genesis_to_alpha.md`.

## Цели
1. Перевести `Izotope.Core`, `Izotope.Genesis` и служебный реестр `Izotope.Server` на полный реестр из **58 веществ в 4 ярусах** (`1..8`, `101..112`, `201..216`, `301..322`).
2. Реализовать честный 4-эпохный синтез (`BIG_BANG` → Ярус 0 → Ярус 1 → Ярус 2 → Ярус 3) с точным сохранением каждого кванта (`UInt128`, без `double`, остатки → `ENTROPY_SINK`, `FREE_SPACE` после 4 эпох равен 0).
3. Увеличить масштаб карты до целевого (`±5_000_000`, стократный рост звёзд), оптимизировать проверку дистанций при генерации координат и перевести создание счетов/переводов в TigerBeetle на чанкованные батчи (по 4000).
4. Обновить `/api/world/substances`, `/substances.html` (все 58 веществ + сводка по видам тел и сред) и `PgWorldOverviewProvider` (проверка баланса по всем 8 прекурсорам).
5. Пометить `/api/admin/tick` (`+1ч`/`+24ч`) как DEV-инструмент под флагом конфигурации `Simulation:AllowManualTick` (включён в dev, готов к отключению в боевом режиме).

## Создаваемые и изменяемые файлы
- `AGENTS.md` — зафиксировать правило именования файлов планов с датой и временем (`YYYY-MM-DD_HH-MM_<slug>.md`).
- `src/Izotope.Core/Constants/SubstanceLedgers.cs` — все 58 `LedgerId`, списки `AllPrecursors`, `Tier1`, `Tier2`, `Tier3`, `AllCompounds`, `AllSubstances`, `GetTier`.
- `src/Izotope.Core/Constants/SubstanceNames.cs` — имена всех 58 веществ.
- `src/Izotope.Core/Constants/SystemEntityIds.cs` — добавить системные счета сред Яруса 3 (`315..322`: астероиды, кометы, пыль, лом, аномалии).
- `src/Izotope.Core/Simulation/Tier1Recipes.cs` — 12 рецептов Яруса 1 (`101..112`).
- `src/Izotope.Core/Simulation/Tier2Recipes.cs` — 16 рецептов Яруса 2 (`201..216`).
- `src/Izotope.Core/Simulation/Tier3Recipes.cs` — 22 рецепта Яруса 3 (`301..322`).
- `src/Izotope.Core/Simulation/EntityCompositions.cs` — целочисленный состав тел (Ярус 3 для звёзд и планет; `Bullder`, `Circuit`, `Vita` для корабля) и привязка сред `315..322`.
- `src/Izotope.Core/Simulation/RecipeRegistry.cs` — объединение всех 50 рецептов из `Tier1Recipes`, `Tier2Recipes`, `Tier3Recipes`.
- `src/Izotope.Infrastructure/TigerBeetle/TigerBeetleLedgerService.cs` — чанкование по 4000 в `CreateAccountsBatchAsync`, `TransferBatchLinkedAsync` (при `linked: false`), новый `GetPostedBatchAsync`.
- `src/Izotope.Genesis/GenesisConfig.cs` — добавить `EnvironmentMasses` (массы сред `315..322`) и поддержку `"auto"` / точных бюджетов.
- `src/Izotope.Genesis/EntityCoordinateGenerator.cs` — оптимизация проверки минимальных дистанций (пространственный грид для звёзд и локальная проверка орбит для планет системы).
- `src/Izotope.Genesis/LayeredGenesisPlanner.cs` — чистый планировщик 4-эпохного синтеза (спрос по телам и средам, переходы 0→1→2→3, остатки в `EntropySink`, точные бюджеты).
- `src/Izotope.Genesis/WorldGenerator.cs` — выполнение 4 эпох батчами в TigerBeetle, открытие счетов сущностей только для реально присутствующих веществ.
- `src/Izotope.Genesis/Program.cs` — сверка закона сохранения по всем 4 ярусам (58 веществ) и вывод `Conservation check: PASS`.
- `src/Izotope.Genesis/Data/genesis_config.json` — карта `±5_000_000`, `maxStars: 20000`, массы сред `315..322`, бюджеты прекурсоров.
- `src/Izotope.Server/Features/WorldOverview/SubstanceLedgerEndpoint.cs`, `SubstanceLedgerRowDto.cs`, `SubstanceBodySummaryDto.cs`, `SubstanceLedgerResponse.cs`, `wwwroot/substances.js` — батчевое чтение 58 веществ + сводка масс по видам тел и сред.
- `src/Izotope.Server/Features/WorldOverview/PgWorldOverviewProvider.cs` — проверка сохранения по всем 8 прекурсорам.
- `src/Izotope.Server/Features/Turns/TurnEndpoint.cs`, `TurnOptions.cs`, `Program.cs`, `appsettings.json`, `appsettings.Development.json` — DEV-пометка и флаг `Simulation:AllowManualTick` для `/api/admin/tick`.
- `tests/Izotope.Core.Tests/RecipeSynthesisConservationTests.cs`, `GenesisWorldGeneratorTests.cs` — тесты на все 58 веществ, 4 эпохи и инвариант сохранения.

## Проверка
1. `dotnet build` и `dotnet test` (все тесты зелёные).
2. Очистка тестовых томов PostgreSQL + TigerBeetle (`docker compose down -v && docker compose up -d`).
3. Живой прогон `dotnet run --project src/Izotope.Genesis` → `Conservation check: PASS`.
4. Живой прогон `Izotope.Server` → проверка `/api/world/overview`, `/api/world/substances` (58 веществ + сводка по телам) и `/api/admin/tick`.
5. Коммит и пуш в `origin` и `local`.
