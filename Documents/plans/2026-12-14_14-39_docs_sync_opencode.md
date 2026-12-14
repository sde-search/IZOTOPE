# Сверка документов с моделью OpenCode

**Дата и время:** 2026-12-14 14:39  
**Ветка:** `feature/cursor-trait-axis-names`

Код уже живёт по каналам. Документы верхнего уровня описывают и старую, и новую схему рядом, без пометки. Этот шаг только выравнивает тексты. Код механик не меняется.

Сверено с кодом:

- `GameProperty` — `Substances`, свободный `Reader`, `Parameters`. `PropertyCatalog.Examples`, не `BuiltIn`.
- Ячейка кормит свойство при доле ≥ 1% (`SubstanceComposition.MinimumSharePermille = 10`).
- Живые ключи: `speed`, `cargo`, `tank`, `fuel`, `fuel.economy`, `aging`, `construction`. Ключа `scanner` в `IMechanic` нет.
- `ShipStatsProvider` считает скорость по свойству `speed`, иначе старый путь.
- `POST /api/blueprints/install` пишет только `blueprintId` и `applied: false`.
- `ITurnPhase` регистрируется и не вызывается. Тик механик — `MechanicTurnPhase`.
- Оси — `docs/trait_axes.md`: легаси, плоские лабораторные ячейки их не читают.
