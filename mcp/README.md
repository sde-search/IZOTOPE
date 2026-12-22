# IZOTOPE MCP Server

Лёгкий MCP-сервер (протокол **MCP 2024-11-05**, JSON-RPC 2.0 over stdio) на стандартной библиотеке Python 3 (без внешних зависимостей), позволяющий AI-агенту (OpenCode, Cursor, Claude Desktop и др.) играть в **IZOTOPE** на равных с живым игроком — через собственный постоянный ключ и собственный корабль.

Подробные правила игры для агента — в **`mcp/AGENT_PLAYBOOK.md`**.

`[Изменено 2026-12-20]` Всего в сервере **33 инструмента**: 26 игровых (включая 4 инструмента автоматизации ИИ `izotope_ai_*`) и 7 инструментов конструктора `izotope_lab_*`. Инструменты конструктора ходят на `IZOTOPE_CONSTRUCTORS_URL` (по умолчанию `http://127.0.0.1:5180`), игровые — на `IZOTOPE_BASE_URL` (по умолчанию `http://127.0.0.1:7777`). В OpenCode по умолчанию заданы **test-игра `http://192.168.1.105:7778`** и **test-конструктор `http://192.168.1.105:5181`**; prod 7777/5180 OpenCode не использует. Второго MCP-процесса нет. Спека — `Documents/plans/2026-12-17_12-42_mcp_constructor_for_small_llm.md`, автоматизация ИИ — `Documents/plans/2026-12-20_11-35_ai_automation_hybrid.md`.

## Инструменты игрока (26) — `[Изменено 2026-12-20]`

Скорость, бак и расход читаются из свойств. Шлак — отход, не материал. Стройка тратит трюм и вызывает ту же раскладку ячеек, что и рождение мира.

| Инструмент | Что делает | Эндпоинт |
| :--- | :--- | :--- |
| `izotope_whoami` | Профиль игрока-агента и ID его корабля | `GET /api/auth/me` |
| `izotope_clock` | Текущий ход и обратный отсчёт до часового тика | `GET /api/turns/clock` |
| `izotope_ship_status` | Стабильный глиф сектора, статус полёта, цель/азимут, дистанция | `GET /api/glyphs/self` |
| `izotope_fuel` | Протий (101), шлак (216) как отход, расход и сбор в час | `GET /api/ship/fuel` |
| `izotope_fuel_pump` | Перекачать Protium (101) между трюмом и баком (`direction`, `amount`), нужен `Idempotency-Key` | `POST /api/mechanics/tank/execute` |
| `izotope_events` | Постоянный журнал событий из БД (с датой и временем) | `GET /api/events` |
| `izotope_antenna_status` | Режим антенны, `online`, ход окончания перестройки | `GET /api/antenna/status` |
| `izotope_set_antenna` | Переключить режим антенны (`silence`..`radar-active`) | `POST /api/antenna/mode` |
| `izotope_scan` | Просканировать космос, зафиксировать исследованные глифы | `GET /api/scan` |
| `izotope_send_pulse` | Запустить физический импульс сканера (круг `0..360°` или направленный луч); отражённое эхо приходит в `izotope_events` | `POST /api/scan/pulse` |
| `izotope_send_chat` | Отправить физическое сообщение в чат в заданный сектор `0..360°` | `POST /api/scan/chat` |
| `izotope_set_course` | Проложить курс к целевому глифу | `POST /api/glyphs/course` |
| `izotope_set_heading` | Проложить курс по азимуту `0..359°` на `1..720` ч | `POST /api/glyphs/heading` |
| `izotope_dev_tick` | `[DEV-ONLY]` Прокрутить `1..24` ч (только с разрешения) | `POST /api/admin/tick` |
| `izotope_blueprints_catalog` | Встроенные и лабораторные чертежи, категория и роли | `GET /api/blueprints` |
| `izotope_ship_blueprint` | Ячейки корабля и ТТХ. `maxSpeed` из свойства `speed` | `GET /api/ship/blueprint` |
| `izotope_cargo` | Трюм: вместимость, занято, строки веществ | `GET /api/ship/cargo` |
| `izotope_mechanics` | Ключи, параметры и команды механик | `GET /api/mechanics` |
| `izotope_construction_plan` | Минимум чертежа и хватает ли веществ | `GET /api/mechanics/construction/plan` |
| `izotope_construction_status` | Очередь заказов | `GET /api/mechanics/construction/status` |
| `izotope_entity` | Карточка сущности: чертёж и состав | `GET /api/world/entity/{id}` |
| `izotope_execute_mechanic` | Команда механики (`construction`, `cargo`, …), нужен `Idempotency-Key` | `POST /api/mechanics/{key}/execute` |
| `izotope_ai_status` | Статус программы ИИ на объекте и список автоматизируемых свойств | `GET /api/mechanics/ai/status` |
| `izotope_ai_set_program` | Сохранить/запустить программу ИИ (`fly_to`, `mine`, `wait`), нужен `Idempotency-Key` | `PUT /api/mechanics/ai/program` |
| `izotope_ai_control` | `pause` / `resume` / `restart` программы ИИ, нужен `Idempotency-Key` | `POST /api/mechanics/ai/control` |
| `izotope_ai_clear_program` | Очистить программу ИИ, нужен `Idempotency-Key` | `DELETE /api/mechanics/ai/program` |

