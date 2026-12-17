> **Статус 2026-12-08.** Слои и закон сохранения ниже остаются в силе. Карточка `EntityComputedStats` и рождение мира из шаблонов — текущий код, не цель. Цель — чертёж, кванты в ячейках, закон по `Reader`. План: `Documents/plans/2026-12-08_19-39_constructors_then_laws.md`.
>
> `[Добавлено 2026-12-14]` `ExecutionPlan` / `ITurnPhase` в разделе 1.1 — легаси, час их не вызывает. Живой расчёт механик — `ITurnMechanic` и список `MechanicEffect`. Раскладка массы по ячейкам одна: `EntityCellPlacement`. План: `Documents/plans/2026-12-14_15-54_one_cell_placement.md`.
>
> `[Добавлено 2026-12-17]` Раздел 3.1 (TigerBeetle — единственный источник правды) верен для всех веток, кроме `feature/cursor-postgres-ledger`. Та ветка переносит авторитативные балансы в PostgreSQL, потому что Phenom II не запускает официальный бинарь TigerBeetle. Законы вещества не ослабляются. Спека — `docs/postgres_ledger.md`.

Техническая архитектура проекта (TDD)

Проект: Космическая многопользовательская стратегия с законом сохранения вещества

Основной стек: C# (.NET 10), TigerBeetle, PostgreSQL, REST API. WebSockets/SSE — замысел, в текущем сервере их нет.

Архитектурный стиль: Модульный монолит (Modular Monolith), API-first, Data-Driven

1. Ключевые архитектурные принципы

Система проектируется с расчетом на простоту старта (один серверный процесс) и максимальную гибкость при добавлении новых игровых механик без переписывания ядра.

1.1. Functional Core, Imperative Shell (Чистое ядро + План транзакции)

Игровая математика полностью изолирована от баз данных и сети. Любая команда в игре выполняется в два независимых этапа:

Расчет (Pure Core): чистая функция принимает текущее состояние сущностей и параметры команды, проверяет правила и возвращает декларативный объект ExecutionPlan — список требуемых переводов в TigerBeetle и изменений метаданных в PostgreSQL.

Исполнение (Imperative Shell): инфраструктурный слой принимает ExecutionPlan и атомарно применяет его к базам данных.

Преимущества: мгновенное модульное тестирование формул без поднятия БД; бесплатная реализация режима предпросмотра (dry_run) — достаточно выполнить только первый этап и вернуть ExecutionPlan клиенту.

1.2. Вертикальные срезы (Vertical Slices)

Вместо монолитных сервисов (ShipService, EconomyManager) логика разбивается по игровым фичам. Каждая механика (добыча, синтез, перелет, торговля) живет в отдельной папке со своим обработчиком (Handler), валидатором и тестами. Добавление новой механики не затрагивает существующий код.

1.3. Композиция вместо наследования

С точки зрения программы любая сущность в мире (звезда, планета, корабль, станция, тело игрока, контейнер) — это единый тип WorldEntity, представляющий собой контейнер вещества. Вместо иерархии классов ООП используется компонентный подход (композиция): поведение сущности определяется набором прикрепленных к ней компонентов (например, двигатель, трюм, владелец, параметры распада).

1.4. Data-Driven подход

Конкретные числовые коэффициенты, свойства элементов-предтеч, кривые резонансов/конфликтов, параметры энтропии и шаблоны сущностей не зашиваются в if/else логику кода, а выносятся в конфигурационные файлы (JSON/YAML) или справочные таблицы БД. Код реализует только общий движок обработки правил.

2. Структура C#-решения (Solution)

SpaceSim.slnx
├── src/
│   ├── Izotope.Core/             # Чистое ядро (0 зависимостей от БД и Web)
│   │   ├── Constants/            # Леджеры, EntityId, AccountId, QuantumMass
│   │   └── Simulation/           # Рецепты, навигация, радар, закон сохранения
│   │
│   ├── Izotope.Infrastructure/   # Слой ввода-вывода и хранения данных
│   │   ├── TigerBeetle/          # Клиент и исполнитель переводов
│   │   ├── Postgres/             # Репозитории
│   │   └── Glyphs/               # Шифр координат
│   │
│   ├── Izotope.Server/           # ASP.NET Core
│   │   └── Features/             # Вертикальные срезы (Auth, Glyphs, Antenna, Scan, Turns...)
│   │
│   └── Izotope.Genesis/          # Консольная утилита генерации «Большого Взрыва»
│
└── tests/
    └── Izotope.Core.Tests/       # Юнит-тесты формул и инвариантов сохранения

WebSockets/SSE в этом дереве нет: это будущий транспорт, не текущий API.


3. Архитектура данных и физика вещества

Данные строго разделены между двумя хранилищами с первого дня разработки.

3.1. TigerBeetle — единственный источник правды о веществе

Отвечает исключительно за учет количества материи и гарантию закона сохранения.
Каждое вещество живёт в отдельном `LedgerId`. Четыре яруса и 58 имён — в `docs/substances.md`. `[Добавлено]` В коде реализованы все 58 веществ и 4-эпохный послойный синтез (`LayeredGenesisPlanner` + `RegionalCompositionProfile`).
Системные счета (`BIG_BANG`, `FREE_SPACE`, `ENTROPY_SINK`) создаются для каждого `LedgerId` независимо.
Полный реестр веществ — в `docs/substances.md`.

Тип данных: нативные целые числа UInt128 (никаких float/double). При любых процентных расчетах (КПД, налоги, износ) остаток от деления не отбрасывается, а переводится на счет окружающей среды (космическая пыль / тепло сектора).

Защита от минуса: всем игровым счетам на уровне ядра БД устанавливается флаг DebitsMustNotExceedCredits. Уходить в минус имеет право только системный счет BIG_BANG (и системные счета эмиссии синтеза).

Атомарность: все многокомпонентные операции (добыча с потерями, крафт из нескольких элементов, торговый обмен) выполняются единой цепочкой с флагом TransferFlags.Linked. При нехватке любого ресурса откатывается вся цепочка целиком.

Паттерн «Сейф синтеза» (Synthesis Vault): при создании составного вещества исходные компоненты переводятся со счета игрока на системный счет-сейф (SYNTHESIS_VAULT), а эквивалентный объем нового вещества переводится игроку из системного источника (SYNTHESIS_MINT) в новом леджере. При утилизации или распаде транзакция идет в обратную сторону.

3.2. Детерминированная схема идентификаторов

Чтобы не хранить таблицы связок между PostgreSQL и TigerBeetle, 128-битный адрес счета в леджере вычисляется математически из идентификатора сущности entityId (ulong) и идентификатора вещества ledgerId (uint):

$$\text{AccountId} = (\text{UInt128})(\text{entityId}) \ll 32 \mid \text{ledgerId}$$

3.3. Гибридная схема PostgreSQL

Хранит географию галактики, аккаунты, права собственности, дерево формул открытых веществ и опциональный read-only кэш балансов для сложных выборок в таблицах.

Для легкой расширяемости без частых миграций (ALTER TABLE) основная таблица сущностей world_entities строится по гибридной схеме:

Индексируемые колонки: id, entity_type, parent_id (контейнер/сектор), owner_id, last_updated_tick.

