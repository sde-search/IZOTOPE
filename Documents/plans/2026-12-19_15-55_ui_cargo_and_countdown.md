# Трюм на мостике и отсчёт до конца стройки в днях/часах/минутах/секундах

Дата: 2026-12-19 15:55. Ветка `feature/cursor-postgres-ledger`. Мир test.

## Что просил оператор
- В интерфейсе не видно, что лежит в трюме — добавить отдельный блок со списком веществ и количеств.
- Отсчёт до окончания строительства/производства должен идти в днях, часах, минутах и секундах.
- После изменений снова пересобрать мир test и положить ресурсы для строительства бурового корабля (`bp_lab_n_9da9fd0a`).

## UI
1. **Мостик (`index.html` + `cockpit.js` + `cockpit.css`)**
   - Панель `04 // Топливо` — только бак/расход/сбор/шлак, без строки «Трюм».
   - Отдельная панель `05 // Трюм` с `#cargoBlock`: занято `used / capacity` и список `lines[]` из `GET /api/ship/cargo` (иконка `substanceIconImg`, имя, количество), пусто — «Трюм пуст.», нет данных — «Нет данных о трюме.».
   - Нумерация нижних панелей: журнал `06`, производство `07`.
   - `renderCargo()` вызывается из `loadCockpit()` независимо от наличия топлива.
2. **Формат длительности (`ui-components.js`)**
   - `formatDuration(seconds)` → `N д N ч N мин N с` (целые неотрицательные секунды, floor).
3. **Производство (`craft.js`)**
   - Строка «Осталось» рисуется в `#craftRemaining` и обновляется раз в секунду через `formatDuration`.
   - Дедлайн привязан к `window._clockState.nextMs` (`app.js`), если часы доступны, иначе `remainingHours × 3600`; ключ заказа (`blueprintId|progress|remainingHours|blocked`) сохраняет дедлайн между перерисовками, при смене прогресса/часов пересчитывается. Заблокированный заказ показывает статическую оценку.
4. **Стройка (`construction.js` + `construction.html`)**
   - Сервер `GET /api/mechanics/construction/status`: `tickUnit` в ответе; у заказа `remainingTicks` (ceil(`remainingMass / step`), step считается как в `ConstructionTick` с КПД `construction.speed`/`construction.slow`).
   - `ConstructionStatusOrder.RemainingTicks`, `ConstructionStatusResponse.TickUnit`; `ConstructionStatusService.Build` принимает `tickUnit` и `step`.
   - `construction.js` рисует у каждого заказа `до окончания: N д N ч N мин N с` и обновляет раз в секунду; `hour` = 3600 с, `day` = 86400 с.
   - `formatDuration` подключён через существующий `ui-components.js`.

## Файлы
- `src/Izotope.Server/wwwroot/ui-components.js`, `cockpit.js`, `cockpit.css`, `craft.js`, `construction.js`
- `src/Izotope.Server/Features/Mechanics/Construction/ConstructionStatusOrder.cs`, `ConstructionStatusResponse.cs`, `ConstructionStatusService.cs`, `ConstructionEndpoints.cs`
- тесты: `tests/ui/harness.js`, `tests/ui/cockpit.test.js` (новый), `tests/ui/craft.test.js`, `tests/ui/construction.test.js`, `tests/ui/ui-contract.test.js`, `tests/Izotope.Core.Tests/ConstructionPlanTests.cs`

## Проверка
- `dotnet build`, `dotnet test` (587), `cd tests/ui && npm test` (129).
- Cache-busting изменённой статики: `index.html` и `construction.html` с `?v=20261219-cargo`.
- `UInt128`-строки трюма в JS не проходят `Number()`; `step == 0` в стройке → `remainingTicks: ""`, UI `—`.
- Commit/push в `origin` и `local` → Deploy test; затем `POST /api/admin/world/test/regenerate` (`confirm = REGENERATE`) — свежий мир с грузом 101/107/110/206/208 по 100, 301/321/322 по 1000, 315×2000.
- Live test 7778: `/api/ship/cargo` отдаёт состав; `/api/mechanics/construction/status` — `tickUnit`/`remainingTicks`; проверить static `/` отдаёт новую разметку/скрипты.
- `Data/*.json` не коммитить; prod не трогать.

## Live-проверка (`2026-12-19`, `bec7fa8`)
- Deploy test прошёл, `izotope-world-regen@test` (`success`, Genesis PASS, `isWorldGenerated: true`, `isBalanced: true`), все 4 сервиса active; ключ test новый.
- `/api/ship/cargo`: `used 5400` из `50000`, строки 107/110/206/208 по 100, 301/321/322 по 1000, 315×2000; `101×100` — в баке (топливо 40750).
- `craft/plan` и `construction/plan` для `bp_lab_n_9da9fd0a`: `canCraft/canBuild: true`, все позиции `enough: true`.
- `construction/status`: `tickUnit: "hour"`, `orders: []`, `queue 0/3`.
- Статика 7778: `/` содержит `?v=20261219-cargo` у `cockpit.css`, `ui-components.js`, `craft.js`, `cockpit.js`; `/cockpit.js` — `05 // Трюм`, `renderCargo`; `/ui-components.js` — `formatDuration`; `/construction.js` — `order-countdown`, `tickUnit`; `/construction.html` — `?v=20261219-cargo`, `.order-countdown`.
