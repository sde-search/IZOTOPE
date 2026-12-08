> **Статус 2026-12-08.** История решения, не текущая очередь.
> Живой план: `Documents/plans/2026-12-08_19-39_constructors_then_laws.md`.
> Объект — экземпляр чертежа. Механика — закон по метке свойства, не класс корабля или планеты.

# Глобальная система характеристик сущностей (EntityStatSystem)

**Дата:** 2026-12-06  
**Основание:** `IEntityStatContributor`, `MaterialTraits`, `EntityComputedStats`, `SlotNode`, `BlueprintRegistry`  
**Принцип:** каждая характеристика сущности выводится из *состава* её чертежа (набора веществ в слотах) через взвешенную сумму `MaterialTraits`. Никаких магических чисел.

---

## 1. Формула: взвешенная сумма по всем веществам

```
EntityStat[X] = Sum( Mass(substance) * MaterialTraits[substance].X ) / Sum( Mass(substance) )
```

Или, для производных характеристик:

```
EntityStat[X] = f( Sum( Mass * Trait(ledger) ) , TotalMass, SlotLookup(slotId) )
```

Где:
- `Mass(substance)` — количество квантов вещества в рекурсивном дереве слотов (FlattenTotalMaterials)
- `MaterialTraits[substance].X` — одно из 8 свойств вещества (`Density`, `Conductivity`, `ThermalResistance`, `Shielding`, `EnergyOutput`, `QuantumFactor`, `BioCompatibility`, `DecayPower`)
- `SlotLookup(slotId)` — можно сузить расчёт до конкретного слота (например, только `engine.chamber` для тяги)

---

## 2. Базовый вектор MaterialTraits (8 осей)

| Ось | Что измеряет | Влияет на |
|:----|:-------------|:----------|
| `Density` (0..1000) | Плотность, инертность | **Масса → инерция → скорость**; прочность корпуса |
| `Conductivity` (0..1000) | Электропроводность | **Скорость сканера**, эффективность передачи энергии |
| `ThermalResistance` (0..1000) | Термоизоляция | **Экономия топлива**, защита от звезды, охлаждение расщепителя |
| `Shielding` (0..1000) | Защита, экранирование | **TankCapacity**, **ShieldRating**, защита от сканирования |
| `EnergyOutput` (0..1000) | Энергоотдача | **Тяга двигателя**, **мощность расщепителя**, **дальность импульса** |
| `QuantumFactor` (0..1000) | Квантовая активность | **Ускорение сканера**, **шум антенны**, **скорость крафта** |
| `BioCompatibility` (0..1000) | Биосовместимость | **BioSupportRating**, **скорость лечения**, **урожайность плантации** |
| `DecayPower` (0..1000) | Радиоактивность, распад | **Скорость расщепления**, **урон экипажу**, **активация аномалий** |

---

## 3. Какие характеристики считаются и как

### 3.1. (Уже работает) MaxSpeed — скорость корабля

Из `MassAndPropulsionContributor`:

```
avgDensity = WeightedAverage(Density, totalMass)
inertia = totalMass * (500 + avgDensity) / 1000
thrust = Sum( engine.chamber.Mass * (200 + EnergyOutput) )
MaxSpeed = (thrust * 145) / (inertia * 100)
Clamp(10, 420)
```

**Эффект:** тяжёлый корпус из `ArmorPlate` (высокая плотность) замедляет корабль. `Supercond` в двигателе (высокий `EnergyOutput`) ускоряет.

### 3.2. (Уже работает) TankCapacity — ёмкость бака

Из `TankCapacityContributor`:

```
bonus = 800 + Shielding/2  (промилле)
capacity = Sum( tank.shell.Mass * bonus / 50_000 )
```

**Эффект:** `ArmorPlate` (высокий Shielding) в слоте `tank` даёт больше объёма, чем `Bullder`.

### 3.3. (Уже работает) ScannerSpec — состав сканера

Из `ScannerSpecContributor`: прямое копирование масс `Circuit`, `QuantumLens`, `Supercond`, `Xenium`, `Signal`, `Anomaly` из слота `scanner`.

