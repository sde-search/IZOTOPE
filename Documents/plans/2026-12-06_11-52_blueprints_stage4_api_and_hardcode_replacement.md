> **Статус 2026-12-08.** История решения, не текущая очередь.
> Живой план: `Documents/plans/2026-12-08_19-39_constructors_then_laws.md`.
> Объект — экземпляр чертежа. Механика — закон по метке свойства, не класс корабля или планеты.

# Технический план: Этап 4 — API чертежей и замена хардкода ТТХ

**Дата и время:** 2026-12-06 11:52  
**Основание:** `Documents/plans/2026-12-06_11-22_blueprints_and_slots_integration_plan.md` (Этап 4)  
**Предыдущие этапы:** `Documents/plans/2026-12-06_11-27_blueprints_stage1_report.md`, `Documents/plans/2026-12-06_11-41_celestial_blueprints_and_stage2_3.md`  
**Цель:** внедрить API-эндпоинты для системы чертежей и заменить 5 хардкодов в существующих фичах на вычисляемые ТТХ из `EntityStatsCalculator`.

---

## 1. Общая архитектура

Центральный элемент — **`ShipStatsProvider`**, сервис, который:
1. Читает `world_entities.slots` для корабля игрока через `WorldRepository.GetEntityWithSlotsAsync`
2. Десериализует `SlotNode` через `BlueprintSerializer.Deserialize`
3. Если `slots == "{}"` (старый мир до миграции) — возвращает `EntityComputedStats` с дефолтными значениями
4. Иначе — вычисляет актуальные ТТХ через `EntityStatsCalculator.Default.Calculate(node)`
5. Кеширует результат на время запроса (не требуется долгого кеша — каждый запрос читает свежие слоты)

```
HTTP Request → Эндпоинт
                ↓
         ShipStatsProvider.GetShipStatsAsync(shipEntityId)
                ↓
         WorldRepository.GetEntityWithSlotsAsync(shipEntityId)
                ↓
         BlueprintSerializer.Deserialize(slotsJson) → SlotNode
                ↓
         EntityStatsCalculator.Default.Calculate(node) → EntityComputedStats
                ↓
         Результат: { MaxSpeed, TankCapacity, ScannerSpec, TotalMass, ... }
```

---

## 2. Новые файлы

### 2.1. `src/Izotope.Server/Features/Blueprints/ShipStatsProvider.cs`

Сервис для DI, ≤ 80 строк:

```csharp
public sealed class ShipStatsProvider
{
    private readonly WorldRepository _worldRepo;

    public async Task<EntityComputedStats> GetShipStatsAsync(long shipEntityId, CancellationToken ct = default)
    {
        var record = await _worldRepo.GetEntityWithSlotsAsync(shipEntityId, ct);
        if (record == null) return DefaultStats();

        var node = BlueprintSerializer.Deserialize(record.SlotsJson);
        if (node == null) return DefaultStats();

        return EntityStatsCalculator.Default.Calculate(node);
    }

    private static EntityComputedStats DefaultStats() => EntityComputedStatsBuilder.New().Build();
}
```

Фолбэк-значения (при `"{}"`): `MaxSpeed=42`, `TankCapacity=10_000`, `ScannerSpec.Basic`.

### 2.2. `src/Izotope.Server/Features/Blueprints/BlueprintCatalogResponse.cs`

DTO для `GET /api/blueprints` (список чертежей):

```csharp
public sealed class BlueprintCatalogResponse
{
    public required string BlueprintId { get; init; }
    public required string Category { get; init; }
    public required string ResultTemplate { get; init; }
    public required IReadOnlyList<BlueprintSlotDto> Slots { get; init; }
}

public sealed class BlueprintSlotDto
{
    public required string SlotId { get; init; }
    public required string Kind { get; init; }
    public bool Required { get; init; }
    public string? AcceptsCategory { get; init; }
    public IReadOnlyList<uint>? AllowedLedgers { get; init; }
}
```

### 2.3. `src/Izotope.Server/Features/Blueprints/ShipBlueprintResponse.cs`

DTO для `GET /api/ship/blueprint` (дерево слотов + ТТХ):

```csharp
public sealed class ShipBlueprintResponse
{
    public required string BlueprintId { get; init; }
    public required Dictionary<string, MaterialSlotDto>? Materials { get; init; }
    public required Dictionary<string, ShipBlueprintResponse>? Children { get; init; }
    public required EntityComputedStatsDto Stats { get; init; }
}

public sealed class EntityComputedStatsDto
{
    public string TotalMass { get; init; }
    public long MaxSpeed { get; init; }
    public string TankCapacity { get; init; }
    public ScannerStatsDto ScannerSpec { get; init; }
    public long FuelDeltaPermille { get; init; }
    public long ShieldRating { get; init; }
}

public sealed class MaterialSlotDto
{
    public uint LedgerId { get; init; }
    public string Mass { get; init; }
}
```

