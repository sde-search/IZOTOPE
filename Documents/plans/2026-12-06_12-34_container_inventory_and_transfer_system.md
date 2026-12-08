> **Статус 2026-12-08.** История решения, не текущая очередь.
> Живой план: `Documents/plans/2026-12-08_19-39_constructors_then_laws.md`.
> Объект — экземпляр чертежа. Механика — закон по метке свойства, не класс корабля или планеты.

# Концепция: Система контейнеров, инвентаря и передачи веществ между игроками

**Дата:** 2026-12-06  
**Основание:** `docs/substances.md`, `src/Izotope.Core/Constants/SystemEntityIds.cs`, `src/Izotope.Core/Blueprints/`  
**Архитектурное правило №1:** Абсолютный закон сохранения вещества — никакие кванты не создаются и не уничтожаются вне `BIG_BANG`.

---

## 1. Базовый принцип: контейнер как сущность

**Контейнер** — это полноценная сущность в `world_entities` (как звезда, планета или корабль), созданная по чертежу контейнера. Любое вещество во вселенной, не являющееся частью другой сущности (корабля, звезды, планеты), находится **внутри контейнера**.

```
Мир IZOTOPE:
  ┌─────────────────────────────────────────────────────┐
  │  TigerBeetle (единственный источник правды баланса) │
  │  Account(EntityId, LedgerId) → Balance(UInt128)     │
  └─────────────────────────────────────────────────────┘
         ↕
  PostgreSQL world_entities:
    • Star (5101)          ─ имеют слоты (Tier 3)
    • Planet (27619)       ─ имеют слоты (Tier 3)
    • PlayerShip (2)       ─ имеет слоты (модули + бак)
    • Container (0)        ─ будут иметь слоты (трюм)
    • CargoPod (0)         ─ слот с контейнерами
```

### Ключевые тезисы

1. **Контейнер != слот корабля.** Контейнер — самостоятельная сущность, которую можно:
   - создать (заплатив веществом по чертежу `bp_container_standard`)
   - пристыковать к кораблю через модульный слот `cargoBay` (чертёж `bp_cargo_bay`)
   - отстыковать и оставить в космосе (передаётся по глифу)
   - передать другому игроку (физически — через стыковку/электромагнитный захват)

2. **Закон сохранения в TigerBeetle:**
   - Вещество внутри контейнера хранится на счету `Account(ContainerEntityId, LedgerId)` в TB
   - Перевод контейнера кораблю = `Transfer(ContainerAccount → ShipAccount)` или смена владельца контейнера
   - Масса контейнера-пустышки (оболочка) — отдельный `LedgerId` (например `Bullder(201)`) на счету контейнера
   - Полная масса контейнера = `Mass(оболочка) + Sum(Mass(содержимое))`

3. **Тип контейнера:** единый, неважно какого объёма — просто «контейнер»

---

## 2. Чертежи контейнерной системы

### 2.1. `bp_container_standard` — базовый контейнер

```json
{
  "blueprintId": "bp_container_standard",
  "category": "Container",
  "resultTemplate": "Container",
  "slots": [
    {
      "slotId": "shell",
      "kind": "material",
      "allowedLedgers": [201, 207, 213],
      "minMass": "10000",
      "maxMass": "1000000",
      "required": true
    },
    {
      "slotId": "cargo",
      "kind": "material",
      "allowedLedgers": [],
      "minMass": "0",
      "maxMass": "100000000000000000",
      "required": false
    }
  ]
}
```

- `shell` — оболочка (масса контейнера, любого разрешённого вещества)
- `cargo` — содержимое (любое вещество любого яруса, 0 = пустой контейнер)

### 2.2. `bp_cargo_bay` — слот корабля для контейнера

```json
{
  "blueprintId": "bp_cargo_bay",
  "category": "CargoBay",
  "resultTemplate": "ShipModule",
  "slots": [
    {
      "slotId": "container",
      "kind": "module",
      "acceptsCategory": "Container",
      "required": false
    }
  ]
}
```

Слот `cargoBay` необязательный — у стартового корабля его нет. Игрок крафтит/покупает модуль грузового отсека, устанавливает в слот `utility` (или новый `cargo`) — и получает возможность нести контейнер.

### 2.3. Стартовый корабль — обновление

Добавить в `bp_ship_starter` опциональный слот:
```json
{ "slotId": "cargo", "kind": "module", "acceptsCategory": "CargoBay", "required": false }
```

---

## 3. Жизненный цикл контейнера

### 3.1. Создание