### Автоматизация ИИ (`izotope_ai_*`) — `[Добавлено 2026-12-20]`

Механика `ai` исполняет программу на часовом тике. У объекта должно быть свойство с `reader: "ai"`, а свойства, которые вызывает шаг `mine`, должны быть отмечены «Доступно для ИИ» (`automatable`) в конструкторе свойств. Шаги: `{type:"fly_to", glyph:"⟨...⟩"}` (стабильный глиф сектора), `{type:"mine", property:"mining.t1"}` (ключ свойства), `{type:"wait", hours:N}` (1..720). Программа: `name` ≤ 80, `repeat` bool, 1..20 шагов. `Idempotency-Key` для мутаций генерирует Python.

Пример программы бурового бота:

```json
{
  "name": "Буровой бот",
  "repeat": true,
  "steps": [
    {"type": "fly_to", "glyph": "⟨...⟩"},
    {"type": "mine", "property": "mining.t1"}
  ],
  "enabled": true
}
```

Вызов инструмента: `izotope_ai_set_program(name="Буровой бот", repeat=true, steps=[{type:"fly_to",glyph:"⟨...⟩"},{type:"mine",property:"mining.t1"}], enabled=true)`. Затем `izotope_ai_status` показывает `status`, `stepIndex`, `currentStep` и `automatableProperties`.

## Инструменты конструктора (7) — `[Добавлено 2026-12-17]`

Конструктор — порт **`5180`** (`Izotope.Constructors`), база `IZOTOPE_CONSTRUCTORS_URL` (по умолчанию `http://127.0.0.1:5180`). Запись идёт в файлы `src/Izotope.Server/Data/` (`game_properties.json`, `lab_blueprints.json`). `Idempotency-Key` (uuid4) генерирует Python, модель его не передаёт. Закон механики — по-прежнему только класс `IMechanic` в коде: конструктор его не создаёт. Инструментов записи рецептов, осей, имён веществ и `POST /api/blueprints/install` нет.

| Инструмент | Что делает | Эндпоинт конструктора |
| :--- | :--- | :--- |
| `izotope_lab_mechanics` | Живые ключи механик (только классы `IMechanic`). Нет ключа — стоп, нужен код | `GET /api/dev/mechanics` |
| `izotope_lab_materials` | Реестр 58 веществ: `ledgerId`, имена, ярусы, рецепты (только чтение) | `GET /api/dev/materials` |
| `izotope_lab_properties` | Сохранённые карточки свойств | `GET /api/dev/properties` |
| `izotope_lab_blueprints` | Лабораторные чертежи: id, имя, категория, роли | `GET /api/dev/blueprints` |
| `izotope_lab_preview_blueprint` | Предпросмотр чертежа: масса, доли, покрытие свойств. Файл не пишется | `POST /api/dev/blueprints/preview` |
| `izotope_lab_save_property` | Сохранить свойство. `reader` пустой (черновик) или из `izotope_lab_mechanics`, иначе отказ «нужен код» без записи; `substances` — целые `LedgerId` из реестра 58 | `POST /api/dev/properties` (без `id`), `PUT /api/dev/properties/{id}` (с `id`) |
| `izotope_lab_save_blueprint` | Сохранить чертёж: сначала превью с новым ключом, затем проверка покрытия `sharePermille >= 10` (≥ 1%), и только потом запись. Непокрытый чертёж не сохраняется | `PUT /api/dev/blueprints` |