Колонка components (JSONB): словарь динамических компонентов (двигатель, трюм, параметры орбиты, флаги состояния). Добавление нового компонента в C# не требует изменения схемы БД.

Отдельная таблица substances хранит реестр открытых игроками составных веществ: каноническое дерево состава, его криптографический хэш (для дедупликации), вычисленный вектор свойств, автора открытия и назначенный LedgerId в TigerBeetle.

3.4. Ленивая симуляция (Lazy Evaluation)

Сервер не запускает фоновые тики по всей галактике. Для каждой сущности фиксируется метка времени последнего пересчета (last_updated_tick). Энтропия, коррозия, распад нестабильных веществ и прогресс добычи рассчитываются строго по требованию — в момент, когда игрок обращается к сущности или сектору.

4. Сетевой протокол, клиенты и изоляция ИИ

4.1. Требования к API (API-First)

Сервер предоставляет стандартный документированный REST API (OpenAPI/Swagger) для команд и WebSockets (или SSE) для потоковой доставки обновлений. Это позволяет подключать любые клиенты (тонкий веб, TUI, десктоп/3D) без изменения серверного кода.

Обязательные правила протокола:

Сериализация больших чисел: все значения UInt128 (балансы и ID счетов) передаются в JSON строго как строки, чтобы избежать потери точности в JavaScript-клиентах.

Идемпотентность: все мутирующие запросы обязаны содержать заголовок Idempotency-Key (UUID), который преобразуется в Transfer.Id для TigerBeetle. Повторный запрос при сетевом сбое не приведет к двойному списанию.

Серверные таблицы: фильтрация, сортировка и пагинация больших списков (планеты, рынок) выполняются исключительно на стороне сервера.

Изоляция счетов: клиент никогда не передает сырые ID счетов TigerBeetle — только игровые ID сущностей. Валидацию прав владения и сборку AccountId выполняет сервер.

4.2. Изоляция ИИ-агентов на стороне игрока

Игровой сервер не содержит встроенной логики ИИ и не поддерживает серверные MCP-сессии:

Локальное исполнение: все ИИ-агенты, аналитика, базы заметок, графики и MCP-мосты работают локально на устройстве игрока и общаются с игрой через публичный REST API.

Режим «Штурман»: локальный агент может проверять свои планы через флаг dry_run в API и формировать черновик пакета команд для ручного подтверждения игроком.

Защита сервера от спама и циклов:

Встроенный Rate Limiter (ASP.NET Core) с привязкой к API-ключу/аккаунту.

Обязательный физический минимум массы/объема для создаваемых сущностей и ордеров.

Энергетический налог на создание новых записей в БД (спам физически невозможен без топлива).

Жесткие квоты на количество активных ордеров и сущностей.

Механизм мгновенного отзыва API-ключа (Kill Switch) для игрока и администратора.

5. Правила расширяемости (Scalability & Extensibility)

В кодовую базу заложены жесткие правила, обеспечивающие масштабируемость вширь и вглубь без раздувания файлов и потери контроля над типами.

5.1. Строгие доменные типы (Strongly-Typed Domain Primitives)

Запрещено использовать сырые `ulong` и `UInt128` в сигнатурах игровой логики. Вместо них применяются строгие `readonly record struct`:

| Тип | Хранит | Назначение |
|---|---|---|
| `EntityId` | `ulong` | 64-битный ID любой игровой сущности (маппится на BIGINT в PostgreSQL) |
| `LedgerId` | `uint` | ID леджера вещества в TigerBeetle |
| `AccountId` | `UInt128` | 128-битный адрес счета в TigerBeetle (вычисляется из EntityId + LedgerId) |
| `SubstanceId` | `UInt128` | ID зарегистрированного составного вещества |
| `QuantumMass` | `UInt128` | Квантованное значение массы (целые кванты) |
| `QuantumEnergy` | `UInt128` | Квантованное значение энергии |
| `SectorHeat` | `UInt128` | Тепло сектора (энтропийный счетчик) |

Каждый тип:
- Лежит в отдельном файле (1 публичный тип на файл, до 200 строк).
- Содержит явные операторы сложения/вычитания с проверкой на переполнение (`OverflowException`) и контроль отрицательного результата.
- Имеет собственный JSON-конвертер для сериализации в строку.

5.2. Конвейеры правил вместо монолитных методов

Любая глубокая симуляция (химия, энтропия, сканирование, движение) строится как конвейер из независимых правил/модификаторов:

- `IChemistryRule` — правило синтеза: проверка совместимости, расчет свойств, вычисление потерь.
- `IEntropyModifier` — модификатор энтропии: коррозия, распад, теплоотвод.
- `IScanningRule` — правило обнаружения: дальность, уровень точности, генерация следа.
- `IMovementModifier` — модификатор движения: расход топлива, влияние массы на скорость.

Каждый конвейер — это набор правил, подхватываемых через DI. Добавление нового правила не требует изменения существующего конвейера — достаточно реализовать интерфейс и зарегистрировать реализацию в DI.

5.3. Авторегистрация ITurnPhase и эндпоинтов через DI

Все реализации `ITurnPhase`, правил симуляции и эндпоинтов подхватываются в DI автоматически через сканирование сборок при старте приложения:

- Порядок выполнения фаз хода задаётся атрибутом `[TurnPhaseOrder(int)]`.
- Новые фазы хода подключаются без правки `Program.cs`.
- Все эндпоинты в `Features/<FeatureName>/` регистрируются автоматически на основе маркерных интерфейсов или атрибутов.

5.4. Изоляция вертикальных срезов (Feature Isolation)

Папки внутри `Izotope.Server/Features/` не имеют права ссылаться друг на друга:

- `Features/Mining/` не импортирует типы из `Features/Synthesis/` или `Features/Navigation/`.
- Общая логика выносится в `Izotope.Core` (чистые формулы и модели) или в `Izotope.Infrastructure` (работа с БД), но не переиспользуется между фичами напрямую.

Это гарантирует, что добавление новой фичи не сломает существующие и не потребует их изменений.

5.5. Архитектурные тесты (Architecture Tests)

В `Izotope.Core.Tests` поддерживаются автоматические тесты на базе рефлексии (`System.Reflection`):

- **NoFloatDoubleDecimal**: проверяет, что в сборке `Izotope.Core` нет полей, свойств и параметров типов `float`, `double`, `decimal`.
- **NoForbiddenReferences**: проверяет, что `Izotope.Core` не ссылается на `Izotope.Infrastructure`, `Izotope.Server` и библиотеки БД (Npgsql, TigerBeetle).
- **FeatureIsolation**: проверяет, что классы внутри одной папки `Features/<FeatureA>` не ссылаются на типы из другой папки `Features/<FeatureB>`.

Тесты прогоняются в CI после каждого коммита.

5.6. Диагностический web-клиент Альфы v0.1

На этапе v0.1 в проекте работает минимальный диагностический веб-интерфейс для визуального обзора состояния сгенерированного мира.

