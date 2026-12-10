# Каркас механик: плагины, эффекты, состояние, команды

**Дата:** 2026-12-10 16:00
**Ветка:** `feature/cursor-authoring-architecture-docs`
**Основание:** указание пользователя. Сейчас не делаем старение/торговлю; готовим каркас, чтобы любая механика добавлялась одним классом без правки ядра.

## Цель

- Любая механика = отдельный класс, найденный сканированием сборки.
- Ядро не знает слов «старение», «торговля», «жизнь».
- Механика только **возвращает эффекты**; мир меняет исполнитель, атомарно и с проверкой сохранения.
- Свойство хранит **описание механики** (напоминание автору) и параметры; описание не исполняется.

## Контракты (Core, `Izotope.Core/Mechanics/`)

```csharp
public interface IMechanic
{
    string Key { get; }
    string Title { get; }
    string Description { get; }
    IReadOnlyList<MechanicParameter> Parameters { get; }
    MechanicResult Evaluate(MechanicContext ctx); // превью, чисто
}

public interface IStatefulMechanic : IMechanic
{
    int StateVersion { get; }
    string CreateInitialState(MechanicContext ctx); // JSON
    string Migrate(string oldJson, int oldVersion);
}

public interface ITurnMechanic : IMechanic
{
    IReadOnlyList<MechanicEffect> OnTick(MechanicRuntimeContext ctx);
}

public interface ICommandMechanic : IMechanic
{
    IReadOnlyList<CommandField> CommandSchema { get; }
    IReadOnlyList<MechanicEffect> Execute(MechanicCommandContext ctx);
}
```

- `MechanicContext` — ячейки, масса, свойства канала, параметры, traits, состояние.
- `MechanicRuntimeContext` — то же + `EntityId`, `BlueprintId`, `StateJson`, `Turn`, `IWorldView` (поиск ближайших сущностей и их веществ).
- `MechanicCommandContext` — актор, поля команды, те же данные.
- `CommandField`: `Name`, `Title`, `Kind` (`Text`, `Number`, `Entity`, `Ledger`), `Required`, `Description`.

## Эффекты

```csharp
public abstract record MechanicEffect;
public sealed record TransferEffect(AccountId From, AccountId To, LedgerId Asset, UInt128 Amount) : MechanicEffect;
public sealed record SetStateEffect(EntityId Entity, string MechanicKey, string Json) : MechanicEffect;
public sealed record DeleteEntityEffect(EntityId Entity) : MechanicEffect;
public sealed record EmitEventEffect(string Kind, string Message, EntityId? Entity) : MechanicEffect;
public sealed record CreatePlayerEffect(EntityId Ship, string DisplayName) : MechanicEffect;
```

- `IEffectHandler` + `EffectExecutor` в Infrastructure/Server; каждый тип эффекта — свой обработчик, найденный сканированием. Новый тип эффекта = новый обработчик, исполнитель не правится.
- Переводы — `TransferFlags.Linked`, проверка сохранения.
- `CreatePlayerEffect` выдаёт ключ в shell, не в ядре.

## Состояние и данные

- `world_entities.state JSONB NOT NULL DEFAULT '{}'` — состояние по ключу механики.
- `WorldEntityRecord.State`, чтение/запись.
- `world_events (id, turn, kind, message, entity_id, created_at)` — журнал эффектов.
- Для приватных данных механик — общая таблица `mechanic_records(mechanic_key, entity_id, data JSONB)` и интерфейс доступа; конкретные механики используют её позже.

## Runtime

- `MechanicRegistry` — автосканирование `IMechanic`; `PropertyMechanics` остаётся обёрткой превью.
- `EffectExecutor` — атомарное применение списка эффектов.
- `MechanicTurnPhase : IServerTurnPhase` — на тике выбирает сущности с непустыми `properties`, разрешает свойства в механики, вызывает `ITurnMechanic.OnTick`, применяет эффекты и сохраняет состояние.
- `MechanicCommandEndpoint`:
  - `GET /api/mechanics` — ключи, описания, схемы параметров и команд;
  - `POST /api/mechanics/{key}/execute` — Bearer + `Idempotency-Key`, валидация полей, выполнение, эффекты.

## Описание механики в свойстве

