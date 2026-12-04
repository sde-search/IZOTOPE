# Архитектурный аудит расширяемости IZOTOPE

**Дата и время:** 2026-12-04 23:51  
**Объём кодовой базы:** ~8 702 строки C# (4 проекта + 107 тестов), чистый HTML/CSS/JS фронтенд, Python stdio MCP-сервер.  
**Цель аудита:** выявить узкие места, которые будут тормозить добавление новых модулей (добыча, крафт, расщепители, баффы, клонилки, цивилизации, торговые пути) и новых типов сущностей (`Station`, `TradeShuttle`, `Civilization`, `CloneVat`).

---

## 1. Сильные стороны (что уже хорошо масштабируется)

1. **Чистое функциональное ядро (`Izotope.Core`):** ноль зависимостей от БД и ASP.NET, ноль `float`/`double`/`decimal` — автоматически контролируется архитектурными тестами (`NoFloatDoubleDecimalTests`, `NoForbiddenReferencesTests`).
2. **Изоляция вертикальных срезов (`Features/*`):** папки фич не ссылаются друг на друга (`FeatureIsolationTests`), новые API-срезы (`Events`, `Fuel`) добавляются без поломки соседей.
3. **Задел под конвейеры:** уже введены `IFuelConsumptionModifier` и `ITurnPhase` + `TurnPhaseRegistrar`.
4. **Быстрые тесты:** 107 юнит- и архитектурных тестов выполняются < 1 секунды.

---

## 2. Критические проблемы расширяемости и рекомендации

### Проблема 1 (Высокий приоритет): Хардкод `template_name` в 38 местах
- **Где:** `WorldRepository.cs` (`0..3`), `SignalWaveTickHandler.cs`, `WorldMapDensityEndpoint.cs`, `SubstanceLedgerEndpoint.cs`, `PgWorldOverviewProvider.cs`, `RegionalCompositionProfile.cs`, `EntityCompositions.cs`.
- **Риск:** при добавлении `Station`, `TradeShuttle`, `Civilization`, `CloneVat`, `Asteroid` придётся искать и править десятки `switch`/`if` по всему решению.
- **Рекомендация:**
  - Ввести в `Izotope.Core` единый справочник шаблонов **`EntityTemplates`** + флаги возможностей **`EntityCapabilities`** (`CanMove`, `HasAntenna`, `CanReceiveChat`, `IsStarSource`, `IsExtractable`, `IsVisibleOnMap`).
  - Начать использовать `world_entities.slots` (`JSONB`) для компонентного состава сущностей (как заложено в `AGENTS.md`).

### Проблема 2 (Высокий приоритет): `TurnProcessor` как монолитный координатор вместо конвейера `ITurnPhase`
- **Где:** `src/Izotope.Server/Features/Turns/TurnProcessor.cs` (9 зависимостей в конструкторе; `ITurnPhase` зарегистрирован в `Program.cs`, но реально не вызывается).
- **Риск:** добавление фаз для цивилизаций, торговых челноков, клонилок, расщепителей и ежечасных карточек-баффов превратит `TurnProcessor` в монолит на 20+ зависимостей.
- **Рекомендация:**
  - Завести серверный контракт **`IServerTurnPhase`** (с атрибутом `[TurnPhaseOrder(int)]` и общим контекстом `TurnTickContext`).
  - Разнести текущую логику на независимые фазы (`FuelAndNavigationPhase`, `IdleHarvestPhase`, `SignalWavePhase`), авторегистрируемые через DI.
  - В `TurnProcessor` оставить только `SemaphoreSlim`, инкремент хода и цикл по `IEnumerable<IServerTurnPhase>`.

### Проблема 3 (Высокий приоритет): `linked: false` в составных операциях TigerBeetle и разрозненные `TransferId`
- **Где:** `FuelTurnHandler.cs:70, 111`, `SignalEndpoint.cs:134` (списание `Protium` + чеканка `Slag` и сбор `CoronaPlasma` + чеканка `Protium` идут с `linked: false`); `TransferId` генерируется локальными счётчиками от `UtcNow` в 3 разных классах.
- **Риск:** при частичном сбое (например, не хватило баланса звезды или перезапуск во время второго перевода) возможен рассинхрон между `VAULT` и `MINT`; дублирование кода генерации `TransferId` в каждой новой механике (добыча, крафт, торговля).
- **Рекомендация:**
  - Проверить поддержку кросс-леджерных `TransferFlags.Linked` в текущей версии TigerBeetle и перевести 2-шаговые операции на `linked: true`.
  - Вынести единый сервис **`ITransferIdGenerator`** и высокоуровневые доменные операции (например, `ConvertSubstanceAsync`, `TransferSubstanceAsync`) в `Izotope.Infrastructure/TigerBeetle/`.

