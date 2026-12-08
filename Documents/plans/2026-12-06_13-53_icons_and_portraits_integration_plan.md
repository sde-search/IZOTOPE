> **Статус 2026-12-08.** История решения, не текущая очередь.
> Живой план: `Documents/plans/2026-12-08_19-39_constructors_then_laws.md`.
> Объект — экземпляр чертежа. Механика — закон по метке свойства, не класс корабля или планеты.

# План интеграции системы иконок и портретов

**Дата:** 2026-12-06  
**Основание:** `docs/idea_icons.html`, `docs/izotope-portraits.html`, `src/Izotope.Core/Constants/SubstanceLedgers.cs`  
**Архитектурный принцип:** каждая сущность мира (звезда, планета, корабль, контейнер, вещество, игрок) имеет **детерминированную 32×32 пиксельную иконку**. Иконки не повторяются (SHA-256 реестр). Вещества вычисляются на лету из `LedgerId`. Остальные — генерируются при создании сущности и кешируются.

---

## 1. Где иконки нужны

| Что | Сколько | Генерация | Хранение |
|:----|:-------:|:-----------|:---------|
| **58 веществ** | 58 | Вычисляются на лету из `LedgerId` по алгоритму `drawSubstanceGlyph` | Не хранятся (byte[] в памяти или кеш при старте) |
| **Звёзды** | ~5100 | При Genesis: `CelestialIcon.Render(kind=star, composition, seed)` | `entity_icons.png_data` |
| **Планеты** | ~27600 | При Genesis: `CelestialIcon.Render(kind=rocky/gas, composition, seed)` | `entity_icons.png_data` |
| **Корабли игроков** | ~2+N | При создании игрока: `ObjectIcon.Render(shape=ship, playerId)` | `entity_icons.png_data` |
| **Контейнеры / FFO** | по запросу | При создании: `ObjectIcon.Render(shape=container, entityId)` | `entity_icons.png_data` |
| **Портреты игроков** | ~N | При первом запросе: `PortraitRenderer.Render(playerId)` | `player_portraits.png_data` (lazy) |

---

## 2. Pipeline рендера на C#

### 2.1. Прямой byte[] RGBA — без внешних зависимостей

```csharp
// byte[4096] = 32*32*4 (RGBA)
byte[] RenderCelestial(CelestialIconParams p)
{
    var pixels = new byte[32 * 32 * 4];
    // Алгоритм из renderCelestial() в idea_icons.js, портированный на C#
    //   — fillBg
    //   — drawRings (back + front)
    //   — sphere с освещением
    //   — flares для звёзд
    //   — craters/bands/continents для планет
    return pixels;
}
```

**RGBA → PNG (минимальный энкодер, ~80 строк):**

```csharp
byte[] EncodePng(byte[] rgba, int w, int h)
{
    // PNG signature
    // IHDR (w, h, 8-bit RGBA)
    // IDAT (raw pixel data, без сжатия — для 32×32 это быстрее и меньше кода)
    // IEND
}
```

Для 32×32 RGBA без сжатия: 4096 байт данных + ~80 байт заголовков. Никаких внешних библиотек.

### 2.2. Подпроект `Izotope.Core.Icons`

Новая папка `src/Izotope.Core/Icons/` (внутри Core, без внешних зависимостей):

| Файл | Назначение |
|:-----|:-----------|
| `Icons/IconRgba.cs` | `byte[4096]` обёртка + `SetPixel(x, y, r, g, b, a)` |
| `Icons/Palette.cs` | 8 прекурсоров: их цвета (color, light, dark) + 256 цветов фона |
| `Icons/CelestialIcon.cs` | `Render(CelestialParams p) → IconRgba` |
| `Icons/ObjectIcon.cs` | `Render(ObjectParams p) → IconRgba` (корабли, станции, контейнеры) |
| `Icons/SubstanceIcon.cs` | `Render(LedgerId id) → IconRgba` |
| `Icons/PortraitRenderer.cs` | `Render(long seed) → IconRgba` (из izotope-portraits engine) |
| `Icons/PngEncoder.cs` | `Encode(IconRgba) → byte[] PNG` |

**Каноническая строка и fingerprint:**
```csharp
public static class IconFingerprint
{
    public static string CanonicalKey(/* params */) { ... }
    public static string ComputeSha256(string canonical) { ... }
}
```

---

## 3. Хранение в PostgreSQL

### 3.1. `entity_icons` — иконки сущностей

```sql
CREATE TABLE IF NOT EXISTS entity_icons (
    entity_id       BIGINT        PRIMARY KEY REFERENCES world_entities(id) ON DELETE CASCADE,
    icon_kind       TEXT          NOT NULL,   -- 'celestial' | 'object' | 'substance'
    canonical_key   TEXT          NOT NULL UNIQUE,
    fingerprint     CHAR(64)      NOT NULL,
    descriptor_json JSONB         NOT NULL,  -- параметры для ререндера
    png_data        BYTEA,                  -- готовый 32x32 PNG (лениво)
    created_at      TIMESTAMPTZ   NOT NULL DEFAULT NOW()
);

CREATE INDEX IF NOT EXISTS idx_entity_icons_fingerprint
    ON entity_icons (fingerprint);
```

