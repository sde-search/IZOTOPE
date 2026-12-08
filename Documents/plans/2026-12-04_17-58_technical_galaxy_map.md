> **Статус 2026-12-08.** История решения, не текущая очередь.
> Живой план: `Documents/plans/2026-12-08_19-39_constructors_then_laws.md`.
> Объект — экземпляр чертежа. Механика — закон по метке свойства, не класс корабля или планеты.

# План: Техническая карта галактики (`/map.html`)

**Дата и время:** 2026-12-04 17:58  
**Цель:** добавить отдельную служебную (не игровую) страницу `/map.html` с интерактивной Canvas-картой всех звёзд и планет галактики, зумом, координатами в цифрах при наведении, расчётом времени пути и прокладкой курса.

## Создаваемые и изменяемые файлы
- `src/Izotope.Infrastructure/Postgres/WorldMapPoint.cs` — компактная структура точки карты (`Id`, `Kind`, `Name`, `X`, `Y`).
- `src/Izotope.Infrastructure/Postgres/WorldRepository.cs` — метод `GetAllMapPointsAsync` для быстрого чтения всех сущностей карты.
- `src/Izotope.Server/Features/WorldOverview/WorldMapEndpoint.cs` — эндпоинт `GET /api/world/map` (потоковая JSON-сериализация всех 128k+ точек через `Utf8JsonWriter`).
- `src/Izotope.Server/Program.cs` — регистрация `app.MapWorldMap()`.
- `src/Izotope.Server/wwwroot/map.html`, `map.css`, `map.js` — интерактивная Canvas-карта с зумом к курсору, панорамированием, LOD для планет, тултипом координат и времени пути, прокладкой курса (`POST /api/navigation/course`) и DEV-тиками.
- `src/Izotope.Server/wwwroot/overview.js`, `substances.html`, `README.md` — добавить ссылку на `/map.html`.

## Проверка
1. `dotnet build && dotnet test` (все тесты зелёные).
2. Деплой на `http://127.0.0.1:7777` и живая проверка `/api/world/map` и `/map.html`.
3. Коммит и пуш в `origin` и `local`.
