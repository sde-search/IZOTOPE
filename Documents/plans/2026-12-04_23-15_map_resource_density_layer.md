> **Статус 2026-12-08.** История решения, не текущая очередь.
> Живой план: `Documents/plans/2026-12-08_19-39_constructors_then_laws.md`.
> Объект — экземпляр чертежа. Механика — закон по метке свойства, не класс корабля или планеты.

# План: Тепловой слой плотности ресурсов и фильтры на технической карте (`/map.html`)

**Дата и время:** 2026-12-04 23:15  
**Цель:** добавить на техническую карту `/map.html` тепловой слой плотности ресурсов (тепловая карта по ячейкам `125 000 × 125 000` ед.) с фильтром по всем ресурсам, 8 прекурсорам Яруса 0 и 14 конгломератам Яруса 3, плюс отображение 20 локальных очагов редкостей (`QuantumRift` / `SupernovaScar`).

## Создаваемые и изменяемые файлы
- `src/Izotope.Infrastructure/World/SpiralHotspotBuilder.cs` — общий детерминированный расчёт 20 очагов редкостей (используется и в `Izotope.Genesis`, и в `Izotope.Server`).
- `src/Izotope.Genesis/EntityCoordinateGenerator.cs` — делегирование `GenerateHotspots()` в `SpiralHotspotBuilder`.
- `src/Izotope.Server/Features/WorldOverview/WorldMapDensityEndpoint.cs` — эндпоинт `GET /api/world/map/density?ledgerId=<id>` (0 = все ресурсы, 1..8 = прекурсоры, 301..314 = конгломераты Яруса 3).
- `src/Izotope.Server/Program.cs` — регистрация `app.MapWorldMapDensity()`.
- `src/Izotope.Server/wwwroot/map.html`, `map.css`, `map.js` — чекбоксы «Слой плотности» и «Очаги редкостей», выпадающий фильтр вещества, тепловая палитра на Canvas и легенда плотности.
