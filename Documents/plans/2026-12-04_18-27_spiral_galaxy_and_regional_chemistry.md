> **Статус 2026-12-08.** История решения, не текущая очередь.
> Живой план: `Documents/plans/2026-12-08_19-39_constructors_then_laws.md`.
> Объект — экземпляр чертежа. Механика — закон по метке свойства, не класс корабля или планеты.

# План: Спиральная галактика (рукава, войды, звёзды-мосты) и 3-слойная региональная химия

**Дата и время:** 2026-12-04 18:27  
**Цель:** заменить квадратную сетку генерации на 4-рукавную спиральную галактику с плотным ядром, выраженными межрукавными войдами и «звёздами-мостами», а также внедрить 3-слойное региональное распределение веществ (радиальный градиент + химические провинции + локальные очаги редких веществ) с полным сохранением закона сохранения массы (`Conservation check: PASS`).

## Создаваемые и изменяемые файлы
- `Documents/spiral_galaxy.md` — полная спецификация спиральной геометрии, звёзд-мостов и 3-слойной региональной химии.
- `README.md`, `Documents/world_and_alpha.md` — ссылки на `Documents/spiral_galaxy.md`.
- `src/Izotope.Core/Simulation/RareHotspot.cs` — `readonly record struct` очага редких веществ (`QuantumRift`, `SupernovaScar`).
- `src/Izotope.Core/Simulation/RegionalCompositionProfile.cs` — целочисленный 3-слойный расчёт состава тел (сумма весов = 1000‰, без `float`/`double`).
- `src/Izotope.Genesis/GenesisConfig.cs` — секция `SpiralGalaxy` (радиус, ядро, 4 рукава, закрутка, ширина, число звёзд в ядре/рукавах/мостах, число очагов редкостей, масштаб провинций).
- `src/Izotope.Genesis/EntityCoordinateGenerator.cs` — генерация ядра, 4 логарифмических рукавов, перемычек «звёзд-мостов» в войдах, планет, очагов редкостей и стартового корабля рядом с планетой.
- `src/Izotope.Genesis/LayeredGenesisPlanner.cs` и `WorldGenerator.cs` — интеграция `RegionalCompositionProfile` в 4-эпохный синтез.
- `src/Izotope.Genesis/Data/genesis_config.json` — параметры спиральной галактики и точные бюджеты прекурсоров.
- `tests/Izotope.Core.Tests/RegionalChemistryTests.cs` — тесты на радиальный градиент, региональный сдвиг, 0% редких веществ вне очагов и сохранение массы.

## Проверка
1. `dotnet build && dotnet test` (включая архитектурный тест на отсутствие `float`/`double` в `Core`).
2. `docker compose down -v && docker compose up -d` → `dotnet run --project src/Izotope.Genesis` → `Conservation check: PASS`.
3. Деплой на `7777`, проверка `/api/world/overview`, `/api/world/substances`, `/api/world/map` и визуализация спирали на `/map.html`.
4. Коммит и пуш в `origin` и `local`.
