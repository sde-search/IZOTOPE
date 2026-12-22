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
упреждающую точку с учётом скорости планеты (данные о движении/скорости — шаг 7,
issue #112). Планеты и привязанные к ним постройки обновляют координаты
`world_entities.x/y` раз в игровой час (`world_state.sim_seconds`, 3600 с);
`player_discovered_entities.target_x/target_y/target_glyph` синхронизируются в
той же транзакции только для отображения charted-контактов.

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

`BlueprintGraphNode.randomSubstance` (JSON `randomSubstance`) — независимый от массы случайный выбор вещества ячейки по тирам:

```json
{
  "rule": "weighted",
  "options": [
    { "ledgerId": 201, "weight": "3" },
    { "ledgerId": 301, "weight": "7" }
  ]
}
```

- `rule`: `choice` (равновероятно) или `weighted` (по весу); `options` — непустой список веществ из 58 без дублей, `weight > 0`; тиры могут смешиваться («или T2 — A, или T3 — B»).
- Может использоваться вместе с `randomMass`: масса и вещество бросаются независимо; seed вещества — поле `substance` (`worldSeed`, `entityId`, `blueprintId`, `cellId`).
- `ledgerId` узла остаётся обязательным базовым/fallback веществом.
- Превью: `cells[].randomSubstance`, `sampleLedgerId`, `sampleSubstanceName`, `sampleTier`; `samples[].cells[]` отдаёт фактически выбранный `ledgerId`, `name`, `tier`; `byLedger` группирует по выбранному веществу.
- Конструктор `/blueprint-lab.html`: тумблер «случайное вещество», правило `Выбор вещества`/`Вещества с весами`, список вариантов с выбором вещества по тирам; MCP `izotope_lab_preview_blueprint`/`save_blueprint` принимает `nodes[].random_substance` (`{rule, options:[{ledger_id, weight}]}`) и `nodes[].random_mass`.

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
дают баланс. У нового стартового чертежа `bp_lab_n_193784f4` ячеек 101 нет, `installedCell101 = 0`,
`[Устарело 2026-12-22]` а стартовый `playerShip.cargo` даёт `101: 50000` — весь протий оказывается в баке и свободно
перекачивается между баком и трюмом.
`[Изменено 2026-12-22]` `playerShip.cargo` даёт `101: 52000`: 50 000 в баке и 2 000 свободного протия в трюме
(на 10 межзвёздных импульсов × 200); `fill` и `cargoProtium` перекачиваются между баком и трюмом. Перекачка — `POST /api/mechanics/tank/execute` (`direction`: `to_tank`/`to_cargo`,
`amount` > 0, Bearer + `Idempotency-Key`): только `SetStateEffect` на `fuel.tank`, без перевода
леджера; на мостике поле количества и кнопки «В бак» / «В трюм».
`GET /api/mechanics` отдаёт `unit` и `optionLabels` у параметров.

`fuel.economy` — свойство-модификатор: `delta_permille` (‰, `-200` — экономия 20%, `+50` — перерасход 5%); несколько свойств складываются.

`[Устарело 2026-12-22]` Добавлено 2026-12-21]` После экстренной остановки `POST /api/navigation/stop` корабль переходит в
`idle` (курс снят, `fill = 0`, весь бак сожжён в шлак 216), а `GET /api/ship/fuel` →
`harvestPerHour` показывает скорость сбора на стоянке (`840` в `silence`, `100` при активной антенне).
`[Изменено 2026-12-22]` После экстренной остановки `POST /api/navigation/stop` сжигается **50% бака**
(`burned = fill / 2`, `fillAfter = fill - burned`; поле `fillAfter` в ответе), корабль переходит в `idle`.
`GET /api/ship/fuel` → `harvestPerHour` — фактическая ставка сбора с учётом расстояния до ближайшей звезды:
база `4200/ч` в `silence` и `500/ч` при активной антенне (×5), множитель 1000‰ до 20 000 ед., далее обратный
квадрат, минимум 50‰; вне `harvest_radius` или без звезды — 0. Стартовый `playerShip.cargo` даёт `101: 52000`
(50 000 в бак и 2 000 в трюм — 10 межзвёздных импульсов × 200). В окне ТРЮМ `CargoPanel` показывает блок
`cargo-tank-status` (`НАПОЛНЯЕТСЯ`, `+{formatExact(harvestPerHour)}/ч`, `до полного ~…`, прогресс).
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
не превышала эффективную ёмкость (`tank.capacity` или корпус/дефолт); пустое топливо в чертеже
допустимо (стартовый бак может заливаться отдельно). Проверка выполняется в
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