**Эффект:** `ScannerPhysics.ComputeSignalSpeed` использует `Conductivity` и `QuantumFactor` материалов для расчёта скорости импульса.

### 3.4. (Уже работает) ShieldRating — защита корпуса

```
ShieldRating = WeightedAverage(Shielding, totalMass)
```

### 3.5. (Уже работает) BioSupportRating

```
BioSupportRating = WeightedAverage(BioCompatibility, totalMass)
```

### 3.6. (Уже работает) FuelDeltaPermille — экономия топлива

```
saving = Clamp(insulation.ThermalResistance * 150 / 1000, 0, 150)
FuelDeltaPermille -= saving
```

---

## 4. Новые характеристики (добавить)

### 4.1. PowerGeneration — мощность генерации

Для модулей-расщепителей, солнечных панелей, реакторов:

```
PowerGen = Sum( reactor.Mass * (200 + EnergyOutput) / 1000 )
```

Влияет на:
- Скорость расщепления (кванты в час)
- Мощность щита (восстановление в час)

### 4.2. HeatDissipation — теплоотвод

```
HeatDissipation = WeightedAverage(ThermalResistance, totalMass)
+ Sum( heatsync.Mass * Conductivity / 1000 )
```

Влияет на:
- Максимальная скорость работы расщепителя
- Кулдаун антенны (чем выше, тем быстрее перестройка)
- Защита от звёздной радиации при сборе `CoronaPlasma`

### 4.3. SignalNoise — шум антенны

```
SignalNoise = WeightedAverage(QuantumFactor, antennaMaterials)
```

Влияет на:
- Дальность обнаружения пассивным радаром
- Вероятность быть засечённым вражеским сканером
- Качество связи (помехи в чате)

### 4.4. CargoMass — грузоподъёмность (для будущего слота `cargoBay`)

```
CargoCapacity = Sum( cargoBay.Mass * (300 + Shielding) / 1000 )
```

Максимальная суммарная масса всех контейнеров, которые может нести корабль (отдельными контейнерами, не физическим трюмом).

### 4.5. ProcessingSpeed — скорость обработки (для крафта)

```
ProcessingSpeed = Base(100) + Sum( processor.Mass * (DecayPower + Conductivity) / 10_000 )
```

Базовые 100% = 1 час на крафт. Каждые +100% = в 2 раза быстрее.

---

## 5. Как новый модуль добавляет свою характеристику

**Процесс (2 файла):**

1. **Добавить поле в `EntityComputedStats` + `EntityComputedStatsBuilder`:**
   ```csharp
   // EntityComputedStats.cs — новое поле
   public long PowerGeneration { get; init; }
   public long HeatDissipation { get; init; }
   public long SignalNoise { get; init; }
   ```

2. **Создать новый `IEntityStatContributor`:**
   ```csharp
   public sealed class PowerGenerationContributor : IEntityStatContributor
   {
       public void Apply(SlotNode root, MaterialTraitRegistry traits, EntityComputedStatsBuilder stats)
       {
           if (!root.Children.TryGetValue("reactor", out var reactorNode))
               return;
           UInt128 power = UInt128.Zero;
           foreach (var fill in reactorNode.Materials.Values)
           {
               var t = traits.GetTraits(fill.LedgerId);
               power += fill.Mass * (ulong)(200 + t.EnergyOutput);
           }
           stats.PowerGeneration = (long)(power / 1000);
       }
   }
   ```

3. **Зарегистрировать в `EntityStatsCalculator.Default`:**
   ```csharp
   public static EntityStatsCalculator Default { get; } = new(traits, [
       new MassAndPropulsionContributor(),
       new TankCapacityContributor(),
       new ScannerSpecContributor(),
       new FuelEfficiencyContributor(),
       new PowerGenerationContributor(),  // новая строка
   ]);
   ```

**Готово.** Все эндпоинты, которые вызывают `ShipStatsProvider.GetShipStatsAsync()`, автоматически получат `PowerGeneration` в ответе.

---

## 6. Глобальная формула: что делает чертёж «живым»