### 3.2. `icon_registry` — реестр уникальных иконок (anti-duplicate)

```sql
CREATE TABLE IF NOT EXISTS icon_registry (
    fingerprint      CHAR(64)    PRIMARY KEY,
    canonical_key    TEXT        NOT NULL UNIQUE,
    visual_bucket    CHAR(32)    NOT NULL DEFAULT '',
    owner_player_id  BIGINT      NULL REFERENCES players(id),
    entity_id        BIGINT      NULL,
    created_at       TIMESTAMPTZ NOT NULL DEFAULT NOW()
);
```

Для кастомных иконок игроков:
```sql
-- Проверка визуального кластера
SELECT COUNT(*) FROM icon_registry
WHERE visual_bucket = @bucket
  AND owner_player_id IS NOT NULL;
-- Если > 0 → 409 (похожая иконка уже существует)
```

### 3.3. `player_portraits` — портреты игроков

```sql
CREATE TABLE IF NOT EXISTS player_portraits (
    player_id       BIGINT        PRIMARY KEY REFERENCES players(id) ON DELETE CASCADE,
    portrait_seed   BIGINT        NOT NULL,
    canonical_key   TEXT          NOT NULL UNIQUE,
    png_data        BYTEA,                  -- lazy, генерируется при первом запросе
    created_at      TIMESTAMPTZ   NOT NULL DEFAULT NOW()
);
```

---

## 4. API-эндпоинты

### 4.1. `GET /api/icon/{entityId}` — иконка сущности

```
GET /api/icon/1001?size=32
→ 200 Content-Type: image/png
→ Cache-Control: public, immutable, max-age=31536000
```

- Если `png_data` есть → сразу отдаём
- Если нет (вещество или ленивый рендер) → генерируем, сохраняем, отдаём
- Для веществ: entityId = `-LedgerId` (например `-201` для Bullder)

### 4.2. `GET /api/player/portrait` — портрет текущего игрока

```
GET /api/player/portrait
Authorization: Bearer <key>
→ 200 Content-Type: image/png
```

### 4.3. `GET /api/player/{id}/portrait` — портрет другого игрока

```
GET /api/player/42/portrait
→ 200 Content-Type: image/png
```

### 4.4. `GET /api/icons/substance/{ledgerId}` — иконка вещества

```
GET /api/icons/substance/201
→ 200 Content-Type: image/png
```

---

## 5. Генерация во время Genesis

`WorldGenerator.cs` — после создания всех сущностей:

```csharp
// После world_entities записан в БД
foreach (var star in stars)
{
    var iconParams = CelestialIconParams.FromEntity(star, regionalProfile);
    var icon = CelestialIcon.Render(iconParams);
    var png = PngEncoder.Encode(icon);
    // INSERT INTO entity_icons
}
```

Для стартовых кораблей:
```csharp
var shipIcon = ObjectIcon.Render(new() {
    Base = "ship",
    Tier = 2,
    Primary = "anchor",   // Bullder = Anchor-based
    Accent = "impulse",   // Circuit = Signal+Impulse
    Mode = "working",
    Hazard = "none",
    Owner = "ally",
});
```

---

## 6. Рендеринг на фронтенде

### 6.1. `map.html` — иконки рядом с глифами

```javascript
// В draw() при рендере контакта
contacts.forEach(c => {
    var iconUrl = `/api/icon/${c.entityId}`;
    var img = `<img src="${iconUrl}" width="16" height="16" class="map-icon">`;
    // рисуем img рядом с глифом
});
```

### 6.2. `cockpit.js` — портрет пилота

```javascript
// В whoami-секции
var portraitUrl = `/api/player/portrait`;
document.getElementById('playerPortrait').innerHTML =
    `<img src="${portraitUrl}" width="64" height="64" class="pixel portrait">`;
```

### 6.3. `substances.html` — иконки веществ

```javascript
// Вместо canvas → `<img src="/api/icons/substance/${row.ledgerId}">`
```

---

## 7. C#-портирование алгоритмов

### 7.1. CelestialIcon (из `renderCelestial`)

Алгоритм занимает ~130 строк JS. На C# — такой же:

```csharp
public static IconRgba Render(CelestialParams p)
{
    var img = new IconRgba();
    img.FillBg(p.BgIndex);

    var primary = Palette.Precursors[p.Primary];
    var accent = Palette.Precursors[p.Accent];
    var cx = 15.5f; var cy = 15.5f;

    // 1. Glow (корона/атмосфера)
    if (p.Glow != Glow.None) { ... }

    // 2. Flares (лучи для звёзд)
    if (p.Pattern == Pattern.Flares) { ... }

    // 3. Rings (задняя часть)
    DrawRings(ctx, p, accent, isFront: false);

    // 4. Сфера
    for (int y = 0; y < 32; y++)
        for (int x = 0; x < 32; x++) { ... }

    // 5. Rings (передняя часть)
    DrawRings(ctx, p, accent, isFront: true);

    return img;
}
```

