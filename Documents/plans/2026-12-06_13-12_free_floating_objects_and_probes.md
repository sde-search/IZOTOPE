# Система свободно плавающих объектов (зонды, контейнеры, мусор, дроны)

**Дата:** 2026-12-06  
**Основание:** `Documents/plans/2026-12-06_12-34_container_inventory_and_transfer_system.md`, `EntityTemplates.cs`, `RadarSweep.cs`, `NavigationMath.cs`  
**Принцип:** любой контейнер, зонд, дрон или обломок может быть брошен в космосе как самостоятельная сущность. Она видна всем игрокам в сканере, может быть подобрана, уничтожена, или даже модифицирована (установлен двигатель).

---

## 1. Базовый принцип: FreeFloatingObject (FFO)

**FFO** — сущность в `world_entities` с `template_name IN ('Container', 'Probe', 'Drone', 'Debris')`.

Общие свойства всех FFO:
- `parent_entity_id = NULL` (не пристыкован к кораблю)
- Имеют координаты `(X, Y)` — там, где их бросили/создали
- Видны в сканере всем игрокам в радиусе `PassiveRadius`
- Могут быть подобраны (пристыкованы) любым кораблём
- Имеют счёт в TigerBeetle (независимый баланс веществ)
- Движутся по инерции или по заданному курсу (если есть двигатель)

```
world_entities:
  id: 15001
  template_name: "Container"
  display_name: "Cargo Pod #15001"
  x: 102345
  y: -54321
  parent_entity_id: NULL
  slots: { ... }
```

---

## 2. Типы FFO

### 2.1. Container — грузовой контейнер

Создаётся игроком через `POST /api/container/create` и отстыковывается через `/undock`.

| Слот | Тип | Назначение |
|:-----|:----|:-----------|
| `shell` | material | Оболочка (любой Tier 2 с `Density` > 0) |
| `cargo` | material | Содержимое (любое вещество любого яруса) |

**Чертежи:** `bp_container_standard` (уже в плане).

### 2.2. Probe — исследовательский зонд

Лёгкий, без двигателя, только сканер. Создаётся через `POST /api/probe/launch`.

| Слот | Тип | Назначение |
|:-----|:----|:-----------|
| `chassis` | material | Корпус (минимум массы, любое Tier 2) |
| `antenna` | material | Антенна (влияет на радиус сканирования) |
| `battery` | material | Батарея (определяет время жизни зонда) |

**Чертежи:** `bp_probe_basic`.

Зонд:
- Не имеет двигателя — после запуска остаётся на месте
- Сканирует сектор раз в ход (автоматически)
- Результаты скана доступны **только владельцу**
- Живёт `BatteryMass / 1000` часов, после превращается в `Debris`

### 2.3. Drone — автономный дрон с двигателем

Полноценный мини-корабль (может лететь к глифу).

| Слот | Тип | Назначение |
|:-----|:----|:-----------|
| `chassis` | material | Корпус |
| `engine` | module | Двигатель (чертёж `bp_engine_protium` или `bp_engine_mini`) |
| `cargo` | material | Грузовой отсек (опционально) |
| `computer` | material | Процессор (навигация, логика) |

**Чертежи:** `bp_drone_courier` (только груз), `bp_drone_scout` (только сканер).

Дрон:
- Может двигаться по курсу как корабль (через `NavigationRepository`)
- Тратит топливо из своего бака в TigerBeetle
- Может быть перехвачен другим игроком в полёте
- Если топливо кончилось — дрейфует как `Container` (можно подобрать)

### 2.4. Debris — обломки

Автоматически появляются при уничтожении FFO или корабля (если не реализована полноценная гибель — переход в `DerelictScrap`).

- Не имеют двигателя
- Видны всем
- Можно расщепить на месте (получить `◻DerelictScrap(318)`)
- Со временем (24h) растворяются в среду (списываются в `ENTROPY_SINK`)

---

## 3. Чертёжная база

### 3.1. `bp_container_standard` — базовый контейнер

```json
{
  "blueprintId": "bp_container_standard",
  "category": "Container",
  "resultTemplate": "Container",
  "slots": [
    { "slotId": "shell", "kind": "material", "allowedLedgers": [201, 207, 213], "minMass": "10000", "maxMass": "1000000", "required": true },
    { "slotId": "cargo", "kind": "material", "allowedLedgers": [], "minMass": "0", "maxMass": null, "required": false }
  ]
}
```

### 3.2. `bp_probe_basic` — исследовательский зонд

```json
{
  "blueprintId": "bp_probe_basic",
  "category": "Probe",
  "resultTemplate": "Probe",
  "slots": [
    { "slotId": "chassis", "kind": "material", "allowedLedgers": [201, 207], "minMass": "1000", "maxMass": "50000", "required": true },
    { "slotId": "antenna", "kind": "material", "allowedLedgers": [202, 214], "minMass": "0", "maxMass": "20000", "required": false },
    { "slotId": "battery", "kind": "material", "allowedLedgers": [205, 211], "minMass": "1000", "maxMass": "100000", "required": true }
  ]
}
```

