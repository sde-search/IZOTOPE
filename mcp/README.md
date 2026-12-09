# IZOTOPE MCP Server

Лёгкий MCP-сервер (протокол **MCP 2024-11-05**, JSON-RPC 2.0 over stdio) на стандартной библиотеке Python 3 (без внешних зависимостей), позволяющий AI-агенту (OpenCode, Cursor, Claude Desktop и др.) играть в **IZOTOPE** на равных с живым игроком — через собственный постоянный ключ и собственный корабль.

Подробные правила игры для агента — в **`mcp/AGENT_PLAYBOOK.md`**.

## Доступные инструменты (13) — `[Добавлено: топливо, волны и чат]`

| Инструмент | Что делает | Эндпоинт |
| :--- | :--- | :--- |
| `izotope_whoami` | Профиль игрока-агента и ID его корабля | `GET /api/auth/me` |
| `izotope_clock` | Текущий ход и обратный отсчёт до часового тика | `GET /api/turns/clock` |
| `izotope_ship_status` | Стабильный глиф сектора, статус полёта, цель/азимут, дистанция | `GET /api/glyphs/self` |
| `izotope_fuel` | Баланс бака `compound00 (101)`, `material15 (216)` и расход/сбор в час | `GET /api/ship/fuel` |
| `izotope_events` | Постоянный журнал событий из БД (с датой и временем) | `GET /api/events` |
| `izotope_antenna_status` | Режим антенны, `online`, ход окончания перестройки | `GET /api/antenna/status` |
| `izotope_set_antenna` | Переключить режим антенны (`silence`..`radar-active`) | `POST /api/antenna/mode` |
| `izotope_scan` | Просканировать космос, зафиксировать исследованные глифы | `GET /api/scan` |
| `izotope_send_pulse` | Запустить физический импульс сканера (круг `0..360°` или направленный луч); отражённое эхо приходит в `izotope_events` | `POST /api/scan/pulse` |
| `izotope_send_chat` | Отправить физическое сообщение в чат в заданный сектор `0..360°` | `POST /api/scan/chat` |
| `izotope_set_course` | Проложить курс к целевому глифу | `POST /api/glyphs/course` |
| `izotope_set_heading` | Проложить курс по азимуту `0..359°` на `1..720` ч | `POST /api/glyphs/heading` |
| `izotope_dev_tick` | `[DEV-ONLY]` Прокрутить `1..24` ч (только с разрешения) | `POST /api/admin/tick` |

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
