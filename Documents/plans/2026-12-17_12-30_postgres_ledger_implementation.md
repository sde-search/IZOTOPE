# Реализация Postgres-леджера на ветке feature/cursor-postgres-ledger

Дата: 2026-12-17. Спека — `docs/postgres_ledger.md`.

## План

1. Схема: `ledger_accounts` и `ledger_transfers` в `SchemaInitializer` (суммы `NUMERIC(39,0)`, CHECK >= 0 / amount > 0). Балансы не пишутся в `world_entities`.
2. `PostgresLedgerService : ILedgerService` в `Izotope.Infrastructure/Postgres/`, повторяет контракт `TigerBeetleLedgerService`: счета, пачки, переводы, чтение posted/балансов, конвертация через vault/mint.
3. Атомарность пачки: одна SQL-транзакция, блокировка счетов по `account_id`, идемпотентность по `transfer_id` (нет — применить, все есть — успех без прибавки, часть — ошибка), несистемный дебет только при `credits - debits >= amount`.
4. Перевод всех зависимостей с `TigerBeetleLedgerService` на `ILedgerService` (DI сервера, генезис, механики, эндпоинты, `EffectContext`, `WorldView`, топливо/скорость).
5. Интеграционные тесты `PostgresLedgerServiceTests` на локальном PostgreSQL в изолированной схеме.
6. Проверка: `dotnet build`, `dotnet test`, живой генезис без TigerBeetle (`Conservation check: PASS`), сервер без TigerBeetle (`/api/world/overview`: `isBalanced: true`).
7. Снятие пакета `tigerbeetle`, удаление `TigerBeetleLedgerService`, удаление сервиса TigerBeetle из `docker-compose`, обновление скриптов и ярлыков рабочего стола.
