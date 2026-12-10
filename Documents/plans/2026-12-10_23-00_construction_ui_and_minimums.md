# Постройка: минимум ресурсов, план и UI

**Дата:** 2026-12-10 23:00
**Ветка:** `feature/cursor-authoring-architecture-docs`
**Основание:** указание пользователя. Нужна кнопка постройки с выбором чертежа и минимумом ресурсов; API должно быть пригодно для Unity.

## Модель

- Ячейки чертежа задают **минимум** по каждому веществу (сумма ячеек с одним LedgerId).
- Игрок может дать больше того же вещества: лишнее увеличивает массу и влияет на характеристики (масса, щит, жизнеобеспечение и т.д.).
- Лишние вещества, которых нет в чертеже, запрещены.
- Время стройки считается от **фактически переданной** массы.
- Созданный объект получает состав = переданные компоненты (по LedgerId), свойства — из чертежа.

## API (контракт для любого клиента)

1. `GET /api/mechanics/construction/plan?entityId=&blueprintId=` (Bearer):
   ```json
   {
     "entityId": "33720",
     "blueprintId": "...",
     "blueprintName": "...",
     "category": "Base",
     "domain": "space",
     "required": [{ "ledgerId": 316, "name": "T3_conglomerate15", "minMass": "1", "available": "469000", "enough": true }],
     "totalMinMass": "1",
     "queue": { "used": 0, "max": 3 },
     "rate": 100,
     "tickUnit": "hour",
     "estimatedTicks": 1,
     "canBuild": true,
     "reasons": []
   }
   ```
2. `GET /api/mechanics/construction/status?entityId=` (Bearer): заказы, прогресс, остаток, имя чертежа.
3. `POST /api/mechanics/construction/execute` — как сейчас, `components` = не меньше минимума.
4. Эндпоинты не зависят от UI: Unity/CLI вызывает те же JSON.

## Сервер

- `ConstructionMath.ValidateMinimum(expected, actual)`:
  - для каждого ожидаемого LedgerId `actual >= expected`, иначе «нужно минимум N, есть M»;
  - неизвестный LedgerId — «вещества нет в чертеже».
- `ConstructionCommand` использует новую проверку; заказ хранит фактические компоненты.
- `ConstructionPlanService` (чистый) + эндпоинты `plan`/`status` в `Features/Mechanics/Construction/ConstructionEndpoints.cs`.
- `BuildEntityPlanner` уже собирает слоты из переданных компонентов: лишняя масса попадает в слот и влияет на ТТХ.
- Тесты: минимум/лишнее/чужое вещество; план (достаток/нехватка/очередь/оценка тиков); слоты из увеличенных компонентов.

## UI `/construction.html`

- Ключ игрока из `localStorage['izo_api_key']` (как в `app.js`); если нет — сообщение и ссылка на мостик.
- Шапка: ссылки на мостик/карту.
- Выбор чертежа: список `GET /api/blueprints`, категории `Ship`/`Base` (плюс причина, если домен не совпал).
- Таблица «нужно минимум / есть / хватает»; поля количества с минимумом по умолчанию; можно увеличить.
- Итог: масса, оценка тиков, очередь.
- Кнопка «Построить» → `POST execute` с `fields.blueprintId/components`; после — обновление статуса.
- Очередь: список заказов с прогрессом.
- Ссылка «Постройка» в шапке `index.html`.
- UI-тесты (jsdom): список, план, кнопка отправляет минимум, увеличение массы, ошибка нехватки.

## Документация

- План (факт), `AGENTS.md`, `tech_doc`, `AGENT_MEMORY`.
- Отметить, что ресурсы сверх минимума меняют массу и ТТХ.

## Готово, когда

- `plan` отдаёт минимум и наличие, `status` — очередь.
- UI показывает таблицу и кнопку, заказ создаётся.
- Лишнее того же вещества разрешено и увеличивает массу; чужое отклоняется.
- `dotnet build`, `dotnet test`, `npm test` зелёные.

## Факт реализации (2026-12-10)

- **Минимум:** `ConstructionMath.ValidateMinimum` — по каждому ожидаемому LedgerId `actual >= expected` («нужно минимум N, есть M»), лишний LedgerId — «вещества нет в чертеже». `ConstructionCommand` хранит фактические компоненты, `TotalMass` считается от них; лишнее того же вещества разрешено и увеличивает массу/ТТХ.
- **API:** `GET /api/mechanics/construction/plan` и `/status` (`ConstructionEndpoints`) с Bearer; `ConstructionPlanService`/`ConstructionStatusService` — чистые сборщики. План отдаёт `required[]`, `totalMinMass`, `queue`, `rate`, `tickUnit`, `estimatedTicks`, `canBuild`, `reasons`; доступность — балансы плательщика (корабль игрока, если строитель другой).
- **UI:** `/construction.html` + `construction.js`: ключ из `localStorage['izo_api_key']`, `/api/auth/me`, список Ship/Base, таблица «минимум/есть/хватает», поля с минимумом, увеличение массы, оценка тиков, кнопка «Построить», очередь с прогрессом. Ссылка «Постройка» в шапке `/index.html`.
- **Тесты:** 279 ядра (минимум/лишнее/чужое, план/нехватка/очередь/тики, статус), 71 UI (5 сценариев страницы).
- **Живой прогон:** `/plan` без Bearer — 401; с Bearer для `bp_lab_316_93108cde` — 200, `available 468999`, `canBuild true`; `/status` — 200, очередь пуста; `/construction.html` — 200, ссылка на мостике есть.
