> **Статус 2026-12-08.** История решения, не текущая очередь.
> Живой план: `Documents/plans/2026-12-08_19-39_constructors_then_laws.md`.
> Объект — экземпляр чертежа. Механика — закон по метке свойства, не класс корабля или планеты.

# План: Этап B — Летящие импульсы сканера, отражение (эхо), физический чат и док по топливу

**Дата и время:** 2026-12-04 20:22  
**Цель:**
1. Создать отдельный концептуальный документ `Documents/fuel_system.md` по переработанной топливной системе (сбор реального вещества от ближайших звёзд в состоянии дрейфа, без «протия везде в пустоте»).
2. Реализовать серверную обработку распространения волн (`signal_waves`) и отражённого эха (`pending_echoes`) в часовом тике (`TurnProcessor`), с явными `[STUB]`-заглушками для расхода топлива.
3. Добавить API `POST /api/scan/pulse`, `POST /api/scan/chat`, `GET /api/scan/waves`, визуализацию летящих волн на `/map.html`, управление лучом/чатом на мостике и инструменты в MCP-сервере.

## Создаваемые и изменяемые файлы
- `Documents/fuel_system.md` — отдельный документ по новой топливной системе (звёздный сбор вещества в TigerBeetle).
- `README.md`, `Documents/tech_doc.md` — ссылки и актуализация с метками `[Добавлено]`.
- `src/Izotope.Infrastructure/Postgres/SchemaInitializer.cs` — таблицы `signal_waves` и `pending_echoes`.
- `src/Izotope.Infrastructure/Postgres/SignalWaveRecord.cs`, `PendingEchoRecord.cs`, `SignalWaveRepository.cs` — работа с волнами и эхом.
- `src/Izotope.Server/Features/Turns/TurnProcessor.cs` — распространение волн на каждом часовом тике, предупреждение цели (если `receive`), постановка отражённого эха и доставка эха с фиксацией в `explored_sectors` и `player_events`.
- `src/Izotope.Server/Features/Scan/PulseRequest.cs`, `SignalEndpoint.cs` — `POST /api/scan/pulse`, `POST /api/scan/chat`, `GET /api/scan/waves` (с `[STUB]` заглушками расхода топлива).
- `src/Izotope.Server/Program.cs` — регистрация `SignalWaveRepository` и `MapSignalEndpoints()`.
- `src/Izotope.Server/wwwroot/cockpit.js`, `map.js` — отправка направленного импульса/чата с мостика и отрисовка активных волн на карте.
- `mcp/izotope_client.py`, `mcp/server.py`, `mcp/README.md` — инструменты `izotope_send_pulse` и `izotope_send_chat`.

## Проверка
1. `dotnet build && dotnet test` (все тесты зелёные).
2. Деплой на `7777`, живой тест запуска импульса сканера, прогонки тиков, получения отражённого эха в `player_events`, фиксации в `explored_sectors` и отправки сообщения в физический чат.
3. Коммит и пуш в `origin` и `local`.