### 7.2. SubstanceIcon (из `drawSubstanceGlyph` + `drawTierFrame`)

~40 строк C#. Использует `LedgerId` → `SubstanceLedgers.GetTier()` → цвета прекурсоров.

### 7.3. ObjectIcon (из `renderObjectComposite`)

Силуэты: ship, station, cracker, radar. Каждый — массив строк (11..14 px высотой).

### 7.4. PortraitRenderer (из `izotope-portraits.html`)

Алгоритм chimera-портрета:
- Детерминированный шум от seed
- Композиция из 3-5 слоёв (базовое лицо, глаза, шрамы/аномалии, аксессуары)
- 32×32, палитра из 8 прекурсоров

---

## 8. План имплементации (11 шагов)

| Шаг | Что | Файлы | Коммит |
|:----|:----|:------|:-------|
| **1** | `Icons/IconRgba.cs` — byte[4096] обёртка + `SetPixel(x, y, r, g, b, a)` + FillBg | `src/Izotope.Core/Icons/IconRgba.cs` | `feat(icons): add IconRgba 32x32 pixel buffer` |
| **2** | `Icons/Palette.cs` — 8 прекурсоров (цвета), 256 цветов фона, `PngEncoder.cs` — minimal PNG | `src/Izotope.Core/Icons/Palette.cs`, `PngEncoder.cs` | `feat(icons): add palette and PNG encoder` |
| **3** | `Icons/CelestialIcon.cs` — Render(celParams) → IconRgba (звёзды, планеты) | `src/Izotope.Core/Icons/CelestialIcon.cs` | `feat(icons): celestial icon renderer (stars+planets)` |
| **4** | `Icons/ObjectIcon.cs` — Render(objParams) → IconRgba (корабли, станции, контейнеры) | `src/Izotope.Core/Icons/ObjectIcon.cs` | `feat(icons): object icon renderer (ships+containers)` |
| **5** | `Icons/SubstanceIcon.cs` — Render(LedgerId) → IconRgba + тест на все 58 | `src/Izotope.Core/Icons/SubstanceIcon.cs` | `feat(icons): substance icon renderer (58)` |
| **6** | `Icons/PortraitRenderer.cs` — Render(seed) → IconRgba (из izotope-portraits) | `src/Izotope.Core/Icons/PortraitRenderer.cs` | `feat(icons): portrait renderer` |
| **7** | Schema: `entity_icons`, `icon_registry`, `player_portraits` | `SchemaInitializer.cs` | `feat(db): icon tables` |
| **8** | WorldGenerator: генерация иконок для звёзд, планет, кораблей | `WorldGenerator.cs` | `feat(genesis): generate entity icons` |
| **9** | API: `GET /api/icon/{entityId}`, `GET /api/icons/substance/{ledgerId}` | `Features/Icons/` | `feat(api): icon endpoints` |
| **10** | API: `GET /api/player/portrait`, `GET /api/player/{id}/portrait` | `Features/Player/` | `feat(api): player portrait endpoints` |
| **11** | Фронтенд: иконки в map.html + substances.html + cockpit.js | wwwroot | `feat(wwwroot): display icons on pages` |

---

## 9. Тесты

| Тест | Что проверяет |
|:-----|:--------------|
| `CelestialIcon_renders_deterministically` | Один и тот же `CelestialParams` → одинаковый `IconRgba` (побайтово) |
| `SubstanceIcon_all_58_have_unique_fingerprints` | 58 веществ → 58 разных SHA-256 fingerprint |
| `Portrait_different_seeds_different_images` | `seed=1` и `seed=2` → разные портреты |
| `PngEncoder_encodes_valid_png` | `Encode → Decode` возвращает те же пиксели |
| `IconApi_returns_cached_png` | `GET /api/icon/1001` повторно отдаёт закешированный PNG |
| `AntiDuplicate_registry_rejects_duplicates` | Два одинаковых `canonical_key` → ошибка при вставке |

---

## 10. Ключевые решения

1. **PNG без внешних библиотек.** 32×32 RGBA = 4096 байт. PNG без фильтров и сжатия — ~4176 байт. Не нужен SkiaSharp/ImageSharp.
2. **Вещества не хранятся.** 58 иконок вычисляются за 1 мкс из `LedgerId`. Кеш в `ConcurrentDictionary<uint, byte[]>` при старте сервера.
3. **Ленивый портрет.** `player_portraits.png_data` генерируется при первом запросе `GET /api/player/portrait`, а не при создании игрока.
4. **Cache-Control: immutable.** Иконки и портреты никогда не меняются после генерации (детерминизм).
5. **Отрицательные entityId для веществ.** `GET /api/icon/-201` → иконка Bullder. Не нужно отдельного эндпоинта.