# Механика «Постройка»: очередь строителя

**Дата:** 2026-12-10 18:00
**Ветка:** `feature/cursor-authoring-architecture-docs`
**Основание:** выбранная идея 3. Свойство — способность строителя; цель выбирается командой; очередь, тики, модификаторы, создание объекта.

## Что видно в конструкторе свойств

При ключе `construction` карточка свойства показывает:

| Параметр | Тип | Смысл |
|---|---|---|
| `domain` | выбор: `space` / `ground` | что строит: космос или поверхность |
| `tick_unit` | выбор: `hour` / `day` | единица времени стройки |
| `rate` | число | масса, обрабатываемая за тик |
| `queue` | число | максимум заказов в очереди |
| `radius` | число | радиус поиска площадки на поверхности |

Плюс поле «Описание механики» (уже есть) — напоминание автору.

## Как работает

1. У строителя есть свойство с ключом `construction` и параметрами выше.
2. Игрок вызывает команду `construction` на строителе:
   - `blueprintId` — что строим;
   - `components` — `вещество → количество`, ровно состав целевого чертежа;
   - `targetEntityId` — планета для `ground`.
3. Механика проверяет:
   - домен совпадает с категорией цели (`space` → `Ship`, `ground` → `Base`);
   - компоненты точно равны составу чертежа;
   - очередь не переполнена;
   - для `ground` цель в радиусе.
4. Компоненты переводятся со счетов строителя в его же счёт-сейф (или отдельные счета заказа), в состоянии появляется заказ.
5. На каждом тике (`hour`) или раз в 24 тика (`day`) очередь двигается:
   - `progress += rate × (1000 + speed − slow) / 1000`;
   - `speed`/`slow` — проценты из свойств-каналов `construction.speed` / `construction.slow` на строителе;
   - когда `progress ≥ totalMass`, заказ готов.
6. По завершении создаётся объект:
   - `space` — в точке строителя;
   - `ground` — у целевой планеты;
   - состав — компоненты заказа, свойства — из целевого чертежа, `blueprint_id` — цели.
7. Событие в `world_events`, заказ удаляется из состояния.

## Состояние

```json
{
  "construction": {
    "orders": [
      {
        "id": "c1",
        "blueprintId": "bp_lab_...",
        "components": {"2":"1000","101":"500"},
        "totalMass": "1500",
        "progress": "0",
        "targetEntityId": null
      }
    ]
  }
}
```

## Команды

`POST /api/mechanics/construction/execute` (Bearer + `Idempotency-Key`), тело:

```json
{
  "entityId": "<строитель>",
  "fields": {
    "blueprintId": "bp_lab_...",
    "components": {"2": "1000", "101": "500"},
    "targetEntityId": "<планета>"
  }
}
```

`entityId` необязателен: по умолчанию корабль игрока.

## Что добавляется в каркас

1. `MechanicParameterKind.Select` + `Options`; UI рисует `<select>`.
2. `CommandFieldKind.LedgerMap` — поле «вещество → количество».
3. Доступ механики ко всем свойствам и ячейкам сущности (не только к одному каналу), чтобы читать `construction.speed`/`construction.slow`.
4. `BuildEntityEffect` + обработчик: создать сущность из состава, перевести компоненты со строителя, записать слоты, свойства, `blueprint_id`, родителя. Переводы `Linked`.
5. Категория чертежа `Base` для наземных и воздушных баз; `Ship` — космические.
6. `ITurnMechanic.OnTick` для прогресса; `ICommandMechanic.Execute` для старта.

## Тесты

- Схема параметров: `Select` и `LedgerMap` появляются в `/api/mechanics`, UI рисует поля.
- Команда: неверный домен, неполный состав, очередь переполнена — отказ.
- Тик: `hour` двигает каждый тик, `day` — раз в 24; ускоритель/замедлитель меняют прогресс целочисленно.
- Завершение: `BuildEntityEffect` создаёт сущность, компоненты уходят со строителя, сумма сохраняется.
- Превью свойства не ломается.

