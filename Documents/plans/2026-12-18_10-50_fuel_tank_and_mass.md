# Топливо: согласование бака и чертежа, расход от массы, остаток в энтропию

**Дата:** 2026-12-18 10:50
**Ветка:** `feature/cursor-postgres-ledger`
**Основание:** оператор попросил проверить механику расхода топлива после `451 120 / 50 000 (−410/ч)` и согласился с предложением.

## Что сейчас не так

- Чертёж корабля `bp_lab_n_193784f4`: ячейка `101` массой `10` из `112` при массе корабля `5 000 000` масштабируется в `446 450`, плюс `genesis_config.starterShipProtium = 10 000` добавляется сверху (`AddStarterProtium`), итого старт `456 450` — почти в 9 раз больше бака `50 000`.
- `GenesisComposition` добавляет `StarterShipProtium` к lab-составу, хотя по плану 2026-12-10 стартовый протий для lab-корабля не добавляется отдельно (он в ячейке чертежа).
- Нет проверки, что топливо из ячеек (`fuel.burn_substance`) не превышает `tank.capacity`.
- `FuelSettings` по умолчанию `mass_mode = off` и `reference_mass = 1000`, хотя план 2026-12-14 фиксирует `mass_mode = total`; при массе 5 000 000 и `reference_mass = 1000` расход стал бы `2 050 000/ч` и корабль встал бы.
- `FuelMath.ComputeFlightBurn` возвращает дробный `EntropyRemainder` (‰ кванта), но `FuelTurnHandler` его не учитывает: при `receive` или массе дробная часть теряется.

## Решение (минимум хардкода)

1. **Данные в конструкторе:** ячейка топлива `101` в `bp_lab_n_193784f4` — масса `1` (при 5 000 000 даёт ≈48.5 тыс. ≤ 50 000); у свойства `fuel` — `mass_mode = total`, `reference_mass` не задан (0 = сухая масса корабля).
2. **Правило согласования (`FuelCapacityRules` в Core):** если у объекта есть свойство `fuel`, масса веществ `burn_substance` из состава не должна превышать эффективную ёмкость бака (`TankCapacity.Resolve`: свойство `tank`, иначе корпус/дефолт). Проверка в `CustomBlueprintEndpoint.ErrorsOf` (превью/сохранение) и в `GenesisComposition.Build` (по итоговому масштабированному составу). Ошибка: «Топливо в чертеже: X, ёмкость бака: Y — уменьшите ячейку топлива или увеличьте capacity».
3. **Генезис:** lab-состав больше не получает `StarterShipProtium` сверху (только legacy-путь без lab-чертежа); `Genesis` читает `Data/game_properties.json` через общий `PropertyCatalogFile` и передаёт каталог в `GenesisComposition.Build`.
4. **Расход от массы:** `FuelSettings` по умолчанию `mass_mode = total`, `reference_mass = 0`; при `0` `ShipFuelProfile` подставляет сухую массу корабля (сумму ячеек чертежа). На старте масса = сухая → `410/ч`; растёт от лишней массы/груза.
5. **Остаток деления в энтропию:** новый целочисленный накопитель `FuelEntropyRemainder` (‰ кванта) хранится в `world_entities.state["fuel.entropy"]`; при накоплении 1000‰ `FuelTurnHandler` переводит 1 квант `burn_substance` с корабля в `ENTROPY_SINK` в той же атомарной пачке `ConvertSubstanceAsync` (новый необязательный параметр `entropyDust`). Повтор того же хода не удваивает остаток.

## Файлы

- `src/Izotope.Core/Blueprints/FuelCapacityRules.cs` (новый), `src/Izotope.Infrastructure/Blueprints/PropertyCatalogFile.cs` (новый).
- `src/Izotope.Core/Simulation/FuelSettings.cs`, `FuelEntropyRemainder.cs` (новый).
- `src/Izotope.Core/Storage/ILedgerService.cs`.
- `src/Izotope.Infrastructure/Postgres/PostgresLedgerService.cs`.
- `src/Izotope.Server/Services/PropertyFileStore.cs`, `ShipFuelProfile.cs`, `ShipFuelProfileData.cs`.
- `src/Izotope.Server/Features/Blueprints/CustomBlueprintEndpoint.cs`.
- `src/Izotope.Server/Features/Turns/FuelTurnHandler.cs`.
- `src/Izotope.Genesis/GenesisComposition.cs`, `WorldGenerator.cs`, `Program.cs`.
- `src/Izotope.Server/Data/lab_blueprints.json`, `game_properties.json`.
- тесты: `FuelCapacityRulesTests.cs`, `FuelEntropyRemainderTests.cs`, дополнения `FuelMechanicTests.cs`, `GenesisBlueprintTests.cs`, `PostgresLedgerServiceConservationTests.cs`.

## Проверка

- `dotnet build`, `dotnet test`; UI-тесты не меняются, но прогнать `cd tests/ui && npm test`.
- Живой прогон: `Izotope.Genesis` на локальной БД с реальными Data (Conservation check PASS), сервер `/api/world/overview`, `/api/ship/fuel`, превью/сохранение чертежа в конструкторе.
- Запись в `AGENTS.md`, `Documents/AGENT_MEMORY.md`, `docs/ui_contract.md`, `docs/fuel_system.md`.
