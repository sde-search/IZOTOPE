# Карточка звезды/планеты: состав

**Дата:** 2026-12-11 03:30
**Ветка:** `feature/cursor-authoring-architecture-docs`
**Основание:** указание пользователя. В UI и на карте карточка звезды/планеты показывает состав.

## API

`GET /api/world/entity/{id}` (публичный, read-only):
```json
{
  "id": "33761",
  "name": "Stuzet 7",
  "templateName": "Planet",
  "blueprintId": "bp_lab_...",
  "parentEntityId": "33721",
  "x": 100400,
  "y": 128590,
  "totalMass": "170000000000000000",
  "composition": [
    { "ledgerId": "2", "name": "T0_precursor01", "amount": "42500000000000000" }
  ],
  "properties": ["prop_..."]
}
```
- Состав из `world_entities.slots` через `BlueprintSerializer` + `FlattenTotalMaterials`, имена — `SubstanceNames.GetName`.
- Пустые слоты → `composition: []`, `totalMass: "0"`.
- UInt128 — строками.

## Карта

- При выборе точки (звезда/планета/корабль) карточка `#selectionInfo` дополнительно запрашивает `GET /api/world/entity/{id}`.
- Показывает: тип, имя, чертёж, координаты, **состав** (имя — количество), итоговую массу.
- Кэш по id; при смене выбора — новый запрос; ошибка — «состав недоступен».
- Загрузка не блокирует остальную карточку.
- Стили `.composition-list`, `.composition-row`, `.composition-total` в `map.css`.
- Версия `map.js?v=` поднять.

## UI

- Использовать `ui-components` для иконки/единиц, если страница их подключает; иначе простые строки.
- В обзоре мира (`/api/world/overview` `substanceLocations`) уже есть состав; не дублировать.

## Тесты

- API: звезда/планета отдаёт состав и сумму; пустые слоты; неизвестный id → 404.
- UI: карточка выбора показывает состав (jsdom с заглушкой canvas/getContext и fetch).
- `dotnet build`, `dotnet test`, `npm test`.

## Готово, когда

- На карте клик по звезде/планете показывает состав и массу.
- API отдаёт состав.
- Тесты зелёные.

## Факт (2026-12-11)

- **API готов.** `Features/WorldOverview/WorldEntityEndpoint.cs` → `MapWorldEntity()` в `Program.cs` (после `MapSubstanceLedger`).
  `WorldEntityCompositionMath.Describe` — чистая сборка по `world_entities.slots` (`BlueprintSerializer.Deserialize` +
  `BlueprintValidator.FlattenTotalMaterials`), строки состава отсортированы по `LedgerId`; имена — `SubstanceNames.GetName`.
  `id`/`parentEntityId` — `EntityId` (в JSON строкой), `totalMass`/`amount` — `QuantumMass` (строкой).
  Пустые и битые слоты → `composition: []`, `totalMass: "0"`; `DescribeOrNotFound(null, id)` → `404`; без PostgreSQL → `503`.
- **Карта готова.** `map.js`: `fmtBig` (группировка цифр в строке, без `Number`), `compositionHtml` (чертёж, `.composition-row`
  «имя — количество», `.composition-total`), `requestEntityDetails` (кэш `state.entityCache`, ошибка не кэшируется),
  `renderSelectionComposition` (не перерисовывает карточку, если выбор сменился). `renderSelection` рисует базу сразу и
  догружает состав. `map.css` — `.composition-list/.composition-row/.composition-total/.composition-note/.composition-pending`;
  `map.html` — `map.js?v=20261211-entity`. «Проложить курс» не изменён.
- **Тесты.** `tests/Izotope.Core.Tests/WorldEntityCompositionTests.cs` — 5 (состав и сумма, пустые слоты, битый JSON,
  строковые `id`/`totalMass`/`amount`, `404`/`200`). `tests/ui/map-entity.test.js` — 5 (форматтер, карточка с составом и
  кнопкой курса, кэш по id, 404, пустой состав). `tests/ui/harness.js` получил `beforeScripts`, `worldMap`, `worldEntity`.
  Итог: `dotnet test` 298, `npm test` 80.
- **Документация.** `docs/ui_contract.md` (таблица полей), `AGENTS.md`, `Documents/tech_doc.md` (7.4), `Documents/AGENT_MEMORY.md`.
- **Не проверено:** живой `curl` по PostgreSQL-миру (сервер перезапускался, но БД в этом окружении не поднималась —
  см. отчёт), поэтому 404/503 на реальном сервере не подтверждены; карта в браузере глазами не открывалась.

