# Ручные имена веществ вместо словаря

**Дата:** 2026-12-09 15:20
**Ветка:** `feature/cursor-authoring-architecture-docs`
**Основание:** прямое указание пользователя. Схема, рецепты и законы не меняются — меняются только имена.

## Зачем

Сейчас 58 имён веществ зашиты в `SubstanceNames` (`T0_Anchor`, `T1_Protium`, …). Игрок не может назвать вещество по-своему, а имена не связаны с ярусом. Нужно:

1. Сбросить все имена на дефолтные по ярусу с индексом:
   - `T0_precursor00` … `T0_precursor07` (LedgerId 1–8);
   - `T1_compound00` … `T1_compound11` (101–112);
   - `T2_material00` … `T2_material15` (201–216);
   - `T3_conglomerate00` … `T3_conglomerate21` (301–322).
2. Дать конструктору веществ (`/material-lab.html`) правку имени: меняется только часть после префикса `T{n}_`, префикс фиксирован.
3. Сохранить имена в файл, который сервер читает при старте; сброс возвращает дефолт.

Законы, рецепты, цепочки синтеза, `LedgerId`, ярусы, `MaterialTraits` — без изменений.

## Модель имени

- Полное имя: `T{tier}_{editable}`.
- `TierSlug`: `precursor` (0), `compound` (1), `material` (2), `conglomerate` (3).
- Индекс в ярусе: 0-based позиция LedgerId внутри диапазона.
- Дефолт: `T{tier}_{slug}{index:00:00}` — ровно два знака.
- `editable` — 1–40 символов `[A-Za-z0-9_-]`, без пробелов. Точка, пробел, кириллица и `/` запрещены.
- Переопределение хранится **без префикса** (`{"101":"MyFuel"}`), чтобы смена яруса не ломала запись.
- `CompoundName`/`PrecursorName` продолжают резать префикс уже от итогового имени, поэтому наследуют переименование.

## Изменения по слоям

### Core (`Izotope.Core/Constants/`)

`SubstanceNames.cs`:
- словари T0–T3 заменяются на детерминированную функцию `DefaultName(id)`;
- `GetName(id)` → переопределение, если есть, иначе `DefaultName`;
- `NamePrefix(id)` → `T{n}_`;
- `EditablePart(id)` → имя без префикса;
- `DefaultEditablePart(id)` → `slugNN`;
- `SetOverride(LedgerId, string)`, `ResetOverride(LedgerId)`, `ResetAll()`, `IsOverridden(LedgerId)`;
- переопределения — потокобезопасная структура (`ConcurrentDictionary<uint,string>`), потому что сервер пишет и читает из разных запросов;
- `ValidateEditableName(string)` → список ошибок: пусто, длина > 40, недопустимый символ.

Остальные методы (`TierOf`, `CompoundName`, `PrecursorName`, `StripTier`) сохраняют сигнатуры.

### Server (`Izotope.Server/`)

- `Services/SubstanceNameFileStore.cs` — по образцу `MaterialTraitFileStore`: читает `Data/substance_names.json` при старте, применяет через `SubstanceNames.SetOverride`, пишет файл при сохранении/сбросе.
- `Features/Materials/MaterialNameEndpoint.cs`:
  - `PUT /api/dev/materials/{ledgerId}/name` — тело `{ "name": "..." }`, обязателен `Idempotency-Key`, LedgerId только из 58, валидация Core, сохраняет и возвращает `{ ledgerId, name, defaultName, prefix, editable, overridden }`;
  - `DELETE /api/dev/materials/{ledgerId}/name` — сброс к дефолту.
- В `Describe` (`MaterialTraitEndpoint`) добавить `defaultName`, `prefix`, `editable`, `nameOverridden`; поле `name` уже есть и начнёт отдавать переопределение.
- Подключение стора в `Izotope.Server/Program.cs` и `Izotope.Constructors/Program.cs` до регистрации эндпоинтов.

### Frontend (`wwwroot/material-lab.*`)

- В карточке выбранного вещества — блок «Имя»:
  - фиксированный префикс `T1_` отдельным элементом (не редактируется);
  - `input` на редактируемую часть;
  - кнопки «Сохранить имя» и «Сбросить имя» (видна только при переопределении);
  - ошибки валидации — в существующий `#status`.
- После сохранения/сброса список слева и заголовки перерисовываются новыми именами.
- Версия скрипта `?v=` поднимается для сброса кэша.

### Тесты

- `tests/Izotope.Core.Tests/SubstanceNamesTests.cs`:
  - дефолтные имена для всех 58 (границы: 1, 8, 101, 112, 201, 216, 301, 322);
  - `DefaultName`/`EditablePart`/`NamePrefix`;
  - переопределение: `GetName`, `CompoundName`, `ResetOverride`, `ResetAll`;
  - валидация: пусто, 41 символ, пробел, кириллица, допустимое имя.
- `tests/ui/material-lab.test.js` (новый): префикс не редактируется, сохранение отправляет `PUT` с `Idempotency-Key`, сброс отправляет `DELETE`, ошибка валидации показывается, XSS в имени экранируется.

### Документация

- `docs/substances.md` — единственный реестр: заменить имена на дефолтные `T{tier}_{slug}{NN}` по всему файлу, состав и цепочки не трогать; добавить раздел «Переименование» (файл, API, ограничения).
- `Documents/substances.md` — пометка о смене имён.
- `AGENTS.md` — короткая запись `[Изменено 2026-12-09]` со ссылкой на этот план.
- `Documents/tech_doc.md` — пометка в 7.7.

## Порядок

1. Core: `SubstanceNames` + тесты.
2. Server: файловый стор, эндпоинты, `Describe`, подключение в оба `Program.cs`.
3. UI: блок имени + перерисовка.
4. Тесты UI.
5. Документация и реестр.
6. `dotnet build`, `dotnet test`, `cd tests/ui && npm test`.
7. Живой прогон: конструкторы на 5180, переименовать вещество, перезапустить, проверить, что имя сохранилось и видно в `/material-lab.html` и `/api/dev/materials`.

## Что считать готовым

- Все 58 имён по умолчанию — `T{tier}_{slug}{NN}`.
- Переименование сохраняется в `Data/substance_names.json`, применяется без пересборки и переживает рестарт.
- Сброс возвращает дефолт.
- Префикс `T{n}_` изменить нельзя.
- Рецепты, `LedgerId`, ярусы и суммы сохранения не изменились.
