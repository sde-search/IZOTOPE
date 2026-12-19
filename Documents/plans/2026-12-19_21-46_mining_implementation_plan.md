# План реализации: добыча `mining.t1/t2/t3` (финальные решения)

Дата: 2026-12-19. Статус: **реализовано** (код + тесты, 2026-12-19); обновление
параметров существующих свойств в общем `/opt/izotope/data` через конструктор `5181`
/ MCP ещё не выполнялось (каталог общий с prod).
Предыдущий черновик: `Documents/plans/2026-12-19_21-21_mining_nearest_body_status.md`
(этот файл его дополняет и фиксирует числа/формулы).

Итог реализации: Core `MiningMath` (+ новый `MiningMath.Measure.cs`: `DistanceSquared`,
`DistanceUnits`, `DistanceFactorPermille`, `EffectiveNumerator`, `Accumulate`,
`IsAllowedTarget`), `MiningSettings` (дефолты 10/50/100 и 1..1/1..5/1..10, запрет
шлака 216 в `power_substance`), `IWorldView.FindNearestAllowedTargetAsync` +
`WorldRepository` (SQL-фильтр целей/контроллера/радиуса до `LIMIT 1`, сортировка
`d², id`), `IWorldView.FindPlayerShipIdAsync` + `WorldRepository` (`players.ship_entity_id`),
новые файлы `Features/Mechanics/Mining/` (`MiningState*`, `MiningTargetResolver`,
`MiningDestination*`, `MiningStatusService`, `MiningEndpoints`, DTO),
`MiningMechanicBase` (гибридное назначение, прогресс 1/1e6, удаление только безопасных
пустых целей), `MapMiningEndpoints()` в `Program.cs`. Тесты: ядро **641/641**,
UI **129/129** (UI не менялся).

## 1. Итоговые решения

### 1.1. Тиры (Вариант A) и единицы

Координаты `x,y` — целые (`long`), расстояние `d = floor(sqrt(dx² + dy²))` в «ед.».
`1 день = units_per_day = 1000 ед.` (эталон: скорость 42 ед/ч × 24 ≈ 1008 ед/сутки).

Радиус зависит от доли `power_substance` в **кормящих ячейках** активного свойства
(`MiningMath.PowerSharePermille`, 0..1000‰):
`Rдней = min_radius_days + (max_radius_days − min_radius_days) × share / 1000`;
`Rед = Rдней × units_per_day`.

Максимальный радиус достигается при `share = 1000‰` — когда **весь кормящий материал
добытчика состоит из `power_substance`** (100% доля; это и есть «максимальное
количество вещества»). При `share = 0` (материала мощности нет) действует
минимальный радиус (`min_radius_days = 1` дн = 1000 ед.) — добыча не блокируется.

| Тир | `rate`, квант/ч | `min_radius_days` | `max_radius_days` | `Rmax`, ед |
|---|---:|---:|---:|---:|
| T1 | 10 | 1 | 1 | 1000 (1 дн) |
| T2 | 50 | 1 | 5 | 5000 (5 дн) |
| T3 | 100 | 1 | 10 | 10000 (10 дн) |

То есть T3 = 100% максимальных характеристик, T2 = 50%, T1 = 10%.
У T1 при `min=1` и `max=1` радиус фиксирован 1 дн (доля мощности его не расширяет);
если позже понадобится диапазон у T1 — можно задать min < max (в каких единицах
хранить дробные дни — отдельное решение, в текущих параметрах дни целые).

### 1.2. Расстояние и скорость

- Выбирается ровно **одно ближайшее** разрешённое тело (сортировка по `d²`, ничья — по `Id`).
- `d >= Rед` → добычи нет.
- `distanceFactor‰ = (Rед − d) × 1000 / Rед` (вплотную 1000, на границе 0).
- Рабочая скорость за час (числитель, масштаб 1 000 000):
  `numerator = rate × efficiencyPermille × distanceFactorPermille`.
  `efficiencyPermille` — существующий КПД канала свойства (`PropertyChannel.EfficiencyPermille`).

### 1.3. Цели

- Запрещены корабли (`PlayerShip`, `Ship`).
- Запрещены постройки других игроков (`ControllerPlayerId != null` и не равен
  `ControllerPlayerId` добытчика), **кроме** звёзд и планет (`Star`, `Planet`,
  `RockyPlanet`, `GasPlanet`).
- Нейтральные сущности и свои постройки (кроме кораблей) разрешены; сам добытчик исключён.
- Фильтр свойства `target` (`any`/`star`/`planet`) сохраняется.
- Если ближайшее тело пустое или без вещества нужного яруса — тик пустой; к следующему
  не переходим (цель только ближайшая). Когда все 58 балансов тела стали нулевыми,
  тело удаляется из мира через существующий `DeleteEntityEffect` (эффект ставится
  последним в списке эффектов тика).

### 1.4. Куда идёт добыча (гибрид 1+2)