Игрок отправляет `POST /api/container/create`:
1. Валидация: есть ли у игрока `Bullder(201)` или другое вещество для оболочки
2. TigerBeetle: списать вещество на оболочку + опционально содержимое
3. PostgreSQL: новый `WorldEntityRecord(TemplateName="Container", SlotsJson=...)`
4. Ответ: ID контейнера + глиф (если отстыкован) или `docked: shipId` (если пристыкован)

### 3.2. Загрузка

```
POST /api/container/{id}/load
  LedgerId: 202 (Circuit)
  Mass: "500000"
```
1. Списать у игрока `500000 Circuit` в TigerBeetle
2. Зачислить `500000 Circuit` на счёт контейнера
3. Обновить `SlotsJson.cargo = { ledgerId: 202, mass: "500000" }`

### 3.3. Выгрузка

```
POST /api/container/{id}/unload
```
Обратный процесс: всё из `cargo` обратно игроку.

### 3.4. Стыковка к кораблю

```
POST /api/container/{id}/dock?shipId=1001
```
- Контейнер привязывается к кораблю через `world_entities.parent_entity_id`
- Балансы контейнера **не сливаются** с балансами корабля — каждый остаётся на своём счету
- Контейнер «путешествует» с кораблём, не тратя топливо (просто висит в трюме)

### 3.5. Отстыковка (сброс в космос)

```
POST /api/container/{id}/undock
```
- `parent_entity_id = NULL`
- Контейнер появляется в координатах корабля как самостоятельный объект на карте
- Другие игроки могут его подобрать (пристыковать к себе)

### 3.6. Передача между игроками

**Сценарий: игрок A → контейнер → игрок B**

1. A отстыковывает контейнер (`undock`)
2. Контейнер появляется в координатах A как объект `Container` на карте
3. B прибывает в тот же сектор (глиф) и вызывает `POST /api/container/{id}/dock?shipId=2002`
4. TigerBeetle: **перевод не нужен** — контейнер просто меняет `parent_entity_id`
5. B может выгрузить содержимое к себе, отстыковать обратно, перегрузить

**Важно:** TigerBeetle-балансы контейнера **не затрагиваются** при смене владельца. Только когда содержимое реально переводится на счёт корабля (`unload`), TB фиксирует перевод.

---

## 4. TigerBeetle: схема счетов

### Системные счета (добавить)

```csharp
public static readonly EntityId ContainerFreeSpace = new(20);  // Свободные контейнеры
```

### Счёт контейнера

Каждый контейнер получает **два счёта** (как и любой другой entity):

```
Account(ContainerEid, LedgerId оболочки) = масса оболочки
Account(ContainerEid, LedgerId содержимого) = масса содержимого
```

### Перевод при загрузке

```
PlayerCargo → Debit(PlayerEid, LedgerId)          // забрали у игрока
           → Credit(ContainerEid, LedgerId)        // положили в контейнер
```

### Перевод при выгрузке

```
PlayerCargo → Debit(ContainerEid, LedgerId)        // забрали из контейнера
           → Credit(PlayerEid, LedgerId)            // отдали игроку
```

### Создание контейнера

```
→ Debit(PlayerEid, Bullder) или FreeSpace → Credit(ContainerEid, Bullder)  // оболочка
→ Если с содержимым: Debit(PlayerEid, Ledger) → Credit(ContainerEid, Ledger)
```

### Idempotency

Все переводы — `TransferFlags.Linked` с `DeterministicTransferId("container:{action}:{playerId}:{idemKey}")`.

---

## 5. Изменение SlotNode для поддержки cargo

### Новый MaterialKind?

Пока не требуется. `SlotsJson.cargo` — это обычный `MaterialFill` (как `frame` или `logic`), с той разницей, что `AllowedLedgers = []` (любое вещество).

### cargoBay на корабле

В `bp_ship_starter` добавить опциональный модульный слот:

```csharp
new()
{
    SlotId = "cargo",
    Kind = SlotKind.Module,
    AcceptsCategory = "CargoBay",
    Required = false,
},
```

В `bp_cargo_bay` — один материальный слот `container` с `kind = "module"`, `acceptsCategory = "Container"`.

---

## 6. API-эндпоинты

### Новые (`Features/Container/`)

| Эндпоинт | Описание |
|----------|----------|
| `POST /api/container/create` | Создать контейнер (оболочка + опц. содержимое) |
| `POST /api/container/{id}/load` | Загрузить вещество в контейнер |
| `POST /api/container/{id}/unload` | Выгрузить всё из контейнера |
| `POST /api/container/{id}/dock?shipId=N` | Пристыковать контейнер к кораблю |
| `POST /api/container/{id}/undock` | Отстыковать (сбросить в космос) |
| `GET /api/container/{id}` | Информация о контейнере (состав, владелец, координаты/глиф) |
| `GET /api/ship/containers` | Список контейнеров, пристыкованных к кораблю |

