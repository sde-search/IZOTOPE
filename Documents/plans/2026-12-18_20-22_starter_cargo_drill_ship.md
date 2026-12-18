# Стартовый груз и буровой корабль

Дата: 2026-12-18 20:22. Ветка `feature/cursor-postgres-ledger`. Мир test.

## Что
- `GenesisConfig.PlayerShipConfig.Cargo` (`playerShip.cargo` в `genesis_config.json`) — свободный груз стартовых кораблей игрока 1001 и агента 1002.
- Количество должно быть кратно `RecipeRegistry.GetExactBatch(ledger).BatchSize`: иначе Genesis уводит остаток в энтропию и груз не попадает на счёт.
- `GenesisComposition.Build` добавляет груз к составу корабля с `ControllerPlayerId != null` (игрок и агент).
- `GenesisSlotPopulator.Populate` вычитает груз из `MintToEntity`, чтобы в ячейки чертежа шла только установленная масса 5 000 000.
- `WorldGenerator.SpawnAgentShipOpposite` клонирует шаблон/чертёж/свойства стартового корабля и получает ту же целевую массу, что и корабль игрока.
- Груз в конфиге: 107×10, 110×10, 208×50, 206×100, 322×1000, 321×1000, 101×10, 301×1000, 315×2000 — минимум для чертежа `bp_lab_n_9da9fd0a` («T3 Буровой корабль»: 107/110/208/206/322/321/101/301 по 10, 315×20) с запасом до кратности партиям рецептов.

## Live
- Пересобрать тестовый мир, исправить свойства чертежа бурового корабля (добавить `mining.t1`/`mining.t2`), проверить трюм игрока и агента, построить корабль через `construction`.

## Проверки
- `dotnet build`, `dotnet test` (583), `tests/ui` (122).
- Live test `86a5d31`: `bp_lab_n_9da9fd0a` дополнен `mining.t1/t2`; мир пересобран (Genesis PASS); у игрока `33720` и агента `34061` груз в трюме; `construction` (exact 100) + `POST /api/admin/tick?count=1` → построены `34062` (игрок 1001) и `34063` (агент 1002), масса 100, свойства `cargo/speed/tank/fuel/mining.t1/t2/t3`.
