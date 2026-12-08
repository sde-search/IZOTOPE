> **Статус 2026-12-08.** История решения, не текущая очередь.
> Живой план: `Documents/plans/2026-12-08_19-39_constructors_then_laws.md`.
> Объект — экземпляр чертежа. Механика — закон по метке свойства, не класс корабля или планеты.

# План: Постоянный ключ для AI-агента (MCP), отдельный корабль, вечные логи и руководство

**Дата и время:** 2026-12-04 19:10  
**Цель:**
1. Создать постоянного игрока `AI-Agent` (`id = 1002`) со своим кораблём и постоянным API-ключом в `.agent_api_key` (не коммитится в git), который автоматически сохраняется/перепривязывается при перезапусках и перегенерации галактики.
2. Обеспечить неубиваемое логирование действий агента:
   - в PostgreSQL `player_events` (идентично обычному игроку, не очищается в `Izotope.Genesis`);
   - в постоянный append-only файл `mcp/logs/agent_actions.jsonl` (переживает рестарт сервера, перегенерацию мира и сброс Docker-томов).
3. Дополнить MCP-сервер новыми игровыми инструментами (`izotope_set_heading`, `izotope_events`, `izotope_clock`) и приоритизировать `.agent_api_key`.
4. Написать подробное руководство `mcp/AGENT_PLAYBOOK.md` для любого AI-агента, подключающегося к игре.

## Создаваемые и изменяемые файлы
- `.gitignore` — добавить `.agent_api_key` и `mcp/logs/`.
- `mcp/izotope_client.py` — приоритет `.agent_api_key`, методы `set_heading`, `events`, `clock`.
- `mcp/server.py` — инструменты `izotope_set_heading`, `izotope_events`, `izotope_clock` + append-only лог в `mcp/logs/agent_actions.jsonl`.
- `mcp/AGENT_PLAYBOOK.md` — полные правила игры и стратегия для AI-агента.
- `mcp/README.md` — актуализация списка инструментов, постоянного ключа и логов.
- `src/Izotope.Genesis/WorldGenerator.cs` — сохранение/перепривязка постоянного игрока `AI-Agent` (`id = 1002`) из `.agent_api_key` при каждой генерации мира.
- Живая БД (`izotope-postgres`): добавить корабль `SHP-AI01` (`id = 127459`) и игрока `AI-Agent` (`id = 1002`) с постоянным ключом без перегенерации текущего мира.

## Проверка
1. `dotnet build && dotnet test` (все тесты зелёные).
2. Живой тест MCP-сервера от имени `AI-Agent` (`izotope_whoami`, `izotope_ship_status`, `izotope_clock`, `izotope_events`), проверка записи в `mcp/logs/agent_actions.jsonl` и `player_events`.
3. Коммит и пуш в `origin` и `local` (без `.agent_api_key` и `mcp/logs/`).
