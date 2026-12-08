> **Статус 2026-12-08.** История решения, не текущая очередь.
> Живой план: `Documents/plans/2026-12-08_19-39_constructors_then_laws.md`.
> Объект — экземпляр чертежа. Механика — закон по метке свойства, не класс корабля или планеты.

# План: Исследованные глифы, постоянный журнал событий и полёт по азимуту (0°–359°)

**Дата и время:** 2026-12-04 18:56  
**Цель:**
1. Внедрить глобально исследованные стабильные глифы (`explored_sectors` + `GlyphCodec.EncodeStable`), фиксирующиеся при сканировании и в текущей точке корабля, с возможностью передачи другому игроку.
2. Внедрить постоянный журнал событий игрока в PostgreSQL (`player_events`, без ограничений/удаления, с датой, временем и номером хода) для перелётов, прибытия, антенны и сканирования.
3. Реализовать целочисленное перемещение по направлению `0°..359°` с точностью `1°` (`DirectionTable` без `float`/`double`, без кнопки «Стоп»).
4. Актуализировать документацию с техническими подробностями и метками `[Добавлено]`.

## Создаваемые и изменяемые файлы
- `src/Izotope.Core/Simulation/DirectionTable.cs` — целочисленная таблица `0..359°` (масштаб `10 000`, без `float`/`double`).
- `src/Izotope.Core/Simulation/NavigationMath.cs` — метод `CalculateHeadingStep` для целочисленного движения по азимуту.
- `src/Izotope.Infrastructure/Glyphs/GlyphCodec.cs` — `EncodeStable(x, y)` (HMAC-SHA256 детерминированный `nonce`) + `EncodeVolatile(x, y)`.
- `src/Izotope.Infrastructure/Postgres/SchemaInitializer.cs` — таблицы `explored_sectors`, `player_events` и миграция `ship_navigation` (`mode`, `heading_deg`, `remaining_hours`).
- `src/Izotope.Infrastructure/Postgres/ExploredSectorRepository.cs` — запись/проверка глобально исследованных секторов.
- `src/Izotope.Infrastructure/Postgres/PlayerEventRecord.cs` и `PlayerEventRepository.cs` — запись и чтение всех событий игрока с датой и временем.
- `src/Izotope.Infrastructure/Postgres/ActiveCourseRecord.cs` и `NavigationRepository.cs` — поддержка обоих режимов курса (`target` и `heading`).
- `src/Izotope.Server/Features/Events/EventsEndpoint.cs` — `GET /api/events`.
- `src/Izotope.Server/Features/Glyphs/HeadingCourseRequest.cs` и `GlyphEndpoint.cs` — стабильный глиф своей позиции, `POST /api/glyphs/heading`, запись в `explored_sectors` и `player_events`.
- `src/Izotope.Server/Features/Scan/ScanEndpoint.cs` — фиксация просканированных контактов в `explored_sectors`, стабильные глифы + `explored: true`, запись результатов сканирования в `player_events`.
- `src/Izotope.Server/Features/Turns/TurnProcessor.cs` — поддержка движения по `heading` и `target`, фиксация точки прибытия в `explored_sectors` и запись прибытия в `player_events`.
- `src/Izotope.Server/Features/Antenna/AntennaEndpoint.cs` и `Navigation/NavigationEndpoint.cs` — запись событий в `player_events`.
- `src/Izotope.Server/Program.cs` — регистрация новых репозиториев и `MapEventsEndpoints()`.
- `src/Izotope.Server/wwwroot/app.js`, `cockpit.js`, `cockpit.css` — постоянный журнал с датой и временем с сервера, подсветка исследованных глифов, форма полёта по азимуту `0°–359°` (без кнопки «Стоп»).
- `Documents/world_and_alpha.md`, `Documents/tech_doc.md`, `README.md` — актуализация с техническими подробностями и метками `[Добавлено]`.
- `tests/Izotope.Core.Tests/` — юнит-тесты для `DirectionTable`, `NavigationMath.CalculateHeadingStep` и `GlyphCodec.EncodeStable`.

## Проверка
1. `dotnet build && dotnet test` (все тесты зелёные, включая архитектурные).
2. Деплой на `http://127.0.0.1:7777` (схема мигрируется автоматически без сброса мира).
3. Живая проверка: стабильный глиф (`GET /api/glyphs/self` дважды — одинаковый), скан (`explored: true`), `GET /api/events` (с датой и временем), `POST /api/glyphs/heading`.
4. Коммит и пуш в `origin` и `local`.