- `GameProperty.Description` (0–1000 символов), JSON `description`.
- `PropertyDraftRequest`, `PropertyFileStore`, `Describe`, `POST/PUT`.
- `/property-lab.html`: textarea «Описание механики» всегда видно; сохраняется; показывается в списке и в карточке.
- `/blueprint-lab.html`: в панели свойства — описание свойства и описание механики (напоминание).
- Описание не участвует в расчётах.

## UI

- Параметры свойства — из схемы (уже есть).
- Команды — общая форма из `CommandSchema` (без отдельной страницы под механику).
- Состояние — read-only.

## Тесты

- `Description` round-trip, валидация, UI-сохранение.
- `MechanicRegistry` находит все реализации.
- `EffectExecutor` с фейковыми обработчиками: порядок, атомарность, ошибка откатывает.
- `MechanicTurnPhase` с тестовой механикой: вызов OnTick, SetState/EmitEvent.
- `CommandSchema` и валидация полей.
- Превью не ломается; 231 тест ядра и 57 UI остаются зелёными.

## Готово, когда

- Механика добавляется одним классом, без правки `Program.cs` и ядра.
- Эффекты применяются через один исполнитель.
- Состояние и журнал есть.
- Описание механики видно и сохраняется в конструкторе.
- `dotnet build`, `dotnet test`, `npm test` зелёные.
- Живой прогон: конструктор показывает описание, `/api/mechanics` отдаёт схемы.

## Не делаем сейчас

- Конкретные механики: старение, торговля, жизнь.
- Полный UI команд — только схема и общий эндпоинт.

## Факт реализации (2026-12-10)

- **Контракты:** `IMechanic`, `IStatefulMechanic`, `ITurnMechanic`, `ICommandMechanic`, `CommandField`/`CommandFieldKind`, `MechanicRuntimeContext`, `MechanicCommandContext`, `IWorldView` лежат в `Izotope.Core/Mechanics/`; `IGameMechanic` удалён, все ссылки и тесты переведены на `IMechanic`.
- **Эффекты:** `TransferEffect`, `SetStateEffect`, `DeleteEntityEffect`, `EmitEventEffect`, `CreatePlayerEffect`; `IEffectHandler` и `EffectExecutor` в `Izotope.Infrastructure/Mechanics/`, авторегистрация обработчиков в DI, переводы `TransferFlags.Linked`, откат применённых эффектов при ошибке.
- **Данные:** `world_entities.state JSONB NOT NULL DEFAULT '{}'`, `WorldEntityRecord.State`, `IMechanicEntityStore`, `WorldRepository.GetEntitiesWithPropertiesAsync`/`UpdateMechanicStateAsync`/`FindNearbyAsync`; таблицы `world_events` и `mechanic_records`, `WorldEventRepository` и `MechanicRecordRepository`.
- **Runtime:** `MechanicRegistry` в DI; `MechanicTurnPhase` (`Order = 400`) обходит сущности с `properties`, вызывает `ITurnMechanic.OnTick`, первичное состояние пишет `SetStateEffect`, эффекты применяет `EffectExecutor`; `WorldView` реализует `IWorldView`.
- **API:** `GET /api/mechanics`; `POST /api/mechanics/{key}/execute` (Bearer + `Idempotency-Key`, `fields`, валидация по `CommandSchema`, `401/400/404/503`, текущий ход из `TurnStateRepository`).
- **Описание:** `GameProperty.Description` (≤ 1000) в `PropertyFileStore`, `POST/PUT` и `Describe`; textarea `/property-lab.html`; описание свойства и механики в `/blueprint-lab.html` и в `propertyScores`.
- **Отличия от ТЗ:** `MechanicTurnPhase.Order = 400`; начальное состояние сохраняется эффектом, а не прямым апдейтом; `CreatePlayerEffect` берёт id из `PlayerRepository.GetNextIdAsync`; дополнительно реализован `MechanicRecordRepository`.
- **Проверки:** `dotnet build` — 0 ошибок; `dotnet test` — 236/236; `cd tests/ui && npm test` — 58/58.
- **Живой прогон:** сервер на `5174` перезапущен; `GET /api/mechanics` отдаёт `speed` со схемой; `POST /api/mechanics/...` без Bearer — `401`, с Bearer для неизвестного ключа и `speed` — `404`; `state`, `world_events`, `mechanic_records` созданы. Genesis не запускался.
