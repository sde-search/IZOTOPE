# IZOTOPE MCP Server

Лёгкий MCP-сервер (протокол **MCP 2024-11-05**, JSON-RPC 2.0 over stdio) на стандартной библиотеке Python 3 (без внешних зависимостей), который позволяет AI-агенту (OpenCode, Cursor, Claude Desktop и др.) играть в **IZOTOPE** строго глазами игрока — только через глифы и публичное API.

## Доступные инструменты

| Инструмент | Что делает | Эндпоинт |
| :--- | :--- | :--- |
| `izotope_whoami` | Профиль игрока и ID корабля | `GET /api/auth/me` |
| `izotope_ship_status` | Текущий глиф сектора, статус полёта, глиф цели, ход | `GET /api/glyphs/self` |
| `izotope_antenna_status` | Режим антенны, статус `online`, ход окончания перестройки | `GET /api/antenna/status` |
| `izotope_set_antenna` | Переключить режим (`silence`, `receive`, `transmit`, `radar-passive`, `radar-active`) | `POST /api/antenna/mode` |
| `izotope_scan` | Просканировать космос вокруг корабля и получить глифы контактов | `GET /api/scan` |
| `izotope_set_course` | Проложить курс к целевому глифу | `POST /api/glyphs/course` |
| `izotope_dev_tick` | `[DEV-ONLY]` Прокрутить время на `1..24` часов (если включён `Simulation:AllowManualTick`) | `POST /api/admin/tick` |

## Настройка через переменные окружения

- `IZOTOPE_BASE_URL` — адрес игрового сервера (по умолчанию `http://127.0.0.1:7777`).
- `IZOTOPE_API_KEY` — Bearer-ключ игрока. Если не задан, сервер автоматически берёт ключ из `/api/auth/dev-key` (при включённом `Auth:AutoLogin`) или из `../.api_key`.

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

## Подключение в Cursor (`.cursor/mcp.json`)

```json
{
  "mcpServers": {
    "izotope": {
      "command": "python3",
      "args": ["/home/pppo/SYNC/SYNC/IZOTOPE/mcp/server.py"],
      "env": {
        "IZOTOPE_BASE_URL": "http://127.0.0.1:7777"
      }
    }
  }
}
```
