> **Статус 2026-12-08.** История решения, не текущая очередь.
> Живой план: `Documents/plans/2026-12-08_19-39_constructors_then_laws.md`.
> Объект — экземпляр чертежа. Механика — закон по метке свойства, не класс корабля или планеты.

# План повышения отказоустойчивости IZOTOPE (сеть, транзакции, питание)

**Дата:** 2026-12-05 11:45

## Цель
Устранить уязвимости при обрыве интернета во время мутирующего запроса, гонке повторных запросов и внезапной/штатной перезагрузке сервера во время часовых тиков.

## Изменяемые и создаваемые файлы
1. `src/Izotope.Core/Constants/DeterministicTransferId.cs` *(новый)* — детерминированный генератор 128-битных `TransferId` из ключа идемпотентности и параметров часового тика (SHA-256 → `UInt128`, без `0` и `MaxValue`).
2. `src/Izotope.Infrastructure/TigerBeetle/TigerBeetleLedgerService.cs` — поддержка опционального `idempotencyKey` в `ConvertSubstanceAsync`.
3. `src/Izotope.Infrastructure/Postgres/SchemaInitializer.cs` — добавление `idempotency_keys.status` и `world_state.next_tick_utc`.
4. `src/Izotope.Infrastructure/Postgres/IdempotencyRepository.cs` — атомарное бронирование (`TryReserveAsync` со снятием зависших >5 мин `processing`), завершение (`CompleteAsync`) и освобождение при 5xx (`ReleaseAsync`).
5. `src/Izotope.Server/Middleware/IdempotencyMiddleware.cs` — защита от гонки параллельных повторов (`409 Conflict` + `Retry-After: 1`) и сохранение результата с `CancellationToken.None`, чтобы обрыв клиента не ломал запись ключа.
6. `src/Izotope.Server/Features/Scan/SignalEndpoint.cs` — передача детерминированного ключа идемпотентности в `ConvertSubstanceAsync`.
7. `src/Izotope.Infrastructure/Postgres/TurnStateRepository.cs` — сохранение и чтение `next_tick_utc`.
8. `src/Izotope.Server/Features/Turns/FuelTurnHandler.cs` и `IdleFuelHarvestPhase.cs` — детерминированные `TransferId` по `(turn, phase, shipId)` для списания и сбора топлива.
9. `src/Izotope.Server/Features/Turns/HourlyTurnService.cs` — восстановление расписания тиков из `world_state.next_tick_utc` после рестарта и завершение начатого тика с `CancellationToken.None` при `SIGTERM`.
10. `docker-compose.yml` — добавление `stop_grace_period: 30s` для `postgres` и `tigerbeetle`.
11. `tests/Izotope.Core.Tests/DeterministicTransferIdTests.cs` *(новый)* — юнит-тесты генератора `TransferId`.
12. `docs/fault_tolerance.md` *(новый)*, `README.md`, `AGENTS.md` — итоговый отчёт по отказоустойчивости и актуализация документации.
