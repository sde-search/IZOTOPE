> **Статус 2026-12-08.** Не очередь работ. Очередь: `Documents/plans/2026-12-08_19-39_constructors_then_laws.md`.

# Топливная система IZOTOPE (концепция на проработку)

> **Статус:** `[Добавлено]` базовая реализация работает в TigerBeetle (`FuelPhysics`, `FuelTurnHandler`, `GET /api/ship/fuel`). Расстояние до звезды для скорости сбора и модификаторы двигателя/массы подключаются через `IFuelConsumptionModifier` на следующих этапах.

## Реализовано сейчас (`[Добавлено]`)
- **Начальный бак:** `10 000` `Protium (101)` (~24 ч полёта при `410/ч` → `410 Slag (216)` в трюм корабля).
- **В полёте:** разрешены `silence`, `receive` (`+3%` расхода, остаток → энтропия) или `transmit` (`100` `Protium → Slag` за импульс/чат); одновременный режим `radar-active` доступен только на стоянке. При пустом баке корабль автоматически встаёт в дрейф.
- **На стоянке:** сбор `CoronaPlasma (302)` с ближайшей звезды → `Protium (101)` в бак: `840/ч` в `silence` (12 ч до полного начального бака) и `100/ч` при `receive`/`transmit`/`radar-*` (можно слать SOS).

---

## 1. Главный принцип: никакого «топлива из пустоты»

Ранний замысел «протий пропитывает весь космос» переработан в пользу более строгой физики и закона сохранения вещества:

- **Когда корабль стоит (в дрейфе),** его коллекторы улавливают **конкретное вещество**, излучаемое ближайшими звёздами (звёздный ветер / корональная плазма).
- **Чем ближе звезда — тем выше поток вещества** в бак корабля. В глубоком межрукавном войде, далеко от звёзд, поток падает до мизерных величин (в худшем случае — **около недели реального времени**, чтобы набрать полный бак и снова стартовать).
- **Абсолютный закон сохранения (TigerBeetle):** это не абстрактная «энергия из воздуха», а реальный перевод квантов вещества в TigerBeetle **со счёта ближайшей звезды** (например, `CoronaPlasma (302)` → крекинг/переработка в `Protium (101)`, либо прямой перевод звёздного топлива) **на счёт корабля**. Звезда при этом реально теряет ровно столько квантов, сколько получил корабль (остатки деления → `ENTROPY_SINK`).

---

## 2. Основные статьи расхода топлива (на будущее)

1. **Движение корабля (часовой тик):**
   - Расход `Protium (101)` (или `HyperFuel (215)`) за каждый час полёта зависит от массы корабля и двигателя.
   - Отработанное топливо превращается в **`Slag (216)`** (`10 Protium → 10 Slag` через `TransferFlags.Linked`), не нарушая закон сохранения.
   - Если топливо кончается в пути — корабль останавливается в дрейфе и начинает пассивно собирать вещество от ближайших звёзд.
2. **Режим антенны «Приём» (`receive`):**
   - Добавляет **`+3%`** к общему расходу топлива корабля (формула уже реализована в `ScannerPhysics.ComputeReceiveFuelOverhead`, остаток деления на `100` уходит в `ENTROPY_SINK`).
3. **Режим антенны «Передача» (`transmit`):**
   - Запуск импульса сканера или сообщения чата тратит энергию/топливо, растущее **квадратично** от бонуса скорости сканера (`ScannerPhysics.ComputePulseEnergyCost`).
   - Для сверхбыстрых мегасканеров потребуется стационарная станция-коллектор прямо у звезды.
4. **Режим «Молчание» (`silence`):**
   - `0%` дополнительного расхода топлива — максимальная экономия и скрытность.

---

[Добавлено 2026-12-18] Бак и стартовое топливо согласуются с чертежом: `FuelCapacityRules` проверяет, что масса ячеек с `fuel.burn_substance` не превышает ёмкость бака (`tank.capacity`, иначе корпус/дефолт), в превью/сохранении чертежа и в `Genesis`; lab-корабль больше не получает `StarterShipProtium` сверху (протий только из ячейки чертежа); `fuel` по умолчанию `mass_mode = total`, `reference_mass = 0` означает сухую массу корабля; дробный остаток расхода копится в `world_entities.state["fuel.entropy"]` и при 1000‰ уходит 1 квантом `burn_substance` в `ENTROPY_SINK`. План — `Documents/plans/2026-12-18_10-50_fuel_tank_and_mass.md`.

## 3. Что предстоит проработать перед реализацией

- `[Добавлено 2026-12-07]` Базовый сбор короны уже есть: `IdleFuelHarvestPhase` переводит `CoronaPlasma (302)` ближайшей звезды в `Protium (101)` (`840/ч` в `silence`, `100/ч` при активной антенне). Расстояние до звезды в эту формулу не входит.
- Точная целочисленная формула потока сбора вещества от ближайшей звезды `Flow(distToNearestStar)` (обратный квадрат или кусочно-линейная кривая на `UInt128`, дающая ~1 неделю в войде и ~часы рядом со звездой).
- Выбор конкретного вещества-донора на звезде (`CoronaPlasma (302)` / `Protium (101)` через синтез на борту) и защита от избыточных RPC (начисление ленивым батчем раз в N часов или при действии игрока).
- Механика «1-часового события» при перерасходе или поломке топливного контура.


