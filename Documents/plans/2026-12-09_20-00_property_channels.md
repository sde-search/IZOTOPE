# Свойство — канал. Конструктор без встроенных поведений

**Дата:** 2026-12-09 20:00
**Ветка:** `feature/cursor-authoring-architecture-docs`
**Основание:** указание пользователя. Конструктор — инструмент автора контента, а не внутриигровой редактор. Нужны чистый лист и максимальная гибкость.

## Проблема

1. `PropertyCatalog.BuiltIn` жёстко задаёт четыре свойства (`speed`, `cargo`, `tank`, `scanner`) и их метки. Удалить их нельзя, начать с пустого места нельзя.
2. `Reader` исполняется только как поле: нет реестра, который связывает метку с кодом, и пользовательское свойство навсегда остаётся черновиком.
3. Список «разрешённых поведений» ограничивал бы автора контента. Метка должна быть свободной строкой.
4. Превью не показывает, что даст свойство объекту: только покрытие.

## Решение

**Свойство = канал данных.**

- `GameProperty` хранит `Id`, `Title`, `Substances`, `Reader` (ключ канала, свободная строка или пусто).
- Ключ не проверяется по списку: только формат `[a-z0-9_.-]{1,40}` (пусто разрешено).
- Механики — код, который подписывается на ключ. Реестр потребителей только перечисляет реализованные ключи для подсказки; конструктор ничего не запрещает.
- Встроенные свойства превращаются в **необязательный пример** (`PropertyCatalog.Examples`), каталог по умолчанию пуст. Есть «Загрузить примеры» и «Очистить всё».
- Превью показывает канал: полезная масса, покрытие, потребитель и оценку.

## Изменения

### Core

- `PropertyRules.ValidateDraft(title, substances, reader)`: прежние проверки + формат ключа (`string.IsNullOrEmpty` или `^[a-z0-9_.-]{1,40}$`).
- `PropertyCatalog.BuiltIn` → `Examples`; из `Catalog()` убрать неявное добавление встроенных.
- Новый `IPropertyConsumer` (`Izotope.Core/Blueprints`): `Key`, `Title`, `Description`.
- `PropertyValue` дополнить `ChannelOf(graph, key, properties)`:
  - объединение ячеек всех свойств с этим ключом;
  - на ячейку берётся максимум доли среди веществ этих свойств (без двойного счёта);
  - `UsefulMass`, `CellsMass`, `EfficiencyPermille`.
- Оценка канала `speed` (первый потребитель): `Value = BaseSpeed × efficiency / 1000`, `BaseSpeed = 42`, кламп `1..420`. Формула живёт в потребителе, не в свойстве.

### Server

- `Services/PropertyConsumers.cs` — реестр реализованных потребителей из DI (`IEnumerable<IPropertyConsumer>`), поиск по ключу.
- `Features/Properties/ConsumerEndpoint.cs` — `GET /api/dev/consumers` → `[{ key, title, description }]`.
- `PropertyDraftRequest` получает `Reader`; `POST/PUT` передают его в стор; `Describe` уже отдаёт `reader`.
- `PropertyFileStore`:
  - `Catalog()` — только сохранённые свойства;
  - `SeedExamples()` — записывает `PropertyCatalog.Examples` без перезаписи существующих;
  - `ClearAll()` — удаляет всё;
  - эндпоинты `POST /api/dev/properties/seed-examples` и `POST /api/dev/properties/clear-all` (оба с `Idempotency-Key`).
- `Features/Properties/PropertyEndpoint` при отсутствии стора отдаёт пустой каталог (не примеры).
- `CustomBlueprintPayload`:
  - у свойства `consumer` (`key`, `title`, `description`) и `hasConsumer`;
  - новый блок `channels`: `key`, `usefulMass`, `cellsMass`, `efficiencyPermille`, `value` для известных потребителей.
  - `active` = есть потребитель и канал покрыт; `pending` = ключ есть, потребителя нет; `draft` = ключ пуст.
- `SpeedConsumer` (`Features/Properties/Consumers/SpeedConsumer.cs`): `Key = "speed"`, `Value = 42 × efficiency / 1000`.

### Frontend

- `/property-lab.html`:
  - поле «Ключ потребителя» (свободный текст) с подсказкой из `GET /api/dev/consumers` и статусом «потребитель: движение / нет»;
  - убрать деление на встроенные и черновики: все свойства равны, все удаляются;
  - кнопки «Загрузить примеры» и «Очистить всё» с подтверждением.
- `/blueprint-lab.html`:
  - в панели свойства: `канал: speed → движение` или `без потребителя`;
  - в превью блок «Каналы объекта»: покрытие, полезная масса и оценка (для `speed` — ед/ч).
- Версии скриптов поднять.

### Тесты