Архитектура:
- **Статика:** чистый HTML/CSS/JS в `Izotope.Server/wwwroot/` (без Node.js, без сборщиков).
- **API:** единственный read-only эндпоинт `GET /api/world/overview`, возвращающий `WorldOverviewResponse`.
- **Провайдер:** интерфейс `IWorldOverviewProvider` с временной заглушкой `EmptyWorldOverviewProvider` (возвращает `IsWorldGenerated = false`). При появлении генератора мира заглушка заменяется на реальную реализацию через DI.
- **Данные:** статус генерации мира, список счётчиков сущностей по шаблонам, распределение вещества по локациям, координаты корабля игрока.

6. Порядок реализации (Roadmap)

Этап 1: Ядро математики (Izotope.Core + Izotope.Core.Tests)

Реализация констант предтеч и детерминированного генератора UInt128 ID.

Реализация движка процедурной химии (дерево состава $\rightarrow$ канонический хэш + вектор свойств).

Реализация моделей ExecutionPlan и формул ленивой энтропии.

Покрытие юнит-тестами.

Этап 2: Инфраструктура и «Большой Взрыв» (Izotope.Infrastructure + Izotope.Genesis)

Настройка локального окружения (PostgreSQL + TigerBeetle).

Создание SQL-миграций для гибридной таблицы world_entities и реестра substances.

Утилита Izotope.Genesis генерирует галактику и проводит стартовые переводы со счета BIG_BANG.

Написание интеграционного теста-инварианта: проверка, что сумма всех балансов по каждому леджеру (включая BIG_BANG) равна 0.

Этап 3: Игровой цикл и игроки (Izotope.Server)

Реализация спавна игрока (сборка тела и стартового корабля из свободного вещества мира).

Реализация вертикальных срезов: добыча, перелет, синтез вещества, передача/торговля.

Подключение Rate Limiter, идемпотентности и режима dry_run.

Этап 4: Тонкий клиент и инструменты

Подключение WebSockets/SSE для обновлений в реальном времени.

Разработка минимального веб-интерфейса на таблицах и 2D-карты.

Публикация OpenAPI-спецификации и (опционально) локального опенсорсного MCP-моста для игроков.

---

## 7. Актуальные подсистемы сервера и БД — `[Добавлено]`

### 7.1. Стабильные исследованные глифы (`GlyphCodec` + `explored_sectors`) — `[Добавлено]`
- **`GlyphCodec.EncodeStable(x, y)`** (`Izotope.Infrastructure/Glyphs/GlyphCodec.cs`): вычисляет детерминированный 12-байтный `nonce = HMAC-SHA256(key, x || y)[0..12]` для AES-GCM. Одна и та же точка `(x, y)` всегда кодируется в идентичный неизменный глиф, который можно передать другому игроку. `TryDecode` одинаково расшифровывает стабильные и случайные глифы.
- **Таблица `explored_sectors` (PostgreSQL):** `(x BIGINT, y BIGINT, first_discovered_by BIGINT, discovered_turn BIGINT, discovered_at TIMESTAMPTZ, PRIMARY KEY (x, y))` — единое глобальное знание Вселенной. Заполняется при сканировании (`GET /api/scan`), чтении текущей позиции (`GET /api/glyphs/self`) и прибытии корабля (`TurnProcessor`).

### 7.2. Постоянный журнал событий (`player_events` + `GET /api/events`) — `[Добавлено]`
- **Таблица `player_events` (PostgreSQL):** `(id BIGSERIAL PRIMARY KEY, player_id BIGINT, turn BIGINT, kind TEXT, message TEXT, created_at TIMESTAMPTZ)` с индексом `(player_id, id DESC)`. Хранит все события без автоудаления (курс, прибытие, антенна, сканирование и открытия) с датой, временем и ходом.
- **API:** `GET /api/events?limit=N` (`Features/Events/EventsEndpoint.cs`).

### 7.3. Целочисленная навигация по азимуту 0°–359° — `[Добавлено]`
- **`DirectionTable` (`Izotope.Core/Simulation/DirectionTable.cs`):** предвычисленная целочисленная таблица `cos/sin` в масштабе `10 000` для `0..359°` (без `float`/`double`).
- **`NavigationMath.CalculateHeadingStep`:** считает целочисленный шаг `(speed * cos / 10000, speed * sin / 10000)` и завершает полёт при исчерпании `remaining_hours` (кнопки «Стоп» нет).
- **Расширение `ship_navigation`:** колонки `mode ('target' | 'heading')`, `heading_deg`, `remaining_hours`.
- **API:** `POST /api/glyphs/heading` (`{ headingDeg, hours }`, требует `Idempotency-Key` и Bearer-токен).

### 7.4. Фоновый часовой таймер и потокобезопасный `TurnProcessor` — `[Добавлено]`
- **`TurnProcessor` (`Features/Turns/TurnProcessor.cs`):** сериализует фоновый таймер (`HourlyTurnService`) и ручные DEV-тики (`POST /api/admin/tick`) через `SemaphoreSlim(1, 1)`. `[Добавлено 2026-12-07]` Фазы идут через `TurnPhaseGate`: успешная фаза пишется в `turn_phase_log`, повтор того же номера пропускается, частично записанный ход доигрывается без нового инкремента.
- **`GET /api/turns/clock`:** отдаёт текущий ход, интервал и `nextTickUtc` для обратного отсчёта на фронтенде.
- **Техническая карта и MCP:** `GET /api/world/map` + `/map.html` (Canvas-карта спиральной галактики) и локальный stdio MCP-сервер в `mcp/server.py`.
- **Карточка сущности на карте — `[Добавлено 2026-12-11]`:** `GET /api/world/entity/{id}` (`Features/WorldOverview/WorldEntityEndpoint.cs`, публичный, read-only) отдаёт `id, name, templateName, blueprintId, parentEntityId, x, y, totalMass, composition[{ledgerId,name,amount}], properties`. Состав — `WorldEntityCompositionMath.Describe` по `world_entities.slots` через `BlueprintSerializer.Deserialize` + `BlueprintValidator.FlattenTotalMaterials`, имена — `SubstanceNames.GetName`; `id`/`parentEntityId` (`EntityId`) и `UInt128` — строками. Пустые/битые слоты → `composition: []`, `totalMass: "0"`; неизвестный id → `404`, без PostgreSQL → `503`. `/map.html` + `map.js`: при выборе точки `#selectionInfo` догружает сущность (`state.entityCache`, ошибка не кэшируется), `compositionHtml` рисует чертёж, строки `.composition-row` «имя — количество», `.composition-total`; большие целые группируются как строка (`fmtBig`). Контракт — `docs/ui_contract.md`. План: `Documents/plans/2026-12-11_03-30_map_entity_composition.md`.