Каждый чертёж (`BlueprintDefinition`) — это не просто набор слотов, а **конвейер характеристик**. Добавление нового чертежа в реестр = добавление его материалов в расчёт ТТХ.

```
Новый модуль X с материалом Y:
  → Y имеет MaterialTraits[Density=500, EnergyOutput=700, ...]
  → Контрибьютор для слота X считывает эти оси
  → EntityComputedStats обновляются
  → API возвращает новые ТТХ
  → Игрок видит, что модуль X даёт +15% скорости/ёмкости/мощности
```

### Матрица влияния веществ на характеристики

| Вещество (пример) | Density | Shielding | EnergyOutput | BioCompat | Влияние |
|:------------------|:-------:|:---------:|:------------:|:---------:|:--------|
| Bullder (201) | 800 | 650 | 50 | 100 | Тяжёлый, защитный, слабая энергия |
| Supercond (208) | 400 | 400 | 650 | 0 | Лёгкий, мощный, без биосовместимости |
| ArmorPlate (213) | 900 | 950 | 30 | 50 | Очень тяжёлый, максимальная защита |
| AeroGel (210) | 100 | 200 | 50 | 0 | Очень лёгкий, термоизолятор |
| Xenium (112) | 50 | 100 | 200 | 500 | Квантовый, лёгкий, биоактивный |
| QuantumLens (214) | 300 | 550 | 200 | 0 | Оптический, проводящий |

---

## 7. Правила баланса (не нарушать)

1. **Никакой прямой модификации `Mass` в контрибьюторах.** Масса — входные данные из TigerBeetle. Контрибьюторы только *читают* массы, никогда не меняют.

2. **Все контрибьюторы — pure functions.** Один и тот же `SlotNode` + `MaterialTraitRegistry` → одинаковый `EntityComputedStats`.

3. **Каждый контрибьютор отвечает за ровно одну характеристику** (SRP). Если модуль влияет на 3 характеристики — 3 контрибьютора (или 1 с чёткой группировкой, если характеристики неразрывны).

4. **Фолбэк к дефолту.** Если слот отсутствует или пуст — характеристика возвращается к базовому значению (константа или 0). Без исключений.

5. **Диапазоны:** все результирующие характеристики должны быть в разумных пределах. `MaxSpeed` = `[10..420]`, `ShieldRating` = `[0..1000]`, `FuelDeltaPermille` = `[-150..0]`.

---

## 8. Что даёт эта система для геймдизайна

- **Скорость:** игрок выбирает между лёгким корпусом (быстрый, слабая защита) и тяжёлым (медленный, бронированный)
- **Бак:** нельзя просто «навесить bigger tank» — нужно либо жертвовать защитой (Polymer вместо ArmorPlate), либо массой
- **Сканер:** чистый Circuit = базовый. QuantumLens/ Xenium = быстрый импульс, но дорого и шумно
- **Топливо:** AeroGel в изоляции экономит ~15% Protium, но не защищает. Polymer — компромисс
- **Модульность:** хочешь лететь далеко и быстро — ставь облегчённые модули (AeroGel везде, где можно). Хочешь в бой — ArmorPlate везде, но скорость упадёт
- **Эмерджентность:** комбинация из `Supercond(208)` в двигателе + `ArmorPlate(213)` в корпусе + `QuantumLens(214)` в сканере + `AeroGel(210)` в изоляции даёт уникальный профиль ТТХ, не заложенный напрямую дизайнером

---

## 9. Пример: будущий модуль «Расщепитель» (Refinery)

Чертёж `bp_refinery_mk1` (слот `refinery` на корабле):

```
слот "chamber"  (материал: Bullder / RadCore / Supercond)
слот "coolant"  (материал: Cryogen / AeroGel)
```

Контрибьютор `RefinerySpeedContributor`:

```csharp
// chamber.EnergyOutput → скорость расщепления
// coolant.ThermalResistance → меньше штрафа к HeatDissipation
// Итоговые: stats.RefinerySpeed (от 0 до 1000)
//           stats.RefineryHeatPenalty (от 0 до 1000)
```

Никакого хардкода «расщепитель делает X за Y часов». Только: состав камеры × состав охлаждения = скорость и нагрев.