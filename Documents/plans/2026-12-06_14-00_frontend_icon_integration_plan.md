> **Статус 2026-12-08.** История решения, не текущая очередь.
> Живой план: `Documents/plans/2026-12-08_19-39_constructors_then_laws.md`.
> Объект — экземпляр чертежа. Механика — закон по метке свойства, не класс корабля или планеты.

# План интеграции иконок и портретов во фронтенд

**Дата:** 2026-12-06  
**Основание:** `Documents/plans/2026-12-06_13-53_icons_and_portraits_integration_plan.md`, `wwwroot/cockpit.js`, `wwwroot/map.js`, `wwwroot/substances.js`, `wwwroot/blueprints.js`  
**Предусловие:** серверные эндпоинты `GET /api/icon/{entityId}`, `GET /api/icons/substance/{ledgerId}`, `GET /api/player/portrait` уже работают и отдают PNG.

---

## 1. Куда вставлять иконки

| Страница | Что меняем | Иконка | Размер |
|:---------|:-----------|:-------|:------:|
| **map.html** (карта) | Canvas — звёзды/планеты рисуются иконками вместо кружков | `CelestialIcon` | 16×16 |
| **map.html** (сайдбар) | Рядом с глифом контакта — мини-иконка | `CelestialIcon` / `ObjectIcon` | 16×16 |
| **cockpit.js** (мостик) | Баннер: портрет пилота рядом с именем | `PortraitRenderer` | 64×64 |
| **cockpit.js** (сканер) | Рядом с каждым контактом — иконка объекта | `CelestialIcon` / `ObjectIcon` | 16×16 |
| **substances.html** (58 веществ) | Вместо Canvas — `<img src="/api/icons/substance/{ledger}">` | `SubstanceIcon` | 32×32 |
| **blueprints.html** (чертежи) | Рядом с каждым чертежом — иконка результата | `ObjectIcon` | 16×16 |
| **index.html** (шапка) | Маленькая иконка корабля рядом с названием IZOTOPE | `ObjectIcon(ship)` | 16×16 |

---

## 2. Механизм: `<img>` вместо Canvas

Стратегия — **максимум `<img>` и минимум Canvas на клиенте**, чтобы иконки кешировались браузером.

### 2.1. Базовый хелпер

Добавить в `app.js` (глобальный хелпер, доступный всем страницам):

```javascript
// app.js — общий для всех страниц
function iconImg(entityId, size, className) {
  size = size || 16;
  return '<img src="/api/icon/' + entityId + '" width="' + size + '" height="' + size +
    '" class="game-icon ' + (className || '') + '" loading="lazy" alt="">';
}

function substanceIconImg(ledgerId, size) {
  size = size || 32;
  return '<img src="/api/icons/substance/' + ledgerId + '" width="' + size + '" height="' + size +
    '" class="game-icon" loading="lazy" alt="">';
}

function portraitImg(playerId, size) {
  size = size || 64;
  var path = playerId ? '/api/player/' + playerId + '/portrait' : '/api/player/portrait';
  return '<img src="' + path + '" width="' + size + '" height="' + size +
    '" class="portrait-icon" loading="lazy" alt="">';
}
```

### 2.2. CSS для иконок

Добавить в `styles.css`:

```css
.game-icon {
  image-rendering: pixelated;
  image-rendering: crisp-edges;
  vertical-align: middle;
  border-radius: 2px;
  flex-shrink: 0;
}

.portrait-icon {
  image-rendering: pixelated;
  image-rendering: crisp-edges;
  border-radius: 50%;
  border: 1px solid var(--border-bright);
  flex-shrink: 0;
}

.celestial-icon-round {
  border-radius: 50%;
}
```

---

## 3. Изменения по каждой странице

### 3.1. `map.html` + `map.js` — карта галактики

**Сейчас:** звёзды/планеты рисуются цветными кружками через Canvas 2D.

**Стало:** загружаем иконки как `ImageBitmap` через `fetch()` + `createImageBitmap()`, рисуем на Canvas.

```javascript
// map.js — кеш иконок
var iconCache = {};  // entityId → ImageBitmap

async function loadIcon(entityId) {
  if (iconCache[entityId]) return iconCache[entityId];
  var res = await fetch('/api/icon/' + entityId);
  var blob = await res.blob();
  var bitmap = await createImageBitmap(blob);
  iconCache[entityId] = bitmap;
  return bitmap;
}

// В draw(): вместо fillRect-круга
for (var i = 0; i < state.points.length; i++) {
  var p = state.points[i];
  var bitmap = iconCache[p[0]]; // entityId = p[0]
  if (bitmap) {
    ctx.drawImage(bitmap, -8 + sx, -8 + sy, 16, 16);
  } else {
    // Фолбэк: старый кружок
    ctx.beginPath(); ctx.arc(sx, sy, 5, 0, Math.PI * 2); ctx.fill();
    loadIcon(p[0]);  // загружаем асинхронно
  }
}
```

