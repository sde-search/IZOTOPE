# Сущность = экземпляр чертежа: состав, свойства, параметры

**Дата:** 2026-12-10 14:00
**Ветка:** `feature/cursor-authoring-architecture-docs`
**Основание:** указание пользователя. Чертёж описывает сущность целиком; в коде остаётся только метод механики.

## Проблема

1. `world_entities` хранит `template_name` и `slots`, но **не хранит свойства** чертежа. Механика не узнает, что у планеты есть «Старение».
2. Генезис создаёт сущности по шаблонам `Star`/`RockyPlanet`/`GasPlanet`/`PlayerShip`, а не по чертежам. Лабораторный чертёж подставляется только для состава.
3. Нельзя сказать «создай 40 экземпляров этого чертежа» без привязки к шаблону.

## Решение

**Экземпляр = чертёж + координаты + родитель.**

- `world_entities.blueprint_id` — id чертежа (lab или встроенного).
- `world_entities.properties` — JSONB-массив id свойств с чертежа (`["prop_..."]`), без снимка параметров: параметры живут в свойстве и читаются сервером.
- `world_entities.slots` — состав (массы ячеек), как сейчас.
- `template_name` остаётся **ярлыком категории** для карты/обзора (`Star`, `Planet`, `Ship`, `Custom`), поведением не управляет.

## Генезис

`genesis_config.json` получает список экземпляров:

```json
"spawn": [
  { "blueprintId": "bp_lab_n_ea6008e0", "count": 40,  "mass": "2000000000000000000", "placement": "star" },
  { "blueprintId": "bp_lab_n_69667b35", "count": 300, "mass": "170000000000000000",  "placement": "planet" }
]
```

- `placement` — только расположение: `star` (спираль), `planet` (орбита звезды), `random` (около центра). Поведением не управляет.
- Если `spawn` пуст — старый путь по шаблонам остаётся как совместимость.
- Стартовый корабль — экземпляр `bp_ship_starter` (состав из `StarterShipBlueprintFactory`, свойства пустые).

Для каждого экземпляра:

- состав — ячейки чертежа, отмасштабированные на `mass` (для встроенного корабля — готовый `SlotNode`);
- `blueprint_id` — id чертежа;
- `properties` — id свойств из графа;
- `template_name` — категория чертежа (`Star`/`Planet`/`Ship`/`Custom`);
- `parent_entity_id` — звезда для планет.

## Схема и репозиторий

```sql
ALTER TABLE world_entities ADD COLUMN IF NOT EXISTS blueprint_id TEXT NULL;
ALTER TABLE world_entities ADD COLUMN IF NOT EXISTS properties JSONB NOT NULL DEFAULT '[]'::jsonb;
```

`WorldEntityRecord`/`WorldRepository` читают и пишут оба поля. Старые строки читаются с `NULL`/`[]`.

## Карта и обзор

`template_name` остаётся категорией, поэтому `/api/world/map` и `/map.html` работают без изменений. В ответ карты добавить `blueprintId`, чтобы позже рисовать по чертежу.

## Тесты

- Генезис с `spawn`: число звёзд/планет равно `count`, у каждого `blueprint_id` и `properties` из чертежа.
- Состав экземпляра равен масштабированным ячейкам; сумма по `LedgerId` сходится с `MintToEntity`.
- Старый путь без `spawn` не ломается.
- `WorldRepository` round-trip `blueprint_id`/`properties`.
- Обзор/карта отдают `blueprintId` и категорию.

## Готово, когда

- В БД у планет есть `blueprint_id` и `properties` («Старение»).
- `spawn` из конфига создаёт нужное число одинаковых экземпляров.
- Карта показывает звёзды и планеты.
- `dotnet build`, `dotnet test` зелёные.
- Живой прогон: сброс TigerBeetle, Genesis, `Conservation check: PASS`, `/api/world/overview`, `/api/world/map`.

## Не входит

- Исполнение механик (шаг C): метод по ключу свойства.
- Удаление `template_name` полностью.
- Разные массы/свойства у экземпляров одного чертежа.

## Факт (2026-12-10)

- **Схема/репозиторий:** `world_entities.blueprint_id TEXT NULL`, `properties JSONB NOT NULL DEFAULT '[]'` добавлены в `CREATE` и `ALTER ... IF NOT EXISTS`; `WorldEntityRecord` несёт `BlueprintId`/`Properties`; `WorldRepository` пишет и читает оба поля, старые строки дают `NULL`/`[]`.
- **Genesis:** `GenesisConfig.spawn` (`blueprintId/count/mass/placement`) + `GenesisSpawner`; координаты `star` берутся из спирали, `planet` — орбита выбранной звезды с `parent_entity_id`, `random` — около центра. Для lab-чертежа состав масштабируется на `mass`; для `bp_ship_starter` используется `StarterShipBlueprintFactory`. В записи идут `blueprint_id`, список id свойств, `template_name`-категория. Старый путь без `spawn` не менялся.
- **План/слоты:** `GenesisSynthesisPlanner` не знает типов; `GenesisSlotPopulator` для lab-чертежа собирает слоты из `MintToEntity` и сверяет суммы, для `bp_ship_starter` — готовая фабрика.
- **Карта:** `/api/world/map` отдаёт шестым элементом `blueprintId`; старые индексы `map.js` не сломаны.
- **Тесты:** 231/231 ядра, 57/57 UI.
