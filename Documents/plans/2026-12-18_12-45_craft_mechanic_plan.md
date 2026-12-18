# Механика производства `craft`: пробелы и план внедрения

**Дата:** 2026-12-18 12:45
**Ветка:** `feature/cursor-postgres-ledger`
**Основание:** оператор описал механику производства: объекты с чертежа со свойством `craft` (T3-станок, встроенный в стартовый корабль) производят по чертежам объекты из веществ трюма; прогресс по часовым тикам; в UI отдельный блок с выбором чертежа, списком нужных материалов и активной кнопкой при достатке; настройки в свойстве; результат — корабль, космос, планета или звезда; пример — космическая база появляется в координатах корабля в момент завершения.

## 1. Что уже есть и можно переиспользовать

- **Каркас механик:** `IMechanic`, `ICommandMechanic`/`IAsyncCommandMechanic`, `ITurnMechanic`/`IAsyncTurnMechanic`, `IStatefulMechanic` (`Izotope.Core/Mechanics/`); авторегистрация всех `IMechanic` из сборки через `AddPropertyMechanics()` (`Server/DI/PropertyMechanicRegistration.cs`); общий `POST /api/mechanics/{key}/execute` (`Features/Mechanics/MechanicCommandEndpoint.cs`) уже умеет Bearer + `Idempotency-Key`, поля `Text`/`Number`/`Entity`/`Ledger`/`LedgerMap`/`Select` (`MechanicCommandValidation.cs`), состояние `world_entities.state[reader]`.
- **Образец `construction`** (`Features/Mechanics/Construction/`): `ConstructionCommand` (поля `blueprintId`, `components`, `targetEntityId`; проверка категории/очереди/радиуса/баланса), `ConstructionState` (`orders`, `nextId`, прогресс/массы строками UInt128), `ConstructionTick` (часовой прогресс, `LastTickTurn`, по завершении `BuildEntityEffect`), `ConstructionPlanService`/`StatusService`/`ConstructionEndpoints` (`plan`/`status`), `ConstructionMechanic` (команда + тик + состояние).
- **Создание результата:** `BuildEntityEffect` (`Core/Mechanics/BuildEntityEffect.cs`), `BuildEntityPlanner` (`Infrastructure/Mechanics/BuildEntityPlanner.cs`), `BuildEntityEffectHandler`: выделяет id, пишет `world_entities` (`TemplateFor(category)`, `X/Y`, `parent`, `slots` через `EntityCellPlacement.Place`, `properties` из чертежа) и одной Linked-пачкой переводит компоненты со счёта строителя на новый объект; при ошибке откатывает/удаляет. `BlueprintGraphRules.TemplateFor`: `Ship → PlayerShip`, `Base → Base`, `Planet → RockyPlanet`, `Star → Star`.
- **Трюм и леджер:** `CargoBook.Stacks/Used` (свободный остаток = баланс − установленные ячейки − топливо в баке), `CargoCapacity.Resolve`, `TankCapacity.Resolve`, `CargoEndpoint` (`GET /api/ship/cargo`) как эталон расчёта; `ILedgerService` (`TransferBatchLinkedAsync`, одна SQL-транзакция на пачку), `TransferEffect`, `EffectExecutor`; `SubstanceComposition.IsSpendableMaterial` (шлак 216 нельзя).
- **Каталог чертежей:** `GET /api/blueprints` (`BlueprintEndpoint`) отдаёт builtin + lab; `BlueprintCatalogProvider.LoadAsync` — `BlueprintInfo` с `Cells`/`Properties`/`Category`/`TotalMass`; lab-чертежи пишутся конструктором `5180/5181` в `lab_blueprints.json` (+ PostgreSQL, если подключён).
- **Данные сейчас (проверено на `5181`):** механики `craft` нет; свойства `craft` нет; материалы/чертежи: стартовый корабль `bp_lab_n_193784f4` (`Ship`, роль `player_start`) содержит свойства `cargo`, `construction`, `speed`, `tank`, `fuel` и ячейки 315/210/214/316/101/301; свободные T3-вещества с дефолтными именами: 302–309, 313, 314, 317–320 (322 и 321 заняты добычей, 301/310–312/315/316 — существующими чертежами/свойствами). `GET /api/dev/mechanics` — 10 ключей, `craft` отсутствует.