### 7.5. Ядро физики сканирования и распространения волн (`Izotope.Core`) — `[Добавлено]`
- **`ScannerSpec` (`Izotope.Core/Simulation/ScannerSpec.cs`):** состав модуля сканера в квантах `UInt128` (`Circuit`, `QuantumLens`, `Supercond`, `Xenium`, `Signal`, `Anomaly`).
- **`ScannerPhysics` (`Izotope.Core/Simulation/ScannerPhysics.cs`):** целочисленные формулы скорости сигнала (`BaseSpeedPermille = 1100` = `1.10×` + сублинейный `IntegerMath.Sqrt` бонус без потолка), фокусировки луча `1..360°`, квадратичной стоимости энергии импульса, `+3%` расхода при приёме с остатком в энтропию и расчёта хода возврата отражённого эха (`ComputeEchoArrivalTurn`).
- **`WaveGeometry` (`Izotope.Core/Simulation/WaveGeometry.cs`):** целочисленная проверка попадания объекта в кольцо `(prevR, nextR]`, в направленный сектор `[α₁..α₂]` (через `DirectionTable` и векторные произведения `Int128`, включая переход через `0°/360°`) и вычисление азимута прихода сигнала (`ApproximateBearingDeg`).
- **Серверная обработка волн и эха — `[Добавлено]`:**
  - Таблицы PostgreSQL `signal_waves` и `pending_echoes` (`SignalWaveRepository`).
  - `SignalWaveTickHandler` (вызывается из `TurnProcessor` на каждом часовом тике): расширяет волны на `+speed`, предупреждает корабли в режиме `receive` о чужом скане, доставляет физический чат и возвращает отражённое эхо отправителю с фиксацией в `explored_sectors` и `player_events`.
  - API: `POST /api/scan/pulse`, `POST /api/scan/chat`, `GET /api/scan/waves` (визуализируются на `/map.html`).
  - Расход топлива временно помечен `[STUB]`; концепция новой топливной системы (звёздный сбор вещества в TigerBeetle) — в **`Documents/fuel_system.md`**.
  - `[Добавлено 2026-12-07]` Пометка `[STUB]` в `SignalWaveTickHandler` снята: `+3%` на `receive` и сбор короны делает `FuelTurnHandler`, фаза 300 только двигает волны и эхо.
- **Справочник крафтов:** `docs/crafts.md`.

### 7.6. Топливная система в TigerBeetle — `[Добавлено]`
- **`Izotope.Core`:** `FuelPhysics`, `FuelBurnPlan`, расширяемый конвейер `IFuelConsumptionModifier`.
- **`Izotope.Server`:** `FuelTurnHandler` (списание `Protium 101 → Slag 216` в трюм в полёте, автостоп в дрейф при пустом баке, сбор `CoronaPlasma 302` с ближайшей звезды → `Protium 101` на стоянке), `GET /api/ship/fuel`, запрет одновременного `radar-active` в полёте (`AntennaEndpoint`), списание топлива за импульс/чат (`SignalEndpoint`).