- У добытчика есть свойство `cargo` → в его собственный трюм (его счёт), с проверкой
  `CargoCapacity` и свободного места (`CargoLedger`; для корабля резерв протия до
  `TankCapacity`, как сейчас). Трюм полон → добыча останавливается, прогресс не растёт.
- Свойства `cargo` нет → на **счёт основного корабля владельца** (`ControllerPlayerId`
  → `players.ship_entity_id`), **без лимита ёмкости** (это счёт, а не трюм).
  Масса груза уже учитывается в `ShipStatsProvider`/`ShipFuelProfile` (`totalMass`,
  `cargoMass`) → корабль медленнее и расходует больше топлива.
- Нет владельца и нет своего `cargo` → добыча не идёт (статус: `no_destination`).
- Масса/материя только переводится 1:1 со счёта цели на счёт назначения одним
  `TransferEffect`; энтропия/потери не добавляются.

### 1.5. Дробный прогресс (математически корректно, без float)

Масса — только целые `UInt128`; переносится всегда целое число квантов. Дробных
квантов нет. Прогресс — целый счётчик «работы» в миллионных долях кванта:

- `D = 1_000_000` (1000‰ КПД × 1000‰ дистанции).
- В `state["mining.tN"]`: `lastTickTurn` и `progress` (целое `UInt128` строкой, 0..999999).
- За тик (если добыча не заблокирована):
  `total = progress + rate × efficiencyPermille × distanceFactorPermille`
  `planned = total / D` (целые кванты к переносу)
  `newProgress = total % D` (остаток на следующий тик)
- Переносится `amount = min(planned, доступно_в_цели, свободно_в_трюме)`;
  при неограниченном счёте корабля `свободно = ∞`.
  Если `planned > amount` из-за исчерпания цели/заполнения трюма, недополученные
  целые кванты не сохраняются (это не масса, а несостоявшаяся добыча); остаток
  округления `newProgress` сохраняется.
- Если `planned == 0`, но `newProgress` изменился → возвращается только
  `SetStateEffect` (прогресс копится, квант придёт позже).
- Если цель вне радиуса/нет подходящей цели/`distanceFactor=0`/трюм полон/нет
  назначения/`numerator=0` → тик пустой (никаких эффектов), прогресс замораживается
  и сохраняется (не сбрасывается, не растёт).
- Повтор хода отсекается `lastTickTurn >= turn` (как сейчас).
- Переполнение: `rate` ≤ `long.MaxValue`, множители ≤ 1000×1000 → произведение ≤ ~9.2e24,
  помещается в `UInt128`; `progress < 1_000_000`; безопасно.
- Старое состояние `{"lastTickTurn":N}` читается как `progress=0` (совместимость).
- `Evaluate` в превью property-lab остаётся номинальной скоростью при 100% и `d=0`
  (`rate × efficiency / 1000`), без изменения контракта.

### 1.6. Статус API

`GET /api/mechanics/mining/status?entityId=<id>` (Bearer; по умолчанию корабль игрока;
свой корабль или сущность с `ControllerPlayerId == player.PlayerId`, иначе 403;
без PostgreSQL 503). Read-only, леджер не меняет.

Ответ — по каждой механике `mining.tN` на сущности (массив `channels`):
`key`, `tier`, `covered`, `efficiencyPermille`, `powerSubstance`, `powerSharePermille`,
`radiusDays`, `radiusUnits`, `nominalRatePerHour`, `effectiveNumeratorPerHour` (строкой),
`progress` (`value` строкой, `scale`: 1000000, `permille` 0..999),
`target` (`id` строкой, `name`, `templateName`, `x`, `y`, `distanceUnits`, `inRange`,
`distanceFactorPermille`) или `null`,
`destination` (`kind`: `own_cargo`/`owner_ship_account`/`none`, `entityId`, `limited`,
`capacity`, `used`, `free`), `blockedReasons` (`no_target`, `out_of_range`,
`target_no_substance`, `cargo_full`, `no_destination`, `zero_distance_factor`).
Все `UInt128` — строками.

## 2. Архитектурный подход: только дополнения

Не переписываем существующие контракты и не трогаем другие механики:
- Без изменений: `IMechanic`, `ITurnMechanic`, `MechanicTurnPhase`, `EffectExecutor`,
  `TransferEffect`, `DeleteEntityEffect`, формат `GameProperty`/`params`/`state`,
  схема PostgreSQL, `Craft`, `Construction`, `Cargo`, `Fuel`, `Admin`, UI, MCP.
- `MiningMath.cs` — только новые методы (`DistanceUnits`, `InRange`,
  `DistanceFactorPermille`, `EffectiveNumerator`, `Accumulate`, `IsAllowedTarget`);
  старые `TransferAmount`/`PowerSharePermille`/`StarRadiusDays/Units`/`PickSubstance`
  остаются.
- `MiningSettings.cs` — те же 7 параметров и ключи; меняются дефолты
  (`DefaultRate` 10/50/100, `DefaultMin/MaxRadiusDays`: T1 1/1, T2 1/5, T3 1/10)
  и текстовые подписи/описания (радиус — «небесного тела», а не только звезды).