UInt128 сериализуется строго как строки (по правилу API).

### 2.4. `src/Izotope.Server/Features/Blueprints/BlueprintInstallRequest.cs`

DTO для `POST /api/blueprints/install`:

```csharp
public sealed class BlueprintInstallRequest
{
    /// ID чертежа, который устанавливается (корабль, модуль или материал)
    public required string BlueprintId { get; init; }
    /// Путь к слоту: "hull.frame" или "scanner.optics" (пусто = корень)
    public string SlotPath { get; init; } = "";
    /// Для материального слота: какое вещество кладём
    public uint? LedgerId { get; init; }
    /// Для материального слота: сколько квантов
    public string? Mass { get; init; }
    /// Для модульного слота: ID чертежа, который устанавливается
    public string? ModuleBlueprintId { get; init; }
}
```

### 2.5. `src/Izotope.Server/Features/Blueprints/BlueprintEndpoint.cs`

Эндпоинты (1 публичный метод, 3 эндпоинта, ≤ 200 строк).

**Метод расширения:**

```csharp
public static IEndpointRouteBuilder MapBlueprintEndpoints(this IEndpointRouteBuilder app) { ... }
```

#### `GET /api/blueprints`
- **Аутентификация:** не требуется (публичный каталог)
- **Логика:** возвращает все чертежи из `BlueprintRegistry.Default.All`, преобразованные в `BlueprintCatalogResponse[]`
- **Пример ответа:**
  ```json
  [
    {
      "blueprintId": "bp_ship_starter",
      "category": "Ship",
      "resultTemplate": "PlayerShip",
      "slots": [
        { "slotId": "hull", "kind": "module", "acceptsCategory": "Hull", "required": true },
        ...
      ]
    },
    { "blueprintId": "bp_star_basic", ... },
    { "blueprintId": "bp_planet_basic", ... }
  ]
  ```

#### `GET /api/ship/blueprint`
- **Аутентификация:** Bearer (только свой корабль)
- **Логика:**
  1. Определить `shipEntityId` из `AuthenticatedPlayer`
  2. Прочитать `world_entities.slots` через `WorldRepository.GetEntityWithSlotsAsync`
  3. Десериализовать `SlotNode` через `BlueprintSerializer.Deserialize` (если `null` — вернуть `{"blueprintId": "legacy", "stats": defaultStats}`)
  4. Вычислить `EntityComputedStats` через `EntityStatsCalculator`
  5. Рекурсивно построить `ShipBlueprintResponse`
- **Пример ответа:**
  ```json
  {
    "blueprintId": "bp_ship_starter",
    "children": {
      "hull": {
        "blueprintId": "bp_hull_standard",
        "materials": { "frame": { "ledgerId": 201, "mass": "2500000" } }
      },
      ...
    },
    "stats": {
      "totalMass": "5000000",
      "maxSpeed": 42,
      "tankCapacity": "10000",
      "scannerSpec": { ... },
      "fuelDeltaPermille": 0,
      "shieldRating": 0
    }
  }
  ```

#### `POST /api/blueprints/install`
- **Аутентификация:** Bearer + `Idempotency-Key`
- **Логика (7 шагов):**

  1. **Валидация:** разобрать `SlotPath`, найти целевой слот в `BlueprintRegistry`, проверить:
     - Существует ли такой слот
     - Совместимость категории (для модуля)
     - Разрешённость вещества (для материала)
     - `[minMass..maxMass]` для массы
  2. **Чтение текущего состояния:** получить `world_entities.slots` корабля, десериализовать
  3. **Расчёт дельты:** `added` vs `removed` материалы (снятый модуль → его масса возвращается в трюм эквивалентными прекурсорами или тем же веществом)
  4. **TigerBeetle (первым!):** единый `TransferFlags.Linked` батч с `DeterministicTransferId("bp:install:{playerId}:{idem}")`:
     - Перевод нужных материалов со счёта трюма/склада игрока на счёт корабля
     - Возврат снятых материалов со счёта корабля обратно в трюм
  5. **PostgreSQL (вторым!):** атомарное обновление `world_entities.slots` через `WorldRepository.UpdateSlotsAsync`
  6. **Лог:** запись события в `player_events`
  7. **Ответ:** обновлённое дерево слотов + свежие `EntityComputedStats`

---

## 3. Изменения в существующих файлах

### 3.1. Замена хардкода `speed = 42`

