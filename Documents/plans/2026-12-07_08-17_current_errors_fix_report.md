# Отчёт: исправление текущих ошибок

**Дата и время:** 2026-12-07 08:17  
**План:** `Documents/plans/2026-12-07_08-02_current_errors_fix_plan.md`  
**Ветка:** `feature/cursor-glyphs-radar`

## Что сделано

- `POST /api/glyphs/course` и `POST /api/glyphs/heading` пишут скорость из `ShipStatsProvider.MaxSpeed` (не меньше 1). Пустые слоты `{}` по-прежнему дают фолбэк 42.
- `TurnProcessor` читает и пишет `turn_phase_log`. Если у текущего хода записана только часть фаз, следующий тик доигрывает оставшиеся и не увеличивает номер хода. Пустой журнал ход не переигрывает. Фазы TigerBeetle остаются на `DeterministicTransferId`.
- `GET /api/icon/{id}` для сущности мира рисует детерминированную 32×32 иконку по шаблону (`EntityIconRecipe`). Отрицательные id по-прежнему вещества.
- На `/map.html` при приближении звёзды и планеты берутся как `ImageBitmap` с `/api/icon/{id}`; если PNG ещё нет, остаётся круг. В сайдбаре и тултипе контакта стоит мини-иконка. Тепловой слой и лучи сканера не менялись. Шапка `index.html` уже содержала `/api/icon/-1001`.
- Снят комментарий `[STUB]` про топливо в `SignalWaveTickHandler`. Формула топлива не дублировалась.

## Документы

Дополнены `AGENTS.md`, `Documents/tech_doc.md`, `Documents/fuel_system.md`, `docs/fault_tolerance.md`. Исторические планы этапов не переписывались.

## Хвост, не в этом заходе

- `Radar:passiveRadius = 15_000` не берётся из `ScannerSpec`.
- Спавн стартового корабля у планеты всё ещё помечен `[STUB]`.
- Сбор короны не зависит от расстояния до звезды.

## Проверка

- `dotnet build`: 0 ошибок, 0 предупреждений.
- `dotnet test`: 125 / 125.
- Живой прогон: контейнеры PostgreSQL и TigerBeetle были запущены. Повторный генезис на старом леджере дал `Conservation check: FAIL` (шлак уже был начислен, переводы пропущены). Файл `izotope.tigerbeetle` сброшен, генезис повторён: `Conservation check: PASS`.
- `GET /api/world/overview`: `isWorldGenerated: true`, `isBalanced: true`, корабль `(-1807093, 861589)`, счётчики звёзд и планет непусты.
- `GET /api/icon/1000`: PNG 32×32. Сервер после проверки остановлен.
