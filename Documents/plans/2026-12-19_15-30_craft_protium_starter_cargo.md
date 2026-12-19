# Протий в производстве и запас стартового груза

Дата: 2026-12-19 15:30. Ветка `feature/cursor-postgres-ledger`. Мир test.

## Что случилось
- На test-мире в блоке «Производство» чертёж `bp_lab_n_9da9fd0a` («T3 Буровой корабль») показывает
  `T1_Protium 10 / 0 нет`, `T1_compound06 10 / 0 нет`, `T1_Catalyst 10 / 0 нет`.
- Первые 107×10, 110×10 и 101×10 израсходовал живой прогон `86a5d31`: `construction` построил
  корабль `34062` из трюма `33720` (100 квант). Это не ошибка списания, но запас был ровно на 1 корабль.
- В коде две ошибки учёта протия для `craft`:
  1. `CraftCargo.FreeCargo` вычитает весь свободный протий как топливный резерв, поэтому
     `T1_Protium` недоступен как материал свойства/чертежа даже при наличии свободного остатка.
  2. `CraftCargo.FuelAvailable` для корабля берёт только свободный протий (баланс минус
     установленная ячейка бака) вместо общего баланса, которым реально жжёт `FuelTurnHandler`;
     после escrow протия топливо показывается `0` при полном баке `40 650`.
- `ConstructionCommand`/план стройки проверяют полный баланс, а не свободный трюм: при нехватке
  груза стройка могла бы списать установленные ячейки корпуса.

## Решение
1. `CraftCargo.FreeCargo`: доступно к трате = `баланс − установленные ячейки` для всех веществ,
   включая протий (резерв бака остаётся только в расчёте свободного объёма трюма `FreeSpace`).
2. `CraftCargo.FuelAvailable`: для корабля — общий баланс `fuel_substance` (как `FuelTurnHandler`
   и `GET /api/ship/fuel`), для базы/планеты — свободный трюм.
3. Стройка: `ConstructionCommand` и план `/api/mechanics/construction/plan` считают доступным
   свободный остаток (баланс − установленные ячейки плательщика).
4. `genesis_config.json`: стартовый груз `playerShip.cargo` — с запасом на 10 буровых кораблей:
   `101`, `107`, `110`, `206`, `208` — по `100`; `301`, `321`, `322` — по `1000`; `315` — `2000`
   (все кратны партиям рецептов, сумма 5500 из ёмкости трюма 50000).

## Файлы
- `src/Izotope.Server/Features/Mechanics/Craft/CraftCargo.cs`
- `src/Izotope.Server/Features/Mechanics/Construction/ConstructionCommand.cs`
- `src/Izotope.Server/Features/Mechanics/Construction/ConstructionEndpoints.cs`
- `src/Izotope.Genesis/Data/genesis_config.json`
- тесты: `tests/Izotope.Core.Tests/CraftMechanicTests.cs`, `ConstructionMechanicTests.cs`

## Проверка
- `dotnet build`, `dotnet test`, `cd tests/ui && npm test`.
- Deploy test, пересборка мира test через админку (`POST /api/admin/world/test/regenerate`,
  `confirm = REGENERATE`), затем `GET /api/mechanics/craft/plan` для `bp_lab_n_9da9fd0a`:
  все позиции `enough: true`, топливо `enough: true`.
- Живой заказ `craft.t3` (по желанию, с последующей чистой пересборкой мира): прогресс и
  завершение, списание топлива, новый корабль с составом из escrow.
- `Data/*.json` не коммитить; prod не трогать.

## Live-проверка (`2026-12-19`)
- Деплой test `ce2ca40` (7778/5181), затем пересборка мира test через
  `POST /api/admin/world/test/regenerate` (`confirm = REGENERATE`): `admin_job` `success`, Genesis PASS,
  `isWorldGenerated: true`, `isBalanced: true`, все 4 сервиса active, корабль игрока 1001 — `33720`.
- `GET /api/ship/cargo`: 107/110/206/208 по 100, 301/321/322 по 1000, 315×2000, `used 5400` из `50000`
  (101×100 — в баке/топливе, не в строках трюма).
- `GET /api/mechanics/craft/plan?blueprintId=bp_lab_n_9da9fd0a`: `canCraft: true`, все 9 позиций
  `enough: true` (включая `T1_Protium 10/100`), `fuel.available 40750 ≥ 4`, `reasons: []`.
- `GET /api/mechanics/construction/plan` для того же чертежа: `canBuild: true`, все позиции `enough: true`.
- `GET /api/mechanics`: 13 ключей, включая `mining.t1-t3`/`craft.t1-t3`; `craft/status` — `order: null`.
- Сам заказ `craft.t3` в живом мире не запускался, чтобы не расходовать свежий стартовый груз;
  запуск/тик проверены юнит-тестами. Ключ test после Genesis — новый (`/opt/izotope/test/.api_key`).
