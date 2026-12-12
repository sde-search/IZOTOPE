# Редактируемые имена восьми осей вещества

**Дата:** 2026-12-12 12:37
**Ветка:** `feature/cursor-trait-axis-names`

## Зачем

Оси `MaterialTraits` — легаси: мир их почти не читает, но функционал остаётся
как задел. Подписи восьми осей были захардкожены в `material-lab.js`
(`density → «Плотность»` и т.д.) и звучали как готовые игровые смыслы, которых
в коде нет. Нужно: имя меняется в конструкторе, ключ в коде не меняется никогда,
дефолт — нейтральное имя с индексом (`axis00…axis07`).

## Решение

Стабильный ключ + редактируемая подпись.

- **Ключ** — `density`, `conductivity`, `thermalResistance`, `shielding`,
  `energyOutput`, `quantumFactor`, `bioCompatibility`, `decayPower`.
  Совпадает с полями `MaterialTraits` и JSON API. Не переименовывается.
- **Подпись** — данные: `Data/trait_axis_names.json` (только переопределения).
- **Дефолт** — `axis00…axis07` в каноническом порядке.
- В интерфейсе рядом с подписью показан сам ключ, чтобы разработчик видел
  связь «слово ↔ поле кода».

## Файлы

### Ядро

- `src/Izotope.Core/Blueprints/TraitAxes.cs` — каталог ключей, порядок,
  `IsKnown`, `IndexOf`, `DefaultTitle` (`axisNN`).
- `src/Izotope.Core/Blueprints/TraitAxisNames.cs` — переопределения
  (immutable), `GetTitle`, `IsOverridden`, `ApplyOverrides`, `SetOverride`,
  `ResetOverride`, `ResetAll`, `ValidateTitle` (1–40 символов, буквы/цифры/
  пробел/`-`/`_`/`.`; кириллица разрешена).

### Сервер

- `src/Izotope.Server/Services/TraitAxisNameFileStore.cs` — чтение/запись
  `Data/trait_axis_names.json`, по образцу `SubstanceNameFileStore`.
- `src/Izotope.Server/Features/Materials/TraitAxisEndpoint.cs`:
  - `GET /api/dev/trait-axes` — список `{key, title, defaultTitle, overridden}`;
  - `PUT /api/dev/trait-axes/{key}` — `{"title": "..."}`, обязателен
    `Idempotency-Key`;
  - `DELETE /api/dev/trait-axes/{key}` — сброс к `axisNN`.
- `src/Izotope.Server/Features/Materials/TraitAxisRequest.cs` — тело запроса.
- Регистрация стора и эндпоинтов в `Izotope.Server/Program.cs` и
  `Izotope.Constructors/Program.cs` (конструктор на 5180 видит те же имена).

### UI

- `src/Izotope.Server/wwwroot/material-lab.js`:
  - `FIELDS` — только ключи; подписи из `AXIS_TITLES` (API, фолбэк `axisNN`);
  - блок «Имена характеристик» в форме: 8 строк «ключ + поле ввода»,
    кнопки «Сохранить имена» и «Сбросить имена»;
  - подпись рядом с полем показывает ключ мелким серым.
- `material-lab.html` — пояснение и версия скрипта.

### Тесты

- `tests/Izotope.Core.Tests/TraitAxisNamesTests.cs` — дефолты, порядок,
  переопределение/сброс, валидация, пропуск неизвестных ключей при загрузке.
- `tests/ui/material-lab.test.js` — подписи приходят с API, переименование
  отправляет `PUT /api/dev/trait-axes/{key}` с `Idempotency-Key`, сброс
  отправляет `DELETE`, подпись возвращается к `axisNN`.
- `tests/ui/harness.js` — мок `GET /api/dev/trait-axes`.

### Документация

- `docs/trait_axes.md` — таблица: ключ, индекс, дефолт, исторический смысл,
  кто читает.
- Запись в `AGENTS.md`.

## Границы

- Значения `MaterialTraits` и их читатели не меняются.
- `Data/material_traits.json` не трогаем: там числа, не имена.
- Новые оси не добавляются, старые не удаляются.
