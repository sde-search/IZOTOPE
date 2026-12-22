# Автоматизация ИИ (механика `ai`)

`[Добавлено 2026-12-20]` Гибридная система: серверная детерминированная механика `ai`, визуальный конструктор программ и Python/MCP-клиент. Пользовательский код (Python/Lua/JS) в тике не исполняется: программа — это данные в `world_entities.state["ai"]`.

## Свойства и флаг `Automatable`

- Свойство с ключом `ai` («Искусственный интеллект») ставится на чертёж/объект. Без него программа не сохраняется и не исполняется.
- У свойства в `/property-lab.html` есть галочка «Доступно для ИИ» (`automatable`, bool в `Data/game_properties.json`). Только свойства с этим флагом можно указывать в шагах `mine`. Сейчас разрешены ключи `mining.*` (например `mining.t1`).
- API свойств: `GET /api/dev/properties` отдаёт `automatable`; `POST/PUT /api/dev/properties` принимает `automatable`.

## Программа

JSON-программа (`AiProgram`): `name` (≤ 80 символов), `repeat` (bool), `steps` (1..20).

| Шаг | Поля | Поведение |
| :--- | :--- | :--- |
| `fly_to` | `glyph` (строка, координатный или объектный стабильный глиф `⟨...⟩`) | Требует у сущности свойства скорости (`ISpeedLaw`, обычно `speed`); без него — `blocked` «Нет свойства speed». Координатный глиф декодируется в точку (`GlyphCodec.TryDecode`). Объектный глиф (`TryDecodeEntity`) при сохранении программы резолвится в сущность с проверкой тумана войны и фиксируется в `resolvedGlyph` (координатная точка на момент команды; скрытая/несуществующая цель → `400`); курс идёт в эту точку и не следует за планетой. Старая программа без `resolvedGlyph` фиксирует точку на первом тике и сохраняет её. Курс задаётся через `SetCourseEffect` для `entityId`; ждёт прибытия в сектор. Нераспознанный глиф — `blocked`. Если позиция не меняется 2 тика — статус `blocked` («проверьте топливо и скорость»). |
| `mine` | `property` (`mining.tN`) | Требует свойство с этим `reader` и `automatable = true`. Если у канала нет `selectedSubstance`, шаг выбирает первое допустимое вещество свойства (иначе первое из белого списка тира) и включает канал. При полном трюме (`cargo` присутствует) — `blocked` с сообщением `cargo_full`. Добычу выполняет существующая механика `mining.tN` (на этом или следующем тике). |
| `wait` | `hours` (1..720) | Ждёт N часовых тиков, затем переходит к следующему шагу. |

