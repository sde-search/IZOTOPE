# Механика «Старение»: срок жизни в тиках

**Дата:** 2026-12-11 07:00
**Ветка:** `feature/cursor-authoring-architecture-docs`
**Основание:** указание пользователя. Базово — ровно заданный срок; рандом опционален (RandomSpec уже есть). Ускорение/замедление не делаем.

## Свойство

- Ключ `aging`.
- Параметр `lifetime_ticks` (Number): срок жизни в тиках. Может быть числом или `RandomSpec` (range) — существующий механизм случайных параметров.
- Описание: «Сколько часов (тиков) живёт объект».

## Механика

- `AgingMechanic`: `IMechanic`, `IStatefulMechanic`, `ITurnMechanic`.
- Начальное состояние:
  ```json
  { "aging": { "lifetime": 48, "progress": 0, "expired": false } }
  ```
  `lifetime` разрешается из `lifetime_ticks` с seed сущности (число или бросок range).
- Тик (каждый час):
  - `progress += 1`;
  - при `progress >= lifetime` — событие `aging` «Срок жизни истёк» один раз, `expired = true`;
  - объект пока не удаляется и вещество не переносится — это следующий шаг (нужны правила, куда именно).
- `Evaluate` для превью: `lifetime` (тики).

## UI

- В `/property-lab.html` параметр «Срок жизни, тиков»; при включении «случайно» — диапазон ОТ/ДО.
- В чертеже/превью — срок жизни в тиках и часах.
- В карточке объекта (map) — при наличии state: «Возраст N / lifetime тиков» (если просто).

## Тесты

- `lifetime` фиксированный → state.
- `lifetime` random range → бросок стабилен по seed.
- тик: progress растёт, событие ровно один раз.
- срок 1 → истекает на первом тике.
- прежние тесты не ломать.

## Документация

- план (факт), AGENTS.md, tech_doc, AGENT_MEMORY.
- `docs/ui_contract.md` — единицы тиков.

## Не входит

- Ускорение/замедление (`aging.speed`/`aging.slow`).
- Удаление/взрыв и перенос вещества.

## Факт реализации (2026-12-11)

- `AgingMechanic` (`Features/Mechanics/Aging/`, ключ `aging`): `IMechanic`+`IStatefulMechanic`+`ITurnMechanic`, параметр `lifetime_ticks` (Number, default 48, число или `RandomSpec`), `Evaluate` — тики, `CreateInitialState` — `{lifetime,progress:0,expired:false}`, `OnTick` — progress+1, событие «Срок жизни истёк» один раз, объект не удаляется.
- Авторегистрация через сканирование `IMechanic`; `/api/mechanics` и `/api/dev/mechanics` отдают `aging` (`stateful`, `turn`).
- UI: параметр «Срок жизни, тиков» с человеческим описанием, random-редактор работает; канал/превью показывает единицу «тиков».
- Живой прогон: `prop_n_ca009e77` переведён через API в `reader=aging`, `lifetime_ticks=48`; у планеты 33761 после +1ч `state.aging = {lifetime:48,progress:1,expired:false}`, событий `aging` — 0.
- Тесты: 311 ядра, 84 UI. Удаление/перенос вещества и ускорение/замедление не входят.