**Ленивая загрузка:** карта рендерится сразу фолбэк-кружками, иконки подгружаются асинхронно. После загрузки — перерисовка только изменившихся.

**Для новых контактов (сайдбар):**

```javascript
// Рядом с глифом — иконка
function renderContact(c) {
  return '<span class="contact-row">' +
    iconImg(-c.ledgerId, 16) + // или c.entityId для звёзд/планет
    ' ' + glyphUnit(c.glyph, c.explored) +
    ' <span class="contact-kind">' + escapeHtml(c.kind) + '</span></span>';
}
```

### 3.2. `cockpit.js` — мостик корабля

**Портрет пилота в баннере (рядом с ходом):**

```javascript
// renderBanner()
banner.innerHTML =
  portraitImg(null, 48) + // портрет текущего игрока
  '<div class="banner-item">' + statusPill +
  '<span class="banner-turn">Ход #' + formatInt(g.currentTurn) + '</span></div>' +
  ...
```

**Иконки в сканере (рядом с каждым контактом):**

```javascript
// scanSpace() — рендер списка контактов
list.innerHTML = contacts.map(function(c) {
  var iconId = c.entityId || ('-' + (c.ledgerId || 0));
  return '<div class="panel-row">' +
    iconImg(iconId, 16) +
    glyphUnit(c.glyph, c.explored) +
    '<button type="button" onclick="useGlyph(this)" data-glyph="' + escapeHtml(c.glyph) + '">' +
    escapeHtml(c.kind) + '</button></div>';
}).join('');
```

**Иконка топлива в ресурсах:**

```javascript
// fillResources()
block.innerHTML =
  '<div class="panel-row">' +
    substanceIconImg(101, 16) + ' <label>Протий (101)</label>' +
    '<strong>' + formatInt(prot) + ' / ' + formatInt(cap) + ' (' + pct + '%)</strong>' +
  '</div>' +
  '<div class="fuel-bar">...</div>' +
  '<div class="panel-row">' +
    substanceIconImg(216, 16) + ' <label>Шлак в трюме (216)</label>' +
    '<span>' + formatInt(slag) + '</span>' +
  '</div>';
```

### 3.3. `substances.html` + `substances.js` — 58 веществ

**Сейчас:** каждая иконка рендерится Canvas на клиенте через `renderSubstanceIcon()`.

**Стало:** `<img src="/api/icons/substance/{ledgerId}">` — сервер отдаёт готовый PNG. Canvas-код в substances.js удаляется.

```javascript
// substances.js — renderSubstanceRows()
function renderSubstanceRows(rows) {
  ...
  var body = rows.map(function(row) {
    var mark = ...
    return '<tr><td>' + escapeHtml(row.ledgerId) + '</td>' +
      '<td>' + substanceIconImg(row.ledgerId, 32) + ' ' +
      prefix + ' ' + nameOnly + '</td>' + ...
    '</tr>';
  }).join('');
  ...
}
```

**Что удалить из substances.js:**
- `renderSubstanceIcon()` — больше не нужен
- `drawTierFrame()` — больше не нужен
- `drawSubstanceGlyph()` — больше не нужен
- `galleryItems` и цикл рендера — заменяется на серверные PNG

### 3.4. `blueprints.html` + `blueprints.js` — чертежи

**Иконка результата чертежа рядом с ID:**

```javascript
// renderBlueprint()
function renderBlueprint(bp) {
  var iconId = iconIdForBlueprint(bp); // entityId или -ledgerId
  return '<div class="bp-card">' +
    '<div class="bp-header">' +
    iconImg(iconId, 16) +
    '<span class="bp-id">' + escapeHtml(bp.blueprintId) + '</span>' +
    ...
}
```

Где `iconIdForBlueprint`:

| resultTemplate | iconId |
|:---------------|:-------|
| `PlayerShip` | `-1001` (фиктивный entityId для корабля) |
| `ShipModule` | по категории: `-201` для Hull, `-208` для Engine, `-202` для Scanner |
| `Star` | `-301` (SolarCore — пример) |
| `Planet` | `-305` (BasaltRegolith — пример) |
| `Container` | `-1500` |
| `Probe` | `-1501` |
| `Drone` | `-1502` |

### 3.5. `index.html` — шапка

**Маленькая иконка корабля рядом с заголовком IZOTOPE:**

```html
<h1><img src="/api/icon/-1001" width="16" height="16" class="game-icon" style="margin-right:6px;"> IZOTOPE</h1>
```

