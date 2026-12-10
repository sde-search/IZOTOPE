# IZOTOPE — Инструкции для AI-агента
Общашься только на русском языке
- **Память агента:** `Documents/AGENT_MEMORY.md` — краткая карта состояния, файлов, механик и пробелов. Читай её первой, чтобы не перечитывать проект; обновляй при изменениях.
## О проекте
Асинхронная пошаговая (WEGO, расчет хода в 00:00) космическая стратегия на C# (.NET 10), PostgreSQL и TigerBeetle с абсолютным законом сохранения вещества.


## Правило.
Любое изменение — код, данные, конфиги, скрипты, UI, тесты, документация, архитектурное решение — сопровождается краткой записью в AGENTS.md в том же коммите. Запись — часть Definition of Done наравне с dotnet build и dotnet test.
В разделе шесть блоков:
1. Что считается изменением — фичи, механики, эндпоинты, API/JSON/схема БД, Data/*.json, UI и конструкторы, тесты и валидаторы, скрипты и конфиги, архитектурные решения, удаления/переименования. Исключение — опечатки и форматирование.
2. Куда писать — архитектура и подсистемы → «Актуальные подсистемы»; статус шага → «Порядок работ» и живой план; правила → «Стиль работы». AGENTS.md — единственный журнал верхнего уровня, подробности в docs/ и Documents/plans/.
3. Формат — 1–3 строки «что сделано, зачем, где» + маркеры [Добавлено] / [Изменено] / [Устарело]. Старое не удаляется, противоречия снимаются пометкой. Имена как в коде, числа и лимиты явно.
4. Когда — в том же коммите до пуша; отдельный коммит «документация потом» запрещён; при откате — запись с причиной.
5. Чек-лист перед коммитом — сборка, тесты ядра, UI-тесты, строка в AGENTS.md, отсутствие противоречий с docs/substances.md.
6. Запреты — коммит без записи, удаление старых записей, «работает» без проверки, запись без сути; при конфликте с указанием пользователя — выполнить указание и зафиксировать отступление.

## Поиск символов
Индекс символов: файл `.tags` в корне (не коммитится, в `.gitignore`). Чтобы найти определение, выполни:
  grep -P '^ИМЯ\t' .tags
Перед поиском, если код менялся без коммита, пересобери индекс:
  ctags -R --fields=+n --languages=C#,JavaScript --exclude=.git --exclude=node_modules --exclude=bin --exclude=obj -f .tags .
Не читай весь проект, открывай только файл и строку из результата.

`[Добавлено 2026-12-09]` Проверено: Universal Ctags 5.9.0, индекс на 249 `.cs` + JS — 2 219 строк (332 КБ), пересборка ~0,03 с. Класс `ИМЯ` → `c`, метод → `m`, свойство → `p`, функция JS → `f`, есть `line:` и `class:`. Поиск по `class:` уточняет одноимённые члены: `grep -P '^AcceptsCategory\t.*\tclass:BlueprintSlotDef' .tags`. Флаги `--languages=C#,JavaScript --exclude=bin --exclude=obj` обязательны: без них в индекс попадают `obj/*.json` (18 МБ, ~95% мусора) и определение ищется среди дублей. Предупреждения `ignoring null tag` от ctags — анонимные функции, безопасны; `Program` (топ-левел `Program.cs`) не индексируется, потому что генерируется в `obj/`.



## Жесткие архитектурные правила (НАРУШАТЬ ЗАПРЕЩЕНО)
1. **Закон сохранения вещества:**
   - Никаких `float`, `double` или `decimal` для учета массы, ресурсов и энергии — только `UInt128` (целые кванты).
   - Остатки от деления никогда не отбрасываются: они обязаны уходить в счет энтропии/космической пыли сектора (`ENTROPY_SINK` используется именно для неделимых остатков деления, а не как искусственный «слив» игровых ресурсов).
   - TigerBeetle — единственный источник правды о балансах. В PostgreSQL запрещено хранить авторитативные балансы ресурсов.
   - Любые составные операции (крафт, добыча с потерями, синтез) делаются строго через `TransferFlags.Linked`.
   - **Полный реестр веществ (LedgerId, составы, объекты) — в `docs/substances.md`.** Этот файл — единственный источник правды; любое изменение в механике веществ, БД или API должно сопровождаться обновлением этого документа.
2. **Functional Core, Imperative Shell:**
   - `Izotope.Core` не имеет зависимостей от БД, сети и ASP.NET. Все расчеты возвращают чистый `ExecutionPlan`.
   - Запросы в Postgres и TigerBeetle живут только в `Izotope.Infrastructure`.
3. **Расширяемость:**
   - Новые игровые механики добавляются как вертикальные срезы в `Izotope.Server/Features/<FeatureName>/`.
   - Новые шаги расчета хода в 00:00 реализуются как `ITurnPhase`.
   - Сущности строятся через композицию (`WorldEntity` + `JSONB` компоненты), без глубокого ООП-наследования.
4. **API и протокол:**
   - Все `UInt128` и 128-битные ID сериализуются в JSON строго как строки.
   - Все мутирующие эндпоинты обязаны принимать `Idempotency-Key`.
5. **UI**
   - Весь UI разрабатывается чтак что его можно испотзовать как для web интерфейса так и для unity. (кнопки, поля ввода и всё остальное)

## Масштабируемость вширь и вглубь (AI-Native архитектура)
- **Размер файлов:** строго 1 публичный тип на файл, целевой размер — до 200 строк. При росте логики разбивай на мелкие композитные классы.
- **Строгие доменные типы:** запрещено использовать сырые `ulong` и `UInt128` в сигнатурах игровой логики. Используй строгие `readonly record struct` (`EntityId`, `LedgerId`, `AccountId`, `SubstanceId`, `QuantumMass`, `QuantumEnergy`, `SectorHeat`).
- **Конвейеры вместо монолитов:** любая глубокая симуляция (химия, энтропия, сканирование, движение) строится как набор независимых правил/модификаторов (`IChemistryRule`, `IEntropyModifier` и т.д.), а не как один большой метод с `if/else`.
- **Изоляция фич и авторегистрация:** папки внутри `Izotope.Server/Features/` не имеют права ссылаться друг на друга. Все реализации `ITurnPhase`, правил симуляции и эндпоинтов должны подхватываться в DI автоматически через сканирование сборок.
- **Архитектурные тесты:** в `Izotope.Core.Tests` должны поддерживаться тесты (через рефлексию), автоматически проверяющие отсутствие запрещенных зависимостей, отсутствие `float/double/decimal` в `Core` и изоляцию фич.

## Команды проверки
После любых изменений кода обязательно прогоняй проверку и не считай задачу выполненной, пока она не пройдет:
- Сборка: `dotnet build`
- Тесты: `dotnet test`

## Обязательный живой прогон сервисов
Если задача затрагивает реальные сервисы (PostgreSQL, TigerBeetle, Genesis, Server),
после успешного `dotnet test` обязательно выполни живой прогон:

1. **Docker:** убедись, что контейнеры запущены (`docker compose ps`).
2. **Genesis:** запусти `dotnet run --project src/Izotope.Genesis` и проверь, что генерация
   завершилась без ошибок, а баланс материи в консоли сошёлся (`Conservation check: PASS`).
3. **API:** запусти `Izotope.Server` в фоне, проверь реальный ответ
   `curl -s http://localhost:5174/api/world/overview`:
   - `isWorldGenerated: true`
   - `conservationSummary` присутствует
   - `isBalanced: true`
   - Все счётчики сущностей и координаты корабля непусты
4. Останови фоновый сервер после проверки.
5. Если на любом этапе возникает ошибка — исправь её, перепрогони тесты
   и повтори живой прогон до чистого результата.

## Стиль работы
- Перед написанием кода для новой фичи сначала предложи краткий план (какие файлы создашь/изменишь) и сразу запиши его отдельным markdown-файлом в `Documents/plans/` с датой и временем в имени: `YYYY-MM-DD_HH-MM_<тема>.md`.
- Перед работой сверяйся с `docs/`, `Documents/` и `Documents/plans/` как с документацией проекта. Реестр веществ — только `docs/substances.md`.
- Не рефактори код, не относящийся к текущей задаче.
- При добавлении формул в `Izotope.Core` всегда пиши юнит-тест, проверяющий, что сумма балансов (с учетом энтропии) не изменилась.
- **После любых изменений в архитектуре, механике, API, БД или реестре сущностей/веществ обязательно актуализируй соответствующие файлы в `docs/`, `Documents/` и `AGENTS.md` в рамках той же ветки до финального коммита. Документация не должна расходиться с кодом.**
- **`[Добавлено 2026-12-09]` Каждое изменение и нововведение в проекте кратко фиксируется в `AGENTS.md` в том же коммите.** Полное правило — раздел «Фиксация изменений в AGENTS.md» ниже. Запись — часть Definition of Done наравне со сборкой и тестами.
- При обновлении документации **дополняй** (с меткой `[Добавлено]` при необходимости), не удаляя существующие заметки и идеи без явного указания.

## Фиксация изменений в AGENTS.md (`[Добавлено 2026-12-09]`)

**Правило.** Любое изменение в проекте — код, данные, конфиги, скрипты, UI, тесты, документация, архитектурное решение — сопровождается краткой записью в этом файле **в том же коммите**. Запись — обязательная часть Definition of Done, наравне с `dotnet build` и `dotnet test`. Изменение без записи считается незавершённым и не коммитится.

### 1. Что считается изменением

Запись требуется для:

- новой фичи, механики, свойства, закона хода, эндпоинта, команды, вкладки или страницы;
- любого изменения поведения, включая багфикс, который меняет видимое поведение (даже если код стал «правильнее»);
- изменения API, формата JSON, схемы PostgreSQL, файлов `src/Izotope.Server/Data/*.json`, состава полей запроса/ответа;
- правки UI: страница, скрипт, стиль, поведение конструкторов (`material-lab`, `property-lab`, `blueprint-lab`, `map`, мостик);
- нового или изменённого теста, проверки, валидатора, лимита, порога, правила;
- скриптов запуска/остановки/деплоя, `docker-compose`, конфигурации, `launchSettings`;
- архитектурного решения, нового запрета или разрешения, смены владельца источника правды;
- удаления или переименования файла, типа, эндпоинта, поля.

Не требует записи: исправление опечатки, чистое форматирование, комментарий без изменения поведения. Если такой правки нет в списке — она всё равно упоминается одной строкой в сообщении коммита.

### 2. Куда писать

- Архитектура, подсистемы, API, БД, реестр веществ, конструкторы, страницы UI → раздел «Актуальные подсистемы и документы».
- Статус шага, сделанное/оставшееся, очередь работ → «Порядок работ» и живой план в `Documents/plans/`.
- Правило поведения агента, процесса, проверки → «Стиль работы» или профильный раздел.
- Если запись не подходит ни к одному разделу — новый раздел с меткой `[Добавлено YYYY-MM-DD]` в конце подходящей части файла.

`AGENTS.md` — единственный журнал изменений верхнего уровня. Не создавать параллельный файл-журнал; подробности живут в `docs/` и `Documents/plans/`, а в `AGENTS.md` остаётся краткая строка со ссылкой.

### 3. Формат записи

- Одна–три строки: **что** сделано, **зачем**, **где** (файл, эндпоинт, страница), ссылка на план или документ.
- Маркер состояния: `[Добавлено YYYY-MM-DD]`, `[Изменено YYYY-MM-DD]`, `[Устарело YYYY-MM-DD]`.
- Существующие записи не удалять и не переписывать задним числом. Устаревшая запись помечается `[Устарело YYYY-MM-DD]`, новая добавляется рядом и описывает текущее состояние.
- Любое противоречие со старой записью обязательно снимать: старая → `[Устарело]`, новая → `[Изменено]`/`[Добавлено]`. Два взаимоисключающих правила в файле без пометки недопустимы.
- Имена и термины — как в коде (`GameProperty`, `BlueprintGraph`, `POST /api/blueprints/install`, `material_traits.json`), чтобы запись можно было сверить `grep`-ом.
- Числа, лимиты, пороги, единицы измерения указывать явно.
- Не дублировать полный текст плана: только суть и ссылка на план/документ.

### 4. Когда писать

- В том же коммите, до пуша. Отдельный коммит «документация потом» запрещён.
- Если шаг разбит на несколько коммитов: запись делает коммит, меняющий поведение или архитектуру; последующие коммиты уточняют её.
- При завершении шага живого плана: обновить статус шага в плане **и** короткую строку в `AGENTS.md`.
- При откате изменения: запись об откате с датой, причиной и тем, что вернули.

### 5. Чек-лист перед коммитом

- `dotnet build` — без ошибок.
- `dotnet test` — зелёный; для фронтенда — `cd tests/ui && npm test`.
- В `AGENTS.md` есть строка о текущем изменении с корректной датой и маркером.
- Запись не противоречит коду, `docs/` и `docs/substances.md` (реестр веществ — единственный источник правды).
- Устаревшие записи помечены, а не удалены.
- Сообщение коммита и запись в `AGENTS.md` описывают одно и то же изменение.
- В отчёте разделены «тесты ядра» и «поведение UI»; если проверка не запускалась — так и написано.

### 6. Запреты

- Нельзя коммитить изменение без записи в `AGENTS.md`.
- Нельзя удалять старые или чужие записи без явного указания пользователя.
- Нельзя писать «работает», если проверка не запускалась; указывать, что именно проверено и чем.
- Нельзя оставлять запись противоречащей коду или другой записи этого файла.
- Нельзя заменять запись ссылкой на план без сути изменения.
- Если правило конфликтует с прямым указанием пользователя — выполняется указание пользователя, а отступление фиксируется в `AGENTS.md` отдельной строкой.

## Порядок работ (`[Добавлено 2026-12-08]`)

Живой план: `Documents/plans/2026-12-08_19-39_constructors_then_laws.md`.

Сначала конструкторы (вещество, свойство, чертёж). Потом ты собираешь планету и корабль. Потом сервер оживляет экземпляр чертежа. Новая механика — свойство с меткой `Reader` и один закон на эту метку. Класса «Корабль» и «Планета» в новой механике нет. Старые планы в `Documents/plans/` — история, не очередь. Отчёты удалены.

Пока это не сделано, мир всё ещё рождается из шаблонов, а `CelestialBlueprintCatalog` — второй реестр чертежей, который лаборатория не редактирует. `PropertyValue` не смотрит массу. Полёт читает фолбэк `42`, если слоты пустые.

## Делегирование субагентам (`[Добавлено 2026-12-09]`)

Я обязан использовать субагентов для любой работы, которую можно распараллелить или делегировать:

| Задача | Субагент | Модель |
|---|---|---|
| Поиск файлов, grep, обзор структуры | `explore` | `opencode-go/claude-haiku-5-5` |
| Написание кода по готовому плану | `general` | `opencode-go/deepseek-v4.1-flash` |
| Ревью кода, проверка архитектуры | `reviewer` | `opencode-go/deepseek-v4-pro` |

**Когда звать:**
- **Следопыт** — перед началом работы над задачей, чтобы понять, какие файлы трогать. Всегда, если задача затрагивает больше одного файла.
- **Строитель** — когда план утверждён и задача расписана по файлам. Не писать код самому, если это может сделать субагент.
- **Хранитель** — перед каждым коммитом, после `dotnet test`. Проверяет закон сохранения, `float`/`double` в Core, изоляцию фич.

Я координирую, собираю результаты, проверяю сборку (`dotnet build`), тесты (`dotnet test`), делаю коммит и пуш. Не выполнять работу субагента за него.

## Definition of Done для фронтенда (`[Добавлено 2026-12-09]`)

Изменение в `src/Izotope.Server/wwwroot/` считается готовым только после поведенческого прогона:

```
cd tests/ui && npm install && npm test
```

Правила отчёта:
- Нельзя писать «работает», если проверено только `curl` («сервер отдал HTML», «API вернул JSON»). Это проверка транспорта, не поведения.
- `dotnet test` покрывает ядро, не фронтенд. Нельзя переносить его зелёный результат на UI.
- В отчёте разделять: «тесты ядра: N/N» и «поведение UI: N/N» — разные строки.
- Если проверка не запускалась — писать прямо «в браузере не проверял».
- Новый UI-сценарий (кнопка, форма, сохранение) добавляется тестом в `tests/ui/`.

`jsdom` — только dev-зависимость для проверки. На прод-сервер не влияет, сборщиков нет.

## Актуальные подсистемы и документы (`[Добавлено]`)
- **Вещества и крафты:** `docs/substances.md` (58 веществ, 4 яруса), `docs/crafts.md` (таблица крафтов игрока).
- **Галактика:** `Documents/spiral_galaxy.md` — асимметричная 4-рукавная спираль, галактическое ядро с центральным «оком», звёзды-мосты в войдах, 3-слойная региональная химия (радиальный градиент, 4 поля провинций, 20 очагов редких веществ), 4-эпохный генезис (`LayeredGenesisPlanner`, `FREE_SPACE = 0`).
- **Время и ходы:** фоновый часовой таймер `HourlyTurnService` + потокобезопасный `TurnProcessor` (`SemaphoreSlim`), `GET /api/turns/clock`; ручные тики `+1ч`/`+24ч` (`POST /api/admin/tick`) — только под DEV-флагом `Simulation:AllowManualTick`.
- **Навигация, глифы и журнал:** стабильные глобально исследованные глифы (`GlyphCodec.EncodeStable` + `explored_sectors`), целочисленный полёт по азимуту `0°–359°` (`DirectionTable`, без кнопки «Стоп`), постоянный журнал событий `player_events` (`GET /api/events`, без автоудаления).
- **Волны и физический чат:** `ScannerPhysics`, `WaveGeometry`, `signal_waves`, `pending_echoes` (отражённое эхо сканера, предупреждение цели `scan_alert`, физический чат `chat_in`, визуализация на `/map.html`).
- **Независимые конструкторы (`[Добавлено]`):** `dotnet run --project src/Izotope.Constructors` на `http://localhost:5180`. Вещества, свойства и чертежи пишут файлы в `src/Izotope.Server/Data/`. Игровой сервер читает их при старте. Страницы также открываются с мостика.
- **Конструктор свойств (`[Добавлено]`):** `/property-lab.html`. Свойство задаёт оси, доли из 1000, роли слотов и читателя. Скорость, трюм, бак и сканер правятся там же, правка ложится поверх заготовки в `game_properties.json`. Процесс без метода хода всё равно ставится на чертёж, и объект, собранный по нему, этот процесс получает. Ноль по формуле — способности нет. Полёт стартового корабля пока считает прежняя формула.
- **Трюм и контейнер (`[Добавлено]`):** `bp_container_standard` — оболочка из Опоры (`1`) и слот любого вещества без верхнего предела. `GET /api/ship/cargo` делит балансы корабля на слоты, бак и трюм. Вместимость трюма считается из плотности и распада корпуса (`CargoHoldMath`) и не создаёт квантов. Добыча с планеты ещё не пишет в трюм. План — `Documents/plans/2026-12-07_09-13_cargo_hold_foundation.md`.
- **Топливная система:** `Documents/fuel_system.md` — `Protium (101) → Slag (216)` в трюм (`410/ч`, `+3%` при `receive`, `100` за импульс/чат, расширяемый `IFuelConsumptionModifier`), сбор `CoronaPlasma (302)` от ближайшей звезды на стоянке (`840/ч` в `silence`, `100/ч` при активной антенне), запрет одновременного `radar-active` в полёте (`GET /api/ship/fuel`).
- **Редактор 58 веществ (`[Добавлено]`):** `/material-lab.html` — правит восемь характеристик существующих веществ, новые LedgerId не создаёт. Состав показывается деревом рецепта. Отличия от расчёта пишутся в `src/Izotope.Server/Data/material_traits.json` и сразу попадают в `MaterialTraitRegistry.Default`.
- **Лаборатория чертежей (`[Добавлено]`):** `/blueprint-lab.html` — служебный конструктор связанных слотов. Слот задаёт вещество без количества. `PUT /api/dev/blueprints` пишет граф в `custom_blueprints`; чертёж сразу входит в `GET /api/blueprints`. Сумма живых векторов веществ становится профилем чертежа. Объект без собственной массы получает из него скорость, щит, бак, жизнеобеспечение и расход (`BlueprintObjectStats`). Если масса в слотах уже есть, ТТХ по-прежнему считает `EntityStatsCalculator` по этим же векторам. `[Добавлено 2026-12-08]` Категории `Star` и `Planet` — для звёзд и планет. Роль слота свободное имя (`fusion`, `corona`), не только список корабля. Свойство на чертеже хранит `NodeIds` — конкретные ячейки, которые его кормят; пусто значит чтение по ролям свойства. Превью считает число и для черновика без читателя: `active` только с читателем, `pending` показывает, что закона ещё нет. `[Устарело 2026-12-09]` «Слот без количества», связи по углам, роль слота и `NodeIds` больше не действуют: см. запись ниже.
- **Чертёж = ячейки с массой (`[Изменено 2026-12-09]`):** `BlueprintGraphNode` хранит `UInt128 Mass` (в JSON строкой через `UInt128StringJsonConverter`); ячейка — `Label + LedgerId + Mass`, все ячейки обязательны (`Mass > 0`), чертёж — плоский список, `BlueprintGraph.Links` необязателен и игнорируется. `BlueprintGraphRules.ToSlotNode(graph)` переносит ячейки в `SlotNode` (`n{Id}`) без округлений; `PropertyRules.ValidateUses` требует ячейку с массой > 0 для каждого вещества свойства. Превью и `PUT /api/dev/blueprints` отдают `mass` ячеек, `totalMass`, `byLedger` и `stats` из `EntityStatsCalculator.Default`; `POST /api/blueprints/install` записывает массы в `world_entities.slots`, lab-чертёж ищется в БД, затем в файле `Data/lab_blueprints.json`. Старые lab-чертежи без `mass` читаются как `0` и требуют пересоздания. План: `Documents/plans/2026-12-09_16-30_blueprint_cells_with_mass.md`. `[Устарело 2026-12-09]` Установка больше не пишет массы в `world_entities.slots`; источник lab-чертежа — файл, затем БД. См. запись ниже.
- **Установка lab-чертежа — предпросмотр, роли не считаются (`[Изменено 2026-12-09]`):** `POST /api/blueprints/install` пишет в `world_entities.slots` только `{"blueprintId": "..."}` и возвращает `applied: false`, вычисленные `slots`/`totalMass`/`stats` и `note`; переводов в TigerBeetle (`TransferFlags.Linked`, сверка сумм) и материализации масс ещё нет — это пробел, закрывается вместе со сборкой. Источник lab-id — сначала `LabBlueprintFileStore` (файл конструкторов, перечитывается по `LastWriteTimeUtc` + размер), затем `CustomBlueprintRepository`. Превью помечает `roleStatsAvailable: false`: плоские ячейки не задают роли `engine`/`tank`/`scanner`, поэтому скорость/бак/сканер — «—»; масса, щит и жизнеобеспечение считаются. Потолок массы ячейки — `MaxCellMass = 10^30`; `LinkCount` теперь 0, и `+5` щита за связь больше не начисляется. План: `Documents/plans/2026-12-09_16-30_blueprint_cells_with_mass.md`.
- **Свойство как правило (`[Добавлено 2026-12-08]`):** `GameProperty` хранит `Mode` (`ratio` тяга/масса, `threshold` порог качества, `capacity` доля ячейки от корпуса) и `Threshold`. Режим и порог правятся в `/property-lab.html` и сохраняются в `game_properties.json`. Закон хода читает свойство по `Reader`; пустая метка означает черновик. `[Устарело 2026-12-09]` `Mode`/`Threshold` в `GameProperty` больше нет: свойство — канал, см. запись ниже.
- **Свойство = вещества (`[Изменено 2026-12-09]`):** `GameProperty` хранит `Substances` вместо осей и режимов; `BlueprintPropertyUse` — только `PropertyId`. `PropertyRules.ValidateDraft` проверяет минимум одно вещество из реестра 58 без дублей, `ValidateUses` требует ячейку чертежа с этим веществом, `PropertyValue.AmountOf` считает такие ячейки. Встроенные: `speed` ← T1_compound00 (101), `cargo` ← T0_precursor00 (1), `tank` ← T0_precursor03 (4), `scanner` ← T0_precursor06 (7). Старые `game_properties.json` с `axes`/`mode`/`threshold` читаются без веществ и требуют пересоздания. План: `Documents/plans/2026-12-09_08-50_property_substances.md`. `[Добавлено 2026-12-09]` Фронтенд переведён: `/property-lab.html` — два выпадающих списка (тир → вещество), кнопка «Добавить», чипы с «×»; русских названий веществ больше нет. `[Добавлено 2026-12-09]` Имена веществ — тировый префикс `T0_`…`T3_` (`SubstanceNames.GetName`), латиница везде; `CompoundName`/`PrecursorName` режут префикс до первого `_`; добавлен `TierOf`. `[Устарело 2026-12-09]` Точное совпадение `LedgerId` больше не требуется: ячейка кормит свойство, если содержит его вещество с долей ≥ 1%. См. запись ниже. `[Устарело 2026-12-09]` `PropertyCatalog.BuiltIn` и деление на встроенные/черновики отменены: каталог — только сохранённые свойства, встроенные карточки стали необязательными примерами. См. запись ниже.
- **Свойство кормится содержанием ≥ 1% (`[Изменено 2026-12-09]`):** ячейка кормит свойство, если её вещество содержит нужную цель с долей не меньше `MinimumSharePermille = 10` (шкала `ShareScale = 1000`), а `CellShare` берёт максимум по веществам свойства; точное совпадение `LedgerId` не требуется. `PropertyValue.UsefulMass` отделяет полезную массу, остаток — балласт в общей массе; ответы превью отдают `sharePermille`/`usefulMass`/`cellsMass`/`efficiencyPermille`, UI показывает доли и блокирует непокрытое свойство. `GET /api/dev/blueprints/{id}` валидирует граф и отдаёт `400 {error, errors}` на невалидный или переполняющий. План: `Documents/plans/2026-12-09_18-00_substance_containment.md`.
- **Свойство = канал, конструктор с чистого листа (`[Изменено 2026-12-09]`):** `GameProperty` = `Id + Title + Substances + Reader`, ключ свободный (`^[a-z0-9_.-]{1,40}$` или пусто); `PropertyCatalog.BuiltIn` заменён необязательным `Examples`, каталог по умолчанию — только сохранённые свойства, `SeedExamples()`/`ClearAll()` (`POST /api/dev/properties/seed-examples|clear-all`), `POST/PUT` принимают `Reader`. `IPropertyConsumer` (`Key/Title/Description`) и `SpeedConsumer` (`speed`, `42×efficiency/1000`, кламп 1..420), `GET /api/dev/consumers` — подсказка; `PropertyValue.ChannelOf` объединяет ячейки одного ключа и берёт максимум доли на ячейку. Превью отдаёт `consumer`/`hasConsumer` и `channels`; `active` = потребитель+покрытие, `pending` = ключ без потребителя, `draft` = пустой ключ. **Мир пока не материализует ячейки:** канал работает в превью, полёт — после постройки с переводами в TigerBeetle. План: `Documents/plans/2026-12-09_20-00_property_channels.md`. `[Изменено 2026-12-09]` `IPropertyConsumer.Evaluate(PropertyChannel)` — реестр работает только через интерфейс, без `Features.*`; канал считается по подключённым свойствам, `active = hasConsumer && satisfied && covered`, статусы `draft/pending/active/uncovered`; ключ нормализуется к нижнему регистру (`Speed` → `speed`). `[Устарело 2026-12-10]` `IPropertyConsumer`/`PropertyConsumers`/`GET /api/dev/consumers` заменены `IGameMechanic`/`PropertyMechanics`/`GET /api/dev/mechanics`; `consumers` остаётся алиасом. См. запись ниже.
- **Механика = контракт (`[Изменено 2026-12-10]`):** `IGameMechanic` (`Key/Title/Description/Parameters/Evaluate`) заменил `IPropertyConsumer`; `MechanicContext` несёт `Cells` (`MaterialFill`), `TotalMass`, `Properties`, `Parameters`, `Traits` и `Channel`, `MechanicResult` различает `Flag`/`Number` с `Unit`, `MechanicParameter` — `Name/Title/Kind/DefaultValue/Description`. `GameProperty.Parameters` (JSON `params`), `With(..., parameters)`; `PropertyRules` проверяет имена `^[a-z0-9_]{1,32}$`, значения ≤ 64 и схему механики; неизвестный параметр или не число → `400` на `POST/PUT/preview` (и `seed-examples`). `PropertyMechanics` (`Find/Evaluate/Describe`) без ссылок на `Features.*`, `GET /api/dev/mechanics`, `GET /api/dev/consumers` — устаревший алиас. `SpeedMechanic` (`speed`, `base=42/min=1/max=420`, `base×efficiency/1000`, кламп, `0` без покрытия; `ValidateParameters`: `base≥0`, `min≥0`, `max≥min`). Превью: у свойства `mechanic`/`parameters`, у канала `kind/value/unit`, флаг — да/нет. **Мир пока не применяет механики, превью только считает.** План: `Documents/plans/2026-12-10_10-00_mechanic_contract.md`. `[Устарело 2026-12-10]` Имя `IGameMechanic` и «мир не применяет механики»: контракт называется `IMechanic`, появились `ITurnMechanic`/`MechanicTurnPhase`; см. запись ниже.
- **Каркас подключаемых механик (`[Добавлено 2026-12-10]`):** `IMechanic` (`Key/Title/Description/Parameters/Evaluate`) переехал в `Izotope.Core/Mechanics/`; рядом `IStatefulMechanic` (`StateVersion/CreateInitialState/Migrate`), `ITurnMechanic.OnTick`, `ICommandMechanic` (`CommandSchema`, `Execute`), `CommandField` (`Text/Number/Entity/Ledger`), `MechanicRuntimeContext` (`EntityId`, `BlueprintId`, `StateJson`, `Turn`, `IWorldView`), `MechanicCommandContext`, `MechanicEffect` (`TransferEffect`, `SetStateEffect`, `DeleteEntityEffect`, `EmitEventEffect`, `CreatePlayerEffect`). `IEffectHandler` + `EffectExecutor` (`Izotope.Infrastructure/Mechanics/`) автосканирует обработчики, применяет по порядку и при ошибке откатывает применённое; переводы — `TransferFlags.Linked`. `world_entities.state JSONB NOT NULL DEFAULT '{}'` (ключ механики → JSON), `WorldEntityRecord.State`, `IMechanicEntityStore` (`WorldRepository.GetEntitiesWithPropertiesAsync`/`UpdateMechanicStateAsync`, `FindNearbyAsync`), таблицы `world_events(turn, kind, message, entity_id)` и `mechanic_records` + `WorldEventRepository`/`MechanicRecordRepository`; `world_events` отдельно от `player_events`. `MechanicRegistry` (`Find/All/Describe`) и `PropertyMechanics` (обёртка превью) в DI; `MechanicTurnPhase : IServerTurnPhase` (`Order = 400`) обходит сущности с непустыми `properties`, вызывает `ITurnMechanic.OnTick`, первичное состояние пишет через `SetStateEffect`, эффекты — через `EffectExecutor`; `CreatePlayerEffect` берёт следующий id из `PlayerRepository.GetNextIdAsync`. API: `GET /api/mechanics` (ключи, параметры, `commands`, `stateful`, `turn`); `POST /api/mechanics/{key}/execute` (Bearer + `Idempotency-Key`, `fields`, валидация `Number/Entity/Ledger`, `401` без игрока, `404` без механики/команды, `400` на поля, `503` без PostgreSQL; ход из `TurnStateRepository`). `GameProperty.Description` (`JSON description`, ≤ 1000 символов) в store/API, textarea в `/property-lab.html`, описание свойства и механики в `/blueprint-lab.html`. **Конкретных механик нет, кроме `speed`; командных механик нет — `execute` для них пока `404`.** План: `Documents/plans/2026-12-10_16-00_mechanic_plugin_runtime.md`. `[Устарело 2026-12-10]` «Конкретных механик нет, кроме `speed`; командных механик нет» — появилась `construction` (команда + тик); см. запись ниже.
- **Механика «Постройка» и расширение каркаса (`[Добавлено 2026-12-10]`):** `MechanicParameterKind.Select` + `Options` (валидация в `PropertyRules.ValidateParameters`), `CommandFieldKind.LedgerMap` (объект `LedgerId → количество`, проверка ключей и положительных сумм), `IAsyncCommandMechanic`/`IAsyncTurnMechanic` для асинхронного доступа к миру. `MechanicRuntimeContext`/`MechanicCommandContext` несут `AllProperties`/`AllCells`/`Blueprints`; `BlueprintInfo`/`IBlueprintView` отдают имя, категорию, ячейки и свойства чертежа (файл конструкторов + `custom_blueprints`). `BuildEntityEffect` + `BuildEntityEffectHandler`: id из `WorldRepository.AllocateEntityIdAsync` (`world_state.next_entity_id`), запись `world_entities` (`slots`, `properties`, `blueprint_id`, `parent_entity_id`), счета TigerBeetle и перевод компонентов одной `TransferFlags.Linked`-цепочкой; `BuildEntityPlanner` — чистый план для тестов. Категория `Base` в `BlueprintGraphRules.Categories`/`TemplateFor`/`EntityTemplates`; `[Устарело 2026-12-10]` `space → только Ship`; действует `space: Ship/Base`, `ground: Base`. `ConstructionMechanic` (`Features/Mechanics/Construction/`, `ICommandMechanic`+`ITurnMechanic`+`IStatefulMechanic`): параметры `domain` (`space`/`ground`), `tick_unit` (`hour`/`day`), `rate`, `queue`, `radius` (дефолты 100/3/5000); команда `blueprintId`+`components`+`targetEntityId`, проверка домена/категории, точного состава, очереди и радиуса; состояние `state.construction.orders`; тик `hour` каждый ход, `day` раз в 24, прогресс `rate × (1000 + construction.speed − construction.slow) / 1000` (КПД каналов, 0..1000); завершение создаёт объект в точке строителя или планеты, пишет `world_events` и удаляет заказ. `POST /api/mechanics/{key}/execute` принимает необязательный `entityId` (по умолчанию корабль игрока); `GET /api/mechanics` и `GET /api/dev/mechanics` отдают `construction` с `select`/`options`/`ledgerMap`/`commands`/`stateful`/`turn`. UI: `/property-lab.html` рисует `<select>` для `Select`, `/blueprint-lab.html` — категория `Base`. Тесты: 251 ядра, 60 UI (включая `ConstructionMechanicTests`, `BuildEntityPlanner`, `Select`/`LedgerMap`). План: `Documents/plans/2026-12-10_18-00_construction_mechanic.md`. Живьём проверены схемы и страницы; команда с реальным свойством не запускалась, потому что ключ `construction` в `game_properties.json` не выставлялся.
- **Автодобавление ячеек под свойство (`[Добавлено 2026-12-10]`):** при подключении свойства в `/blueprint-lab.html` `ensureCellsForProperty(property)` проверяет покрытие каждого вещества (`mass > 0`, `bestShare ≥ MIN_SHARE = 10`) и добавляет недостающие ячейки `mass: "1"` (метка — имя вещества) до лимита `MAX_CELLS = 48`; повторное покрытие и составные вещества не дублируют ячейки. После добавления — `renderCells`/`renderProperties`/`renderBadges`/`schedulePreview` и статус «Добавлено ячеек для свойства: N». Роли и связи не затрагиваются. Тесты `tests/ui/blueprint-lab.test.js` (две ячейки, повтор, лимит, сохранение). UI-тесты: 66.
- **Стройка `space`: Ship и Base (`[Изменено 2026-12-10]`):** `ConstructionMath.AllowedCategories` — `space`: `Ship`, `Base`; `ground`: `Base`; ошибка перечисляет допустимые категории. `EntityTemplates.GetMapKind(Base) = MapKindPlayerShip (3)`, база видна на карте. Тесты: 272 ядра, 66 UI. Временный lab-чертёж `bp_lab_316_93108cde` («Тестовая база 316», `Base`, 316×1) создан через `PUT /api/dev/blueprints` на 5180.
- **Компактный редактор RandomSpec (`[Изменено 2026-12-11]`):** в `/blueprint-lab.html` и `/property-lab.html` блок `.random-editor` (max-width 420px, поля ~90px), русские подписи правил «Диапазон (ОТ–ДО)»/«Значения с весами»/«Выбор из вариантов», подписи ОТ/ДО/ШАГ, пояснения, строки «значение / вес / ×» с «+ значение» (вес скрыт для choice), «Пример: N» и «Ещё бросок», полоса ОТ…ДО. JSON `RandomSpec` не изменился. Тесты UI: 83.
- **Механика «Топливный бак» (`[Добавлено 2026-12-11]`):** Core `TankCapacity` (`tank.capacity`, дефолт 10000, число/`RandomSpec`, максимум из свойств, иначе корпус); `TankMechanic` (`Features/Mechanics/Tank/`, ключ `tank`, параметр `capacity` квант) с авторегистрацией; `ShipStatsProvider` подменяет `TankCapacity` до расчёта скорости. Живой прогон: `prop_n_f7e8cc0d` → `tank/50000`, `/api/ship/fuel` 50000, `/api/mechanics` содержит `tank`. Тесты: 317 ядра, 90 UI.
- **Ползунки без связей (`[Изменено 2026-12-11]`):** `/material-lab.html` — движение ползунка traits/рецепта меняет только его, рядом числовое окно `.slider-num` (64px), зажим 0..1000/бюджет; `#budgetHint`/`#recipeHint` показывают «Превышение: N из B», `saveTraits`/`saveRecipe` при превышении блокируют запрос и пишут статус. `fillFromRecipe` синхронизирует ползунок и число. Тесты: 312 ядра, 90 UI.
- **Единицы и подписи параметров (`[Добавлено 2026-12-11]`):** `MechanicParameter.Unit`/`OptionLabels` и `CommandField.Unit`/`OptionLabels`; `/api/mechanics`/`/api/dev/mechanics` отдают `unit`/`optionLabels`. Заполнены speed (ед./ч, квант, %), construction (квант/тик, ед., заказ), cargo (квант, Положить/Взять), aging (тик). UI: единицы в property-lab, ОТ/ДО/ШАГ с квантами, select по русским подписям; construction — «Нужно минимум, квант»/«Есть, квант»/скорость/радиус; blueprint — «Масса, квант»/«Итого масса, квант»; map — «квант»; material-lab — «0–1000». Тесты: 312 ядра, 85 UI.
- **Механика «Старение» (`[Добавлено 2026-12-11]`):** `AgingMechanic` (`Features/Mechanics/Aging/`, ключ `aging`) — `IMechanic`+`IStatefulMechanic`+`ITurnMechanic`; параметр `lifetime_ticks` (Number, default 48, число или `RandomSpec`), `Evaluate` — «тиков», состояние `{lifetime,progress,expired}`, `OnTick` +1 и одно событие «Срок жизни истёк», объект не удаляется. Сканирование подхватывает механику; `/api/mechanics`/`/api/dev/mechanics` отдают `aging`. Живой прогон: `prop_n_ca009e77` → `reader=aging`, у планеты 33761 `state.aging.progress=1`, событий 0. Тесты: 311 ядра, 84 UI.
- **Случайные параметры свойств, этап 3 (`[Добавлено 2026-12-11]`):** `IRandomizer`/`Randomizer.Default`, `RandomParameter.TryParse/ResolveNumber`; `PropertyRules.ValidateParameters` принимает Number как число или валидный `RandomSpec`. `MechanicContext`/`MechanicRuntimeContext`/`MechanicCommandContext` несут `Randomizer`/`Seed`; `SpeedSettings`/`ConstructionSettings`/`CargoCapacity` разрешают random, `ShipStatsProvider`/механики передают seed; калькулятор принимает `seed`. UI `/property-lab.html`: чекбокс «случайно», правило/диапазон/значения, пример и JSON в `params`; превью чертежа — `parameterSamples`. План: `Documents/plans/2026-12-11_05-00_randomizer_module.md`. Тесты: 307 ядра, 82 UI. Этап 4 не начат.
- **Случайные массы чертежей, этапы 1–2 (`[Добавлено 2026-12-11]`):** Core `RandomSpec`/`RandomValue` (`rule range|weighted|choice`, JSON-конвертер), `IRandomRule`/`RandomRules`/`Randomizer`, `RandomSeed`/`RandomContext`; детерминированный бросок, целые числа, валидация min≤max/step>0/веса>0. `BlueprintGraphNode.RandomMass` (JSON `randomMass`), валидация «Mass>0 или валидный random»; `CustomBlueprintJson` round-trip; `ToDefinition` — MinMass/MaxMass из spec, `ToSlotNode` — min. Genesis `LabBlueprintCatalog.Compose/ComposeAligned` бросает массу по seed `(worldSeed, entityId, blueprintId, cellId)` и раскладывает целевую массу; превью отдаёт `randomMass`/`sampleMass`; `GET /api/dev/blueprints/{id}/samples`. UI: переключатель «случайная масса», правило, диапазон/значения, бейдж «разброс», «ещё бросок». Этап 3 (свойства) не начат. План: `Documents/plans/2026-12-11_05-00_randomizer_module.md`. Тесты: 303 ядра, 81 UI.
- **UI-контракт скорости и компоненты (`[Добавлено 2026-12-11]`):** `GET /api/glyphs/self` и `/api/navigation/status` отдают `speed`/`maxSpeed` = актуальная скорость, `speedUnit = "ед./ч"`, `speedIcon = "speed"`; `estimated*` — по ней. `wwwroot/ui-components.js|css`: `UI_ICONS` (`speed`,`fuel`,`cargo`,`course`,`heading`,`scan`,`antenna`,`turn`,`build`,`ship`,`planet`,`star`), `uiIcon`/`uiStat`/`uiButton`, классы `.ui-stat/.ui-icon/.ui-btn/.ui-unit/.ui-hint`. Мостик: скорость в баннере и `uiStat` с подсказкой 0–359°/1°, кнопки через `uiButton` с `data-action`; `/construction.html` — кнопка build; контракт в `docs/ui_contract.md`. Движение/статусы берут `ShipStatsProvider` каждый тик, сохранённый `ship_navigation.speed` больше не определяет шаг; скорость 0 — шаг не выполняется. Тесты: 291 ядра, 75 UI.
- **UI скорости в ед./ч (`[Изменено 2026-12-11]`):** `SpeedMechanic` для `base`/`min`/`max` — заголовки и описания с «ед./ч»; в `/property-lab.html` блок «Скорость, ед./ч» с пояснением «расстояние за час, направление 0–359°, скорость от угла не зависит, точность 1°», результат с «ед./ч»; `/blueprint-lab.html` показывает `ед./ч`. Тесты UI: 73.
- **`PropertyFileStore` видит правки файла (`[Изменено 2026-12-11]`):** как `LabBlueprintFileStore`, стор хранит `LastWriteTimeUtc` + размер под `lock`; `Catalog`/`List`/`Add`/`Update`/`Delete`/`SeedExamples`/`ClearAll` вызывают `RefreshIfChanged()` и перечитывают `Data/game_properties.json` при изменении/удалении, запись обновляет метку. Игровой сервер видит свойства конструктора без рестарта. Тесты: 286 ядра, 73 UI.
- **Штраф груза от общей массы (`[Изменено 2026-12-11]`):** `cargo_penalty` = `cargoMass × cargoPenalty / totalMass` (cap 1000), `reference_mass` только для `amount`/`sqrt`. `SpeedMath.Compute` принимает `mass` и `totalMass` отдельно; `ShipStatsProvider` передаёт оба, калькулятор — `totalMass`. У корабля 33720 `maxSpeed` стал 4 (было 1). Тесты: 293 ядра, 75 UI.
- **Скорость по свойству (`[Добавлено 2026-12-11]`):** `SpeedSettings` (`base/min/max/reference_mass/mass_mode/curve/useful_factor/cargo_penalty`, дефолты 42/1/420/1000/total/ratio/1000/0) и `SpeedMath.Compute` — `ratio`/`amount`/`sqrt`, `IntegerMath.Sqrt`, штраф груза, clamp, 0 без покрытия. `SpeedMechanic` — 8 параметров с человеческими описаниями, `Evaluate` через закон. `ShipStatsProvider` (+`PropertyFileStore`, `TigerBeetleLedgerService?`) при свойстве `speed` считает `MaxSpeed` с массой `total`/`dry`/`withoutCargo` и грузом, иначе прежний путь; `GET /api/ship/blueprint` использует провайдер. `POST /api/dev/mechanics/speed/calc` (`{params,usefulMass,mass,cargoMass}` → `{speed}`). UI: описания под параметрами, блок «Проверить скорость» в `/property-lab.html`, подсказка про излишек массы в `/construction.html`. План: `Documents/plans/2026-12-11_00-30_speed_law_balance.md`. Тесты: 285 ядра, 73 UI.
- **Стройка: минимум, план и UI (`[Добавлено 2026-12-10]`):** ячейки чертежа — минимум; `ConstructionMath.ValidateMinimum` разрешает больше того же вещества и запрещает чужие, `ConstructionCommand` хранит фактические компоненты, масса/ТТХ растут от излишка. `GET /api/mechanics/construction/plan|status` (Bearer) через `ConstructionPlanService`/`ConstructionStatusService`: `required[]` (min/available/enough), очередь, `rate`, `tickUnit`, `estimatedTicks`, `canBuild`, `reasons`; статус — заказы с прогрессом/остатком. UI `/construction.html` + `construction.js`: ключ `localStorage['izo_api_key']`, список Ship/Base, таблица, увеличение массы, кнопка «Построить», очередь; ссылка в `index.html`. План: `Documents/plans/2026-12-10_23-00_construction_ui_and_minimums.md`. Тесты: 279 ядра, 71 UI.
- **Стройка проверяет компоненты (`[Изменено 2026-12-10]`):** `ConstructionCommand` перед заказом читает `GetBalancesAsync` у плательщика (`SourceEntity`, если задан и не строитель, иначе сам строитель) и требует `components[ledger] >= amount`; при нехватке — `MechanicCommandException` «Не хватает вещества X: нужно N, есть M». Тесты: 273 ядра, 66 UI.
- **Механика «Трюм» (`[Добавлено 2026-12-10]`):** `CargoMechanic` (`Features/Mechanics/Cargo/`, ключ `cargo`) — параметр `capacity` (Number, default 1000), `Evaluate` = ёмкость, команды `put`/`take` (`action` Select, `substance` Ledger, `amount` Number); один `TransferEffect`, проверки свойства/amount/источник≠цель/переполнения/нехватки. `IWorldView.GetBalancesAsync(entityId)` читает все 58 веществ через `TigerBeetleLedgerService`; `CargoCapacity` выбирает максимум `capacity` среди свойств `cargo`, иначе ёмкость корпуса. `GET /api/ship/cargo` отдаёт `capacitySource` (`property`/`hull`), `capacity`, `used`, `overCapacity`, `lines`. `CommandFieldKind.Select`/`Options` добавлены в схему и валидацию. План: `Documents/plans/2026-12-10_22-00_cargo_mechanic.md`. Тесты: 270 ядра, 66 UI.
- **Роли чертежей и корабль игрока по роли (`[Добавлено 2026-12-10]`):** `BlueprintGraph.Roles` (`roles` в JSON, по умолчанию пусто), `CustomBlueprintJson` пишет/читает роли; `BlueprintGraphRules.Validate` проверяет формат `^[a-z0-9_.-]{1,40}$`, до 10 и дубли, пустой список допустим. Роли проходят через `LabBlueprintRequest`, `CustomBlueprintPayload` (`roles`), `GET /api/dev/blueprints`, `GET /api/blueprints` (`BlueprintCatalogResponse.Roles`); в `/blueprint-lab.html` поле «Роли» через запятую (подсказка `player_start`, `builder`, `base`), пустое значение сохраняется как `[]`. `GenesisConfig.PlayerShip` = `SpawnRadius` + `Role` + `BlueprintId` + `Mass`; `genesis_config.json` — `role: "player_start"`, `blueprintId: ""`, `mass: "5000000"`. `GenesisSpawner` выбирает: явный `blueprintId` → ровно один Ship-чертёж с ролью (`LabBlueprintCatalog.FindByRole`; 0/2+ — остановка Genesis) → `bp_ship_starter`, если роль пустая. Состав lab-корабля масштабируется на `mass`, `blueprint_id`/`properties` из графа, `template_name = Ship`, стартовый протий отдельно не добавляется. `LabBlueprintCatalog.ComposeAligned` выравнивает количества по партиям рецептов, поэтому `MintToEntity` и `slots` сходятся с `mass` (для Ship в `GenesisComposition`). План: `Documents/plans/2026-12-10_20-00_player_ship_blueprint.md`. Тесты: 262 ядра, 62 UI.
- **Генезис из составов (`[Изменено 2026-12-10]`):** `GenesisComposition.Build` даёт `entityId → (LedgerId → UInt128)` (lab-чертёж масштабируется на массу шаблона, иначе шаблонный/региональный состав); `GenesisSynthesisPlanner` не знает типов сущностей, глубина вещества считается по рецептам, план — `Emission`/`ToVault`/`MintToFreeSpace`/`MintToEntity`/`Entropy`. `WorldGenerator` выполняет обобщённые переводы, `GenesisSlotPopulator` раскладывает `MintToEntity` по ячейкам lab-чертежа и сверяет суммы. `LayeredGenesisPlanner`/ярусные поля удалены. `Izotope.Genesis` не запускать без сброса TigerBeetle. План: `Documents/plans/2026-12-10_12-00_genesis_from_blueprints.md`.
- **Сущность = экземпляр чертежа (`[Изменено 2026-12-10]`):** `world_entities` хранит `blueprint_id TEXT NULL` и `properties JSONB NOT NULL DEFAULT '[]'`; `WorldEntityRecord`/`WorldRepository` читают и пишут оба поля. `genesis_config.json` получил необязательный `spawn` (`blueprintId/count/mass/placement`); `GenesisSpawner` создаёт экземпляры по lab-чертежам, `blueprint_id` и id свойств пишутся в запись, `template_name` — ярлык категории (`Star`/`Planet`/`Ship`/`Custom`), старый путь без `spawn` остаётся. Карта отдаёт `blueprintId`. `GenesisSlotPopulator.WithSlots` сохраняет `BlueprintId` и `Properties` при пересборке записи. `PgWorldOverviewProvider` показывает реальные вещества из `slots` (не `PrimordialMatter`), считает `AllocatedByTemplate` по слотам, `IsBalanced` с балансами сущностей и берёт корабль игрока из `players[1001]`. План: `Documents/plans/2026-12-10_14-00_blueprint_entities.md`.
- **Состав и использование вещества (`[Добавлено 2026-12-09]`):** в `/property-lab.html` под списками выбора — состав выбранного в списке вещества деревом `T3 → T2 → T1 → T0`: выход каждой ступени (`выход 10`), у прекурсора только количество, точный итог `precursors` — на точную партию (`Итого на точную партию 1000 (10 × выход 100)`); под чипами — «Где используется»: другие свойства с тем же `LedgerId`. Оба блока живут в `property-lab-composition.js`, превью синхронизирует `syncPreviewFromPick()`. Тесты — `tests/ui/property-lab-composition.test.js`. План: `Documents/plans/2026-12-09_14-00_property_lab_composition.md`.
- **Имена веществ по умолчанию и переименование (`[Изменено 2026-12-09]`):** дефолт — `T{tier}_{slug}{NN}` (`precursor`/`compound`/`material`/`conglomerate`, индекс два знака): `T0_precursor00`…`T3_conglomerate21`; словари `T0`–`T3` из `SubstanceNames` убраны, дефолт считается из `LedgerId`. В `/material-lab.html` блок «Имя» правит только хвост после фиксированного `T{n}_`, сохраняет `PUT /api/dev/materials/{ledgerId}/name` с `Idempotency-Key`, сбрасывает `DELETE` того же адреса. Переопределения (без префикса) лежат в `Data/substance_names.json`, читаются `SubstanceNameFileStore` в `Izotope.Server` и `Izotope.Constructors`; хвост 1–40 символов `[A-Za-z0-9_-]`. Ответ `Describe` в `GET /api/dev/materials` дополнен `defaultName`, `prefix`, `editable`, `nameOverridden`. Тесты — `tests/Izotope.Core.Tests/SubstanceNamesTests.cs` (коллекция `SubstanceNamesMutable`), `tests/ui/material-lab.test.js`. План: `Documents/plans/2026-12-09_15-20_substance_names_editable.md`.
- **Гайд по характеристикам (`[Добавлено]`):** `Documents/trait_guide.md` — число на карточке объекта появляется только вместе с механикой, которая его читает. Восемь осей остаются внутренним языком вещества. У корпуса базы в будущем три строки: прочность, энергопотребление, размер. Срок стены, сбор и такт станка в гайде — заготовка, не текущая панель.
- **Узкие места архитектуры (`[Добавлено]`):** `Documents/plans/2026-12-07_09-07_architecture_bottlenecks.md` — живой тик это `IServerTurnPhase`, `ITurnPhase`/`ExecutionPlan` пока без реализаций. Новая характеристика объекта не дописывается в `EntityComputedStats`. Установка чертежа ставит только корабль.
- **Чертежи, рекурсивные слоты и характеристики 58 веществ:** история — `Documents/plans/2026-12-06_11-22_blueprints_and_slots_integration_plan.md`. Отчёт этапа 1 удалён. **Этапы 1–4 в коде:** `src/Izotope.Core/Blueprints/`, сериализация `SlotNode` в `world_entities.slots`, `parent_entity_id`, наполнение слотов в `Izotope.Genesis`, API `Features/Blueprints/`, бак и сканер из слотов. Курс по глифу и азимуту берёт `ShipStatsProvider.MaxSpeed` (пустые слоты `{}` остаются на фолбэке 42). `[Добавлено]` `TurnProcessor` пишет `turn_phase_log` и доигрывает ход, если записана только часть фаз. Хвост: `Radar:passiveRadius` всё ещё константа `15_000`, спавн корабля у планеты помечен `[STUB]`, поток короны не зависит от расстояния до звезды.
- **Отказоустойчивость и системные требования (`[Добавлено]`):** `docs/fault_tolerance.md`, `docs/system_requirements.md` — атомарное бронирование `idempotency_keys` (`processing`/`completed`, `409 Conflict` при гонке, сохранение с `CancellationToken.None`), детерминированные `TransferId` (`DeterministicTransferId`) для `SignalEndpoint` и топливных фаз тика, сохранение `world_state.next_tick_utc` и защита начатого тика от `SIGTERM`, `stop_grace_period: 30s` в `docker-compose.yml`. Журнал `turn_phase_log` доигрывает незавершённый ход; пустой журнал уже начатый ход не повторяет.
- **Карточка сущности на карте (`[Добавлено 2026-12-11]`):** публичный `GET /api/world/entity/{id}` (`Features/WorldOverview/WorldEntityEndpoint.cs`) отдаёт `id, name, templateName, blueprintId, parentEntityId, x, y, totalMass, composition[{ledgerId,name,amount}], properties`; состав собирает `WorldEntityCompositionMath.Describe` из `world_entities.slots` через `BlueprintSerializer.Deserialize` + `BlueprintValidator.FlattenTotalMaterials`, имена — `SubstanceNames.GetName`, `id`/`parentEntityId` (`EntityId`) и `UInt128` — строками. Пустые/битые слоты → `composition: []`, `totalMass: "0"`; неизвестный id → `404`, сервер без PostgreSQL → `503`. `/map.html` + `map.js`: при выборе точки карточка `#selectionInfo` догружает сущность (кэш `state.entityCache` по id, ошибка не кэшируется), рисует `compositionHtml` — чертёж, строки `.composition-row` «имя — количество», `.composition-total` «Итого масса»; большие целые группируются как строка (`fmtBig`); стили `.composition-*` в `map.css`, `map.js?v=20261211-entity`, «Проложить курс» не тронут. Тесты: `tests/Izotope.Core.Tests/WorldEntityCompositionTests.cs` (5), `tests/ui/map-entity.test.js` (5, jsdom с заглушкой canvas). План: `Documents/plans/2026-12-11_03-30_map_entity_composition.md`; контракт — `docs/ui_contract.md`.
- **Служебные страницы и MCP:** `/map.html` (Canvas-карта; при приближении звёзды и планеты берутся из `/api/icon/{id}`, иначе круг), `/substances.html` (58 веществ), шапка мостика уже показывает `/api/icon/-1001`, `mcp/` (stdio MCP-сервер, 13 инструментов, постоянный игрок `AI-Agent #1002`, ключ `.agent_api_key`, вечный лог `mcp/logs/agent_actions.jsonl`, гайд `mcp/AGENT_PLAYBOOK.md`).
- **Идеи на будущее:** `IDEAS.md`, `Documents/cloning_and_invites.md` (Клонилки), `Documents/hourly_events_and_buffs.md` (ежечасные карточки-баффы), `Documents/planetary_civilizations.md` (планетарные цивилизации и торговые пути), `Documents/plans/2026-12-04_23-48_deterministic_name_generator.md` (независимый генератор имён по `id`), `Documents/plans/2026-12-04_22-13_master_roadmap_next_stages.md`.

## Правила работы с Git
- После каждого логически завершенного шага (и только после успешного `dotnet build` и `dotnet test`) делай отдельный коммит.
- Не сваливай все изменения в один гигантский коммит.
- Формат сообщения коммита (Conventional Commits):
  - Заголовок: `<type>(<scope>): <краткая суть>` (например, `feat(core): add UInt128 AccountId generator and ledger constants`).
  - Тело коммита (обязательно): маркированный список, что именно добавлено/изменено и зачем.
- **Всегда работай через отдельные feature-ветки.** В имени ветки обязательно слово `cursor`, например `feature/cursor-<суть>`. Запрещено коммитить и пушить напрямую в `main`.
- Коммит и пуш в оба репозитория — часть завершения каждого логически завершённого шага, сразу после успешного `dotnet build` и `dotnet test`. Отдельную команду на коммит или пуш не ждать.
  - `origin` — `git@github.com-izotope:sde-search/IZOTOPE.git` (ключ `~/.ssh/izotope_deploy`)
  - `local` — `git@gitea-izotope:enot/IZOTOPE.git` (веб `http://192.168.1.105:3030/enot/IZOTOPE.git`, ключ `~/.ssh/izotope_local`, SSH-порт 2222)
  - Команды: `git push -u origin HEAD` и `git push -u local HEAD`.
- Не коммитить `.api_key`, `.agent_api_key`, `mcp/logs/`, приватные ключи и `.cursor/debug-*.log`.
- `[Добавлено 2026-12-09]` Локальные `.tags` (индекс ctags) и `opencode.json` (разрешения инструментов) не коммитятся — они в `.gitignore`.