Core:
- `ValidateDraft` с ключом: пусто, валидный, кириллица/пробел/41 символ — ошибка.
- `PropertyValue.ChannelOf`: два свойства с одним ключом складываются без двойного счёта; ячейка с двумя веществами ключа даёт максимум.
- Оценка `speed`: 100% → 42, 30% → 12, 0% → 0/1.

UI:
- свободный ключ сохраняется в `PUT`;
- статус «потребитель: нет» для неизвестного ключа;
- «Очистить всё» и «Загрузить примеры» шлют запросы и перерисовывают список;
- превью показывает канал `speed`.

### Документация

- `AGENTS.md`: `[Изменено 2026-12-09]` свойство = канал, ключ свободный, built-in — пример, реестр потребителей, чистый лист.
- `Documents/tech_doc.md`: та же модель, `IPropertyConsumer`, `GET /api/dev/consumers`, seed/clear.
- `docs/substances.md` не меняется.
- Живой план `2026-12-08_19-39_constructors_then_laws.md`: пометить, что `Reader` теперь свободный ключ и потребитель — код механики.

## Ограничение, которое не прячем

Мир пока не материализует ячейки lab-чертежа в TigerBeetle. Поэтому канал считается в превью, а в полёте применяется только после постройки объекта переводами `TransferFlags.Linked`. Это записывается в AGENTS и план.

## Готово, когда

- В конструкторе можно удалить все свойства и начать с пустого списка.
- Любое свойство сохраняется со свободным ключом без списка разрешений.
- `GET /api/dev/consumers` отдаёт реализованные ключи, превью показывает статус.
- Чертёж со свойством ключа `speed` показывает оценку скорости в превью.
- `dotnet build`, `dotnet test`, `npm test` зелёные.

## Факт (2026-12-09)

- **Core:** `PropertyRules.ValidateDraft(title, substances, reader)` проверяет свободный ключ `^[a-z0-9_.-]{1,40}$` или пусто; `PropertyCatalog.BuiltIn` заменён `Examples`; новый `IPropertyConsumer`; `PropertyValue.ChannelOf` объединяет свойства одного ключа и берёт максимум доли на ячейку; `PropertyChannel` хранит `UsefulMass`/`CellsMass`/`EfficiencyPermille`.
- **Server:** `PropertyFileStore` хранит только сохранённые свойства, `SeedExamples()`/`ClearAll()`, `POST/PUT` принимают `Reader`; эндпоинты `seed-examples`/`clear-all` с `Idempotency-Key`. `SpeedConsumer` (`speed`, `42×efficiency/1000`, кламп `1..420`), `PropertyConsumers` в DI, `GET /api/dev/consumers`. `CustomBlueprintPayload` отдаёт `consumer`/`hasConsumer`, `active`/`pending`/`draft` и блок `channels` с `value`.
- **UI:** `/property-lab.html` — свободный ключ с подсказкой и статусом, единый список, «Загрузить примеры»/«Очистить всё»; `/blueprint-lab.html` — строка канала у свойства и блок «Каналы объекта» с оценкой.
- **Тесты:** ядро 205/205, UI 52/52.
- **Живой прогон 5180:** очистка → пусто; примеры → 4 свойства; свойство `speed` с веществом `206`; чертёж 206×1000 → канал `speed` = 12 ед/ч; неизвестный `my_key` → «потребителя нет»; файл свойств восстановлен к «Старение» и «Тест111».
- **Ограничение:** мир не материализует ячейки lab-чертежа; канал работает в превью, применение в полёте — после постройки с переводами `TransferFlags.Linked` в TigerBeetle.

## Правки по ревью (2026-12-09, второй проход)

- `IPropertyConsumer.Evaluate(PropertyChannel)` — реестр `PropertyConsumers` больше не ссылается на `Features.*` и не делает кастов; конкретные потребители регистрируются в `Program.cs`.
- Канал считается по подключённым свойствам с тем же ключом и для свойства, и для блока `channels`; `active = hasConsumer && satisfied && covered`, добавлены `covered` и `status` (`draft`/`pending`/`active`/`uncovered`).
- `PropertyConsumers.Evaluate` просто делегирует `Find(key)?.Evaluate(channel)`, без `Math.Max(1, efficiency)`; `SpeedConsumer.Value(0) = 0`.
- Ключ нормализуется `PropertyRules.NormalizeKey` (`Trim().ToLowerInvariant()`), старый `Speed` читается как `speed`.
- `CustomBlueprintPayload` разделён: свойства/каналы — в `CustomBlueprintPropertyPayload.cs`.
- Тесты: `PropertyFileStore` на временном файле (seed/clear/чтение), `PropertyConsumers` (12 для 300‰, null для неизвестного), нормализация ключа, `With` заменяет ключ и хранит `Id`. Ядро 208/208, UI 52/52.
