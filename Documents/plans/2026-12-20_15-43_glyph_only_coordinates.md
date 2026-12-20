# Координаты — только глифами (API + UI + MCP)

Дата: 2026-12-20.

**Правило:** сырые координаты мира `(x, y)` не отдаются в открытом виде ни в одном
не-админском API/UI. Везде — стабильные глифы (`GlyphCodec.EncodeStable/TryDecode`).
Исключение — админ-логи и админ-инструменты (техническая карта `/map.html`,
`/api/world/map*`, `/api/admin/*`).

## Публичные эндпоинты

- `GET /api/world/entity/{id}`: убрать `x`,`y`; добавить `glyph = EncodeStable(X,Y)`.
  `WorldEntityDetailsDto` (X/Y → Glyph), `WorldEntityCompositionMath.Describe`,
  иначе `WorldEntityEndpoint` инжектит `GlyphCodec`.
- `GET /api/world/overview`: `SubstanceLocationDto` и `PlayerShipCoordinatesDto` —
  вместо `x/y` поле `glyph`; провайдер/`WorldOverviewMath` получают `GlyphCodec`
  (чистая математика — колбэк кодирования).
- `GET /api/scan/waves`: всегда `originGlyph`; сырые `originX/originY` — только при
  валидном `X-Admin-Key` (для админ-карты).

## Эндпоинты с Bearer

- `GET /api/navigation/status`: `currentGlyph`, `targetGlyph` вместо `currentX/Y`,
  `targetX/Y`. Сырые поля — только при валидном `X-Admin-Key` (админ-карта).
- `POST /api/navigation/course`: удалить (курс только `POST /api/glyphs/course` по
  глифу); `map.js` переводится на глифовый путь + `Idempotency-Key`.
  Обновить `docs/notifications.md`.
- `GET /api/mechanics/objects`: `OwnedObjectDto` — `glyph` вместо `x/y`.
- `GET /api/mechanics/mining/status`: `MiningTargetStatus` — `glyph` вместо `x/y`.
- `GET /api/mechanics/ai/status` + `PUT/DELETE /api/mechanics/ai/program`:
  шаг `fly_to` хранит/принимает/отдаёт `glyph` (строка) вместо `x/y`.
  `AiStep.X/Y` → `AiStep.Glyph` (Core, без Infrastructure). Валидация глифа и
  декодирование `TryDecode` — в сервере (`AiEndpointRules`/`AiMechanic` с `GlyphCodec`).
  `AiState.LastX/LastY` → `LastPositionGlyph`; сообщение статуса — `Полёт к {glyph}`.
  `AiMechanic` декодирует глиф в `(x,y)` для `SetCourseEffect` и сравнения позиции.

## Админ-карта (`/map.html`)

- `/map.html` — админ-инструмент (как `/admin.html`, `/logs.html`): `map.js` берёт
  ключ из `/api/admin/auto-key`, шлёт `X-Admin-Key`.
- `GET /api/world/map` и `GET /api/world/map/density` требуют админ-авторизацию
  (`AdminEndpoint.AuthorizeWithKey`: `X-Admin-Key`/Bearer админ-ключ).
- В `/api/world/map` точка получает глиф (для курса по выбранной точке).
- `map.js`: `refreshShip` использует `navigation/status` (с админ-ключом сырые поля
  есть), `waves` — тоже с админ-ключом; `plotSelectedCourse` → `POST /api/glyphs/course`
  с глифом выбранной точки и `Idempotency-Key` (`uiIdempotencyKey`).
- Числовые координаты на самой админ-карте допустимы (админ-инструмент).

## UI (не-админский)

- `overview.js`: колонка «Сектор» с глифом (`glyphUnit`), без X/Y.
- `object-panel.js`: «Сектор: глиф» из `/api/world/entity/{id}`.
- `ai.js`: список объектов и редактор `fly_to` — глиф вместо X/Y.
- `cockpit.js` уже на глифах — не менять.

## MCP и документы

- `mcp/server.py`: схема/валидация `fly_to` → `glyph`; тесты `mcp/tests/test_ai_tools.py`.
- `mcp/izotope_client.py`, `mcp/AGENT_PLAYBOOK.md`, `mcp/README.md`.
- `docs/ui_contract.md` (карточка сущности, navigation/status), `docs/ai_automation.md`,
  `docs/notifications.md`, `AGENTS.md`, `Documents/AGENT_MEMORY.md`.

## Тесты

- C#: `NavigationStatusContractTests`, `WorldOverviewMathTests`,
  `WorldOverviewSerializationTests`, `WorldEntityCompositionTests`,
  `WorldEntityPropertiesTests`, `ObjectsEndpointTests`, `MiningStatusTests`,
  `MiningEndpointTests`, `AiEndpointTests`, `AiMechanicTests`, `AiProgramTests` +
  новые проверки «нет сырых x/y без админ-ключа».
- UI: `map-entity.test.js`, `map-built.test.js`, `map-object-panel.test.js`,
  `ai.test.js`, `ai-objects.test.js`, `harness.js`.
- Python: `python3 -m unittest discover -s mcp/tests -v`.

## Запреты

- `src/Izotope.Server/Data/*.json` не менять/не коммитить.
- `Izotope.Core` не ссылается на Infrastructure; без `float/double/decimal`.
- Один публичный тип на файл, до 200 строк.
- Коммит/пуш — делает координатор после проверки.
