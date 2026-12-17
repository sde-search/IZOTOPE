# IZOTOPE MCP Server

Лёгкий MCP-сервер (протокол **MCP 2024-11-05**, JSON-RPC 2.0 over stdio) на стандартной библиотеке Python 3 (без внешних зависимостей), позволяющий AI-агенту (OpenCode, Cursor, Claude Desktop и др.) играть в **IZOTOPE** на равных с живым игроком — через собственный постоянный ключ и собственный корабль.

Подробные правила игры для агента — в **`mcp/AGENT_PLAYBOOK.md`**.

`[Добавлено 2026-12-17]` Следующая доработка этого сервера, ещё не сделана: инструменты конструктора `izotope_lab_*` на порт `5180` для слабой модели. Спека — `Documents/plans/2026-12-17_12-42_mcp_constructor_for_small_llm.md`. Второй MCP не заводить. Игровые инструменты ниже остаются на игровом порте.

## Доступные инструменты (21) — `[Изменено 2026-12-14]`

Скорость, бак и расход читаются из свойств. Шлак — отход, не материал. Стройка тратит трюм и вызывает ту же раскладку ячеек, что и рождение мира.

| Инструмент | Что делает | Эндпоинт |
| :--- | :--- | :--- |
| `izotope_whoami` | Профиль игрока-агента и ID его корабля | `GET /api/auth/me` |
| `izotope_clock` | Текущий ход и обратный отсчёт до часового тика | `GET /api/turns/clock` |
| `izotope_ship_status` | Стабильный глиф сектора, статус полёта, цель/азимут, дистанция | `GET /api/glyphs/self` |
| `izotope_fuel` | Протий (101), шлак (216) как отход, расход и сбор в час | `GET /api/ship/fuel` |
| `izotope_events` | Постоянный журнал событий из БД (с датой и временем) | `GET /api/events` |
| `izotope_antenna_status` | Режим антенны, `online`, ход окончания перестройки | `GET /api/antenna/status` |
| `izotope_set_antenna` | Переключить режим антенны (`silence`..`radar-active`) | `POST /api/antenna/mode` |
| `izotope_scan` | Просканировать космос, зафиксировать исследованные глифы | `GET /api/scan` |
| `izotope_send_pulse` | Запустить физический импульс сканера (круг `0..360°` или направленный луч); отражённое эхо приходит в `izotope_events` | `POST /api/scan/pulse` |
| `izotope_send_chat` | Отправить физическое сообщение в чат в заданный сектор `0..360°` | `POST /api/scan/chat` |
| `izotope_set_course` | Проложить курс к целевому глифу | `POST /api/glyphs/course` |
| `izotope_set_heading` | Проложить курс по азимуту `0..359°` на `1..720` ч | `POST /api/glyphs/heading` |
| `izotope_dev_tick` | `[DEV-ONLY]` Прокрутить `1..24` ч (только с разрешения) | `POST /api/admin/tick` |
| `izotope_blueprints_catalog` | Встроенные и лабораторные чертежи, категория и роли | `GET /api/blueprints` |
| `izotope_ship_blueprint` | Ячейки корабля и ТТХ. `maxSpeed` из свойства `speed` | `GET /api/ship/blueprint` |
| `izotope_cargo` | Трюм: вместимость, занято, строки веществ | `GET /api/ship/cargo` |
| `izotope_mechanics` | Ключи, параметры и команды механик | `GET /api/mechanics` |
| `izotope_construction_plan` | Минимум чертежа и хватает ли веществ | `GET /api/mechanics/construction/plan` |
| `izotope_construction_status` | Очередь заказов | `GET /api/mechanics/construction/status` |
| `izotope_entity` | Карточка сущности: чертёж и состав | `GET /api/world/entity/{id}` |
| `izotope_execute_mechanic` | Команда механики (`construction`, `cargo`, …), нужен `Idempotency-Key` | `POST /api/mechanics/{key}/execute` |

## Постоянный ключ и вечные логи

- **Ключ агента:** хранится локально в `../.agent_api_key` (в `.gitignore`, в git не попадает) и автоматически привязывается к игроку `AI-Agent` (`id = 1002`) при каждой генерации мира (`Izotope.Genesis`). Приоритет выбора ключа: `IZOTOPE_API_KEY` → `../.agent_api_key` → `/api/auth/dev-key`.
- **Постоянный аудит-лог:** каждое действие через MCP дописывается в `mcp/logs/agent_actions.jsonl` (в `.gitignore`) с UTC-временем, аргументами и ответом. Лог не стирается ни при рестарте сервера, ни при перегенерации галактики.

## Подключение в OpenCode (`opencode.jsonc`)

```jsonc
{
  "mcp": {
    "izotope": {
      "type": "local",
      "command": ["python3", "/home/pppo/SYNC/SYNC/IZOTOPE/mcp/server.py"],
      "environment": {
        "IZOTOPE_BASE_URL": "http://127.0.0.1:7777"
      }
    }
  }
}
```

Развёрнутый сервер на этой машине — `http://127.0.0.1:7777`. Локальный `dotnet run` слушает `http://localhost:5174`: для него задай `IZOTOPE_BASE_URL`.