---

## 4. Кеширование и производительность

### 4.1. HTTP-кеш

Сервер отдаёт:
```
Cache-Control: public, immutable, max-age=31536000
```
Браузер загружает каждую иконку **один раз**.

### 4.2. ImageBitmap cache (map.js)

```javascript
var iconCache = {};
var iconLoadQueue = {};

async function getIcon(entityId) {
  if (iconCache[entityId]) return iconCache[entityId];
  if (iconLoadQueue[entityId]) return iconLoadQueue[entityId];  // уже грузится

  var promise = (async () => {
    var res = await fetch('/api/icon/' + entityId);
    var blob = await res.blob();
    var bitmap = await createImageBitmap(blob);
    iconCache[entityId] = bitmap;
    delete iconLoadQueue[entityId];
    draw();  // перерисовка после загрузки
    return bitmap;
  })();

  iconLoadQueue[entityId] = promise;
  return promise;
}
```

### 4.3. Ленивая загрузка для карты

При старте загружаем иконки **только видимых** объектов (те, что попадают в current viewport). При зуме/панорамировании — догружаем новые.

```javascript
function drawVisibleIcons() {
  var visible = getVisiblePoints(); // только те, что на экране
  for (var i = 0; i < visible.length; i++) {
    getIcon(visible[i][0]);  // запускаем загрузку (кеш)
  }
}
```

### 4.4. Preload для 58 веществ

При загрузке `substances.html` — один запрос на все 58 иконок не нужен. `<img loading="lazy">` загрузит их по мере скролла. Можно добавить preload для первых экранных:

```html
<link rel="preload" as="image" href="/api/icons/substance/1">
<link rel="preload" as="image" href="/api/icons/substance/2">
...
```

---

## 5. Material icons для веществ (альтернатива PNG)

Вместо PNG можно отдавать **SVG** — браузер сможет рендерить их в любом размере без потери качества, и вес будет меньше (каждая иконка ~400 байт SVG vs ~4КБ PNG).

```javascript
// GET /api/icons/substance/201 → <svg>...</svg> с Content-Type: image/svg+xml
```

Но PNG проще для кеширования и рендера на Canvas (карта). **Рекомендую PNG для карты и SVG для списков/таблиц.** Но для простоты — везде PNG, 32×32 достаточно мал.

---

## 6. План шагов

| Шаг | Что | Файлы |
|:----|:----|:------|
| **1** | Хелперы `iconImg()`, `substanceIconImg()`, `portraitImg()` в app.js | `wwwroot/app.js` |
| **2** | CSS `.game-icon`, `.portrait-icon`, `.celestial-icon-round` | `wwwroot/styles.css` |
| **3** | Карта: ленивая загрузка ImageBitmap, рендер иконок на Canvas | `wwwroot/map.js` |
| **4** | Мостик: портрет в баннере, иконки контактов в сканере, иконки веществ в ресурсах | `wwwroot/cockpit.js`, `wwwroot/cockpit.css` |
| **5** | 58 веществ: замена Canvas на `<img>` | `wwwroot/substances.js` |
| **6** | Чертежи: иконка результата чертежа | `wwwroot/blueprints.js` |
| **7** | Шапка: иконка корабля рядом с IZOTOPE | `wwwroot/index.html` |
| **8** | Тесты: иконки отображаются, кеш работает, карта не тормозит | |

---

## 7. Что НЕ нужно делать

- **Не переписывать Canvas рендер карты полностью.** Иконки загружаются лениво, фолбэком остаются старые кружки.
- **Не удалять JS-рендер веществ из `idea_icons.html`** — это инструмент дизайна, он остаётся в `docs/`.
- **Не подгружать все 32721 иконку при старте карты.** Только видимые + лимит на 200 запросов в секунду.
- **Не использовать WebP для 32×32** — PNG достаточно, иконки кешируются навсегда.

---

## 8. Итого: что увидит игрок

| Элемент | До | После |
|:--------|:---|:------|
| **Шапка** | Текст `IZOTOPE` | Иконка корабля + `IZOTOPE` |
| **Баннер мостика** | Текст статуса | Портрет пилота (круглая 48px) + статус |
| **Список контактов** | Только глиф + кнопка | Иконка + глиф + кнопка |
| **Топливо** | Цифры | Иконка `▫Protium` + цифры |
| **58 веществ** | Canvas-рендер в браузере | Серверный PNG (быстрее, кешируется) |
| **Карта галактики** | Цветные кружки | Пиксельные иконки звёзд/планет |
| **Чертежи** | Только текст | Иконка результата + текст |
| **Портрет** | Нет | Круглая 32×32 пиксель-арт лицо пилота |