#### `GlyphEndpoint.cs` (строка 49)
```csharp
// Было:
var speed = status.Speed > 0 ? status.Speed : 42L;
// Стало:
var stats = await shipStats.GetShipStatsAsync(player.ShipEntityId, ct);
var speed = status.Speed > 0 ? status.Speed : stats.MaxSpeed;
```
- **Сигнатура:** добавить параметр `ShipStatsProvider shipStats` и `CancellationToken ct` в лямбду эндпоинта

#### `NavigationEndpoint.cs` (строка 52 и 64)
```csharp
// Было:
var sp = speed ?? 42;
// Стало:
var stats = await shipStats.GetShipStatsAsync(player.ShipEntityId, ct);
var sp = speed ?? stats.MaxSpeed;

// Аналогично в строке 64:
Speed = speed ?? stats.MaxSpeed,
```

#### `NavigationEndpoint.cs` (строка 96–97, задание курса)
```csharp
// Было:
const long defaultSpeed = 42;
await navRepo.SetCourseAsync(...);
// Стало:
var stats = await shipStats.GetShipStatsAsync(player.ShipEntityId, ct);
var defaultSpeed = stats.MaxSpeed;
await navRepo.SetCourseAsync(..., defaultSpeed);
```

### 3.2. Замена хардкода `tank = DefaultTankCapacity (10_000)`

#### `FuelEndpoint.cs` (строка 47)
```csharp
// Было:
var tankCap = new UInt128(0, FuelPhysics.DefaultTankCapacity);
// Стало:
var stats = await shipStats.GetShipStatsAsync(player.ShipEntityId, ct);
var tankCap = stats.TankCapacity;
```

#### `FuelTurnHandler.cs` (строка 84)
```csharp
// Было:
var tankCap = new UInt128(0, FuelPhysics.DefaultTankCapacity);
// Стало:
// ShipStatsProvider получается через DI (см. п. 3.4)
```

#### `FuelTurnHandler.cs` — уточнение логики харвеста
- На стоянке: сбор `CoronaPlasma` со звезды → `Protium` в бак. Ёмкость бака теперь берётся из `EntityComputedStats.TankCapacity`, а не из `FuelPhysics.DefaultTankCapacity`.
- **Изменение:** `FuelTurnHandler` принимает `ShipStatsProvider` в конструкторе и использует его для расчёта `TankCapacity` каждого корабля в `ProcessIdleHarvestAsync`.

### 3.3. Замена хардкода `ScannerSpec.Basic` + `BaseShipSpeed = 42`

#### `SignalEndpoint.cs` (строки 19, 110–113)
```csharp
// Было:
private const long BaseShipSpeed = 42;
...
var spec = ScannerSpec.Basic; // [STUB]
var speed = ScannerPhysics.ComputeSignalSpeed(BaseShipSpeed, spec);
// Стало:
var stats = await shipStats.GetShipStatsAsync(player.ShipEntityId, ct);
var spec = stats.ScannerSpec;
var speed = ScannerPhysics.ComputeSignalSpeed(stats.MaxSpeed, spec);
```

### 3.4. Регистрация `ShipStatsProvider` в DI

Добавить в `Program.cs`:
```csharp
builder.Services.AddSingleton(new ShipStatsProvider(
    builder.Services.GetService<WorldRepository>()
        ?? new WorldRepository(pgConnectionString)));
```

---

## 4. Регистрация новых эндпоинтов в `Program.cs`

Добавить 2 строки в `Program.cs`:

```csharp
using Izotope.Server.Features.Blueprints;
...
app.MapBlueprintEndpoints();
```

Порядок регистрации — после существующих эндпоинтов, перед `app.Run()`.

---

## 5. Idempotency и TigerBeetle для `POST /api/blueprints/install`

(Детализирует шаг 4 из п. 2.5)

**Формат ключа идемпотентности:**
```
DeterministicTransferId("bp:install:{playerId}:{idemKey}")
```

**Батч переводов (TransferFlags.Linked):**

Для каждого изменённого материала:
1. **Добавление материала X массы M:**
   - `Debit: EntityId(PlayerCargo), LedgerId(X), Amount(M)`
   - `Credit: EntityId(Ship), LedgerId(X), Amount(M)`
2. **Снятие материала Y массы N:**
   - `Debit: EntityId(Ship), LedgerId(Y), Amount(N)`
   - `Credit: EntityId(PlayerCargo), LedgerId(Y), Amount(N)`

Весь батч — атомарный: если один перевод не проходит, откатываются все.

**После TB — запись в PostgreSQL.** Если Postgres упал — при повторном `Idempotency-Key` TB вернёт уже выполненный перевод, и PG обновится.