## Готово, когда

- В `/property-lab.html` при ключе `construction` видны `domain`, `tick_unit`, `rate`, `queue`, `radius`.
- `/api/mechanics` отдаёт схему и команды.
- Команда и тик проходят тесты; Genesis не трогаем.
- `dotnet build`, `dotnet test`, `npm test` зелёные.

## Факт реализации (2026-12-10)

- **Каркас:** `MechanicParameterKind.Select` + `Options` (валидация в `PropertyRules.ValidateParameters`), `CommandFieldKind.LedgerMap` с проверкой ключей и положительных сумм, `IAsyncCommandMechanic`/`IAsyncTurnMechanic` для доступа к миру, `MechanicRuntimeContext.AllProperties/AllCells/Blueprints`, `BlueprintInfo`/`IBlueprintView` (файл конструкторов + БД), `BuildEntityEffect` и `BuildEntityEffectHandler`.
- **Эффект постройки:** `BuildEntityPlanner` собирает `WorldEntityRecord` (`slots`, `properties`, `blueprint_id`, `parent_entity_id`) и переводы; `WorldRepository.AllocateEntityIdAsync` выделяет id из `world_state.next_entity_id`; переводы компонентов идут одной `TransferFlags.Linked`-цепочкой.
- **`ConstructionMechanic`:** параметры `domain` (`space`/`ground`), `tick_unit` (`hour`/`day`), `rate`, `queue`, `radius`; команда `blueprintId` + `components` + `targetEntityId`; проверка домена/категории (`[Устарело 2026-12-10] space → только Ship`; сейчас `space: Ship/Base`, `ground: Base`), точного состава, очереди и радиуса; `hour` двигает каждый тик, `day` — раз в 24; прогресс `rate × (1000 + construction.speed − construction.slow) / 1000`; завершение создаёт объект в точке строителя (space) или планеты (ground), пишет событие и удаляет заказ.
- **API:** `POST /api/mechanics/{key}/execute` принимает `entityId` (по умолчанию корабль игрока), `components` — JSON-объект; `GET /api/mechanics` отдаёт `construction` с `commands`, `stateful`, `turn`, `options`.
- **UI:** `/property-lab.html` рисует `<select>` для `Select`-параметров; `/blueprint-lab.html` содержит категорию `Base`.
- **Проверки:** `dotnet build` — 0 ошибок; `dotnet test` — 251/251; `cd tests/ui && npm test` — 60/60.
- **Живой прогон:** сервер `5174` и конструкторы `5180` перезапущены на новой сборке; `/api/mechanics` и `/api/dev/mechanics` отдают `construction` с `select`/`ledgerMap`; `next_entity_id` создан, Genesis не запускался, `game_properties.json`/`lab_blueprints.json` не менялись.
- **Не проверено живьём:** команда с реальным `construction`-свойством и тик — в пользовательских данных ключ не выставлен (по указанию); сценарий покрыт unit-тестами с фейками.

- **`space` + `Base` (`[Изменено 2026-12-10]`):** `ConstructionMath.AllowedCategories` разрешает `space: Ship/Base`, `ground: Base`; `EntityTemplates.GetMapKind(Base) = MapKindPlayerShip`. Временный чертёж для живой проверки: `bp_lab_316_93108cde` («Тестовая база 316», категория `Base`, ячейка 316×1), создан через `PUT /api/dev/blueprints` на 5180.

- **Проверка компонентов (`[Изменено 2026-12-10]`):** перед созданием заказа `ConstructionCommand` читает `GetBalancesAsync` у плательщика (`SourceEntity`, если задан и не строитель, иначе `runtime.EntityId`) и требует `components[ledger] >= amount`; иначе `MechanicCommandException` «Не хватает вещества X: нужно N, есть M».