## 2. Чего не хватает (пробелы)

1. **Класса механики `craft` нет.** Нужен `Features/Mechanics/Craft/CraftMechanic.cs` с `Key = "craft"` (`IMechanic` + `IAsyncCommandMechanic` + `IAsyncTurnMechanic` + `IStatefulMechanic`), иначе конструктор не создаст закон, `izotope_lab_save_property` откажет «нужен код», `/api/mechanics` не покажет команду/тик.
2. **Схемы и валидации параметров свойства `craft` нет.** Нужны настройки в свойстве (минимум `rate` прогресс/час, `queue`, `domain`/назначение: `ship`/`space`/`planet`/`star`, `tick_unit`, `radius` для планеты/звезды; при желании `craft.speed`/`craft.slow` каналы). Валидация — как у `ConstructionSettings`, отдельный `CraftSettings` в Core (или общий `FeatureSettings`).
3. **Материала «крафтовый станок T3» нет.** Новый `LedgerId` конструктор не создаёт; нужно выбрать свободное T3-вещество с дефолтным именем и переименовать через `PUT /api/dev/materials/{id}/name`. Предложение: `303` (`T3_conglomerate02`) → `T3_Fabricator` (либо другой свободный T3). Нужно также решить, нужен ли отдельный lab-чертёж станка (для крафта станков другим объектам) или достаточно материала + свойства `craft` на стартовом корабле.
4. **Свойства `craft` и привязки к стартовому кораблю нет.** Нужно создать свойство `craft` (вещества-кормители: материал станка `303` и, при необходимости, другие вещества; параметры из п.2), подключить его к `bp_lab_n_193784f4` и добавить в чертёж ячейку материала станка (покрытие ≥ 1%). Правка чертежа не меняет уже созданный в PostgreSQL `world_entities` корабль: для существующего мира нужна перегенерация (`POST /api/admin/world/{env}/regenerate` с подтверждением) или миграция/пересборка корабля; иначе свойство `craft` у живого корабля не появится.
5. **Расхода из трюма и резервирования нет.** `ConstructionCommand` проверяет общий баланс, но не фильтрует свободный трюм (`CargoBook`: без установленных ячеек и топлива в баке) и не резервирует вещества при заказе: `BuildEntityEffect` списывает компоненты только при завершении. Для `craft` нужны:
   - проверка по свободному трюму, а не по общему балансу;
   - решение по резерву: списывать/переводить в escrow при постановке заказа (тогда не нужно блокировать `cargo take`, но нужен возврат при отмене) или проверять на каждом тике/завершении (дешевле, но возможна нехватка к завершению и гонка с `cargo take`); рекомендуется резерв на старте;
   - атомарное списание нескольких веществ: либо новый `TransferBatchEffect`/пачка `TransferBatchLinkedAsync`, либо `BuildEntityEffect` на завершении; запись `world_entities` и леджер — разные транзакции, при сбое между ними нужен идемпотентный guard.