## Явный бак Protium и перекачка (`[Добавлено 2026-12-20]`)

- Счёт `Protium (101)` один; бак — величина `world_entities.state["fuel.tank"].fill` (`FuelTankFill`).
  Нет ключа в state — как раньше `min(свободный 101, tank.capacity)`, чтобы живые корабли не опустели.
- Свободный 101 = баланс − установленные ячейки 101. `GET /api/ship/fuel` отдаёт `protium = fill` и
  `cargoProtium` (свободный минус fill); полёт жжёт только `fill`, сбор пишет в `fill`.
- Перекачка: `POST /api/mechanics/tank/execute` (`direction`: `to_tank` | `to_cargo`, `amount` > 0,
  Bearer + `Idempotency-Key`, нужно свойство `tank`). Меняется только `fill` (`SetStateEffect`), счёт
  101 и масса не двигаются; `to_cargo` проверяет вместимость трюма. На мостике — поле и кнопки
  «В бак» / «В трюм»; MCP — `izotope_fuel_pump`.

## Экстренная остановка и автозаправка от ближайшей звезды (`[Добавлено 2026-12-21]`)

- **Остановка:** `POST /api/navigation/stop` (`NavigationStopService.StopAsync`, Bearer + `Idempotency-Key`)
  сжигает весь `fill` бака `Protium (101)` → `Slag (216)` через `ILedgerService.ConvertSubstanceAsync`
  (установленная ячейка 101 и трюмный протий не трогаются), пишет
  `world_entities.state["fuel.tank"] = {v:"2", fill:"0"}`, снимает курс (`NavigationRepository.ClearCourseAsync`),
  обнуляет накопители `DistRemainder`/`BurnRemainder`/`HeadingRemX`/`HeadingRemY` (сохраняя
  `HarvestRemainder`/`WaveRemainder`) и переводит корабль в `ActiveFlags.IdleHarvest` (снимая `InTransit`).
  Ответ: `mode: "idle"`, `fuelBurned`, `slagProduced`, `fillAfter: "0"`, `cargoProtiumAfter`; событие
  игрока `stop`, SignalR `entity.nav.updated` / `entity.fuel.updated` / `entity.cargo.delta`.
- **Автозаправка на тиках:** фаза 200 (`IdleFuelHarvestPhase`) на каждом 1-Гц тике (`dtSeconds = 1`) вызывает
  `FuelTurnHandler.ProcessIdleHarvestRealtimeAsync` → `ProcessIdleHarvestDtAsync`. Корабли из
  `MovedShipIds` пропускаются; для стоящих `FuelMath.ComputeIdleHarvestDt` начисляет целые кванты по
  ставке `harvest_silence = 840/ч` в `silence` и `harvest_active = 100/ч` при активной антенне
  (`receive`/`transmit`/`radar-*`), дробный остаток копится в `SimulationAccumulatorStore.HarvestRemainder`
  (при `dtSeconds ≥ 3600` — часовой путь `ComputeIdleHarvest`).
- **Источник вещества:** ближайшая звезда (`world_entities.template_name = 'Star'`) через
  `WorldRepository.FindNearestStarIdAsync(x, y)` при `harvest_radius = 0`, иначе `FindNearestStarAsync`
  с проверкой `FuelMath.WithinHarvestRadius(settings, distanceSquared)`. С её счёта берётся
  `harvest_substance` (`CoronaPlasma (302)`) в объёме `actual = min(баланс звезды 302, начислено)` и
  переводится `ConvertSubstanceAsync(star 302 → ship 101)` (дебет звезды 302 → `SynthesisVault 302`,
  `SynthesisMint 101` → счёт корабля 101; закон сохранения сохраняется). Если звезды в радиусе нет
  или у неё 0 `CoronaPlasma (302)` — заправки нет (баланс/бак не растут).
- **Бак и события:** `world_entities.state["fuel.tank"].fill` увеличивается на `actual` с потолком
  `tank.capacity` (`FuelTankFill` v2); установленная ячейка 101 и трюмный протий не меняются.
  После успешного сбора отправляется SignalR `entity.fuel.updated` (`FuelUpdatedPayload`: `fill`,
  `accountBalance101`, `harvestPerHour`, `burnPerHour = 0`, `inTransit = false`). В API/UI это видно в
  `GET /api/ship/fuel` (`protium` = `fill`, `harvestPerHour` = ставка сбора на стоянке) и в
  `fuel.tank`; `GET /api/mechanics/mining/status` и прочие контуры не затрагиваются.
  Интеграционный тест: `tests/Izotope.Core.Tests/IdleHarvestAfterStopTests.cs`.