### 7.7. Ядро чертежей, рекурсивных слотов и характеристик материалов (`Izotope.Core/Blueprints/`) — `[Добавлено]`
- **`MaterialTraits` + `MaterialTraitRegistry`:** целочисленный вектор из 8 свойств (`0..1000`) для всех 58 веществ (Ярусы 1–3 вычисляются детерминированно из прекурсоров через `RecipeRegistry.GetExactBatch`).
- **`BlueprintDefinition` / `BlueprintRegistry` / `SlotNode` / `BlueprintValidator`:** рекурсивные материальные и модульные слоты (лимит глубины `<= 4`), валидация и `FlattenTotalMaterials` для сверки с TigerBeetle.
- **`EntityStatsCalculator` + `IEntityStatContributor`:** расширяемый конвейер расчёта `MaxSpeed`, `TankCapacity`, `ScannerSpec`, `FuelDeltaPermille`, `ShieldRating` и `BioSupportRating` (`MassAndPropulsionContributor`, `TankCapacityContributor`, `ScannerSpecContributor`, `FuelEfficiencyContributor`).
- `[Добавлено 2026-12-07]` Серверная часть этапов 2–4 на месте: `BlueprintSerializer`, `GenesisSlotPopulator`, `Features/Blueprints/`, `ShipStatsProvider`. `POST /api/glyphs/course` и `POST /api/glyphs/heading` сохраняют `MaxSpeed` из слотов (не константу 42). Пустые слоты по-прежнему дают фолбэк 42.
- `[Добавлено 2026-12-07]` Редактор `/material-lab.html`: 58 веществ, дерево рецепта, правка вектора `MaterialTraits` (0..1000) в файл `Data/material_traits.json`. Рецепты не редактируются. Расчётные значения остаются в `MaterialTraitRegistry.Baseline`.
- `[Добавлено 2026-12-07]` Лаборатория `/blueprint-lab.html`: граф слотов с одним разрешённым веществом и без количества хранится в `custom_blueprints` и публикуется в каталог `GET /api/blueprints` (`source: lab`). Макет конструктора — `docs/izotope-blueprints.html`. `[Устарело 2026-12-09]` «Слот без количества» и связи по углам отменены: ячейка хранит массу, чертёж — плоский список.
- `[Изменено 2026-12-09]` Чертёж = ячейки с массой. `BlueprintGraphNode` несёт `UInt128 Mass`, в JSON строго строкой (`UInt128StringJsonConverter`; читает строку и число — старые файлы без `mass` дают `0`). `BlueprintGraph.Links` необязателен (`= []`) и игнорируется; связи и координаты холста из `BlueprintGraphRules.Validate` удалены. Все ячейки обязательны: `Mass > 0`, `LedgerId` из 58, потолок `MaxCellMass = 10^30`. `BlueprintGraphRules.ToSlotNode(graph, blueprintId?)` — чистая конверсия в `SlotNode` (`n{Id}`, вещество и масса как есть, сумма слотов равна сумме ячеек); `ToDefinition` ставит `MinMass = 1`; `SumTraits` даёт `LinkCount = 0`, поэтому `+5` щита за связь больше не начисляется. `PropertyRules.ValidateUses` требует ячейку с веществом свойства и `Mass > 0`; `PropertyValue.AmountOf` считает только заполненные. `[Устарело 2026-12-09]` Точное вещество не требуется: см. запись ниже (содержание ≥ 1%, `CellShare` — максимум по веществам свойства). `CustomBlueprintEndpoint`: `preview`/`PUT`/`GET` отдают `totalMass`, `byLedger`, `stats` (`EntityStatsCalculator.Default.Calculate`), `roleStatsAvailable: false` и `notes`, а также статусы свойств `required`/`satisfied`; битый JSON графа даёт `400 {error}`. `POST /api/blueprints/install` ищет lab-чертёж сначала в `LabBlueprintFileStore` (файл перечитывается по `LastWriteTimeUtc` + размер), затем в БД, проверяет через `BlueprintGraphRules.Validate`; в `world_entities.slots` пишется только `{blueprintId}`, ответ содержит `applied: false` и вычисленные `slots`/`totalMass`/`stats` — массы ячеек не материализуются, пока сборка не делает переводы `TransferFlags.Linked` и сверку с TigerBeetle. UI `/blueprint-lab.html` — плоский список (метка, вещество по тирам, количество строкой, «×»), без canvas, ссылок и панорамирования; скорость/бак/сканер показаны как «—», потому что плоские ячейки не задают роли `engine`/`tank`/`scanner`. Тесты: `tests/Izotope.Core.Tests/BlueprintGraphRulesTests.cs`, `CustomBlueprintJsonTests.cs`, `tests/ui/blueprint-lab.test.js`. План: `Documents/plans/2026-12-09_16-30_blueprint_cells_with_mass.md`.
- `[Изменено 2026-12-09]` Свойство кормится содержанием. `SubstanceComposition` (`Izotope.Core/Simulation`) считает `SharePermille(substance, target)` по дереву `RecipeRegistry` рекурсивно, целочисленно, глубина ≤ 4, с защитой от циклов; `ShareScale = 1000`, `MinimumSharePermille = 10` (1%). `Contains` = доля ≥ порога, `PassesThreshold(9) = false`, `PassesThreshold(10) = true`. Точное совпадение `LedgerId` больше не требуется: материал `206` (Гелиос) даёт 300‰ протия `101`, `301` (Звёздное ядро) — 700‰ для `206`. `PropertyValue.AmountOf` считает ячейки по содержанию; `UsefulMass = Σ масса × доля / 1000`, `CellsMass` — масса кормящих ячеек, `EfficiencyPermille` — полезная доля, `IsSatisfied` — все вещества свойства содержатся. `CellShare` берёт максимум доли по веществам свойства, а не сумму, чтобы одна масса не учитывалась дважды. Остаток массы — балласт, входит в `totalMass`. `PropertyRules.ValidateUses` требует ячейку с `Mass > 0` и `Contains`; сообщение «В чертеже нет ячейки, содержащей вещество X (минимум 1%)». `CustomBlueprintPayload` отдаёт у свойства `substances[].sharePermille`, `cells`, `usefulMass`, `cellsMass`, `efficiencyPermille`, `required`, `satisfied`; у ячейки — `cells[].shares` с `sharePermille` и `usefulMass`. `GET /api/dev/blueprint-materials` отдаёт `shares` (доли всех целей, промилле > 0) для локального счёта покрытия; `GET /api/dev/blueprints/{id}` валидирует граф и отдаёт `400 {error, errors}` на невалидный или переполняющий. UI `/blueprint-lab.html`: бейджи `Скорость: 30% (300 полезных)` или «балласт»; панель свойства — `покрытие: 30% · полезная масса: 300 из 1000 · обязательно: выполнено / не заполнено (нужно ≥ 1%)`; сохранение блокируется по содержанию. План: `Documents/plans/2026-12-09_18-00_substance_containment.md`.
- `[Изменено 2026-12-09]` Свойство = канал, конструктор с чистого листа. `GameProperty` хранит `Id + Title + Substances + Reader`; `Reader` — свободный ключ `^[a-z0-9_.-]{1,40}$` или пусто (проверяет `PropertyRules.ValidateDraft(title, substances, reader)`). `PropertyCatalog.BuiltIn` заменён необязательным `Examples`; `PropertyFileStore` хранит только сохранённые свойства, без деления на built-in/override: `SeedExamples()` добавляет примеры без перезаписи, `ClearAll()` удаляет всё; эндпоинты `POST /api/dev/properties/seed-examples` и `POST /api/dev/properties/clear-all` (оба с `Idempotency-Key`), `POST/PUT` принимают `Reader`. `IPropertyConsumer` (`Izotope.Core/Blueprints`) описывает код механики (`Key/Title/Description`), `SpeedConsumer` (`speed`, `Value = 42 × efficiency / 1000`, кламп `1..420` при покрытии, `0` без канала), реестр `PropertyConsumers` в DI, `GET /api/dev/consumers` — только подсказка. `PropertyValue.ChannelOf(graph, key, properties)` объединяет ячейки всех свойств с ключом и берёт максимум доли на ячейку (без двойного счёта); `CustomBlueprintPayload` отдаёт у свойства `consumer`/`hasConsumer`, `active` (потребитель+покрытие), `pending` (ключ без потребителя), `draft` (пустой ключ), блок `channels` с `usefulMass`/`cellsMass`/`efficiencyPermille`/`value`. UI: `/property-lab.html` — свободный ключ с подсказкой и статусом, единый список, «Загрузить примеры»/«Очистить всё»; `/blueprint-lab.html` — `канал: speed → движение` или «без потребителя», блок «Каналы объекта». **Мир пока не материализует ячейки:** канал считается в превью, применение в полёте — после постройки с переводами `TransferFlags.Linked` и сверкой с TigerBeetle. План: `Documents/plans/2026-12-09_20-00_property_channels.md`. `[Изменено 2026-12-09]` `IPropertyConsumer.Evaluate(PropertyChannel)` — реестр `PropertyConsumers` работает только через интерфейс и не ссылается на `Features.*`; канал свойства считается по подключённым свойствам с тем же ключом, `active = hasConsumer && satisfied && covered`, добавлены `covered` и `status` (`draft`/`pending`/`active`/`uncovered`). Ключ нормализуется (`Trim().ToLowerInvariant()`), старый `Speed` читается как `speed`. `[Устарело 2026-12-10]` `IPropertyConsumer`/`PropertyConsumers`/`GET /api/dev/consumers` заменены контрактом `IGameMechanic`; см. запись ниже.
- `[Изменено 2026-12-10]` Механика = контракт. `IGameMechanic` (`Key/Title/Description/Parameters/Evaluate(MechanicContext)`) заменил `IPropertyConsumer`; `MechanicContext` несёт `Cells` (`MaterialFill`), `TotalMass`, `Properties`, `Parameters`, `Traits`, `Channel`; `MechanicResult` — `Flag`/`Number` + `Unit`; `MechanicParameter` — `Name/Title/Kind/DefaultValue/Description`. `GameProperty.Parameters` (`IReadOnlyDictionary<string,string>`, JSON `params`), `With(..., parameters)`; старые записи без `params` дают пустой словарь. `PropertyRules.ValidateParameters` проверяет имена `^[a-z0-9_]{1,32}$`, значения ≤ 64 и схему механики (неизвестный параметр или не число для Number → 400 на `POST/PUT/preview` и `seed-examples`). `PropertyMechanics` (`Find/Evaluate/Describe`) без ссылок на `Features.*`; `GET /api/dev/mechanics` отдаёт `key/title/description/parameters`, `GET /api/dev/consumers` — устаревший алиас. `SpeedMechanic` (`speed`, `base=42`, `min=1`, `max=420`; `base×efficiency/1000`, кламп, `0` без покрытия; `ValidateParameters`: `base≥0`, `min≥0`, `max≥min`). `CustomBlueprintPayload`: у свойства `mechanic`/`parameters`, у канала `kind` (`number`/`flag`), `value`, `unit`. **Мир пока не применяет механики, превью только считает.** План: `Documents/plans/2026-12-10_10-00_mechanic_contract.md`. `[Устарело 2026-12-10]` `IGameMechanic` переименован в `IMechanic`, мир получил `ITurnMechanic`/`MechanicTurnPhase`; см. запись ниже.
- `[Добавлено 2026-12-10]` Каркас подключаемых механик. `IMechanic` (`Key/Title/Description/Parameters/Evaluate`) в `Izotope.Core/Mechanics/`; `IStatefulMechanic` (`StateVersion/CreateInitialState/Migrate`), `ITurnMechanic.OnTick`, `ICommandMechanic` (`CommandSchema/Execute`), `CommandField` (`Text/Number/Entity/Ledger`), `MechanicRuntimeContext` (`EntityId/BlueprintId/StateJson/Turn/IWorldView`), `MechanicCommandContext`. Эффекты `TransferEffect/SetStateEffect/DeleteEntityEffect/EmitEventEffect/CreatePlayerEffect`; `IEffectHandler` + `EffectExecutor` в `Izotope.Infrastructure/Mechanics/` автосканирует обработчики, применяет по порядку, при ошибке откатывает применённое; переводы — `TransferFlags.Linked`. `world_entities.state JSONB` и `WorldEntityRecord.State`; `IMechanicEntityStore` (`GetEntitiesWithPropertiesAsync`, `UpdateMechanicStateAsync`, `FindNearbyAsync`); `world_events` и `mechanic_records` (`WorldEventRepository`, `MechanicRecordRepository`). `MechanicRegistry`/`PropertyMechanics` в DI; `MechanicTurnPhase : IServerTurnPhase` (`Order = 400`) вызывает `OnTick`, начальное состояние пишет `SetStateEffect`, эффекты — `EffectExecutor`; `CreatePlayerEffect` берёт id из `PlayerRepository.GetNextIdAsync`. API `GET /api/mechanics` и `POST /api/mechanics/{key}/execute` (Bearer + `Idempotency-Key`, валидация `CommandSchema`, текущий ход из `TurnStateRepository`). `GameProperty.Description` (JSON `description`, ≤ 1000) сохраняется и показывается в `/property-lab.html` и `/blueprint-lab.html`. Конкретных механик нет, кроме `speed`; командных механик нет. План: `Documents/plans/2026-12-10_16-00_mechanic_plugin_runtime.md`. `[Устарело 2026-12-10]` Появилась `construction` (команда + тик); см. запись ниже.
- `[Добавлено 2026-12-10]` Механика «Постройка». `MechanicParameterKind.Select` + `Options` с проверкой в `PropertyRules.ValidateParameters`; `CommandFieldKind.LedgerMap` с проверкой объекта `LedgerId → количество`; `IAsyncCommandMechanic`/`IAsyncTurnMechanic`. `MechanicRuntimeContext`/`MechanicCommandContext.AllProperties`/`AllCells`/`Blueprints`; `BlueprintInfo`/`IBlueprintView` (`BlueprintCatalogProvider` читает `LabBlueprintFileStore` и `CustomBlueprintRepository`). `BuildEntityEffect`/`BuildEntityEffectHandler`: `WorldRepository.AllocateEntityIdAsync` из `world_state.next_entity_id`, `world_entities` (`slots`, `properties`, `blueprint_id`, `parent_entity_id`), счета TigerBeetle, переводы `TransferFlags.Linked`; `BuildEntityPlanner` — чистый план. Категория `Base` (`BlueprintGraphRules.Categories`, `TemplateFor`, `EntityTemplates.Base`). `ConstructionMechanic` в `Server/Features/Mechanics/Construction/`: параметры `domain`/`tick_unit` (Select), `rate`/`queue`/`radius`; команда `blueprintId` + `components` (LedgerMap) + `targetEntityId`, проверки домена (`[Устарело 2026-12-10] space → только Ship`; сейчас `space: Ship/Base`, `ground: Base`), точного состава, очереди и радиуса; `state.construction.orders`; тик `hour` каждый ход, `day` раз в 24; прогресс `rate × (1000 + construction.speed − construction.slow) / 1000`; завершение создаёт объект, пишет `world_events`, удаляет заказ. `POST /api/mechanics/{key}/execute` принимает `entityId` (по умолчанию корабль), `GET /api/mechanics`/`/api/dev/mechanics` отдают `construction`. `ConstructionCommand` перед заказом проверяет баланс компонентов у плательщика (`SourceEntity` или строитель): нехватка → `MechanicCommandException` «Не хватает вещества X: нужно N, есть M». UI: `<select>` в `/property-lab.html`, `Base` в `/blueprint-lab.html`. План: `Documents/plans/2026-12-10_18-00_construction_mechanic.md`.
- `[Изменено 2026-12-11]` Штраф груза считается от общей массы: `cargo_penalty = cargoMass × cargoPenalty / totalMass` (cap 1000); `reference_mass` только для `amount`/`sqrt`. `SpeedMath.Compute(settings, usefulMass, mass, totalMass, cargoMass)`, `ShipStatsProvider` передаёт базу и общую массу отдельно, калькулятор принимает `totalMass`.
- `[Добавлено 2026-12-11]` Топливо: модификаторы и масса. `PermilleFuelModifier`; `FuelEconomyMechanic` (`fuel.economy`, `delta_permille` ‰); `ShipFuelProfile` (FuelSettings + модификаторы свойств/DI + масса слотов и груз). `FuelSettings`: `mass_mode`/`reference_mass`/`curve`/`cargo_penalty_permille`; `FuelMath` считает `ratio`/`amount`/`sqrt` и грузовую надбавку, `off` — прежний расход. `FuelTurnHandler`/`FuelEndpoint`/`SignalEndpoint` на `ShipFuelProfile`. План: `Documents/plans/2026-12-11_15-00_fuel_modifiers_and_mass.md`.
- `[Добавлено 2026-12-11]` Механика «Топливо». `FuelSettings.From` (число/`RandomSpec`, дефолты `FuelPhysics`) и `FuelMath` (сгорание с надбавкой ‰, остаток в энтропию, сбор с потолком, цена импульса, радиус); `FuelMechanic` (`fuel`, квант/ч); `ShipFuelSettingsProvider`; `FuelTurnHandler`/`FuelEndpoint`/`SignalEndpoint` читают свойство; `WorldRepository.FindNearestStarAsync`; `MechanicParameterKind.Ledger`. `GenesisSynthesisPlanner` округляет спрос до партии рецепта. План: `Documents/plans/2026-12-11_12-00_fuel_mechanic.md`.
- `[Добавлено 2026-12-11]` Механика «Топливный бак». `TankCapacity` (`tank.capacity`, default `FuelPhysics.DefaultTankCapacity=10000`, число/`RandomSpec`, максимум свойств, иначе hull); `TankMechanic` (`tank`, параметр `capacity` квант) в авторегистрации; `ShipStatsProvider` подменяет `TankCapacity` до `ComputeMaxSpeed`, топливо клампится по новой ёмкости. План: `Documents/plans/2026-12-11_10-00_tank_mechanic.md`.
- `[Изменено 2026-12-11]` Ползунки без связей. `material-lab.js`: traits/рецепт меняют только своё значение, числовые окна `n_*`/`rn_*` синхронизированы с ползунками и зажимаются 0..1000/бюджет; `#budgetHint`/`#recipeHint` показывают превышение, `saveTraits`/`saveRecipe` блокируют PUT при сумме больше бюджета. `.slider-num` — 64px monospace без спиннеров.
- `[Добавлено 2026-12-11]` Единицы и человеческие подписи параметров. `MechanicParameter.Unit`/`OptionLabels`, `CommandField.Unit`/`OptionLabels`; API отдаёт `unit`/`optionLabels`. Speed/construction/cargo/aging заполнены единицами; UI property-lab показывает единицы и русские select-подписи, construction/blueprint/map/material-lab — «квант», «квант/тик», «ед.», «0–1000».
- `[Добавлено 2026-12-11]` Механика «Старение». `AgingMechanic` (`Features/Mechanics/Aging/`, ключ `aging`): `lifetime_ticks` (Number, default 48, число/`RandomSpec`), `Evaluate` — тики, `CreateInitialState` — `{lifetime,progress,expired}`, `OnTick` +1 и одно событие «Срок жизни истёк», без удаления/переноса вещества. Авторегистрация через `IMechanic`; UI property-lab показывает «Срок жизни, тиков». План: `Documents/plans/2026-12-11_07-00_aging_mechanic.md`.
- `[Добавлено 2026-12-11]` Случайные параметры свойств (этап 3). `IRandomizer`/`Randomizer.Default`, `RandomParameter` (число или JSON `RandomSpec`); `PropertyRules.ValidateParameters` принимает оба; `MechanicContext`/runtime/command несут `Randomizer`/`Seed`; `SpeedSettings`/`ConstructionSettings`/`CargoCapacity` разрешают random, калькулятор принимает `seed`; UI property-lab — чекбокс «случайно» и JSON в `params`; превью отдаёт `parameterSamples`. Этап 4 не начат. План: `Documents/plans/2026-12-11_05-00_randomizer_module.md`.
- `[Добавлено 2026-12-11]` Случайные массы чертежей (этапы 1–2). `RandomSpec`/`RandomValue`, `RandomRules` (range/weighted/choice), `Randomizer`, `RandomSeed`/`RandomContext`; `BlueprintGraphNode.RandomMass` с валидацией и round-trip; `ToDefinition` — min/max из spec; Genesis бросает массу по seed `(worldSeed, entityId, blueprintId, cellId)` и раскладывает целевую массу; превью `randomMass`/`sampleMass`, `GET /api/dev/blueprints/{id}/samples`; UI-редактор случайной ячейки. Этап 3 (свойства) не начат. План: `Documents/plans/2026-12-11_05-00_randomizer_module.md`.
- `[Добавлено 2026-12-11]` UI-контракт скорости. `glyphs/self`/`navigation/status` — `speed`/`maxSpeed` из `ShipStatsProvider`, `speedUnit`/`speedIcon`. `ui-components.js|css` (`UI_ICONS`, `uiIcon`, `uiStat`, `uiButton`, `.ui-stat/.ui-icon/.ui-btn/.ui-unit/.ui-hint`); мостик и `/construction.html` используют компоненты. `docs/ui_contract.md` — эндпоинты, иконки, единицы, кнопки и Unity-маппинг. `MovementAndFuelPhase` принимает `IShipStatsProvider` и каждый тик берёт актуальную скорость; 0 — без шага. План: `Documents/plans/2026-12-11_02-00_ui_contract_speed.md`.
- `[Изменено 2026-12-11]` `PropertyFileStore` перечитывает `Data/game_properties.json` при изменении/удалении: хранит `LastWriteTimeUtc` + размер под `lock`, `Catalog`/`List`/`Add`/`Update`/`Delete`/`SeedExamples`/`ClearAll` вызывают `RefreshIfChanged()`, запись обновляет метку. Свойства из конструктора видны игровому серверу без рестарта.
- `[Добавлено 2026-12-11]` Скорость по свойству. `SpeedSettings`/`SpeedMath` (Core): `ratio`/`amount`/`sqrt`, `useful_factor`, `cargo_penalty`, clamp, 0 без покрытия; `SpeedMechanic` — 8 параметров с человеческими описаниями. `ShipStatsProvider` принимает `PropertyFileStore`/`TigerBeetleLedgerService?`, при ключе `speed` считает `MaxSpeed` (mass_mode `total`/`dry`/`withoutCargo`, груз из свободной массы), иначе прежний путь; `/api/ship/blueprint` берёт статы у провайдера. `POST /api/dev/mechanics/speed/calc` — dev-калькулятор без БД. UI: `description` под параметрами и блок «Проверить скорость» в `/property-lab.html`; в `/construction.html` подсказка об излишке массы. План: `Documents/plans/2026-12-11_00-30_speed_law_balance.md`.
- `[Добавлено 2026-12-10]` Стройка: минимум, план и UI. `ConstructionMath.ValidateMinimum` проверяет `actual >= expected` по каждому LedgerId, лишние вещества запрещены; излишек того же вещества увеличивает массу и ТТХ. `ConstructionCommand` хранит фактические компоненты. `ConstructionPlanService`/`ConstructionStatusService`; `GET /api/mechanics/construction/plan|status` (Bearer) отдают `required[]`/`queue`/`rate`/`tickUnit`/`estimatedTicks`/`canBuild`/`reasons` и заказы с прогрессом. UI `/construction.html` + `construction.js` (ключ из `localStorage['izo_api_key']`, список Ship/Base, таблица минимум/есть/хватает, увеличение массы, кнопка, очередь), ссылка в `index.html`. План: `Documents/plans/2026-12-10_23-00_construction_ui_and_minimums.md`.
- `[Добавлено 2026-12-10]` Механика «Трюм». `CargoMechanic` (ключ `cargo`, параметр `capacity` default 1000, `Evaluate` — кванты, `put`/`take` с `action` Select, `substance` Ledger, `amount` Number) возвращает один `TransferEffect`; проверки свойства, положительного amount, источник≠цель, переполнения и свободного баланса. `IWorldView.GetBalancesAsync` — все 58 веществ через TigerBeetle; `WorldView` принимает `TigerBeetleLedgerService?`. `CargoCapacity` (Core) берёт максимум `capacity` свойств `cargo`, иначе hull; `GET /api/ship/cargo` отдаёт `capacitySource`/`capacity`/`used`/`overCapacity`/`lines`. `CommandFieldKind.Select` + `CommandField.Options` в схеме и валидации. План: `Documents/plans/2026-12-10_22-00_cargo_mechanic.md`.
- `[Добавлено 2026-12-10]` Роли чертежей и респ корабля по роли. `BlueprintGraph.Roles` (JSON `roles`, пусто по умолчанию), `CustomBlueprintJson` round-trip, `BlueprintGraphRules.Validate` — формат `^[a-z0-9_.-]{1,40}$`, ≤10, без дублей (пустой список допустим). Роли в `LabBlueprintRequest`, `CustomBlueprintPayload`, `/api/dev/blueprints`, `/api/blueprints` (`BlueprintCatalogResponse.Roles`), UI `bpRoles`. `GenesisConfig.PlayerShip` (`SpawnRadius/Role/BlueprintId/Mass`); конфиг — `role: player_start`, пустой `blueprintId`, `mass: 5000000`. `GenesisSpawner`: explicit `blueprintId` → роль (ровно один Ship через `LabBlueprintCatalog.FindByRole`, иначе ошибка) → `bp_ship_starter`. `LabBlueprintCatalog.ComposeAligned` выравнивает состав по партиям рецептов, чтобы слоты и `MintToEntity` точно равнялись массе; Ship использует его в `GenesisComposition`. План: `Documents/plans/2026-12-10_20-00_player_ship_blueprint.md`.
- `[Изменено 2026-12-10]` Генезис из составов. `GenesisComposition.Build` строит `entityId → LedgerId → UInt128` (lab-чертёж Star/Planet масштабирует ячейки на массу шаблона через `DistributeExact`, иначе шаблонный/региональный состав). `GenesisSynthesisPlanner` не использует типы сущностей: глубина `Depth(sub)` вычисляется из рецептов, спрос агрегируется по глубинам, `PlanSynthesis` даёт партию, остаток — `Entropy`; план содержит `Emission`, `ToVault`, `MintToFreeSpace`, `MintToEntity`, `Entropy`. `WorldGenerator` делает `BIG_BANG→FREE_SPACE`, `MINT→FREE_SPACE`, `FREE_SPACE→VAULT`, `MINT→entity` (для глубины 0 — `FREE_SPACE→entity`), `FREE_SPACE→ENTROPY_SINK`. `GenesisSlotPopulator` для lab-чертежа раскладывает `MintToEntity` по ячейкам пропорционально весам (`DistributeExactParts`, `n{Id}`) и сверяет `FlattenTotalMaterials`; для остальных — старый `CelestialBlueprintFactory`. Стартовый протий входит в состав корабля. План: `Documents/plans/2026-12-10_12-00_genesis_from_blueprints.md`.
- `[Изменено 2026-12-10]` Сущность = экземпляр чертежа. `world_entities.blueprint_id TEXT NULL`, `properties JSONB NOT NULL DEFAULT '[]'` (ALTER IF NOT EXISTS), `WorldEntityRecord`/`WorldRepository` пишут/читают их. `GenesisConfig.spawn` (`{blueprintId,count,mass,placement}`) и `GenesisSpawner` создают экземпляры по lab-чертежам: состав из ячеек, `blueprint_id`, id свойств, `template_name` — категория (`Star`/`Planet`/`Ship`/`Custom`), `parent_entity_id` для планет. Старый путь без `spawn` — по шаблонам. `/api/world/map` добавляет `blueprintId`; `GenesisSlotPopulator.WithSlots` сохраняет `BlueprintId`/`Properties`; `PgWorldOverviewProvider` парсит `slots` через `BlueprintSerializer`, считает `AllocatedByTemplate` по слотам, `IsBalanced` с балансами сущностей, корабль — из `players[1001]`.
- `[Добавлено 2026-12-07]` Связка: `BlueprintGraphRules.SumTraits` берёт живой `MaterialTraitRegistry.Default`. `BlueprintObjectStats` переносит этот профиль на объект без массы. `ShipStatsProvider` оставляет расчёт по массе, если кванты в слотах уже лежат.
- `[Добавлено 2026-12-07]` Гайд чтения осей: `Documents/trait_guide.md`. Новое свойство объекта — формула из восьми чисел. Срок стены, сбор/расщепление и такт станка в гайде; в код они ещё не перенесены.
- `[Добавлено 2026-12-07]` Конструкторы живут отдельно: `src/Izotope.Constructors`, порт `5180`. Файлы `Data/material_traits.json`, `Data/game_properties.json`, `Data/lab_blueprints.json` читает игровой сервер при старте.
- `[Добавлено 2026-12-07]` Конструктор свойств `/property-lab.html` редактирует и заготовки: оси и доли из 1000 пишутся в `game_properties.json`. Полёт стартового корабля эту карточку пока не читает. `[Устарело 2026-12-14]` Свойство больше не хранит оси. Полёт читает ключ `speed`.
- `[Добавлено 2026-12-07]` Конструктор свойств `/property-lab.html`. Черновики пишутся в `Data/game_properties.json`. Подключение и веса живут в графе лабораторного чертежа. Вклад считается `PropertyValue`: ноль означает, что способности нет. `[Устарело 2026-12-14]` Весов на чертеже нет: `BlueprintPropertyUse` — только `PropertyId`.
- `[Изменено 2026-12-14]` Актуальная схема свойства: `Id + Title + Substances + Reader + Parameters`. Ячейка кормит канал при доле вещества ≥ 1%. Ключи с кодом: `speed`, `cargo`, `tank`, `fuel`, `fuel.economy`, `aging`, `construction`. Пример `scanner` в `PropertyCatalog.Examples` закона не имеет. Оси — легаси, `docs/trait_axes.md`.
- `[Изменено 2026-12-09]` Свойство ссылается на вещества напрямую: `GameProperty.Substances` (`IReadOnlyList<LedgerId>`). Оси, `Mode`, `Threshold`, `ReadRoles`, `StarterWeights`, а также веса и `NodeIds` у `BlueprintPropertyUse` удалены. `PropertyRules.ValidateDraft(title, substances)` проверяет реестр 58 веществ, `ValidateUses` требует ячейку чертежа с веществом свойства. `PropertyValue.AmountOf` считает число таких ячеек. Встроенные: `speed` ← T1_compound00 (101), `cargo` ← T0_precursor00 (1), `tank` ← T0_precursor03 (4), `scanner` ← T0_precursor06 (7). Старые `game_properties.json` с `axes` читаются без веществ и требуют правки. `[Добавлено 2026-12-09]` Фронтенд `/property-lab.html` переведён на два выпадающих списка (тир → вещество) и чипы. Имена веществ — латиница с тировым префиксом `T0_`…`T3_`; русские названия убраны со страниц `property-lab`, `blueprint-lab`, `material-lab`, `map`. `[Добавлено 2026-12-09]` `/property-lab.html` показывает состав выбранного в списке вещества деревом `T3 → T2 → T1 → T0`: заголовок с выходом корня (`outputAmount`, `выход 100`), у каждой ступени tier 1–3 свой выход (`выход 10`), у прекурсора только количество, плюс точный итог `Итого на точную партию {batch} ({множитель} × выход {outputAmount}): T0_X 21` из полей `precursors`/`batch` ответа `GET /api/dev/materials`. Пустые `inputs`: «чистый прекурсор» при `tier === 0`, «рецепт не найден» при `tier > 0`. Циклы обрываются `Set`-ом посещённых `ledgerId`, глубина `MAX_COMPOSITION_DEPTH = 5`, отступы — классы `.comp-row.l1…l5`. Блок «Где используется» (`.usage-block`): другие свойства из `GET /api/dev/properties` с тем же `LedgerId`. Логика состава и использования вынесена в `wwwroot/property-lab-composition.js` (подключается до `property-lab.js`), синхронизацию превью делает `syncPreviewFromPick()`, `renderForm()` ставит селект на первое вещество карточки. Тесты — `tests/ui/property-lab-composition.test.js`. План: `Documents/plans/2026-12-09_14-00_property_lab_composition.md`.
- `[Добавлено 2026-12-07]` Трюм: `CargoHoldMath` берёт плотность и распад слота `hull`. `GET /api/ship/cargo` показывает предел и стопки сверх массы слотов; протий в пределах бака остаётся топливом. Чертёж `bp_container_standard` — оболочка из Опоры и безлимитный слот груза. В мир контейнеры не спавнятся.
- `[Изменено 2026-12-09]` Имена веществ: словари `T0`–`T3` в `SubstanceNames` убраны, дефолт считается как `T{tier}_{slug}{NN}` (`precursor`/`compound`/`material`/`conglomerate`, индекс два знака). Хвост после фиксированного `T{n}_` правится в `/material-lab.html`; `PUT`/`DELETE /api/dev/materials/{ledgerId}/name` (обязателен `Idempotency-Key`) пишут `Data/substance_names.json` через `SubstanceNameFileStore`. `GET /api/dev/materials` отдаёт `defaultName`, `prefix`, `editable`, `nameOverridden`; хвост 1–40 символов `[A-Za-z0-9_-]`. Рецепты, `LedgerId` и ярусы не менялись.
