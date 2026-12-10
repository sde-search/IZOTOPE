# Механика как расширяемый контракт: контекст, результат, параметры

**Дата:** 2026-12-10 10:00
**Ветка:** `feature/cursor-authoring-architecture-docs`
**Основание:** указание пользователя. Свойство должно нести целую механику: вещества + параметры + один метод в коде. Это шаг B; шаг C (механика как вертикальный срез с шагом хода) — следующим.

## Что сейчас мешает

- `IPropertyConsumer.Evaluate(PropertyChannel)` получает только полезную массу. Флагу торговли и радиусу это не подходит.
- У свойства нет параметров: числа механики зашиты в код.
- Результат — только `long`, без различия «флаг / число / единица».
- Реестр называется consumers, лежит в Server и регистрируется вручную в двух местах.

## Контракт

### Core

```csharp
public interface IGameMechanic
{
    string Key { get; }
    string Title { get; }
    string Description { get; }
    IReadOnlyList<MechanicParameter> Parameters { get; }
    MechanicResult Evaluate(MechanicContext context);
}
```

- `MechanicContext`: `Cells` (`LedgerId` + `UInt128 Mass`), `TotalMass`, `Properties` (свойства канала), `Parameters` (`IReadOnlyDictionary<string,string>`), `Traits`.
- `MechanicParameter`: `Name`, `Title`, `Kind` (`Number`/`Text`), `DefaultValue`, `Description`.
- `MechanicResult`: `Kind` (`Flag`/`Number`), `long Value`, `string Unit`. Флаг: 1/0.
- Всё целочисленно, без `float/double/decimal`.

### Свойство

`GameProperty` получает `Parameters` (`IReadOnlyDictionary<string,string>`), в JSON — `"params": {"base":"42"}`. Старые записи без `params` читаются с пустым словарём. `With(...)` принимает параметры.

`PropertyRules`:
- имена параметров `^[a-z0-9_]{1,32}$`, без дублей, значения 0–64 символа;
- параметры, не описанные механикой, и нечисловые значения для `Number` — ошибка (проверка на сервере, где известен реестр).

### Механики

- `IPropertyConsumer` → `IGameMechanic` (файл, реестр, DI).
- `PropertyConsumers` → `PropertyMechanics`: `Find(key)`, `Evaluate(context)`, `Describe()`. Без ссылок на `Features.*`.
- `SpeedConsumer` → `SpeedMechanic`, ключ `speed`, параметры:
  - `base` (по умолчанию `42`),
  - `min` (по умолчанию `1`),
  - `max` (по умолчанию `420`).
  Формула: `value = base × efficiency / 1000`, кламп `min..max`, `0` без покрытия.
- Параметры читаются из свойства; дефолты применяются, если поле пустое.
- `GET /api/dev/mechanics` — ключ, название, описание, схема параметров. `GET /api/dev/consumers` остаётся алиасом на один релиз (помечен устаревшим в docs).

### Server

- `PropertyDraftRequest` получает `Parameters`; `POST/PUT` сохраняют их.
- `PropertyFileStore` пишет/читает `params`.
- `CustomBlueprintPayload`:
  - у свойства `mechanic` (key/title/parameters схемы) и текущие значения;
  - у канала `kind` и `unit` рядом с `value`.
- Валидация параметров при `POST/PUT` и `preview`: неизвестный параметр, не число для `Number` — `400` с понятным текстом.

### UI

- `/property-lab.html`: при вводе/выборе ключа подгружать схему из `GET /api/dev/mechanics` и рисовать поля параметров (дефолты, подсказки). Ключ без механики — полей нет, статус «потребителя нет».
- `/blueprint-lab.html`: в панели свойства показывать параметры, в «Каналах объекта» — `value` + `unit`, для флага — «да/нет».
- Версии скриптов поднять.

## Тесты

Core:
- `MechanicResult`/параметры: дефолты, разбор числа, отрицательные/нечисловые.
- `SpeedMechanic`: 1000‰ → `base`, 300‰ → 12, `base=100` → 30; кламп `min/max`; 0 без покрытия.
- `PropertyRules` валидация имён/значений параметров.
- `PropertyChannel` остаётся и не ломается.

