# Скорость в UI и компоненты для Unity

**Дата:** 2026-12-11 02:00
**Ветка:** `feature/cursor-authoring-architecture-docs`
**Основание:** указание пользователя. Скорость видна в UI; компоненты (кнопки, иконки, статы) — по общему контракту, пригодному для Unity.

## API

1. `GET /api/glyphs/self` и `GET /api/navigation/status` дополняются:
   - `maxSpeed` — скорость из свойства (или фолбэк 42);
   - `speedUnit` — `"ед./ч"`;
   - `speedIcon` — `"speed"`;
   - `headingDeg`, `inTransit`, `remainingHours` уже есть/добавить.
2. Контракт для любых клиентов: `docs/ui_contract.md` —
   - эндпоинты и поля;
   - ключи иконок (`speed`, `fuel`, `cargo`, `course`, `heading`, `scan`, `antenna`, `turn`, `build`);
   - единицы (`ед./ч`), углы `0–359°`, точность `1°`;
   - правила кнопок: `data-action`, `data-icon`, `disabled`.
3. Иконки — по ключу; Unity маппит ключ на свой спрайт, веб — на SVG.

## Веб-компоненты

Новый `ui-components.js` + `ui-components.css`:
- `UI_ICONS` — SVG по ключам;
- `uiIcon(name, size)` → `<span class="ui-icon" data-icon="name">…</span>`;
- `uiStat({ icon, label, value, unit, hint, tone })` → карточка стата;
- `uiButton({ action, icon, label, title, disabled, primary })` → кнопка с иконкой;
- классы `.ui-stat`, `.ui-icon`, `.ui-btn`, `.ui-unit`.

Подключить на `index.html` (мостик) и `/construction.html`.

## Мостик

- В баннер добавить «Скорость: N ед./ч».
- В панель «Статус и сектор» — `uiStat` скорости:
  - иконка `speed`, подпись «Максимальная скорость», значение `maxSpeed`, единица `ед./ч`,
  - подсказка: «Любое направление 0–359°, точность 1°. Скорость от угла не зависит.»
- Кнопки «Лететь», «По азимуту», «Сканер» — с иконками (`course`, `heading`, `scan`) и классами `ui-btn`.
- Значение всегда видно, не только в полёте.

## Тесты

- Сервер: `glyphs/self` и `navigation/status` содержат `maxSpeed/speedUnit/speedIcon`.
- UI: мостик показывает скорость с единицей и иконкой; кнопки имеют иконки/`data-action`.
- `ui-components` рендерит стат/кнопку/иконку.
- Прежние 286 ядра/73 UI не ломать.

## Документация

- `docs/ui_contract.md` (эндпоинты, поля, иконки, единицы, кнопки, Unity).
- `AGENTS.md`, `tech_doc`, `AGENT_MEMORY`.

## Готово, когда

- На мостике видна скорость в ед./ч с иконкой и подсказкой.
- API отдаёт maxSpeed/unit/icon.
- Компоненты переиспользуемы, контракт описан.
- `dotnet build`, `dotnet test`, `npm test` зелёные.

## Факт реализации (2026-12-11)

- `GET /api/glyphs/self` и `/api/navigation/status` отдают `speed`/`maxSpeed` = актуальная скорость, `speedUnit = "ед./ч"`, `speedIcon = "speed"`; `estimated*` считаются по ней.
- Добавлены `wwwroot/ui-components.js`/`.css`: `UI_ICONS` (speed/fuel/cargo/course/heading/scan/antenna/turn/build/ship/planet/star), `uiIcon`, `uiStat`, `uiButton`, классы `.ui-stat/.ui-icon/.ui-btn/.ui-unit/.ui-hint`.
- Мостик: в баннере «Скорость: N ед./ч», в «Статус и сектор» — `uiStat` с иконкой speed и подсказкой 0–359°/1°; кнопки «Лететь»/«По азимуту»/«Сканер» — `uiButton` с `data-action`.
- `/construction.html`: кнопка «Построить» через `uiButton` с иконкой build; `docs/ui_contract.md` описывает эндпоинты, иконки, единицы, кнопки и маппинг Unity.
- `MovementAndFuelPhase` принимает `IShipStatsProvider` и каждый тик берёт актуальную `MaxSpeed`; при 0 шаг не выполняется.
- Тесты: 291 ядра, 75 UI.
