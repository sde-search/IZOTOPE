# Автоматизация ИИ (механика `ai`)

`[Добавлено 2026-12-20]` Гибридная система: серверная детерминированная механика `ai`, визуальный конструктор программ и Python/MCP-клиент. Пользовательский код (Python/Lua/JS) в тике не исполняется: программа — это данные в `world_entities.state["ai"]`.

## Свойства и флаг `Automatable`

- Свойство с ключом `ai` («Искусственный интеллект») ставится на чертёж/объект. Без него программа не сохраняется и не исполняется.
- У свойства в `/property-lab.html` есть галочка «Доступно для ИИ» (`automatable`, bool в `Data/game_properties.json`). Только свойства с этим флагом можно указывать в шагах `mine`. Сейчас разрешены ключи `mining.*` (например `mining.t1`).
- API свойств: `GET /api/dev/properties` отдаёт `automatable`; `POST/PUT /api/dev/properties` принимает `automatable`.

## Программа

JSON-программа (`AiProgram`): `name` (≤ 80 символов), `repeat` (bool), `steps` (1..20).

| Шаг | Поля | Поведение |
| :--- | :--- | :--- |
| `fly_to` | `x`, `y` (целые `long`) | Задаёт курс через `SetCourseEffect`, ждёт прибытия в точку. Если координаты не меняются 2 тика — статус `blocked` («проверьте топливо и скорость»). |
| `mine` | `property` (`mining.tN`) | Требует свойство с этим `reader` и `automatable = true`. Держит шаг, статус `mining`; при полном трюме (`cargo` присутствует) — `blocked` с сообщением `cargo_full`. Добычу выполняет существующая механика `mining.tN`. |
| `wait` | `hours` (1..720) | Ждёт N часовых тиков, затем переходит к следующему шагу. |

Состояние `state["ai"]`: `program`, `enabled`, `stepIndex`, `waitTurns`, `status` (`idle/flying/mining/waiting/completed/blocked/paused`), `message`, `lastTickTurn`, `lastX/lastY/stuckTicks`. Повторная обработка одного и того же хода исключена `lastTickTurn`. При `repeat = true` после последнего шага программа возвращается к шагу 0; иначе статус `completed`. Пауза — `paused`, возобновление — с текущего шага, перезапуск — с шага 0.

## API (Bearer)

- `GET /api/mechanics/ai/status?entityId=...` — статус, программа, текущий шаг, `automatableProperties[{id,title,reader}]`, `availableActions`.
- `PUT /api/mechanics/ai/program` (+ `Idempotency-Key`) — тело `{entityId?, program, enabled?}`; валидирует программу и автоматизируемость `mine`, сбрасывает шаг на 0.
- `POST /api/mechanics/ai/control` (+ `Idempotency-Key`) — тело `{entityId?, action: "pause"|"resume"|"restart"}`.
- `DELETE /api/mechanics/ai/program?entityId=...` (+ `Idempotency-Key`) — очищает программу.

Доступ: свой корабль игрока или сущность с `controller_player_id == player_id` (иначе `403`); ошибки `400/401/403/404/503` в общем стиле.

## Интерфейс

- `/ai.html` — выбор сущности, статус, список автоматизируемых свойств, редактор шагов (полёт к X/Y, добыча, ожидание), имя/повтор/включение, кнопки «Сохранить и запустить», «Пауза», «Продолжить», «Перезапустить», «Очистить программу».
- Ссылки «ИИ» добавлены на карту, мостик и страницу конструкторов; из карточки выбранной цели на карте открывается `/ai.html?entityId=...`.

## Python/MCP-клиент

В `mcp/` (32 инструмента) добавлены: `izotope_ai_status`, `izotope_ai_set_program`, `izotope_ai_control`, `izotope_ai_clear_program`. В `mcp/izotope_client.py` — методы `ai_status`, `ai_set_program`, `ai_control`, `ai_clear_program`; мутации отправляют `Idempotency-Key`.

Пример программы бурового бота:

```json
{
  "name": "Буровой бот",
  "repeat": false,
  "steps": [
    {"type": "fly_to", "x": -2025000, "y": 137235},
    {"type": "mine", "property": "mining.t1"}
  ]
}
```

## Ограничения MVP

- В шаге `mine` поддержаны только свойства `mining.*`; стройка, крафт и другие команды в программы пока не входят.
- `AiMechanic` не создаёт и не тратит вещество напрямую: полёт и добыча идут через существующие законы/эффекты. Полный трюм и отсутствие движения останавливают шаг с причиной.
