> **Статус 2026-12-08.** История решения, не текущая очередь.
> Живой план: `Documents/plans/2026-12-08_19-39_constructors_then_laws.md`.
> Объект — экземпляр чертежа. Механика — закон по метке свойства, не класс корабля или планеты.

# План: исправление багов и точный учёт остатков в генераторе

## Цель
1. Исправить найденные баги в инфраструктуре, API и клиенте, не трогая текущие заглушки (`PrimordialMatter` в `PgWorldOverviewProvider`, `MiningHandler`).
2. Полностью убрать `double` и потерю остатков при синтезе и распределении массы в `Izotope.Core` и `Izotope.Genesis`, направляя все неделимые остатки в `EntropySink`.

## Изменяемые и создаваемые файлы
- `src/Izotope.Core/Simulation/SynthesisPlan.cs` — результат точного планирования синтеза (`ProducedAmount`, `RemainderAmount`, `PrecursorsToVault`, `PrecursorsToEntropy`).
- `src/Izotope.Core/Simulation/IntegerShareDistributor.cs` — целочисленное распределение массы по весам без `double` с возвратом точного остатка.
- `src/Izotope.Core/Simulation/RecipeRegistry.cs` — точная развёртка вложенных рецептов через `Gcd`/`Lcm` на `UInt128` и метод `PlanSynthesis`.
- `src/Izotope.Genesis/WorldGenerator.cs` — переход на целые доли и `PlanSynthesis`, перевод остатков в `EntropySink`, строгое равенство `vaultBacking == minted`.
- `src/Izotope.Genesis/Program.cs` — отображение `entropy` в сводке сверки баланса.
- `src/Izotope.Infrastructure/TigerBeetle/TigerBeetleLedgerService.cs` — фикс `GetBalancesAsync` (маппинг по `account.Id` вместо индекса массива).
- `src/Izotope.Server/Features/Turns/TurnEndpoint.cs` — проверка Bearer-авторизации (`AuthenticatedPlayer`) для `POST /api/admin/tick`.
- `src/Izotope.Server/wwwroot/app.js` — фикс `doTick` (`method: 'POST'`).
- `tests/Izotope.Core.Tests/RecipeSynthesisConservationTests.cs` — юнит-тесты сохранения массы с учётом энтропии на некруглых массах и вложенных рецептах.
