# UI-контракт: скорость, иконки, статы и кнопки

Один контракт для веба и Unity. Сервер отдаёт данные и ключи, клиент сам рисует
иконки/кнопки. Никакой логики скорости в клиенте нет.

## Эндпоинты скорости

`GET /api/glyphs/self` и `GET /api/navigation/status` (Bearer) содержат:

| Поле | Тип | Смысл |
|---|---|---|
| `speed` | число | актуальная скорость из свойства `speed` (не сохранённая в курсе) |
| `maxSpeed` | число | та же актуальная скорость |
| `speedUnit` | строка | `"ед./ч"` |
| `speedIcon` | строка | `"speed"` |

`estimatedHours`/`estimatedTicks` считаются по актуальной скорости.
Углы — целые `0–359°`, точность `1°`. Скорость от направления не зависит.

`GET /api/navigation/status` отдаёт координаты только стабильными глифами:
`currentGlyph` (строка) и `targetGlyph` (строка или `null`). Сырые числовые
`currentX/currentY/targetX/targetY` сериализуются только при валидном
`X-Admin-Key` (для админ-карты) и отсутствуют в обычном ответе.

Управление своим построенным кораблём (Issue #3): `GET /api/glyphs/self?entityId=`,
`GET /api/navigation/status?entityId=` и тело `POST /api/glyphs/course|heading`
(`{glyph}` / `{headingDeg, hours}` + необязательный `entityId`) принимают id
своего корабля (`entityId == player.ShipEntityId` или
`world_entities.controller_player_id == player_id`). Курс и азимут требуют
свойство `speed` (`400`, если его нет); чужая сущность — `403`, неизвестная — `404`.
`GET /api/mechanics/objects` отдаёт у объектов `hasSpeed`; карта при выборе своего
объекта с `hasSpeed` добавляет его `entityId` в тело курса.

Курс — всегда фиксированная точка (Issue #82): `POST /api/glyphs/course`
принимает `glyph` и записывает точку в `ship_navigation.target_x/target_y`.
Движущаяся планета не «притягивает» корабль: если она ушла с этой точки,
корабль прилетит в заданную точку, а не на планету. `targetEntityId`/автоследование
не используются; для перехвата движущейся цели игрок/AI сам рассчитывает
упреждающую точку с учётом скорости планеты (поля движения — см. «Полярное
движение цели» ниже, issue #112). Планеты и привязанные к ним постройки обновляют
координаты `world_entities.x/y` раз в игровой час (`world_state.sim_seconds`,
3600 с); `player_discovered_entities.target_x/target_y/target_glyph`
синхронизируются в той же транзакции, но `target_glyph` для charted-цели —
стабильный объектный глиф.

### Глиф сущности и координатный глиф (Issue #82, шаг 6 / #111)

- `GlyphCodec.EncodeEntity(entityId)` → детерминированный глиф `⟨⟐...⟩` из
  отдельного namespace (маркер `⟐` не входит в алфавит координатных глифов);
  `TryDecodeEntity(glyph, out entityId)`. Обратимость и различимость с
  координатным `EncodeStable(x, y)` проверяются тестами; `TryDecode` координат
  не принимает объектный глиф и наоборот. Ключ — общий `Glyph:Secret`.
- Объектный глиф — у сущностей: `GET /api/world/entity/{id}`,
  `GET /api/mechanics/objects`, `GET /api/radar/contact/{id}`,
  `GET /api/radar/discoveries`, `GET /api/radar/polar` (`own`, `charted`,
  известный `passive`; неизвестный `passive` остаётся с координатным глифом).
  Глиф планеты не меняется при часовом сдвиге по орбите.
- Координатный глиф остаётся для точек: `explored_sectors`, текущий сектор
  наблюдателя (`observer.currentGlyph`), `targetGlyph` курса/фиксированной
  точки, волн (`originGlyph`), эха без закрепления (transient), ручного ввода
  точки и `POST /api/glyphs/course` по координатному глифу.
- `POST /api/glyphs/course` принимает и объектный глиф: цель резолвится в
  текущую точку **на момент команды** (проверка тумана: своя сущность или
  запись в `player_discovered_entities`; скрытая/несуществующая → `404`
  `Цель не найдена`, нечитаемый глиф → `400`). В `ship_navigation` пишется
  фиксированная точка, автоследования за планетой нет.
- AI `fly_to` принимает координатный или объектный глиф: `PUT
  /api/mechanics/ai/program` (туман тот же) кладёт в шаг `resolvedGlyph` —
  координатный глиф зафиксированной точки; исходный `glyph` остаётся для
  отображения. Повторное сохранение той же программы (тот же `glyph`) сохраняет
  уже зафиксированный `resolvedGlyph`; новая команда (без сохранённой программы)
  фиксирует текущую точку. Старая программа без `resolvedGlyph` фиксирует точку
  на первом тике и сохраняет её в состоянии (с проверкой тумана войны через
  `IWorldView.IsEntityVisibleAsync`); повторные тики её не пересчитывают.

## Полярное движение цели (Issue #82, шаг 7 / #112)

Аддитивные поля (без сырых `x/y`; всё целое, микро-единицы/с и микро-градусы/с)
в `PolarContactDto` (`GET /api/radar/polar`) и `RadarContactDetailsDto`
(`GET /api/radar/contact/{id}`):

| Поле | Тип | Смысл |
|---|---|---|
| `bearingRateMicroDegPerSec` | число или `null` | скорость изменения пеленга цели относительно наблюдателя; `1e6` = `1°/с` |
| `distanceRateMicroUnitsPerSec` | число или `null` | скорость изменения дистанции относительно наблюдателя; `1e6` = `1 ед./с` |
| `motionValidUntilUtc` | строка или `null` | граница действия линейного прогноза (конец текущего игрового часа, 3600 с симуляции) |
| `orbitRadius` | число или `null` | радиус орбиты цели (справочно для ручного перехвата) |
| `orbitPeriodSeconds` | число или `null` | период орбиты в секундах симуляции |
| `observedAtUtc` | строка или `null` | только карточка: момент, на который рассчитаны `bearingDeg/distance` |

- Расчёт: `PolarMotionMath` (`Izotope.Core.Simulation`, `Int128`, без
  `float/double/decimal`): скорость орбиты (`OrbitMath.SinCos`), скорость
  наблюдателя по курсу/азимуту, относительная скорость в полярных координатах.
  `RadarMotionResolver` учитывает скорость своих кораблей в пути (`overrides` по
  `ship_navigation`), орбиты (`state["orbit"]`) и якоря (`state["anchor"]`,
  цепочка до 8 уровней). Для неподвижных относительно друг друга целей поля
  `null`; неизвестный `passive`-контакт поля движения не получает. Скрытые цели
  в контакты не попадают. Карточка без `TurnStateRepository` (сервис не передан)
  отдаёт только `observedAtUtc`, без прогноза.
- WebClient (`radar/contactMotion.ts`): `displayContactsAt`/`contactPositionAt`
  экстраполируют `bearingDeg`/`distance` между снапшотами (60 FPS), нормализуют
  угол `0..360`, обрезают по `motionValidUntilUtc` и сбрасываются на новом
  `serverUtc`/снапшоте. Hit-test, hover-карточка, кольцо выделения и
  `RadarTargetCard` используют отображаемую точку; карточка показывает строку
  «Дрейф» и орбиту (справочно), курс по-прежнему уходит в фиксированную точку.
- `ПРОЛОЖИТЬ КУРС`/кнопка курса отправляет выбранный глиф (координатный или
  объектный) и не изменяет точку автоматически.

## Эндпоинт карточки сущности

`GET /api/world/entity/{id}` (публичный, read-only, без ключа игрока) — состав
звезды, планеты, базы или корабля из `world_entities.slots`:

| Поле | Тип | Смысл |
|---|---|---|
| `id` | строка | id сущности |
| `name` | строка | имя (`display_name`) |
| `templateName` | строка | шаблон/категория (`Star`, `Planet`, `RockyPlanet`, `GasPlanet`, `Ship`…) |
| `blueprintId` | строка или `null` | чертёж, по которому рождена сущность |
| `parentEntityId` | строка или `null` | родитель (звезда для планеты) |
| `glyph` | строка | стабильный глиф сектора (сырые координаты мира не отдаются) |
| `totalMass` | строка | сумма масс состава; при пустых слотах `"0"` |
| `composition` | массив | `{ ledgerId, name, amount }`, всё строками |
| `properties` | массив строк | id подключённых свойств |

`404` — сущность не найдена, `503` — сервер без PostgreSQL.
Пустые или битые слоты дают `composition: []`, а не ошибку.

Карточка панели объекта на `/map.html` показывает «Сектор: <глиф>».
Чертёж, строки
«имя — количество» (`.composition-row`), итог (`.composition-total`).
Клиент (в том числе Unity) повторяет то же из JSON: имена и количества
не пересчитываются на клиенте.

## Иконки

Ключи `UI_ICONS` (веб — SVG, Unity — спрайт с тем же именем):

`speed`, `fuel`, `cargo`, `course`, `heading`, `scan`, `antenna`, `turn`,
`build`, `ship`, `planet`, `star`.

## Веб-компоненты

`wwwroot/ui-components.js`:

- `UI_ICONS` — SVG по ключам;
- `uiIcon(name, size)` → `<span class="ui-icon" data-icon="name">…</span>`;
- `uiStat({ icon, label, value, unit, hint, tone })` → `.ui-stat`;
- `uiButton({ action, icon, label, title, disabled, primary, id })` → `.ui-btn`,
  атрибуты `data-action`, `data-icon`, `disabled`.

`wwwroot/ui-components.css` задаёт `.ui-stat`, `.ui-icon`, `.ui-btn`,
`.ui-unit`, `.ui-hint`.

### Кнопки

- `data-action` — имя JS-обработчика (веб) / действия (Unity), например `navFly`;
- `data-icon` — ключ иконки;
- `disabled` — действие недоступно; клиент не должен отправлять команду.

## Случайные значения чертежа

`BlueprintGraphNode.randomMass` (JSON `randomMass`):

```json
{ "rule": "range", "min": "100", "max": "500", "step": "10" }
{ "rule": "weighted", "values": [{ "value": "100", "weight": "1" }] }
{ "rule": "choice", "values": [{ "value": "100", "weight": "1" }] }
```

- `mass > 0` — фиксированная масса; `randomMass` при этом не используется.
- `mass = 0` + `randomMass` — масса бросается при рождении экземпляра.
- Seed: `(worldSeed, entityId, blueprintId, cellId)`; один объект — одно значение.
- Превью: `cells[].randomMass`, `cells[].sampleMass`.
- Примеры: `GET /api/dev/blueprints/{id}/samples?count=3&seed=...` →
  `{ blueprintId, count, seed, samples: [{ index, totalMass, cells, byLedger }] }`.

## Единицы и подписи параметров

`MechanicParameter` и `CommandField` могут содержать:

- `unit` — единица для числового поля (`ед./ч`, `квант`, `квант/тик`, `ед.`, `заказ`, `тик`, `%`);
- `optionLabels` — человеческие подписи для `options` (select/команды).

`GET /api/mechanics` и `/api/dev/mechanics` отдают оба поля. UI обязан
показывать `optionLabels`, если они заданы, и `unit` рядом со значением.

## Топливо

Свойство `fuel` задаёт параметры топлива (число или `RandomSpec`):

- `burn_per_hour` — квант/ч, `receive_penalty_permille` — ‰;
- `harvest_silence`/`harvest_active` — квант/ч, `pulse_cost` — квант;
- `burn_substance`/`waste_substance`/`harvest_substance` — LedgerId (`kind: "ledger"` в API);
- `harvest_radius` — ед., 0 — без ограничения;
- `mass_mode` — `off`/`total`/`cargo` (`kind: "select"`, по умолчанию `total`, подписи «Выключено/Вся масса/Только груз»);
- `reference_mass` — квант, по умолчанию `0` = сухая масса корабля (сумма ячеек чертежа); `curve` — `ratio`/`amount`/`sqrt` («Доля/Количество/Корень»);
- `cargo_penalty_permille` — ‰.

`GET /api/ship/fuel` отдаёт `protium` (это `fill` — сколько свободного протия в баке),
`tankCapacity`, `cargoProtium` (свободный 101 в трюме), `slag`, `burnPerHour`, `harvestPerHour`,
LedgerId-поля, `massMode`, `mass`, `totalMass`, `cargoMass`, `modifiers`.
Бак не равен всему балансу 101: счёт 101 один, `fill` + `cargoProtium` + установленные ячейки 101
дают баланс. Перекачка — `POST /api/mechanics/tank/execute` (`direction`: `to_tank`/`to_cargo`,
`amount` > 0, Bearer + `Idempotency-Key`): только `SetStateEffect` на `fuel.tank`, без перевода
леджера; на мостике поле количества и кнопки «В бак» / «В трюм».
`GET /api/mechanics` отдаёт `unit` и `optionLabels` у параметров.

`fuel.economy` — свойство-модификатор: `delta_permille` (‰, `-200` — экономия 20%, `+50` — перерасход 5%); несколько свойств складываются.

`[Добавлено 2026-12-21]` После экстренной остановки `POST /api/navigation/stop` корабль переходит в
`idle` (курс снят, `fill = 0`, весь бак сожжён в шлак 216), а `GET /api/ship/fuel` →
`harvestPerHour` показывает скорость сбора на стоянке (`840` в `silence`, `100` при активной антенне).
На тиках 1 Гц фаза 200 (`IdleFuelHarvestPhase`) сама заправляет бак: берёт `CoronaPlasma (302)` со счёта
ближайшей звезды (в пределах `harvest_radius`, если он > 0) и через `ConvertSubstanceAsync` пишет
`Protium (101)` в счёт корабля и в `fuel.tank.fill` (до `tankCapacity`); установленная ячейка 101 и
трюмный протий не трогаются. Изменение приходит в SignalR `entity.fuel.updated`. Подробности —
`Documents/fuel_system.md`, раздел «Экстренная остановка и автозаправка от ближайшей звезды».

## Топливный бак

`tank.capacity` — ёмкость бака в квантах (default 10000). Несколько свойств — максимум.
`GET /api/ship/fuel` отдаёт `tankCapacity` в квантах.
Команда перекачки живёт на механике `tank`: `POST /api/mechanics/tank/execute`, поля
`direction` (`to_tank`/`to_cargo`) и `amount` (квант > 0), у сущности должно быть свойство `tank`.
`to_cargo` проверяет вместимость трюма (`CargoLedger.Fits`), `to_tank` — остаток протия в трюме и
ёмкость бака; сумма 101 (ячейки + бак + трюм) не меняется.

Согласование с чертежом: `FuelCapacityRules` требует, чтобы масса ячеек с `fuel.burn_substance`
не превышала эффективную ёмкость (`tank.capacity` или корпус/дефолт). Проверка выполняется в
превью/сохранении чертежа (`/api/dev/blueprints/preview|PUT`) и в `Genesis` по итоговому
масштабированному составу. Ошибка: «Топливо в чертеже: X, ёмкость бака: Y — уменьшите ячейку
топлива или увеличьте capacity»; если ячейки с `burn_substance` нет — «В чертеже нет топлива».
Seed для случайных параметров — `entityId` корабля (`Genesis`), в превью — от имени чертежа.
Дробный остаток расхода (`EntropyRemainder`, ‰ кванта)
накапливается в `world_entities.state["fuel.entropy"]` (`remainderPermille`, `lastTurn`) и при 1000‰
переводит 1 квант `burn_substance` в `ENTROPY_SINK`.

## Ползунки и бюджет

- Ползунок меняет только своё значение, без перераспределения остальных.
- Рядом числовое окно `.slider-num` (0..лимит), двусторонняя синхронизация.
- Сумма может превысить бюджет: показывается «Превышение: N из B», сохранение блокируется.
- traits: бюджет 1000; рецепт: 10/100 по ярусу.

## Случайные параметры свойств

Числовой параметр механики может быть числом или JSON-строкой `RandomSpec`:

```json
{"rule":"range","min":"10","max":"20","step":"2"}
{"rule":"weighted","values":[{"value":"10","weight":"1"}]}
{"rule":"choice","values":[{"value":"10","weight":"1"}]}
```

- `PropertyRules.ValidateParameters` принимает оба варианта для `kind=number`; Select/Text — как раньше.
- `aging.lifetime_ticks` измеряется в **тиках** (часах); в UI единица «тиков».
- Seed сущности — `entityId`; превью — от id чертежа; калькулятор принимает `seed`.
- В превью чертежа `parameterSamples` показывает диапазон random-параметра.

## Как использовать в Unity

1. Читать те же JSON-поля (`maxSpeed`, `speedUnit`, `speedIcon`).
2. Для `speedIcon`/`data-icon` брать спрайт по ключу из таблицы иконок.
3. Единицы и углы не пересчитывать: `ед./ч`, `0–359°`, шаг `1°`.
4. Кнопки строить по `data-action`/`data-icon`/`disabled`.