Состояние `state["ai"]`: `program`, `enabled`, `stepIndex`, `waitTurns`, `status` (`idle/flying/mining/waiting/completed/blocked/paused`), `message`, `lastTickTurn`, `lastPositionGlyph`, `stuckTicks`. Старые состояния с `lastX/lastY` читаются без ошибок (позиция считается пустой).
Старые программы и состояния со шагом `fly_to {x, y}` при чтении (статус, тик, `PUT`) конвертируются в стабильный глиф через `GlyphCodec.EncodeStable(x, y)`; в JSON обратно пишется только `glyph`, поля `x/y` не сохраняются (Issue #8). Повторная обработка одного и того же хода исключена `lastTickTurn`. При `repeat = true` после последнего шага программа возвращается к шагу 0; иначе статус `completed`. Пауза — `paused`, возобновление — с текущего шага, перезапуск — с шага 0.

## API (Bearer)

- `GET /api/mechanics/ai/status?entityId=...` — статус, программа, текущий шаг, `automatableProperties[{id,title,reader}]`, `availableActions`.
- `PUT /api/mechanics/ai/program` (+ `Idempotency-Key`) — тело `{entityId?, program, enabled?}`; валидирует программу, читаемость глифа `fly_to` (`400 «Глиф не читается»`; координатный или объектный), наличие свойства скорости для `fly_to` (`400`) и автоматизируемость `mine`, резолвит объектные глифы `fly_to` в `resolvedGlyph` с проверкой тумана войны (`400`, если цель скрыта); повторное сохранение программы с тем же `glyph` сохраняет уже зафиксированный `resolvedGlyph` (точка не «съезжает» при переключении «Включена»), сбрасывает шаг на 0.
- `POST /api/mechanics/ai/control` (+ `Idempotency-Key`) — тело `{entityId?, action: "pause"|"resume"|"restart"}`.
- `DELETE /api/mechanics/ai/program?entityId=...` (+ `Idempotency-Key`) — очищает программу.

Доступ: свой корабль игрока или сущность с `controller_player_id == player_id` (иначе `403`); ошибки `400/401/403/404/503` в общем стиле.

## API объектов и добычи (`[Добавлено 2026-12-20]`)

- `GET /api/mechanics/objects` (Bearer) — свои сущности: корабль игрока и все с `controller_player_id == player_id`. Поля: `id` строкой, `name`, `displayName`, `templateName`, `blueprintId`, `glyph` (стабильный объектный глиф сущности вместо сырых `x/y`), `isShip`, `hasAi`, `hasMining`, `hasCargo`, `mechanics[]` (нормализованные ключи свойств). Используется `/ai.html` (фильтр `hasAi`) и картой (список «Мои объекты»).
- `PUT /api/mechanics/mining/settings` (Bearer + `Idempotency-Key`, `{entityId?, enabled?, substance?, key?}`) — выключает/включает добычу экземпляра у всех его свойств `mining.t1/t2/t3` и/или выбирает добываемое вещество (`substance` — LedgerId числом или строкой; `null`/`""` — сбросить выбор **только у канала `key`**). Сброс без `key` — `400`. В теле нужен хотя бы один из `enabled`/`substance`. 1 майнер = 1 вещество своего тира: `mining.t1` — `101..112`, `mining.t2` — `201..215` (шлак `216` запрещён), `mining.t3` — `301..322`. Отдельно ошибки валидации: `400`, если `substance` не из реестра 58, не яруса 1–3, это шлак `216`/недопустимое для тира вещество или у сущности нет свойства нужного тира `mining.tN`. Выбор хранится в `world_entities.state["mining.tN"].selectedSubstance`, состояние пишется атомарно (`WorldRepository.UpdateMechanicStatesAsync`), сохраняя `lastTickTurn`/`progress`/`enabled`. При `enabled=false` `MiningMechanicBase.OnTickAsync` не переносит вещество и не двигает прогресс (часы простоя не догоняются), а `GET /api/mechanics/mining/status` отдаёт `enabled:false` и причину `disabled` в `blockedReasons`. Ошибки: 400 (нет `Idempotency-Key`, нет ни `enabled`, ни `substance`, нет свойств mining, ошибки валидации тира/шлака/`substance`), 401, 403 (чужая сущность), 404, 503. Старый параметр свойства `substance_pick` оставлен для совместимости схемы и на выбор не влияет.
- `GET /api/mechanics/mining/status?entityId=` отдаёт по каждому каналу: `selectedSubstance`/`selectedSubstanceName`, `allowedSubstances[{ledgerId,name}]`, `effectiveRateMilliPerHour` (фактическая ставка в 0.001 кванта/ч; `0` при простое), `nominalRatePerHour`, `effectiveNumeratorPerHour`, `target` с `glyph` (стабильный глиф сектора вместо `x/y`) и причины `no_substance`, `target_no_substance`, `out_of_range` и др. Если выбранного вещества нет — канал не добывает (`no_substance`). Цель — ближайшая разрешённая с положительным балансом выбранного вещества (сортировка `d², id`), радиус действует на все разрешённые цели; пустая цель удаляется только если у неё нет свойств, детей и она не чужая постройка.
- `GET /api/ship/cargo?entityId=...` и `GET /api/ship/fuel?entityId=...` (Bearer) — трюм и топливо указанной своей сущности; без параметра — корабль игрока. Проверка владения: 400/403/404.

## Интерфейс

`[Изменено 2026-12-20]` См. план `Documents/plans/2026-12-20_12-51_object_panel_and_ai_objects.md`.

- `/ai.html` — выбор сущности, статус, список автоматизируемых свойств, редактор шагов (полёт к глифу, добыча, ожидание), имя/повтор/включение, кнопки «Сохранить и запустить», «Пауза», «Продолжить», «Перезапустить», «Очистить программу». Список объектов показывает глиф сектора.
- Секция «Мои объекты с ИИ» (`#aiObjects`) загружает `GET /api/mechanics/objects` и показывает только объекты с `hasAi: true`; клик по объекту подставляет его `id` и загружает статус/программу. Пустой список — «Нет объектов со свойством ИИ.», ошибка загрузки не ломает страницу.
- Режим встраивания `/ai.html?entityId=...&embed=1` добавляет `body.ai-embed` и скрывает шапку страницы (используется панелью объекта на карте).
- Ссылки «ИИ» добавлены на карту, мостик и страницу конструкторов; из карточки выбранной цели на карте открывается `/ai.html?entityId=...`.
- Панель объекта на `/map.html` (`object-panel.js|css`): в HUD список «Мои объекты» (`#myObjectsSelect`), в карточке выбранной цели кнопка «Настройки объекта» (для своего объекта; для чужого — «Обзор объекта»). Вкладки: «Обзор» (`GET /api/world/entity/{id}`), «ИИ» (iframe `/ai.html?entityId=...&embed=1`), «Добыча» (`GET /api/mechanics/mining/status?entityId=`, выбор вещества по тиру свойства и переключатель `PUT /api/mechanics/mining/settings` с `Idempotency-Key`, номинал и фактическая ставка «сейчас», причины блокировки), «Трюм-Топливо» (`GET /api/ship/cargo|fuel?entityId=`). Доступ к настройкам — только у своих объектов (`controller_player_id`), для чужих вкладки показывают «объект не ваш».

## Python/MCP-клиент

В `mcp/` (32 инструмента) добавлены: `izotope_ai_status`, `izotope_ai_set_program`, `izotope_ai_control`, `izotope_ai_clear_program`. В `mcp/izotope_client.py` — методы `ai_status`, `ai_set_program`, `ai_control`, `ai_clear_program`; мутации отправляют `Idempotency-Key`.

Пример программы бурового бота:

```json
{
  "name": "Буровой бот",
  "repeat": false,
  "steps": [
    {"type": "fly_to", "glyph": "⟨...⟩"},
    {"type": "mine", "property": "mining.t1"}
  ]
}
```

## Ограничения MVP

- В шаге `mine` поддержаны только свойства `mining.*`; стройка, крафт и другие команды в программы пока не входят.
- `AiMechanic` не создаёт и не тратит вещество напрямую: полёт и добыча идут через существующие законы/эффекты. Полный трюм и отсутствие движения останавливают шаг с причиной.