- `MiningMechanicBase.cs` — сигнатуры без изменений; тело тика делегирует новым
  helper-файлам в `Features/Mechanics/Mining/`; убираются только старые ограничения
  (`cargo` обязателен, планета строго в точке, перебор дальних целей).
- `IWorldView.cs` — один новый метод с реализацией по умолчанию:
  `FindPlayerShipIdAsync(long controllerPlayerId)` (или аналог); `WorldView`/
  `WorldRepository` добавляют реализацию (запрос `players.ship_entity_id`).
  Существующий `FindNearbyAsync` не меняется; для выбора ближайшей цели добавить
  аддитивный метод/лимит только внутри фичи Mining.
- `Program.cs` — одна строка `MapMiningEndpoints()`.
- Новые файлы в `Features/Mechanics/Mining/`: `MiningStateJson`, `MiningTargetResolver`,
  `MiningDestinationResolver`, `MiningStatusService`, `MiningEndpoints` + DTO
  (один публичный тип на файл, ≤200 строк). Ссылок на другие `Features/Mechanics/*` нет.

## 3. Данные (только через конструктор/MCP, не код и не коммит Data)

После выкладки кода обновить параметры существующих свойств через конструктор
`5181` (или MCP `izotope_lab_save_property` с `id`), каталог `/opt/izotope/data`
общий с prod — согласовать момент с оператором:
- `prop_n_b592bb1c` (`mining.t1`): `rate=10`, `min_radius_days=1`, `max_radius_days=1`;
- `prop_t2_03ff8e16` (`mining.t2`): `rate=50`, `min_radius_days=1`, `max_radius_days=5`;
- `prop_t3_04ff8fa9` (`mining.t3`): `rate=100`, `min_radius_days=1`, `max_radius_days=10`.

`power_substance` (110/206/321), `units_per_day=1000`, `target`, `substance_pick`,
составы свойств и чертёж `bp_lab_n_9da9fd0a` не меняются. `Data/*.json` не коммитить.
Дефолты в коде изменятся, но существующие свойства читают свои `params` из файла,
поэтому без обновления данных останутся старые 60/40/20 и 1..3/1..5/1..8.

## 4. Тесты (план)

Ядро (`MiningMathTests`, `MiningSettingsTests`):
- расстояние/`InRange`/`DistanceFactorPermille`: 0, середина, граница, дальше,
  `R=0`, большие координаты без переполнения;
- `Accumulate`: 0→0; несколько тиков меньше кванта (`planned=0`, остаток растёт);
  ровно `D` → 1 квант, остаток 0; большой `rate` без переполнения;
- `IsAllowedTarget`: корабли нельзя; чужая не-небесная постройка нельзя; чужая/своя
  звезда/планета можно; нейтральная и своя постройка можно; фильтр `any/star/planet`;
- настройки: те же 7 параметров/ключи; новые дефолты (10/50/100, 1..1/1..5/1..10);
  валидация `power_substance` по ярусу прежняя.

Механика (`MiningMechanicTests`, обновление только изменившихся ожиданий):
- без `cargo` — на счёт корабля владельца без лимита; нет владельца — пусто;
  свой `cargo` — в свой трюм с лимитом; полный трюм — пусто/заморозка;
- планета и звезда добываются с расстояния, на границе радиуса/дальше — пусто;
- при `powerShare=0` используется минимальный радиус (1 дн);
- выбирается только ближайшее разрешённое тело; если у него нет вещества яруса —
  тик пустой, к следующему не переходим; ничья по расстоянию — по `Id`;
- накопление: тики с `planned=0` пишут только `SetStateEffect`, затем приходит
  целый квант; старый `state` без `progress` читается; повтор хода отсекается;
- цель с нулевым балансом после перевода получает `DeleteEntityEffect` последним;
- чужие постройки/корабли не цели, чужая планета/звезда — цель.

Статус (`MiningStatusTests`, новый):
- поля цели/дистанции/коэффициента/радиуса/доли мощности/прогресса/назначения/ёмкости;
- причины простоя (`no_target`, `out_of_range`, `target_no_substance`, `cargo_full`,
  `no_destination`, `zero_distance_factor`);
- `own_cargo` и `owner_ship_account`; статус ничего не пишет в мир/леджер.

Проверки: `dotnet build`, `dotnet test` (включая `FeatureIsolationTests` и запрет
`float/double/decimal`), `cd tests/ui && npm test` (UI не меняется — контроль регрессии).

## 5. Замечания/открытые места

- Природная планета (`bp_lab_n_69667b35`) содержит `2,101,312` (T0/T1/T3), звезда —
  `1` (T0). `mining.t2` сработает только по телу, у которого в балансе есть вещество
  T2; иначе статус покажет `target_no_substance`. Это вопрос баланса/составов тел.
- При полном опустошении удаляется любая цель (включая свою постройку, если её
  допустили как цель); если нужно удалять только звёзды/планеты/обломки — уточнить.
- T1 при `min=max=1` дн имеет фиксированный радиус; для диапазона у T1 нужно
  решение по дробным дням/единицам.