### 3.3. `bp_drone_courier` — грузовой дрон

```json
{
  "blueprintId": "bp_drone_courier",
  "category": "Drone",
  "resultTemplate": "Drone",
  "slots": [
    { "slotId": "chassis", "kind": "material", "allowedLedgers": [201], "minMass": "5000", "maxMass": "100000", "required": true },
    { "slotId": "engine", "kind": "module", "acceptsCategory": "Engine", "required": true },
    { "slotId": "cargo", "kind": "material", "allowedLedgers": [], "minMass": "0", "maxMass": null, "required": true },
    { "slotId": "tank", "kind": "module", "acceptsCategory": "Tank", "required": true },
    { "slotId": "computer", "kind": "material", "allowedLedgers": [202], "minMass": "1000", "maxMass": "10000", "required": true }
  ]
}
```

---

## 4. Жизненный цикл FFO

### 4.1. Создание

```
POST /api/container/create
  blueprintId: "bp_container_standard"
  materials: { shell: { ledgerId: 201, mass: "50000" }, cargo: { ledgerId: 101, mass: "10000" } }
```

1. Сервер создаёт `WorldEntityRecord(Container, SlotsJson=...)`
2. TigerBeetle: `Debit(player, Bullder, 50000) → Credit(containerEid, Bullder, 50000)`
3. TigerBeetle: `Debit(player, Protium, 10000) → Credit(containerEid, Protium, 10000)`
4. Контейнер появляется в координатах корабля

### 4.2. Обнаружение в сканере

**Изменение `RadarContactQuery`:** добавить `Container`, `Probe`, `Drone`, `Debris` в выборку.

**Изменение `RadarSweep.ContactKind`:** для FFO в той же точке — раскрывать точный тип + глиф. Для FFO в радиусе но не в точке — `"container"` / `"probe"` / `"drone"`.

**Изменение `GET /api/scan`:**
```json
{
  "contacts": [
    {
      "glyph": "⟨...⟩",
      "explored": true,
      "kind": "Container",
      "isFloating": true,
      "ownerHint": "SHP-AI01"
    }
  ]
}
```

### 4.3. Стыковка (подбор)

```
POST /api/container/{id}/dock?shipId=1001
```

1. `parent_entity_id = shipId`
2. Координаты контейнера сбрасываются (привязан к кораблю)
3. Контейнер исчезает из сканера других игроков
4. TigerBeetle-балансы не меняются (контейнер остаётся на своём счету)

### 4.4. Отстыковка (сброс в космос)

```
POST /api/container/{id}/undock
```

1. `parent_entity_id = NULL`
2. Координаты = текущие координаты корабля
3. Контейнер появляется в сканере всех игроков

### 4.5. Запуск зонда

```
POST /api/probe/launch
  blueprintId: "bp_probe_basic"
  headingDeg: 90
  hours: 48
```

1. Создаётся `WorldEntityRecord(Probe, ...)`
2. Если зонд имеет двигатель и слот `computer` → может двигаться по курсу
3. Если `antenna` > 0 → автоматически сканирует сектор раз в ход
4. Результаты уходят владельцу в `player_events` (`probe_scan`, `probe_arrival`)

### 4.6. Перехват дрона в полёте

Если дрон движется по курсу и заходит в радиус корабля другого игрока:

```
Входящее событие в player_events:
  kind: "drone_intercept"
  message: "В вашем радиусе обнаружен дрон SHP-AI01 (глиф ⟨...⟩). Вы можете перехватить его."
```

Для перехвата — корабль должен прибыть в ту же точку, что и дрон, и вызвать `POST /api/container/{id}/dock`.

### 4.7. Гибель/распад

- **У контейнера/дрона нет команды — 0 часов:** превращается в `Debris`
- **Debris живёт 24 часа:** после списывается в `ENTROPY_SINK` (с сохранением закона сохранения)
- **Расщепление Debris** на месте: `POST /api/container/{id}/scrap` → переводит `Debris` в `◻DerelictScrap(318)` на счёт игрока

---

## 5. Изменения в RadarContactQuery / Scan

### 5.1. SQL

```sql
SELECT id, template_name, display_name, x, y
FROM world_entities
WHERE parent_entity_id IS NULL
  AND x BETWEEN @minX AND @maxX
  AND y BETWEEN @minY AND @maxY
  AND template_name IN ('Container', 'Probe', 'Drone', 'Debris', 'Star', 'RockyPlanet', 'GasPlanet', 'PlayerShip')
```

### 5.2. RadarSweep.ContactKind

