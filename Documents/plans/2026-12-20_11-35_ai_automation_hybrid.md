# Автоматизация ИИ: механика `ai`, визуальный конструктор и Python-клиент

Дата: 2026-12-20 11:35. Выбор оператора: гибрид — серверная механика `ai` + визуальный конструктор программ + Python/MCP-клиент.

## Цель MVP

Дать игроку возможность на объекте со свойством `ai` (ключ `ai`) задать простую программу поведения и запустить её. Программа исполняется в часовом тике сервера, без пользовательского кода в тике. Пример: буровой корабль летит к заданным координатам и после прибытия работает свойством добычи, пока в трюме есть место.

## Модель данных

- `GameProperty.Automatable` (JSON `automatable`, bool, по умолчанию false) — признак «Доступно для ИИ» в конструкторе свойств. Хранится в `Data/game_properties.json` через `PropertyFileStore`, принимается `POST/PUT /api/dev/properties` и отдаётся в `GET /api/dev/properties`.
- Программа `AiProgram` (Core, `src/Izotope.Core/Mechanics/Ai/`): `name` (≤80), `repeat` (bool), `steps` (1..20).
  Шаги:
  - `fly_to` — `{type:"fly_to", x, y}`: лететь к координатам.
  - `mine` — `{type:"mine", property:"mining.tN"}`: работать, пока свойство добычи не отключено и в трюме есть место; при полном трюме — пауза с причиной `cargo_full`.
  - `wait` — `{type:"wait", hours: 1..720}`: ждать N ходов.
- Состояние `state["ai"]` (`AiStateJson`): программа, `enabled`, `stepIndex`, `waitTurns`, `status` (`idle/flying/mining/waiting/completed/blocked/paused`), `message`, `lastTickTurn`, `lastX`, `lastY`, `stuckTicks`.
- Валидация программы: максимум 20 шагов; `fly_to` — целые `long x/y`; `wait` — часы 1..720; `mine` — непустой `property` из разрешённых `^[a-z0-9_.-]{1,40}$`. При сохранении проверяется, что у сущности есть свойство с `Reader`, равным `property`, и оно помечено `Automatable`.

## Сервер

1. `SetCourseEffect(Entity, TargetX, TargetY, Speed)` (Core) + `SetCourseEffectHandler` (Infrastructure). `EffectContext.Navigation` (NavigationRepository?) заполняется в `MechanicTurnPhase` и `MechanicCommandEndpoint`. Обработчик: если у корабля уже есть активный курс или точка совпадает с текущей — no-op; иначе `SetCourseAsync`. Откат удаляет только созданный им курс.
2. `AiMechanic` (`src/Izotope.Server/Features/Mechanics/Ai/`):
   - ключ `ai`, `Title = "Искусственный интеллект"`, `IStatefulMechanic`, `IAsyncTurnMechanic`;
   - `CreateInitialState` — пустое состояние; `Parameters` — пустой список (свойство `ai` без параметров);
   - `OnTickAsync`: guard `lastTickTurn`, один переход/работу за тик; `fly_to` — пока не в точке, выдаёт `SetCourseEffect` и `SetStateEffect`; если координаты не меняются 2 тика — `blocked` с сообщением о топливе/скорости; по прибытии переходит к следующему шагу; `mine` — проверяет `Automatable` и свободное место в трюме (через `CargoCapacity`/`CargoLedger`/`TankCapacity`), держит шаг и статус `mining`, при полном трюме — `blocked:cargo_full`; `wait` — уменьшает счётчик часов; по концу программы `repeat` возвращает на шаг 0, иначе `completed`.
   - `Evaluate` — флаг (программа есть и включена).
   - `AiCargo` — расчёт свободного места в трюме для `mine` (Core-функции, без ссылок на другие `Features`).
3. API `AiEndpoints`:
   - `GET /api/mechanics/ai/status?entityId=...` (Bearer; свой корабль/сущность, 401/400/403/404/503) — `entityId`, `hasAiProperty`, `program`, `enabled`, `status`, `message`, `stepIndex`, `stepsTotal`, `currentStep`, `automatableProperties[{id,title,reader}]`, `availableActions[]`.
   - `PUT /api/mechanics/ai/program` (Bearer + `Idempotency-Key`; тело `{entityId?, program, enabled?}`) — валидация, запись `state["ai"]`, сброс `stepIndex` при изменении программы или `restart`; ответ статуса.
   - `POST /api/mechanics/ai/control` (Bearer + `Idempotency-Key`; тело `{entityId?, action: "pause"|"resume"|"restart"}`) — пауза/возобновление/перезапуск.
   - `DELETE /api/mechanics/ai/program?entityId=...` (Bearer + `Idempotency-Key`) — очистка программы.
   - `MapAiEndpoints()` в `Program.cs`.

## UI

- `/property-lab.html` + `property-lab.js`: чекбокс «Доступно для ИИ» (`#propAutomatable`), сохранение в `automatable`, отметка в списке свойств.
- Новая страница `/ai.html` + `ai.js` + `ai.css`: выбор сущности (`entityId`, по умолчанию корабль игрока или из `?entityId=`), статус, список автоматизируемых свойств, конструктор шагов (полёт к X/Y, добыча с выбором свойства, ожидание N ч), имя программы, `repeat`, `enabled`; кнопки «Сохранить и запустить», «Пауза», «Продолжить», «Перезапустить», «Очистить»; подсказка про отметку «Доступно для ИИ» в конструкторе свойств. Ключ и `Idempotency-Key` как в `construction.js`/`craft.js`.
- Ссылки «ИИ» в шапке `/map.html`, `/index.html`, `/constructors.html`; в карточке выбранной цели на карте — ссылка на `/ai.html?entityId=...`.

## Python/MCP-клиент

- `mcp/izotope_client.py`: методы `ai_status`, `ai_set_program`, `ai_control`, `ai_clear_program` (с `idempotent=True` у мутаций).
- `mcp/server.py`: инструменты `izotope_ai_status`, `izotope_ai_set_program`, `izotope_ai_control`, `izotope_ai_clear_program`; тесты `mcp/tests/`.
- Документация: `mcp/README.md`, `mcp/AGENT_PLAYBOOK.md`, `AGENTS.md`, `Documents/AGENT_MEMORY.md`.

## Тесты

- Core: `AiProgramTests` (валидация, round-trip JSON, шаги), `SetCourseEffect`/модель.
- Server/Infrastructure: `AiMechanicTests` (полёт, прибытие, добыча/полный трюк, пауза/повтор, guard хода), `AiEndpointTests` (доступ, валидация, сохранение/управление), `PropertyFileStore`/`GameProperty` automatable, архитектурные тесты зелёные.
- UI: `property-lab.test.js` (чекбокс сохраняется), `ai.test.js` (загрузка статуса, добавление шагов, сохранение PUT, управление).
- Python: unittest для новых инструментов/методов.
- Проверки: `dotnet build`, `dotnet test`, `cd tests/ui && npm test`, `python3 -m unittest discover -s mcp/tests -v`.
