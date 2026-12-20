# Панель объекта на карте и список объектов с ИИ

Дата: 2026-12-20 12:51.

## Задача
Игрок строит буровой автомат (свойства `speed`, `ai`, `mining.tN`, `cargo`, топливо) и хочет
управлять построенными объектами из их меню. Сейчас `/ai.html` — отдельная страница, привязанная
к `entityId` (по умолчанию корабль игрока), а на карте есть только ссылка «ИИ» в карточке выбранной
точки. Списка своих объектов и настроек экземпляра нет.

## Решение
1. **API своих объектов:** `GET /api/mechanics/objects` (Bearer) — корабль игрока и все сущности с
   `controller_player_id == player_id`: `id`, `name`, `displayName`, `templateName`, `blueprintId`,
   `x`, `y`, `isShip`, `hasAi`, `hasMining`, `hasCargo`, `mechanics[]`.
   Метод `WorldRepository.GetOwnedEntitiesAsync(playerId, shipId, ct)`.
2. **Настройка добычи экземпляра:** `MiningState.Enabled` (по умолчанию `true`, в JSON пишется
   только `enabled:false`), `MiningMechanicBase` не добывает при `enabled=false`, статус отдаёт
   `enabled` у канала. `PUT /api/mechanics/mining/settings` (`Idempotency-Key`, Bearer):
   `{entityId?, enabled}` — меняет флаг у всех свойств `mining.tN` сущности (владелец),
   ответ `{entityId, enabled, keys[]}`. Ошибки 400/401/403/404/503.
3. **Трюм/топливо для объекта:** `GET /api/ship/cargo?entityId=` и `GET /api/ship/fuel?entityId=`
   (Bearer, проверка владельца, без параметра — корабль игрока как раньше).
4. **UI карты:** список «Мои объекты» в HUD (`#myObjectsSelect`) и кнопка «Настройки объекта» в
   карточке выбора. Панель `#objectPanel` (`wwwroot/object-panel.js|css`) с вкладками
   «Обзор / ИИ / Добыча / Трюм-Топливо»:
   - Обзор — `GET /api/world/entity/{id}` (имя, тип, координаты, масса, чертёж, состав);
   - ИИ — встроенный `iframe /ai.html?entityId=...&embed=1` (для своего объекта);
   - Добыча — `GET /api/mechanics/mining/status?entityId=`, каналы/цель/прогресс/причины и
     переключатель включения (`PUT /api/mechanics/mining/settings`);
   - Трюм-Топливо — `GET /api/ship/cargo|fuel?entityId=`.
   Доступ к вкладкам своего объекта; для чужого — подсказка «объект не ваш».
5. **Страница ИИ:** секция «Мои объекты с ИИ» (`#aiObjects`) — `GET /api/mechanics/objects`,
   фильтр `hasAi`, выбор мышью загружает статус/программу выбранного объекта. Режим `embed=1`
   скрывает шапку страницы для встраивания в панель.
6. **Тесты:** Core/Server — `MiningState` enabled, отказ тика при выключенной добыче, PUT
   settings, список объектов, `entityId` в cargo/fuel; UI — список объектов ИИ и выбор,
   панель объекта на карте (обзор, ИИ iframe, добыча/тумблер, трюм/топливо, Idempotency-Key).
7. **Документация:** `docs/ai_automation.md`, `docs/mining` (если есть; иначе `AGENTS.md`),
   `AGENTS.md`, `Documents/AGENT_MEMORY.md`; этот план.

`Data/*.json` не коммитить.

## Статус: выполнено
Серверная и UI-часть реализованы, проверки: `dotnet build` — 0 ошибок, `dotnet test` — 720/720,
`cd tests/ui && npm test` — 148/148. Документация: `docs/ai_automation.md` §Интерфейс, `AGENTS.md`,
`Documents/AGENT_MEMORY.md`. `src/Izotope.Server/Data/*.json` не затронуты коммитом.
