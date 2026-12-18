# Механика добычи: полный закон (T1/T2/T3, автотик, перенос в трюм)

**Дата:** 2026-12-18 12:05
**Ветка:** `feature/cursor-postgres-ledger`
**Основание:** ответы оператора: цель — любая сущность кроме кораблей игроков; планета — точное совпадение координат; звезда — радиус X дней в зависимости от мощности (материал-мощность из свободных с дефолтным названием, T1/T2/T3); отдельные свойства-ключи; добыча автоматически по часовому тику, без потерь; непонятные места — в настройки свойств; статус нужен (3 варианта на выбор).

## Ключи и свойства

Отдельные механики (авторегистрация сканированием `IMechanic`):
- `mining.t1` — `MiningT1Mechanic`, тир 1, дефолт ставки 60 квант/ч, материал мощности `110` (`T1_compound09`, свободен, дефолтное имя).
- `mining.t2` — `MiningT2Mechanic`, тир 2, дефолт 40 квант/ч, материал мощности `206` (`T2_material05`, свободен, дефолтное имя).
- `mining.t3` — `MiningT3Mechanic`, тир 3, дефолт 20 квант/ч, материал мощности `321` (`T3_conglomerate20`, свободен, дефолтное имя).

Базовый абстрактный `MiningMechanicBase : IAsyncTurnMechanic` в `Features/Mechanics/Mining/`; `Features/Mining/MiningHandler.cs` не трогаем.

## Параметры свойства (общая схема, разные дефолты по тиру)

- `rate` — Number, квант/ч (дефолт 60/40/20).
- `target` — Select: `any` / `star` / `planet` (подписи «Любая сущность»/«Звезда»/«Планета», дефолт `any`).
- `power_substance` — Ledger, материал мощности (дефолт 110/206/321; Validate требует тот же ярус, что и тир свойства).
- `min_radius_days` — Number, дн., дефолт 1.
- `max_radius_days` — Number, дн., дефолт 10 (Validate: max ≥ min).
- `units_per_day` — Number, ед., дефолт 1000 (> 0; 1 день = 1000 ед. вынесено в настройку).
- `substance_pick` — Select: `lowest` / `highest` / `richest` (заглушка выбора вещества одного тира в цели, дефолт `lowest`).

Числа поддерживают `RandomSpec`. `MiningSettings.From(tier, params, randomizer, seed)` и `Validate(tier, params)` в Core.

## Математика (Core `MiningMath`, только целые)

- `TransferAmount`: `rate × channel.EfficiencyPermille / 1000`, 0 при пустом канале/КПД 0. Без потерь: перенос 1:1 из цели в корабль.
- `PowerSharePermille`: доля массы ячеек с `power_substance` среди ячеек, кормящих активное свойство (вещество ячейки содержит вещество свойства ≥ 1%); 0..1000.
- `StarRadiusDays`: `min + (max − min) × share / 1000`; `StarRadiusUnits`: дни × `units_per_day` (насыщение, безопасно для long).
- `TargetKindAllowed`: `star` — только `Star`; `planet` — `Planet`/`RockyPlanet`/`GasPlanet`; `any` — любая сущность кроме `PlayerShip`/`Ship`.
- `InReach`: для `Star` — расстояние в единицах ≤ радиуса; для остальных — точное совпадение `x,y`.
- `PickSubstance(tier, balances, pick)`: только вещества своего тира (`SubstanceLedgers.GetTier == tier`), `lowest`/`highest`/`richest`.

## Часовой тик (`OnTickAsync`)

1. Проверить свойство `cargo` у корабля (иначе 0).
2. `TransferAmount` > 0; активное свойство `mining.tN` и его вещества.
3. `PowerSharePermille` → `radiusUnits`; поиск целей `FindNearbyAsync(ship.x, ship.y, radius, 64)`; для `target=planet` радиус запроса 0.
4. Фильтр: не `PlayerShip`/`Ship`, тип цели разрешён, `InReach`; читать балансы цели, выбрать вещество тира `PickSubstance`; если нет — следующая цель.
5. Свободный трюм: `CargoCapacity.Resolve` (нужно свойство `cargo`), установленные ячейки — `AllCells`, топливо — `TankCapacity.Resolve`/Protium; `CargoBook` даёт `used`; `amount = min(rate, balance цели, free)`.
6. Вернуть один `TransferEffect` со счёта цели на счёт корабля (1:1, без `ENTROPY_SINK`), через `AccountId.From`.

## Статус (предложить оператору 3 решения, не кодить до выбора)

1. `GET /api/mechanics/mining/status?entityId=` (Bearer) — один ответ по всем трём тирам: активность, ставка/КПД, доля мощности, радиус в днях/единицах, найденные цели, выбранное вещество, свободный трюм, причина 0.
2. `GET /api/mechanics/{key}/status` (Bearer) — по одному ключу (`mining.t1` и т.д.), общий контракт для любых механик, ответ компактнее.
3. Без нового эндпоинта: тик пишет снимок в `world_entities.state["mining"]` и его отдаёт существующая карточка `GET /api/world/entity/{id}`/`GET /api/ship/blueprint` (без лишних запросов, но данные на момент последнего тика).

## Файлы

- Core: `src/Izotope.Core/Mechanics/MiningSettings.cs`, `MiningMath.cs`.
- Server: `src/Izotope.Server/Features/Mechanics/Mining/MiningMechanicBase.cs`, `MiningT1Mechanic.cs`, `MiningT2Mechanic.cs`, `MiningT3Mechanic.cs`; удалить старый `MiningMechanic.cs`.
- Тесты: `tests/Izotope.Core.Tests/MiningSettingsTests.cs`, `MiningMathTests.cs`, `MiningMechanicTests.cs` (разбить, чтобы файлы не разрастались).
- Документация: `AGENTS.md`, `Documents/AGENT_MEMORY.md`, `docs/trait_axes.md` (исключение про ось снять — ось больше не читается).

## Проверка

- `dotnet build`, `dotnet test`.
- Живой прогон после деплоя: `GET /api/dev/mechanics` на `5181` содержит `mining.t1/t2/t3`; property-lab показывает 7 полей; превью чертежа с `reader = mining.tN` даёт `hasMechanic: true`.
- `Data/*.json` не коммитить без указания оператора.

## Применено через конструктор (2026-12-18)

- Вещества: `110` → `T1_Catalyst`, `206` → `T2_Helios`, `321` → `T3_Tachyon` (свободные вещества с дефолтными именами; `Data/substance_names.json`).
- Свойства: `prop_n_b592bb1c` «Добыча T1» (`mining.t1`, вещества 107/110, rate 60, radius 1..3 дн.); `prop_t2_03ff8e16` «Добыча T2» (`mining.t2`, 208/206, rate 40, radius 1..5 дн.); `prop_t3_04ff8fa9` «Добыча T3» (`mining.t3`, 322/321, rate 20, radius 1..8 дн.). Общие: `units_per_day=1000`, `target=any`, `substance_pick=lowest`.
- Чертёж `bp_lab_n_9da9fd0a` «Буровой корабль» (`Ship`, масса 100, ячейки 107×10, 110×10, 208×10, 206×10, 322×10, 321×10, 101×10, 301×10, 315×20; свойства cargo/speed/tank/fuel/mining.t1/t2/t3). Превью прошло: все 7 каналов `hasMechanic=true`, `covered=true`; добыча 21/29/20 квант/ч с учётом КПД состава.
- Live: `5181` и `7778` отдают `mining.t1/t2/t3`; на `7778` имена веществ старые до перезапуска сервера. Бэкапы Data на сервере: `/tmp/bak_mining_*.json`.