### Проблема 4 (Средний приоритет): Разрозненная идемпотентность и схема БД в одной строке
- **Где:** `GlyphIdempotencyMemory`, `AntennaIdempotencyMemory` (in-memory, теряются при рестарте), `NavigationEndpoint` без `Idempotency-Key`, `SignalEndpoint` проверяет наличие заголовка, но не кэширует повторный ответ; `SchemaInitializer.cs` — один общий SQL-блок.
- **Риск:** с появлением 15+ мутирующих эндпоинтов (добыча, крафт, торговля, клонилки, баффы) копипаст идемпотентности станет источником багов двойного списания; изменение таблиц на живой БД без версионных миграций станет опасным.
- **Рекомендация:**
  - Сделать единый **Idempotency Middleware** + таблицу `idempotency_keys` в PostgreSQL (с автоочисткой по TTL) — все `POST`-эндпоинты получат настоящую идемпотентность автоматически.
  - Перейти на нумерованные SQL-миграции (`001_init.sql`, `002_...sql` + таблица `schema_migrations`).
  - Авторегистрировать эндпоинты через маркерный интерфейс `IEndpointModule`, чтобы не раздувать `Program.cs`.

### Проблема 5 (Средний приоритет): Производительность и чтение конфига мира на проде
- **Где:**
  - `WorldRepository.FindNearestStarIdAsync`: делает полный скан всех `5 101` звёзд (`ORDER BY dx² + dy²`) для каждого дрейфующего корабля каждый час — при сотнях кораблей/челноков станет узким местом.
  - `PgWorldOverviewProvider.cs` и `WorldMapDensityEndpoint.cs`: ищут `src/Izotope.Genesis/Data/genesis_config.json` вверх по папкам от `AppContext.BaseDirectory`, но в опубликованной сборке (`~/izotope-7777/`) этого файла нет, и код молча падает на захардкоженные дефолты.
- **Рекомендация:**
  - В `FindNearestStarIdAsync` искать в расширяющемся квадрате по индексу `(x, y)` (`WHERE x BETWEEN ... AND y BETWEEN ...`), а при появлении сотен кораблей — кэшировать ближайшую звезду до смены позиции.
  - Записывать метаданные сгенерированного мира (`seed`, `spiralGalaxy`, `entityMasses`) в таблицу **`world_metadata`** в PostgreSQL при запуске `Izotope.Genesis` — тогда сервер на проде всегда читает реальные параметры мира, а не fallback-константы.

### Проблема 6 (Низкий/средний приоритет): Размеры файлов и «1 публичный тип на файл»
- **Превышают целевой лимит 200 строк (6 файлов):**
  - `EntityCoordinateGenerator.cs` (363) → разбить на `SpiralArmGenerator`, `PlanetOrbitGenerator`, `StarterShipSpawner`.
  - `NavigationRepository.cs` (294) → удалить устаревшие tuple-дубли, оставить единый `ActiveCourseRecord`.
  - `TigerBeetleLedgerService.cs` (287), `WorldRepository.cs` (254), `LayeredGenesisPlanner.cs` (237), `WorldGenerator.cs` (233).
- **Несколько публичных типов в одном файле:**
  - `ITurnPhase.cs` (5 типов — разнести по файлам), `MiningHandler.cs` (удалить заглушку, когда появится реальная фича `Mining`), `GenesisConfig.cs` (7 вложенных конфигов).

### Проблема 7 (Фронтенд): Рост монолитных JS-файлов
- **Где:** `wwwroot/cockpit.js` (315 строк), `wwwroot/map.js` (490 строк) с общими глобальными переменными.
- **Рекомендация:** без добавления Webpack/Node.js перейти на нативные браузерные **ES-модули (`<script type="module">`)**: разбить на `api.js`, `cockpit-nav.js`, `cockpit-antenna.js`, `cockpit-fuel.js`, `map-render.js`, `map-density.js`.

---

## 3. Рекомендуемый порядок рефакторинга (перед добавлением новых больших систем)

1. **Конвейер `IServerTurnPhase`** (разгрузит `TurnProcessor` до появления цивилизаций, клонилок и баффов).
2. **`EntityTemplates` + `EntityCapabilities` + `world_metadata`** (уберёт хардкод строк и чтение `genesis_config.json` с диска).
3. **Единый Idempotency Middleware + `linked: true` + `ITransferIdGenerator`** (обезопасит добычу, крафт и торговлю).
4. **Оптимизация `FindNearestStarIdAsync` по индексу + разбиение файлов > 200 строк** (по мере работы с ними).
