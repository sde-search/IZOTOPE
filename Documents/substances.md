> **Статус 2026-12-08.** Не очередь работ. Очередь: `Documents/plans/2026-12-08_19-39_constructors_then_laws.md`.

# Реестр веществ

Полный реестр 58 веществ, четыре яруса и рецепты — в `docs/substances.md`. Этот файл не дублирует список: иначе номера `LedgerId` расходятся с кодом и с реестром.

Послойное рождение мира (четыре эпохи, ещё не в коде) — в `Documents/plans/layered_genesis_plan.md`.

`[Устарело 2026-12-09]` Схема имён — латинский тировый префикс в самом имени вещества: `T0_Anchor` … `T3_EntropyShard`. `SubstanceNames.GetName` отдаёт имя с префиксом, `PrecursorName`/`CompoundName` — базовое без префикса, `TierOf` — ярус `0..3` или `-1`. Полная таблица — `docs/substances.md`.

`[Изменено 2026-12-09]` Дефолтные имена сброшены на `T{tier}_{slug}{NN}`: `T0_precursor00`…`T0_precursor07`, `T1_compound00`…`T1_compound11`, `T2_material00`…`T2_material15`, `T3_conglomerate00`…`T3_conglomerate21`. Префикс `T{n}_` фиксирован, хвост правится в `/material-lab.html` и хранится в `Data/substance_names.json`. API: `PUT`/`DELETE /api/dev/materials/{ledgerId}/name`. Полная таблица и правило валидации — `docs/substances.md`, план — `Documents/plans/2026-12-09_15-20_substance_names_editable.md`.
