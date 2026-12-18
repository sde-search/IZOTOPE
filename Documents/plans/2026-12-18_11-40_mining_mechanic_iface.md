# Механика `mining` в IMechanic: первый шаг (интерфейс и параметры)

**Дата:** 2026-12-18 11:40
**Ветка:** `feature/cursor-postgres-ledger`
**Основание:** оператор попросил добавить механику добычи в `IMechanic` и задать 5 вопросов по ней.

## Состояние до шага

- В `Data/game_properties.json` на сервере уже есть свойство «Добыча» (`prop_n_b592bb1c`, `reader = mining`, вещества 322, 208, 107), но `params: {}`.
- В коде нет `IMechanic` с ключом `mining`: `/api/dev/mechanics` его не показывает, property-lab не рисует поля параметров, чертёж получает статус `pending`.
- `MiningHandler` — пустая заглушка, логики переноса квантов нет.

## Что делаем на этом шаге

1. `Izotope.Core/Mechanics/MiningSettings.cs` — настройки свойства `mining` (6 параметров):
   - `tier1_rate` — Number, квант/ч, дефолт 60 (эффективность добычи T1);
   - `tier2_rate` — Number, квант/ч, дефолт 40 (T2);
   - `tier3_rate` — Number, квант/ч, дефолт 20 (T3);
   - `composition_trait` — Select из 8 осей `TraitAxes` (какая характеристика состава влияет), дефолт `decayPower`;
   - `composition_influence_permille` — Number, ‰ (0..1000), дефолт 500;
   - `radius` — Number, ед., дефолт 5000.
   Плюс `MiningSettings.From(...)`, `MiningSettings.Validate(...)`, числовая валидация (неотрицательные ставки/радиус, влияние 0..1000), поддержка `RandomSpec`.
2. `Izotope.Core/Mechanics/MiningMath.cs` — чистая целочисленная оценка скорости:
   - нет кормящих ячеек / КПД 0 → 0;
   - сумма ставок T1+T2+T3 × КПД канала / 1000 × коэффициент состава / 1000;
   - коэффициент состава: средневзвешенная (по массе кормящих ячеек) выбранная ось `MaterialTraits` с учётом `composition_influence_permille`.
3. `Izotope.Server/Features/Mechanics/Mining/MiningMechanic.cs` — `IMechanic`:
   - `Key = "mining"`, `Title = "Добыча"`, описание, `Parameters = MiningSettings.Schema`;
   - `Evaluate(context)` возвращает `RatePerHour` с единицей «квант/ч» (0 без покрытия);
   - `ValidateParameters(parameters)` → `MiningSettings.Validate`.
   Автоматически подхватится `AddPropertyMechanics()` (сканирование сборки).
4. Тесты `tests/Izotope.Core.Tests/MiningMechanicTests.cs`: схема и единицы, авторегистрация `mining`, валидация параметров, `Evaluate` (0 без покрытия, расчёт по КПД/составу, детерминизм random), `From` (дефолты, отрицательные значения).
5. Документация: запись в `AGENTS.md`, краткое обновление `Documents/AGENT_MEMORY.md`, строка про чтение осей добычей в `docs/trait_axes.md`.

## Что НЕ делаем на этом шаге

- Не добавляем команду/тик, не двигаем кванты через леджер, не трогаем `MiningHandler` — это после ответов оператора на 5 вопросов (откуда добывать, как тирово/по составу, что списывается/куда идёт остаток, радиус/условия, команда или тик).
- Не меняем `Data/*.json` (свойство «Добыча» на сервере уже есть; параметры заполнятся в конструкторе после появления схемы).

## Проверка

- `dotnet build`, `dotnet test`.
- `tests/ui` не меняется.
- После пуша: проверить на тестовом конструкторе `5181` (`GET /api/dev/mechanics` содержит `mining`, property-lab рисует 6 полей, превью «Буровой корабль» показывает `hasMechanic: true`), prod не трогать.
