# UI-контракт: скорость, иконки, статы и кнопки

Один контракт для веба и Unity. Сервер отдаёт данные и ключи, клиент сам рисует
иконки/кнопки. Никакой логики скорости в клиенте нет.

## Эндпоинты скорости

`GET /api/glyphs/self` и `GET /api/navigation/status` (Bearer) содержат:

| Поле | Тип | Смысл |
|---|---|---|
| `speed` | число | актуальная скорость из свойства `speed` (не сохранённая в курсе) |
| `maxSpeed` | число | та же актуальная скорость |
| `speedUnit` | строка | `"ед./ч"` |
| `speedIcon` | строка | `"speed"` |

`estimatedHours`/`estimatedTicks` считаются по актуальной скорости.
Углы — целые `0–359°`, точность `1°`. Скорость от направления не зависит.

## Иконки

Ключи `UI_ICONS` (веб — SVG, Unity — спрайт с тем же именем):

`speed`, `fuel`, `cargo`, `course`, `heading`, `scan`, `antenna`, `turn`,
`build`, `ship`, `planet`, `star`.

## Веб-компоненты

`wwwroot/ui-components.js`:

- `UI_ICONS` — SVG по ключам;
- `uiIcon(name, size)` → `<span class="ui-icon" data-icon="name">…</span>`;
- `uiStat({ icon, label, value, unit, hint, tone })` → `.ui-stat`;
- `uiButton({ action, icon, label, title, disabled, primary, id })` → `.ui-btn`,
  атрибуты `data-action`, `data-icon`, `disabled`.

`wwwroot/ui-components.css` задаёт `.ui-stat`, `.ui-icon`, `.ui-btn`,
`.ui-unit`, `.ui-hint`.

### Кнопки

- `data-action` — имя JS-обработчика (веб) / действия (Unity), например `navFly`;
- `data-icon` — ключ иконки;
- `disabled` — действие недоступно; клиент не должен отправлять команду.

## Как использовать в Unity

1. Читать те же JSON-поля (`maxSpeed`, `speedUnit`, `speedIcon`).
2. Для `speedIcon`/`data-icon` брать спрайт по ключу из таблицы иконок.
3. Единицы и углы не пересчитывать: `ед./ч`, `0–359°`, шаг `1°`.
4. Кнопки строить по `data-action`/`data-icon`/`disabled`.
