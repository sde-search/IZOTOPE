# Треугольная иконка для построенных объектов игроков на карте

Дата: 2026-12-20 11:02.

## Проблема

Буровой корабль `bp_lab_n_9da9fd0a`, построенный через `construction`/`craft`, на `/map.html` не отображается: `map.js` рисует только звёзды и планеты. Тип `MapKindPlayerShip = 3` объединял стартовый корабль (`template_name = Ship`) и построенные объекты (`PlayerShip`, `Base`), а генератор иконок не имел отдельной формы для построек.

## Решение

1. `EntityTemplates`: добавить `MapKindBuiltObject = 4`.
   - `Ship` (стартовый и агентский корабли Genesis) остаётся `MapKindPlayerShip = 3`.
   - `PlayerShip` (построенный/скрафченный `category=Ship`), `Base`, `ShipModule` → `MapKindBuiltObject = 4`.
   - `FromMapKind(MapKindBuiltObject) => PlayerShip` (для существующих вызовов; плотность всё равно пропускает его, т.к. нет `IsExtractable`).
2. `ObjectIcon`: новая форма `triangle` — треугольник 14×12 в общей палитре.
3. `EntityIconRecipe.Render`: для `MapKindBuiltObject` — `ObjectIcon` с `Base = "triangle"` (цвета по `entityId` как у остальных объектов).
4. `/map.html` + `map.js` + `map.css`:
   - `KIND_BUILT = 4`, подпись «Постройка игрока»;
   - отрисовка точек kind 4 иконками `/api/icon/{id}` с треугольным фолбэком, подписи при приближении;
   - счётчик построек в сводке, легенда, подсказка выбора;
   - выбор/тултип/карточка состава работают как для остальных объектов.
5. Тесты:
   - `EntityIconRecipeTests`: детерминированность и отличие треугольника от корабля/звезды;
   - `WorldEntityPropertiesTests`: соответствие шаблонов новым MapKind;
   - UI-тест карты: точка kind 4 доступна для выбора, подписывается как постройка, учитывается в сводке.
6. Документация: `AGENTS.md`, `docs/ui_contract.md` (если нужно), запись в памяти агента (`Documents/AGENT_MEMORY.md`).
