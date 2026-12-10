# Скорость: параметры баланса, закон и движение

**Дата:** 2026-12-11 00:30
**Ветка:** `feature/cursor-authoring-architecture-docs`
**Основание:** указание пользователя. Коэффициенты — в свойстве, в коде только формула; в UI — понятные пояснения к каждому параметру.

## Параметры свойства `speed`

| Параметр | Тип | Смысл для игрока |
|---|---|---|
| `base` | число | скорость при полном покрытии и эталонной массе |
| `min` | число | ниже не опускается |
| `max` | число | выше не поднимается |
| `reference_mass` | число | масса, при которой достигается `base` |
| `mass_mode` | выбор `total`/`dry`/`withoutCargo` | какую массу считать |
| `curve` | выбор `ratio`/`amount`/`sqrt` | как масса и количество влияют |
| `useful_factor` | число (промилле) | множитель полезной массы |
| `cargo_penalty` | число (промилле) | штраф за груз |

Пояснения — человеческим языком, не «что делает код».

## Формула (целые числа)

```
useful = полезная масса × useful_factor / 1000
raw = base × useful / mass          // curve=ratio
raw = base × useful / reference_mass // curve=amount
raw = base × isqrt(useful × reference_mass) / mass // curve=sqrt
raw = raw × (1000 − min(1000, cargoMass × cargo_penalty / reference_mass)) / 1000
speed = clamp(raw, min, max); нет покрытия → 0
```

`mass`:
- `total` — все балансы;
- `dry` — установленный состав слотов;
- `withoutCargo` — установленный состав + топливо бака.

Превью чертежа использует массу графа для всех режимов (груза/бака там нет).

## Интеграция

1. `SpeedMath`/`SpeedSettings` в Core; `SpeedMechanic.Evaluate` использует их.
2. `ShipStatsProvider`:
   - если у корабля есть свойство `speed`, считает `MaxSpeed` по закону (состав слотов + балансы/груз);
   - иначе прежний `EntityStatsCalculator`/фолбэк 42.
3. Движение (`NavigationEndpoint`, `GlyphEndpoint`, `SignalEndpoint`) уже читает `MaxSpeed` — менять их не нужно.
4. `GET /api/ship/blueprint` и превью показывают скорость по закону.

## Калькулятор в конструкторе

- В карточке свойства `speed` — блок «Проверить скорость»:
  - полезная масса, масса корабля, масса груза;
  - результат в ед/ч.
- Считает сервер: `POST /api/dev/mechanics/speed/calc` (dev), чтобы формула не дублировалась в JS.
- При изменении параметров — пересчёт.

## Пояснения в UI

- `property-lab`: под каждым полем — `description` из схемы (человеческий текст).
- Обновить описания `SpeedMechanic`, `ConstructionMechanic`, `CargoMechanic`.
- `blueprint-lab`: у свойства — описание механики и параметров.
- `construction.html`: подсказка «можно взять больше — масса и характеристики вырастут».

## Тесты

- `SpeedMath`: ratio/amount/sqrt, `useful_factor`, `cargo_penalty`, min/max, ноль без покрытия.
- `ShipStatsProvider`: свойство есть → закон; нет → прежний фолбэк.
- Калькулятор: endpoint и UI.
- Описания: у каждого параметра непустой человеческий текст; UI показывает.

## Готово, когда

- В свойстве `speed` видны все параметры с пояснениями.
- Калькулятор считает и обновляется.
- Корабль с `speed` едет по закону; без свойства — 42.
- `dotnet build`, `dotnet test`, `npm test` зелёные.

## Факт реализации (2026-12-11)

- **Core:** `SpeedSettings` (base/min/max/reference_mass/mass_mode/curve/useful_factor/cargo_penalty, дефолты 42/1/420/1000/total/ratio/1000/0) и `SpeedMath.Compute` — целочисленно, режимы `ratio`/`amount`/`sqrt`, `IntegerMath.Sqrt`, штраф груза, clamp, 0 без покрытия.
- **`SpeedMechanic`:** восемь параметров с человеческими `Description`; `Evaluate` использует `SpeedMath` и полезную массу канала; `ValidateParameters` — `SpeedSettings.Validate`.
- **`ShipStatsProvider`:** инжектит `PropertyFileStore` и `TigerBeetleLedgerService?`; при свойстве `speed` считает `MaxSpeed` по закону с массой `total`/`dry`/`withoutCargo` и грузом; без свойства — прежний путь/42. `GET /api/ship/blueprint` берёт статистику из провайдера.
- **Калькулятор:** `POST /api/dev/mechanics/speed/calc` (`SpeedCalcEndpoint`, без БД) → `{speed}`; `SpeedCalcEndpoint.TryCompute` для тестов.
- **UI:** под параметрами выводится `description`; для `speed` — блок «Проверить скорость» с пересчётом при изменении параметров/масс. В `/construction.html` — подсказка, что излишек массы меняет характеристики. Описания `Construction`/`Cargo` переписаны человеческим языком.
- **Тесты:** 285 ядра (SpeedMath/провайдер/калькулятор), 73 UI (пояснения, калькулятор, подсказка).
- **Живой прогон:** калькулятор вернул `21` для base42/useful1000/mass2000; `/api/ship/blueprint` отдаёт `maxSpeed`; страницы и версии JS обновлены.

## Уточнение штрафа груза (2026-12-11)

- `cargo_penalty` — доля груза от **общей массы**: `penalty = cargoMass × cargoPenalty / totalMass` (cap 1000), не зависит от `reference_mass`.
- `reference_mass` участвует только в `curve=amount` и `curve=sqrt`; в `ratio` и штрафе не используется.
- `SpeedMath.Compute(settings, usefulMass, mass, totalMass, cargoMass)`; `ShipStatsProvider` передаёт базу массы и общую массу отдельно; калькулятор принимает `totalMass`.
- Живой прогон: корабль 33720 — `maxSpeed`/`speed` = 4 (было 1), курс после тика движется по актуальной скорости.
