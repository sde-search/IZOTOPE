# Механика «Трюм»: ёмкость, текущее, положить/взять

**Дата:** 2026-12-10 22:00
**Ветка:** `feature/cursor-authoring-architecture-docs`
**Основание:** указание пользователя. Просто: максимум, текущее, извлечение и пополнение.

## Модель

- Свойство `Трюм` с ключом `cargo`.
- Параметр `capacity` — максимум массы в квантах (по умолчанию 1000).
- Текущее = свободная масса сущности: балансы минус установленный состав слотов (как в `CargoBook`), без топлива бака.
- Никакого отдельного состояния: правда — в TigerBeetle, ёмкость — в свойстве.
- Команды: `put` (из корабля игрока в трюм-сущность) и `take` (из трюма на корабль игрока).
- Переводы `TransferFlags.Linked`, без создания вещества.

## Что меняется

1. `CargoMechanic` (`Features/Mechanics/Cargo/`), `ICommandMechanic`:
   - параметр `capacity` (Number, default 1000);
   - `Evaluate` — ёмкость (Number, «квант»);
   - команда: `action` (`put`/`take`), `substance` (Ledger), `amount` (Number);
   - проверки: сущность имеет свойство `cargo`, `amount > 0`, при `put` — свободная масса + amount ≤ capacity, при `take` — баланс вещества на трюме ≥ amount, источник ≠ цель;
   - эффект — один `TransferEffect`.
2. `IWorldView.GetBalancesAsync(entityId)` + реализация в `WorldView` через `TigerBeetleLedgerService`; для команд и проверок.
3. `GET /api/ship/cargo`:
   - если у корабля есть свойство с ключом `cargo`, ёмкость берётся из `capacity` свойства;
   - иначе прежний `CargoHoldMath`;
   - в ответе `capacitySource` (`property`/`hull`), `capacity`, `used`, `overCapacity`, `lines` как сейчас.
4. `/property-lab.html` уже показывает `capacity` как число; достаточно.
5. Документация: план (факт), AGENTS.md, tech_doc, AGENT_MEMORY.

## Тесты

- `CargoMechanic`: `put` в пределах ёмкости, отказ при переполнении, `take` при достаточном балансе, отказ при нехватке, отказ «сам в себя», `Evaluate`.
- `CargoBook`/`CargoEndpoint`: ёмкость из свойства важнее корпуса; без свойства — прежняя.
- `GetBalancesAsync` с фейком.
- Прежние 262 ядра / 66 UI не ломать.

## Живой прогон

1. `Трюм` получает ключ `cargo` (данные пользователя), свойство вешается на корабль игрока.
2. Перегенерация не нужна для механики, но чтобы свойство попало на существующий корабль — нужен повторный Genesis (эмиссия не меняется → TigerBeetle пропустит переводы) или тест на контейнере.
3. `GET /api/ship/cargo` показывает `capacity 1000`, `used`, `capacitySource: property`.
4. Команда `put`/`take` на тестовой сущности с проверкой переводов.

## Не входит

- Отдельный UI трюма (пока API).
- Разная ёмкость от состава (можно позже: `capacity` из полезной массы свойства).

## Факт реализации (2026-12-10)

- **`CargoMechanic`** (`Features/Mechanics/Cargo/`): ключ `cargo`, параметр `capacity` (Number, default 1000), `Evaluate` — ёмкость («квант»), `ICommandMechanic`+`IAsyncCommandMechanic` с полями `action` (Select `put`/`take`), `substance` (Ledger), `amount` (Number). Один `TransferEffect`; проверки: свойство `cargo`, `amount > 0`, источник ≠ цель, `used + amount ≤ capacity` для `put`, свободный баланс вещества ≥ `amount` для `take`.
- **`IWorldView.GetBalancesAsync(entityId)`**: `WorldView` создаёт счета всех 58 веществ и читает `TigerBeetleLedgerService.GetBalancesAsync`; пустой словарь без TB. Обновлены DI, `MechanicCommandEndpoint`, `MechanicTurnPhase`, фейки тестов.
- **`CargoCapacity`** (`Izotope.Core/Blueprints`): ёмкость из свойств с ключом `cargo` (максимум), иначе ёмкость корпуса; `capacitySource = property|hull`.
- **`GET /api/ship/cargo`** принимает `PropertyFileStore`, отдаёт `capacitySource`, `capacity`, `used`, `overCapacity`, `lines`; `used`/`lines` — прежний `CargoBook` без топлива бака.
- **`CommandFieldKind.Select`** + `Options` в схеме и валидации (для `action`).
- **Тесты:** 270 ядра (8 новых: put/take/переполнение/нехватка/сам в себя/amount/нет свойства/`CargoCapacity`), 66 UI.
- **Живой прогон:** сервер `5174` и конструкторы `5180` перезапущены; `/api/mechanics` отдаёт `cargo` с `capacity` и командой `action: select [put,take]`; `/api/ship/cargo` отдаёт `capacitySource` (у текущего корабля без свойства — `hull`). Genesis не запускался, данные пользователя не менялись.