```csharp
public static string ContactKind(long originX, long originY, long x, long y, string templateName)
{
    if (originX == x && originY == y)
        return templateName;

    // FFO на расстоянии — общий тип
    if (templateName is "Container" or "Probe" or "Drone" or "Debris")
        return "floating_object";

    return "unknown";
}
```

---

## 6. Изменения в RadarContactQuery

Существующий `RadarContactQuery` использует `INNER JOIN` с `ship_navigation`. Нужно расширить:

```sql
SELECT we.id, we.template_name, we.display_name, we.x, we.y
FROM world_entities we
LEFT JOIN ship_navigation sn ON sn.ship_entity_id = we.id
WHERE we.parent_entity_id IS NULL
  AND we.x BETWEEN @minX AND @maxX
  AND we.y BETWEEN @minY AND @maxY
  AND (
    we.template_name IN ('Container','Probe','Drone','Debris')
    OR we.template_name IN ('Star','RockyPlanet','GasPlanet')
    OR (we.template_name = 'PlayerShip' AND (sn.target_x IS NULL OR sn.mode = 'idle'))
  )
  AND we.id != @excludeShipId
ORDER BY we.id
LIMIT @limit
```

---

## 7. API-эндпоинты

### Существующие (из container plan)

| Эндпоинт | Описание |
|----------|----------|
| `POST /api/container/create` | Создать контейнер |
| `POST /api/container/{id}/load` | Загрузить вещество |
| `POST /api/container/{id}/unload` | Выгрузить всё |
| `POST /api/container/{id}/dock?shipId=N` | Пристыковать к кораблю |
| `POST /api/container/{id}/undock` | Отстыковать (сбросить) |
| `GET /api/container/{id}` | Инфо |
| `GET /api/ship/containers` | Список пристыкованных |

### Новые

| Эндпоинт | Описание |
|----------|----------|
| `POST /api/probe/launch` | Запустить зонд |
| `GET /api/probe/{id}/scan` | Получить результаты скана зонда |
| `POST /api/drone/launch` | Запустить дрон с курсом |
| `POST /api/drone/{id}/course` | Изменить курс дрона |
| `POST /api/ffo/{id}/dock?shipId=N` | Пристыковать любой FFO к кораблю |
| `POST /api/ffo/{id}/scrap` | Расщепить Debris |
| `GET /api/ffo/nearby?glyph=...` | Список FFO рядом с глифом |

---

## 8. TigerBeetle: None

TigerBeetle не меняется — каждый FFO уже имеет счёт по `EntityId`.

Новый системный EntityId:
```csharp
public static readonly EntityId DebrisSink = new(21);
```

---

## 9. План имплементации

| Шаг | Что | Файлы |
|:----|:----|:------|
| **1** | EntityTemplates: `Container`, `Probe`, `Drone`, `Debris` + MapKind + Capabilities | `EntityTemplates.cs` |
| **2** | Чертежи: `bp_container_standard`, `bp_probe_basic`, `bp_drone_courier` | `BlueprintRegistry.cs` |
| **3** | RadarContactQuery: расширить SQL на FFO | `RadarContactQuery.cs` |
| **4** | RadarSweep.ContactKind: добавить FFO | `RadarSweep.cs` |
| **5** | Features/Container/ContainerEndpoint.cs: create/load/unload/dock/undock | Новый файл |
| **6** | Features/Container/ContainerRepository.cs | Новый файл |
| **7** | Features/Probe/ProbeEndpoint.cs: launch + scan results | Новый файл |
| **8** | Features/Drone/DroneEndpoint.cs: launch + course | Новый файл |
| **9** | NavigationRepository: добавить поддержку дронов (движение как у корабля) | `NavigationRepository.cs` |
| **10** | MovementAndFuelPhase: дроны двигаются как корабли | `MovementAndFuelPhase.cs` |
| **11** | `GET /api/scan`: включить FFO в ответ | `ScanEndpoint.cs` |
| **12** | Юнит-тесты | |

---

## 10. Итого: как это выглядит в игре

1. **Игрок A** отстыковывает контейнер с `▫Protium(101)` в секторе `⟨...⟩`
2. Контейнер появляется как "floating_container" на карте
3. **Игрок B** сканирует сектор и видит: `"kind": "Container", "ownerHint": "A"` 
4. Игрок B летит к глифу, стыкует контейнер, выгружает топливо к себе
5. **Или:** Игрок A запускает дрон-курьер к глифу игрока C, дрон несёт контейнер с ресурсами
6. Игрок C перехватывает дрон в радиусе или ждёт прибытия и стыкует
7. **Или:** Игрок A запускает зонд-разведчик, зонд каждые 24 часа присылает `probe_scan` владельцу
8. **Или:** Чей-то старый дрон с пустым баком дрейфует 24 часа, превращается в `Debris`, кто-то расщепляет его на `◻DerelictScrap(318)`