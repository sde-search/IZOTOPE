> **Статус 2026-12-08.** История решения, не текущая очередь.
> Живой план: `Documents/plans/2026-12-08_19-39_constructors_then_laws.md`.
> Объект — экземпляр чертежа. Механика — закон по метке свойства, не класс корабля или планеты.

# План: MCP-сервер для игры AI-агентов в IZOTOPE

**Дата и время:** 2026-12-04 17:33  
**Цель:** создать в отдельной папке `mcp/` лёгкий MCP-сервер (JSON-RPC 2.0 over stdio, Python 3 без внешних зависимостей), позволяющий OpenCode, Cursor или другому AI-агенту играть в IZOTOPE через публичное API сервера строго «глазами игрока» (только глифы, без сырых координат).

## Создаваемые файлы
- `mcp/izotope_client.py` — HTTP-клиент к `Izotope.Server` (`IZOTOPE_BASE_URL`, `IZOTOPE_API_KEY` с фолбэком на `../.api_key` и `/api/auth/dev-key`, автоматический `Idempotency-Key`).
- `mcp/server.py` — MCP-сервер (протокол `2024-11-05`, stdio JSON-RPC 2.0) с инструментами:
  - `izotope_whoami` (`GET /api/auth/me`)
  - `izotope_ship_status` (`GET /api/glyphs/self`)
  - `izotope_antenna_status` (`GET /api/antenna/status`)
  - `izotope_set_antenna` (`POST /api/antenna/mode`)
  - `izotope_scan` (`GET /api/scan`)
  - `izotope_set_course` (`POST /api/glyphs/course`)
  - `izotope_dev_tick` (`POST /api/admin/tick?count=N`, DEV-only)
- `mcp/README.md` — документация и примеры подключения в OpenCode (`opencode.jsonc`) и Cursor.

## Проверка
1. Живой прогон `python3 mcp/server.py` через JSON-RPC stdio против `http://127.0.0.1:7777` (`initialize`, `tools/list`, `izotope_whoami`, `izotope_ship_status`, `izotope_antenna_status`, `izotope_scan`).
2. `dotnet test` — все 84 теста зелёные.
3. Коммит и пуш в `origin` и `local`.