6. **Правил размещения результата для `ship`/`space`/`planet`/`star` нет.** `BuildEntityEffect` умеет `X/Y/Parent`. Для `space`/`Base` — координаты корабля **в момент завершения** (как в примере с базой); для `planet`/`star` нужно решить: цель `targetEntityId` (родитель/координаты цели), радиус проверки, для `ship` — новый `PlayerShip` или `Ship` и привязка к игроку/владельцу (сейчас `BuildEntityPlanner` игрока/владельца не создаёт). Нужен параметр/ограничение категорий по `domain`.
7. **Идемпотентности и гонок нет.** `ConstructionTick` для `tick_unit="hour"` не проверяет `LastTickTurn` (повторный прогон фазы 400 после сбоя сдвинет прогресс дважды); `TransferEffect`/`BuildEntityEffectHandler` используют `NextTransferId()` (не детерминированный). Для `craft` нужен guard `order.LastTickTurn == turn → skip` и желательно детерминированные id (`DeterministicTransferId.BuildTurnOperationKey`). Команды и тик не блокируют одну сущность; нужна идемпотентность/защита состояния.
8. **Снимок чертежа в заказе.** `ConstructionTick` берёт `Cells` из каталога на завершении, а `Components` из заказа; если чертёж изменили до завершения, `EntityCellPlacement.Place` может упасть. Для `craft` хранить в заказе снимок ячеек/свойств или валидировать совпадение.
9. **Плана/статуса и эндпоинтов для UI нет.** `construction` имеет `GET /api/mechanics/construction/plan|status`, у `craft` нужно аналогичное: `GET /api/mechanics/craft/plan` (список/план: чертёж, нужные материалы, наличие в свободном трюме, достаточно ли, очередь, оценка тиков, `canCraft` + причины), `GET /api/mechanics/craft/status` (очередь, прогресс, осталось тиков), `POST /api/mechanics/craft/execute` (общий маршрут с `blueprintId`, при необходимости `targetEntityId`). Учитывать, что `/api/blueprints` отдаёт все категории, включая `Hull`/`Engine`/…, — фильтровать по `domain`.
10. **UI-блока крафта нет.** Нет страницы/блока: нужен `/craft.html` + `craft.js`/`craft.css` (или блок на мостике/в `construction.html`) с выбором чертежа, таблицей «нужно/есть в трюме/хватает», кнопкой «Крафт» (активна только при достатке, свободной очереди и допустимой категории), очередью и прогрессом; ссылка в шапке `index.html`; тесты `tests/ui/craft.test.js` на harness jsdom (активность кнопки, отправка `Idempotency-Key`/Bearer, ошибки); обновить `docs/ui_contract.md`.
11. **Общей чистой математики для чертежей нет.** `ConstructionMath.ExpectedComponents/ValidateMinimum/ParseStored` живут в `Features/Mechanics/Construction`, а `Features/Mechanics/Craft` не может ссылаться на другой `Features/*`. Нужно вынести общее (`BlueprintRecipeMath`/`BlueprintComponents`) в `Izotope.Core` и перевести туда `Construction`, либо дублировать чистые функции в Core.
12. **Тестов и документации нет.** Нужны `CraftSettingsTests`, `CraftMathTests`, `CraftMechanicTests` (свободный трюм, точный расход/резерв, очередь, часовой прогресс, guard повторного тика, завершение в координатах завершения, категории/домены, отсутствие создания массы/потерь), UI-тест, документ `docs/craft.md` (или раздел в `docs/`), запись в `AGENTS.md`/`AGENT_MEMORY.md`.

## 3. Предлагаемая реализация

### 3.1. Данные через конструкторы (после появления кода механики)

- T3-станок: переименовать `303` → `T3_Fabricator` (свободное T3-вещество с дефолтным именем; при желании — другое из списка 302–309/313/314/317–320).
- Свойство `craft` (например `prop_...`): вещества — `[303]` (или `[303, ...]` по решению), `reader = "craft"`, параметры:
  - `rate` (Number, квант/ч прогресса, дефолт ~100),
  - `queue` (Number, заказов, дефолт ~3),
  - `domain` (Select `ship`/`space`/`planet`/`star`, подписи «Корабль»/«Космос»/«Планета»/«Звезда»),
  - `tick_unit` (Select `hour`/`day`, дефолт `hour`),
  - `radius` (Number, ед., для цели-планеты/звезды).
- Чертёж станка (если нужен отдельный): lab-чертёж «Крафтовый станок T3» с материалом `303` и свойством `craft`.
- Стартовый корабль `bp_lab_n_193784f4`: добавить ячейку `303` (масса > 0) и свойство `craft`; проверить превью (`hasMechanic=true`, `covered=true`).
- Живой мир: после правки чертежа перегенерировать мир на тесте (с подтверждением оператора) или добавить свойство/ячейку существующему кораблю миграцией; иначе старый `PlayerShip` останется без `craft`.

### 3.2. Код

- Core:
  - `CraftSettings` (схема/валидация/`From` с RandomSpec, дефолты);
  - `CraftMath` (`ExpectedComponents`, `ValidateExact`/`CanConsume`, прогресс `rate × efficiency/1000`, `ShouldAdvance` с guard `LastTickTurn == turn → skip`, расчёт `estimatedTicks`);
  - вынести общие `BlueprintComponents`/`BlueprintRecipeMath` из `ConstructionMath` в Core, чтобы `Craft` не ссылался на `Features/Construction`.
