# Топливо: модификаторы и расход от массы

**Дата:** 2026-12-11 15:00
**Ветка:** `feature/cursor-authoring-architecture-docs`
**Основание:** рекомендация, выбранная пользователем: сначала B (свойства-модификаторы через `IFuelConsumptionModifier`), затем A (расход от массы).

## B. Свойства-модификаторы

- Новая механика `FuelEconomyMechanic`, ключ `fuel.economy`.
  - Параметр `delta_permille` (Number, ‰, по умолчанию `0`): `-200` — экономия 20%, `+50` — перерасход 5%.
  - `Evaluate` → это же число, единица «‰».
  - Вещества свойства — материал двигателя (что «кормит» свойство), на число не влияют.
- Реализация `IFuelConsumptionModifier` (`PermilleFuelModifier`) — первая в проекте.
- `ShipFuelProfile` (Server): по свойствам корабля собирает `FuelSettings` + список модификаторов (свойства `fuel.economy`) + глобальные из DI. `FuelTurnHandler` и `FuelEndpoint` используют его.

## A. Расход от массы

Новые параметры `fuel`:

| Параметр | Тип | По умолчанию | Смысл |
|---|---|---|---|
| `mass_mode` | Select | `off` | `off` / `total` (вся масса) / `cargo` (только груз) |
| `reference_mass` | Number | 1000 | опорная масса, квант |
| `curve` | Select | `ratio` | `ratio` / `amount` / `sqrt` |
| `cargo_penalty_permille` | Number | 0 | надбавка за груз, ‰ |

Формула (целочисленно, как `SpeedMath`):

```
massFactorPermille = F(mass, reference_mass, curve)   // 1000 = нейтрально
cargoPermille      = cargoMass × cargo_penalty_permille / totalMass
burn = base × (massFactorPermille + cargoPermille) / 1000
```

`mass_mode = off` — прежнее поведение (множитель 1000), тесты и живой корабль не меняются.
Массу и груз берёт `ShipFuelProfile` через существующий расчёт слотов и балансов TigerBeetle.

## Тесты

- `fuel.economy`: экономия и перерасход меняют расход на ‰, несколько свойств складываются.
- `mass_mode`: off — без изменений; total — тяжёлый корабль жрёт больше; cargo — надбавка от груза.
- Остаток деления — в энтропию; `FuelToBurn = SlagProduced`.
- `FuelEconomyMechanic` в реестре (`/api/mechanics`).
- Прежние 326 ядра / 101 UI не ломать.

## Живой прогон

1. `fuel` корабля: `mass_mode=total`, `reference_mass=112`, остальное по умолчанию — расход растёт от массы.
2. Свойство `fuel.economy` не создаём принудительно; проверяем на юнит-тестах и калькулятором/эндпоинтом.
3. `GET /api/ship/fuel` — расход отражает массу.

## Документация

План (факт), AGENTS.md, Documents/tech_doc.md, Documents/AGENT_MEMORY.md, `docs/ui_contract.md`.

## Факт реализации (2026-12-11)

- B: `PermilleFuelModifier` (Core) — первый `IFuelConsumptionModifier`; `FuelEconomyMechanic` (`fuel.economy`, параметр `delta_permille`, ‰, 0) авторегистрирован; `ShipFuelProfile` собирает `FuelSettings`, модификаторы из свойств `fuel.economy` (складываются) и глобальные из DI.
- A: `FuelSettings` получил `MassMode` (`off`/`total`/`cargo`), `ReferenceMass` (1000), `Curve` (`ratio`/`amount`/`sqrt`), `CargoPenaltyPermille` (0); в `Schema` — Select с русскими подписями и единицами.
- `FuelMath.ComputeFlightBurn(..., mass, totalMass, cargoMass)`: `ratio` — `mass×1000/reference`, `sqrt` — корень, `amount` — фиксировано; `cargoPermille = cargoMass × penalty / totalMass`; `off` — прежний расход.
- `ShipFuelProfile` считает массу слотов (`FlattenTotalMaterials`) и груз (`CargoBook`) из балансов TigerBeetle; при `mass_mode = off` балансы не читает.
- `FuelTurnHandler`, `FuelEndpoint`, `SignalEndpoint` переведены на `ShipFuelProfile`; `ShipFuelSettingsProvider` удалён.
- Живой прогон: `mass_mode=total`, `reference_mass=112` → `mass=5 000 000`, `burnPerHour=18 303 571` (в 44 642,86 раза больше базы 410), затем `mass_mode=off` → `burnPerHour=410`, масса не запрашивается.
- Тесты: 333 ядра, 101 UI.
