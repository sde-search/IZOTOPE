# Итоговый отчёт по архитектурному рефакторингу расширяемости IZOTOPE

**Дата и время:** 2026-12-05 00:03  
**Коммит рефакторинга:** `eb2a259`  
**Основание:** аудит `Documents/plans/2026-12-04_23-51_architecture_extensibility_audit.md`.

---

## 1. Что получилось (и проверено вживую)

1. **Конвейер `IServerTurnPhase` вместо монолитного `TurnProcessor`:**
   - `TurnProcessor` сокращён с 9 зависимостей до 4 — теперь он только держит `SemaphoreSlim`, инкрементирует ход и прогоняет авторегистрируемые реализации `IServerTurnPhase` по возрастанию `Order`:
     - `MovementAndFuelPhase` (`Order = 100`)
     - `IdleFuelHarvestPhase` (`Order = 200`)
     - `SignalWaveTickHandler` (`Order = 300`)
   - Новые фазы хода (цивилизации, торговые челноки, ежечасные карточки-баффы, клонилки) теперь добавляются **одним новым файлом** без правки `TurnProcessor` и `Program.cs`.
2. **Единый реестр сущностей и возможностей (`EntityTemplates` + `EntityCapabilities`):**
   - Убран разбросанный хардкод строк в `WorldRepository`, `SignalWaveTickHandler`, `WorldMapDensityEndpoint`, `EntityCompositions`, `RegionalCompositionProfile`.
   - `WorldRepository.FindNearestStarIdAsync` переведён на поиск в расширяющихся квадратах по индексу `idx_world_entities_coords` (`100k → 350k → 1.2M`), убрав полный скан всех звёзд на каждый корабль.
3. **Атомарный кросс-леджерный `TransferFlags.Linked` (`linked: true`) + единый `NextTransferId()`:**
   - В `TigerBeetleLedgerService` добавлены единый потокобезопасный `NextTransferId()` и `ConvertSubstanceAsync(..., linked: true)`.
   - `FuelTurnHandler` и `SignalEndpoint` переведены на `ConvertSubstanceAsync`. Живой тест подтвердил, что **кросс-леджерный `linked: true` поддерживается текущим TigerBeetle** (`Protium 101 → Slag 216` и `CoronaPlasma 302 → Protium 101` проходят атомарно).
4. **Персистентный `IdempotencyMiddleware` (PostgreSQL `idempotency_keys`) + `world_metadata`:**
   - Повторный `POST /api/scan/chat` с тем же `Idempotency-Key` вернул тот же `waveId` из PostgreSQL и списал топливо **ровно 1 раз** (переживает рестарт сервера).
   - Параметры мира сохраняются в таблицу `world_metadata` (записаны и в живую БД, и в `Izotope.Genesis`) — на проде `WorldMapDensityEndpoint` больше не зависит от файла `genesis_config.json` на диске.
5. **Тесты:** `dotnet build` (0 ошибок, 0 предупреждений), `dotnet test` — **107/107 пройдено**.

---

## 2. Сложности в процессе и как решили

- **`NoFloatDoubleDecimalTests` упал на первом `enum` в `Izotope.Core`:** добавление `EntityCapabilities` выявило, что тест проверял унаследованные от `System.Enum` методы `IConvertible.ToSingle/ToDouble/ToDecimal`. Исправлено добавлением `BindingFlags.DeclaredOnly`.
- **Кросс-леджерный `linked: true`:** в старом комментарии `TigerBeetleLedgerService` утверждалось, что `Linked` работает только в одном `LedgerId`; живая проверка на контейнере TigerBeetle подтвердила, что кросс-леджерные цепочки в одном батче работают корректно.

---

## 3. Что сознательно не трогали (осталось на потом)

- **Крупные файлы > 200 строк** (`EntityCoordinateGenerator.cs`, `NavigationRepository.cs`, `TigerBeetleLedgerService.cs`, `WorldRepository.cs`) — лучше разбивать по мере доработки конкретных модулей.
- **Старые in-memory `GlyphIdempotencyMemory` и `AntennaIdempotencyMemory`** — пока оставлены (не мешают `IdempotencyMiddleware`, можно удалить позже).
- **Версионные SQL-миграции (`schema_migrations`)** и **ES-модули фронтенда (`cockpit.js` / `map.js`)** — стоит внедрить перед добавлением новых крупных экранов UI.

---

## 4. Рекомендации по дальнейшей разработке (с учётом всех планов и идей)

1. **Независимый генератор имён `Izotope.Naming`** (`Documents/plans/2026-12-04_23-48_deterministic_name_generator.md`) — красивые фонетические названия по `id` для звёзд, планет, цивилизаций и игроков.
2. **Трюм, осмотр планеты и базовая добыча** (`GET /api/ship/cargo`, `GET /api/sector/inspect`, `POST /api/mining/extract` через `ConvertSubstanceAsync` / `TransferFlags.Linked`) — оживит 58 веществ и региональную химию в руках игрока.
3. **Ежечасные карточки-баффы** (`Documents/hourly_events_and_buffs.md`) — 1 новая фаза `HourlyEventRollPhase : IServerTurnPhase` + реализации `IFuelConsumptionModifier`.
4. **Планетарные цивилизации и автономные торговые пути** (`Documents/planetary_civilizations.md`) — две фазы (`CivilizationDailyPhase`, `TradeShuttlePhase`) с чистым 100%-м круговоротом «планета ↔ популяция».
5. **Расщепители + крафт модулей (`docs/crafts.md`) → Клонилки (`Documents/cloning_and_invites.md`)** — полный мультиплеерный цикл.