### Изменения в существующих

| Эндпоинт | Изменение |
|----------|-----------|
| `GET /api/scan` | Контейнеры видны как объекты `Container`, возвращается их глиф |
| `GET /api/world/map?kind=0` | Добавить `MapKindContainer = 4` |
| `POST /api/blueprints/install` | Дополнить валидацией: слот `cargo` можно установить в `utility` |

---

## 7. Защита от передачи «через пол»

**Проблема:** что мешает игроку A перевести вещества напрямую из своего TB-счёта игроку B?

**Архитектурное решение: прямые переводы между игроками запрещены на уровне TigerBeetle ACL**

```csharp
// В TigerBeetleLedgerService.ConvertSubstanceAsync:
if (IsPlayerAccount(debit) && IsPlayerAccount(credit) && debit != credit)
    throw new InvalidOperationException("Прямые переводы между игроками запрещены. Используйте контейнер.");
```

В TigerBeetle нет ACL, поэтому проверка делается на уровне сервера: если `debit.EntityId` и `credit.EntityId` — оба игроки (`≥1000 && ≤9999`) и не равны — выбрасывается исключение.

---

## 8. EntityTemplates / EntityCapabilities — дополнения

```csharp
public const string Container = "Container";

private static readonly Dictionary<string, EntityCapabilities> CapabilitiesMap = new(StringComparer.Ordinal)
{
    ...
    [Container] = EntityCapabilities.IsVisibleOnMap,
};
```

```csharp
public const byte MapKindContainer = 4;

public static byte GetMapKind(string templateName) => templateName switch
{
    ...
    Container => MapKindContainer,
    _         => MapKindOther,
};
```

---

## 9. Системные EntityId

```csharp
public static readonly EntityId ContainerFreeSpace = new(20);
```

---

## 10. План имплементации

| Шаг | Что | Файлы |
|:----|:----|:------|
| **1** | Чертежи: `bp_container_standard`, `bp_cargo_bay` + обновление `bp_ship_starter` | `CelestialBlueprintCatalog.cs` (переименовать в `CoreBlueprintCatalog.cs`) |
| **2** | EntityTemplates: `Container`, `MapKindContainer` | `EntityTemplates.cs` |
| **3** | EntityCapabilities: `Container` | `EntityCapabilities.cs` |
| **4** | SystemEntityIds: `ContainerFreeSpace = new(20)` | `SystemEntityIds.cs` |
| **5** | `ContainerRepository.cs` — CRUD для контейнеров (PostgreSQL) | Новый файл |
| **6** | `ContainerEndpoint.cs` — 7 эндпоинтов (create/load/unload/dock/undock/info/ship-list) | Новый файл `Features/Container/` |
| **7** | Запрет прямых переводов между игроками в `TigerBeetleLedgerService` | `TigerBeetleLedgerService.cs` |
| **8** | `ScanEndpoint` — контейнеры видны как объекты | `ScanEndpoint.cs` |
| **9** | `WorldMapEndpoint` — MapKindContainer | `WorldMapEndpoint.cs` |
| **10** | Юнит-тесты контейнерных переводов (TigerBeetle conservation) | `BlueprintCoreTests.cs` |
| **11** | `dotnet build && dotnet test && живой прогон` | |

---

## 11. Открытые вопросы

1. **Ёмкость контейнера:** один `bp_container_standard` — сколько суммарной массы может держать? Пока без лимита (`maxMass = UInt128.MaxValue`). В будущем — зависимость от массы оболочки.

2. **Стек контейнеров:** можно ли в один слот `cargoBay` вставить модуль `ContainerBay`, который держит несколько контейнеров? Пока 1 слот = 1 контейнер. Контейнер в контейнере не разрешён (глубина вложенности и так лимитирована).

3. **Визуализация на карте:** пристыкованные контейнеры не отображаются на карте (только как часть корабля). Отстыкованные — видны как точки `Container` (иконка ящика/бокса).

4. **Расщепление контейнера:** можно ли расщепить контейнер вместе с содержимым? Да — оболочка уходит в расщепитель как обычное вещество, содержимое — отдельно. Но игрок должен сначала выгрузить содержимое.

5. **Кража контейнера:** если контейнер отстыкован в космосе, любой может его подобрать (`dock`). Это риск PvP (групповой или соло).

6. **Signal/Scan:** если контейнер отстыкован, он:
   - отсвечивает в пассивном радаре (`radar-passive`) в радиусе `PassiveRadius`
   - если антенна у контейнера выключена (а она есть только у кораблей) — не ловится активным сканированием. Контейнеры сами по себе не имеют антенны.