> **Статус 2026-12-08.** История решения, не текущая очередь.
> Живой план: `Documents/plans/2026-12-08_19-39_constructors_then_laws.md`.
> Объект — экземпляр чертежа. Механика — закон по метке свойства, не класс корабля или планеты.

# План действий по рекомендациям аудита

**Дата:** 2026-12-08  
**Основание:** `docs/Recomendations/recomendations.txt`, `recomendations2.txt`, `recomendation3.txt`  
**Приоритет:** P1 (баги) → P2 (развязка) → P3 (состояние) → P4 (расширяемость)

---

## P1 — Баги (срочно, ломают работу)

### 1.1. PngEncoder — битый PNG
**Проблема:** `DeflateStream` выдаёт сырой Deflate (RFC 1951), PNG требует Zlib (RFC 1950: 2 байта заголовка + Adler-32).  
**Фикс:** заменить `DeflateStream` на `ZLibStream` (доступен в .NET).  
**Файлы:** `src/Izotope.Core/Icons/PngEncoder.cs`

### 1.2. IntegerPerlinNoise — сломан шум Перлина
**Проблема 1:** `ix = x & 255` вместо `(x >> FpShift) & 255` — дробная и целая части из одних бит, получается белый шум.  
**Проблема 2:** `Fade(t)` делает лишний сдвиг в конце → всегда возвращает 0 → интерполяция схлопывается.  
**Фикс:** исправить сдвиги в обоих местах.  
**Файлы:** `src/Izotope.Core/Simulation/IntegerPerlinNoise.cs`

### 1.3. FuelPhysics — риск андерфлоу UInt128
**Проблема:** в `ComputeFlightBurn` вычитание `- extra` из беззнакового `baseBurn` может дать wrap-around.  
**Фикс:** применять модификатор к итоговой сумме `totalBurn = baseBurn + extra`, а не к `baseBurn` отдельно.  
**Файлы:** `src/Izotope.Core/Simulation/FuelPhysics.cs`

### 1.4. SubstanceIcon — нарушение запрета на double
**Проблема:** `Math.Abs(y - 4.5)` — double-литералы в Core.  
**Фикс:** умножить координаты на 2 (как в CelestialIcon).  
**Файлы:** `src/Izotope.Core/Icons/SubstanceIcon.cs`

### 1.5. TigerBeetleLedgerService — андерфлоу и отсутствие чанкинга
**Проблема 1:** `GetBalanceAsync` делает `CreditsPosted - DebitsPosted` напрямую → wrap-around.  
**Проблема 2:** `GetBalancesAsync` не режет запрос на чанки (MaxBatchSize=4000).  
**Фикс:** использовать `PostedAmounts.Balance`, добавить чанкинг.  
**Файлы:** `src/Izotope.Infrastructure/TigerBeetle/TigerBeetleLedgerService.cs`

### 1.6. NavigationRepository — транзакция не передана
**Проблема:** `UpdateShipPositionAsync` открывает транзакцию, но не передаёт её в `NpgsqlCommand`.  
**Фикс:** передать `tx` в конструктор команды.  
**Файлы:** `src/Izotope.Infrastructure/Postgres/NavigationRepository.cs`

---

## P2 — Развязка инфраструктуры

### 2.1. Интерфейсы хранилищ
Выделить `IWorldRepository`, `ILedgerService`, `INavigationRepository` и др.  
Перевести репозитории на `NpgsqlDataSource`.  
**Файлы:** `src/Izotope.Core/`, `src/Izotope.Infrastructure/`

### 2.2. Izotope.Catalog
Выделить проект, перенести туда `*FileStore` и JSON-модели.  
Убрать ссылку `Izotope.Constructors → Izotope.Server`.  
**Новый проект:** `src/Izotope.Catalog/`

---

## P3 — Устранение глобального состояния

### 3.1. Immutable реестры
Перевести `RecipeRegistry`, `MaterialTraitRegistry.Default`, `BlueprintRegistry.Default` на неизменяемые снапшоты через DI.  
**Файлы:** `src/Izotope.Core/`

---

## P4 — Расширяемость и Open/Closed

### 4.1. Геометрия рукавов — в Core
Вынести общую математику профиля рукавов из `Genesis` + `Infrastructure` в один класс в `Core`.  
**Файлы:** `src/Izotope.Core/Simulation/`

### 4.2. ScannerSpecContributor — на MaterialTraits
Убрать жёсткую проверку 6 веществ, перевести на оси MaterialTraits.  
**Файлы:** `src/Izotope.Core/Blueprints/ScannerSpecContributor.cs`

### 4.3. SubstanceIcon — на RecipeRegistry
Убрать хардкод PrecursorMap, вычислять доминирующие прекурсоры из рецепта.  
**Файлы:** `src/Izotope.Core/Icons/SubstanceIcon.cs`

### 4.4. Система свойств (PropertySystem)
Расширить `GameProperty`: `Polarity`, `Kind`, `ActivationThreshold`, `ScaleMode`, `Dependencies`.  
Реализовать `PropertyGraphEvaluator` (топологическая сортировка DAG).  
**Файлы:** `src/Izotope.Core/Properties/`

### 4.5. EntityPropertyBag вместо EntityComputedStats
Заменить жёсткие поля `MaxSpeed`, `TankCapacity` на динамический `EntityPropertyBag`, читаемый фазами.  
**Файлы:** `src/Izotope.Core/Blueprints/`, `src/Izotope.Server/Features/`

---

## Порядок внедрения

```
Неделя 1: P1.1 → P1.2 → P1.3 → P1.4 → P1.5 → P1.6  (6 багов)
Неделя 2: P2.1 → P2.2                              (интерфейсы + Catalog)
Неделя 3: P3.1                                       (immutable реестры)
Неделя 4+: P4.1 → P4.2 → P4.3 → P4.4 → P4.5       (расширяемость)
```