Вход: у `izotope_lab_preview_blueprint` и `izotope_lab_save_blueprint` — `blueprint_id?`, `name` (обязателен для сохранения), `category?` (`Ship`, `Hull`, `Engine`, `Scanner`, `Tank`, `LifeSupport`, `Utility`, `Custom`, `Star`, `Planet`, `Base`), `nodes` (`[{id, label, ledger_id, mass, random_mass?, random_substance?}]`: `mass` строкой цифр, `"0"` допустим с `random_mass`; `random_substance` — `{rule: choice|weighted, options: [{ledger_id, weight}]}` — случайный выбор вещества по тирам, например «или T2 A, или T3 B», независимо от массы), `property_ids` (`[id свойств]`), `roles?` (`[player_start, builder, base]`). У `izotope_lab_save_property` — `id?` (есть — обновление `PUT`, нет — создание `POST`), `title`, `reader?`, `description?`, `params?`, `substances` (целые `LedgerId`). Все схемы замкнутые (`additionalProperties: false`).

## Когда менять mcp/

`mcp/` — часть контракта с агентом. Если в том же шаге меняется API `/api/dev/*` или игровой маршрут, которым пользуется инструмент из таблиц выше, то в **том же коммите** обновляются клиент (`mcp/izotope_client.py`/`constructor_client.py`), схема инструмента в `mcp/server.py`, тесты `mcp/tests/` и документация (`mcp/README.md`, `mcp/AGENT_PLAYBOOK.md`). После правок обязательно `python3 -m unittest discover -s mcp/tests -v`. Коммит и пуш идут в оба remote (`origin` GitHub и `local` Gitea) в ветку `feature/cursor-postgres-ledger`, не в `main`. `Data/*.json` по-прежнему не коммитятся без указания оператора. Второго MCP-процесса нет; lab → test `5181`, игра → test `7778`.

## Постоянный ключ и вечные логи

- **Ключ агента:** хранится локально в `../.agent_api_key` (в `.gitignore`, в git не попадает) и автоматически привязывается к игроку `AI-Agent` (`id = 1002`) при каждой генерации мира (`Izotope.Genesis`). Приоритет выбора ключа: `IZOTOPE_API_KEY` → `../.agent_api_key` → `/api/auth/dev-key` → `../.api_key`.
- **Постоянный аудит-лог:** каждое действие через MCP дописывается в `mcp/logs/agent_actions.jsonl` (в `.gitignore`) с UTC-временем, аргументами и ответом. Лог не стирается ни при рестарте сервера, ни при перегенерации галактики.

## Подключение в OpenCode (`opencode.jsonc`)

```jsonc
{
  "mcp": {
    "izotope": {
      "type": "local",
      "command": ["python3", "/home/pppo/SYNC/SYNC/IZOTOPE/mcp/server.py"],
      "environment": {
        "IZOTOPE_BASE_URL": "http://192.168.1.105:7778",
        "IZOTOPE_CONSTRUCTORS_URL": "http://192.168.1.105:5181"
      }
    }
  }
}
```

OpenCode по умолчанию работает с **test**: игра `http://192.168.1.105:7778`, конструктор `http://192.168.1.105:5181`. Ключ берётся цепочкой `IZOTOPE_API_KEY` → `.agent_api_key` в корне клона → `GET /api/auth/dev-key` на этом `IZOTOPE_BASE_URL` (секреты в git не кладутся; чужой `/opt/izotope/test/.agent_api_key` с другой машины не читается). Lab-инструменты ключ не требуют. Дефолты в `izotope_client.py`/`constructor_client.py` (`7777`/`5180`) не меняются. Локальный `dotnet run` игры слушает `http://localhost:5174`: для него задай `IZOTOPE_BASE_URL`. Игровые инструменты на порт конструктора не переключаются.