- Server `Features/Mechanics/Craft/`:
  - `CraftMechanic : IAsyncCommandMechanic, IAsyncTurnMechanic, IStatefulMechanic` (ключ `craft`, авторегистрация);
  - `CraftCommand`: поля `blueprintId` (`Text`), опционально `targetEntityId` (`Entity`); проверки: свойство `craft`, категория по `domain`, очередь < `queue`, чертёж существует в `IBlueprintView`, точный требуемый состав, свободный трюм (`CargoBook` за вычетом установленных ячеек и топлива в баке) ≥ требуемого; резерв/списание (см. решение 1); запись в `state.craft.orders` (`CraftOrder` с компонентами/прогрессом/`LastTickTurn`/снимком ячеек и свойств);
  - `CraftTick`: часовой шаг, guard повторного тика, прогресс, по завершении `BuildEntityEffect` в координатах строителя на момент завершения (или цели/`Parent` для планеты/звезды), событие «Крафт … завершён», удаление заказа; conservation 1:1, без `ENTROPY_SINK` (потерь нет);
  - `CraftEndpoints`/`CraftPlanService`/`CraftStatusService`: `GET /api/mechanics/craft/plan` (`required[]` с `need`/`available`/`enough`, `canCraft`, `reasons`, `queue`, `estimatedTicks`, `domain`), `GET /api/mechanics/craft/status` (очередь, прогресс), команда через общий `POST /api/mechanics/craft/execute`; для плана использовать свободный трюм (переиспользовать логику `CargoEndpoint`/`CargoBook`).
- UI:
  - `/craft.html` + `/craft.js` + `/craft.css` (или блок на мостике): выбрать чертёж из разрешённых `domain`, таблица материалов «нужно / есть в трюме / хватает», кнопка `uiButton` активна только при `canCraft`; очередь с прогрессом и оценкой тиков; ссылка в шапке `index.html`; тесты `tests/ui/craft.test.js`; при необходимости обновить `docs/ui_contract.md`.

### 3.3. Тесты и приёмка

- Core: `CraftSettingsTests`, `CraftMathTests`; Server: `CraftMechanicTests` (свободный трюм vs установленные/топливо, точный расход, очередь, часовой прогресс, guard повторного тика, координаты завершения, `ship`/`space`/`planet`/`star`, сохранение массы: сумма до = сумма после, нет `ENTROPY_SINK`); UI: `tests/ui/craft.test.js`.
- `dotnet build`, `dotnet test`, `cd tests/ui && npm test`.
- Live на тестовом контуре: `GET /api/dev/mechanics` содержит `craft`; `preview` чертежа со свойством `craft` → `hasMechanic=true`, `covered=true`; `POST /api/mechanics/craft/execute` + `+1ч` → объект появился в координатах завершения; проверить `/api/mechanics/craft/status`.
- Документация: `docs/craft.md`, `AGENTS.md`, `AGENTS_MEMORY.md`, план; `Data/*.json` не коммитить (бэкапы на сервере).

## 4. Решения, которые нужно подтвердить до кода

1. **Резерв материалов:** списывать из трюма при постановке заказа в escrow (рекомендую) или только проверять и списывать при завершении?
2. **Размещение результатов:** `ship` — новый `PlayerShip`/`Ship` у корабля (нужна ли привязка к игроку?), `space` — координаты корабля в момент завершения, `planet`/`star` — цель `targetEntityId` + `Parent`/координаты цели и проверка радиуса? Какие категории чертежей допустимы для каждого `domain`?
3. **Состав:** расходовать ровно массу ячеек чертежа (без излишков, как «нужное количество» в UI) или разрешать больше, как `construction`?
4. **Материал T3-станка и чертёж:** подходит ли `303` → `T3_Fabricator`? Нужен ли отдельный крафтящийся чертёж станка или только встроенный в стартовый корабль?
5. **Стартовый корабль:** можно ли перегенерировать мир на тесте после правки `bp_lab_n_193784f4` (иначе существующий корабль не получит `craft` без миграции)?
6. **UI:** отдельная страница `/craft.html` (как `/construction.html`) или блок прямо на мостике `/index.html`? Нужна ли отмена/очередь из нескольких заказов и показ прогресса в тиках/часах?