UI:
- свойства `base/min/max` появляются по ключу `speed`;
- сохранение отправляет `params`;
- неизвестный ключ — полей нет;
- превью показывает `12 ед/ч` и флаг «да/нет» для флага.

## Документация

- `AGENTS.md`: `[Изменено 2026-12-10]` контракт `IGameMechanic`, параметры свойства, `GET /api/dev/mechanics`, `speed` с `base/min/max`.
- `Documents/tech_doc.md`: то же.
- `Documents/AGENT_MEMORY.md`: обновить карту и правила.
- Старые записи не удалять, помечать `[Устарело 2026-12-10]` там, где отменены.

## Готово, когда

- Новое свойство с ключом `speed` имеет поля `base/min/max`, сохранение и чтение работают.
- Механика получает ячейки, массу, свойства и параметры; флаг и число различаются в ответе.
- `GET /api/dev/mechanics` отдаёт схему; `consumers` работает как алиас.
- `dotnet build`, `dotnet test`, `npm test` зелёные.
- Живой прогон 5180: свойство `speed` с `base=100` даёт 30 при покрытии 30%; неизвестный параметр отклоняется.

## Дальше (шаг C)

`ITurnMechanic` + `MechanicPhase`: механика приносит шаг хода и эффекты. Отдельный план после B.

## Факт (2026-12-10)

- **Core:** `IGameMechanic`, `MechanicContext` (`Cells`/`TotalMass`/`Properties`/`Parameters`/`Traits`/`Channel`), `MechanicResult` (`Flag`/`Number` + `Unit`), `MechanicParameter` (`Number`/`Text`, дефолт и разбор), `GameProperty.Parameters`, `With(..., parameters)`. `PropertyRules.ValidateParameters` проверяет имена, значения и схему; `PropertyValue.ChannelCells`/`TotalMass` добавлены.
- **Server:** `PropertyMechanics` (`Find/Evaluate/Describe`), `MechanicEndpoint` (`/api/dev/mechanics`, старый `/consumers` — алиас), `SpeedMechanic` (`base/min/max`), `PropertyDraftRequest`/`PropertyFileStore`/`Describe` сохраняют `params`.
- **Payload:** у свойства `mechanic`/`parameters`, у канала `kind`/`value`/`unit`; статусы `active/pending/draft` сохранены.
- **UI:** `/property-lab.html` рисует поля параметров по ключу, сохраняет `params`; `/blueprint-lab.html` показывает параметры свойства и `value` + `unit` / да-нет.
- **Тесты:** ядро 213/213, UI 56/56.
- **Живой прогон:** свойство `speed` с `base=100`, ячейка 206×1000 → 30 ед/ч; неизвестный параметр → 400; `GET /api/dev/mechanics` отдаёт схему; пользовательские свойства не тронуты.
- **Ограничение:** механики считаются только в превью; мир пока не применяет их в полёте.

## Правки по ревью (2026-12-10, второй проход)

- Параметры принадлежат каналу: `PropertyRules.EffectiveParameters` и `ValidateChannelParameters`; `POST/PUT`/`SeedExamples`/`preview` дают `400 «У свойств канала X разные параметры»`.
- `SeedExamples` валидирует параметры и канал; `PropertyFileStore.Update` с `parameters = null` сохраняет текущие.
- `preview`/`GET {id}` проверяют схему и `IGameMechanic.ValidateParameters`; мусорные params из ручной правки файла дают `400`.
- `IGameMechanic.ValidateParameters` с дефолтом; `SpeedMechanic` проверяет `base≥0`, `min≥0`, `max≥min`.
- `AddPropertyMechanics()` сканирует сборку Server и регистрирует все `IGameMechanic`; вызван в обоих `Program.cs`. Тест находит `speed`.
- Тестовая `FlagMechanic` проверяет `Kind.Flag`; UI-тесты — поля параметров, сохранение `params`, мусорные ключи, флаг «да/нет».
- Харнесс больше не поддерживает `mechanics || consumers`; только `mechanics`.
- Тесты: ядро 220/220, UI 57/57.