---

## 6. Безопасность и фолбэки

### 6.1. Фолбэк для старых сущностей
- Любой эндпоинт, который вызывает `ShipStatsProvider.GetShipStatsAsync` и получает `slots == "{}"`, возвращает `EntityComputedStats` с дефолтными значениями:
  - `MaxSpeed = 42`
  - `TankCapacity = 10_000`
  - `ScannerSpec = ScannerSpec.Basic`
- Это гарантирует, что сервер не сломается на существующей БД до миграции.

### 6.2. Проверка владельца
- Все эндпоинты чертежей, модифицирующие слоты (`POST /api/blueprints/install`), проверяют, что `shipEntityId` из `AuthenticatedPlayer` совпадает с изменяемой сущностью.

### 6.3. Валидация чертежа перед установкой
- Перед TigerBeetle `BlueprintValidator.Validate(newNode, BlueprintRegistry.Default)` обязан вернуть `IsValid == true`.
- Если нет — `400 Bad Request` со списком ошибок валидации.

---

## 7. Тесты

### 7.1. Новый файл: `src/Izotope.Server.Tests/BlueprintApiTests.cs`

| Тест | Что проверяет |
|------|---------------|
| `GET /api/blueprints returns catalog` | Статус 200, тело — массив, все 14+ чертежей присутствуют |
| `GET /api/ship/blueprint without auth` | Статус 401 |
| `GET /api/ship/blueprint with valid auth` | Статус 200, `blueprintId` корректен, `stats` непусты |
| `GET /api/ship/blueprint legacy ship (empty slots)` | Статус 200, `blueprintId == "legacy"`, дефолтные статы |
| `POST /api/blueprints/install valid module` | Статус 200, слот обновлён, баланс TigerBeetle сошёлся |
| `POST /api/blueprints/install invalid material` | Статус 400, детали ошибки |
| `POST /api/blueprints/install without Idempotency-Key` | Статус 400 |
| `POST /api/blueprints/install idempotent replay` | Статус 200, повторный запрос с тем же ключом — тот же ответ |
| `FuelEndpoint returns real tank capacity` | tankCapacity соответствует расчёту из слотов |
| `SignalEndpoint uses real scanner spec` | SignalSpeed > BaseSpeed, если в сканере QuantumLens |
| `NavigationEndpoint uses real max speed` | Speed совпадает с MaxSpeed из EntityStatsCalculator |

### 7.2. Архитектурные тесты
- Проверить, что `FuelPhysics.DefaultTankCapacity` больше не используется напрямую в эндпоинтах (кроме `EntityComputedStatsBuilder`).

---

## 8. Порядок имплементации

| Шаг | Файлы | Затрагивает |
|:----|:------|:------------|
| **1** | `ShipStatsProvider.cs` | Новый файл |
| **2** | `BlueprintCatalogResponse.cs`, `ShipBlueprintResponse.cs`, `BlueprintInstallRequest.cs` | 3 новых DTO |
| **3** | `BlueprintEndpoint.cs` | 3 эндпоинта |
| **4** | `Program.cs` | +import +app.MapBlueprintEndpoints() +DI регистрация |
| **5** | `GlyphEndpoint.cs` | Замена `42L` на `stats.MaxSpeed` |
| **6** | `NavigationEndpoint.cs` | Замена `?? 42` на `?? stats.MaxSpeed` |
| **7** | `FuelEndpoint.cs` | Замена `DefaultTankCapacity` на `stats.TankCapacity` |
| **8** | `FuelTurnHandler.cs` | DI-инжект `ShipStatsProvider`, замена tankCap |
| **9** | `SignalEndpoint.cs` | Замена `BaseShipSpeed` + `ScannerSpec.Basic [STUB]` |
| **10** | `BlueprintApiTests.cs` | Тесты |
| **11** | `dotnet build && dotnet test` | Проверка |
| **12** | Живой прогон | Docker → Genesis → Server → curl |

---

## 9. После завершения: что меняется для пользователя

| До (хардкод) | После (расчёт из слотов) |
|:-------------|:-------------------------|
| Все корабли летают со скоростью `42` | Каждый корабль летает со скоростью, зависящей от массы корпуса и материалов двигателя |
| Все баки вмещают `10 000` Protium | Ёмкость бака зависит от материала и массы слота `tank` |
| Все сканеры имеют `ScannerSpec.Basic` | Дальность и скорость импульса зависят от материалов в `scanner.logic`, `scanner.optics`, `scanner.accelerator` |
| Нет API для просмотра чертежей | `GET /api/blueprints` и `GET /api/ship/blueprint` |
| Нет API для замены модулей | `POST /api/blueprints/install` |