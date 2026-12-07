# Отчёт: Редактор рецептов и исправление расчёта характеристик

**Дата:** 2026-12-07  
**Ветка:** `feature/cursor-constructor-host`

---

## 1. Что было сделано

### 1.1. Редактор рецептов (состава) в material-lab.html

На странице `/material-lab.html` (порт 5180, Constructors) под блоком 8 характеристик появился новый блок **«Рецепт (состав)»** с ползунками для каждого ингредиента:

| Ярус | Отображаемые ингредиенты | Сумма |
|---|---|---|
| 0 (прекурсоры) | Блок рецепта скрыт — «Базовый прекурсор, рецепта нет» | — |
| 1 (соединения) | 8 прекурсоров (1..8) | 10 |
| 2 (материалы) | 12 веществ Яруса 1 (101..112) | 10 |
| 3 (конгломераты) | 16 веществ Яруса 2 (201..216) | 100 |

Логика распределения бюджета — как у traits: двигаешь один ползунок, остальные пересчитываются пропорционально.

Кнопки:
- **«Применить рецепт»** — сохраняет через `PUT /api/dev/recipes/{id}`, пересчитывает характеристики
- **«Сбросить рецепт»** — возвращает расчётный рецепт из кода через `DELETE /api/dev/recipes/{id}`

### 1.2. API для рецептов

- `PUT /api/dev/recipes/{ledgerId}`
  - Тело: `{"inputs": [[ledgerId, amount], ...]}`
  - Валидация: сумма должна быть 10 (Ярус 1–2) или 100 (Ярус 3)
  - Сохраняет в `Data/recipe_overrides.json`
  - Пересчитывает 8 характеристик из нового состава

- `DELETE /api/dev/recipes/{ledgerId}`
  - Удаляет переопределение из файла
  - Восстанавливает расчётные характеристики

### 1.3. Характеристики read-only для соединений

Для Ярусов 1–3 характеристики отображаются только как числа (без ползунков), с пометкой «из состава». Кнопки «Сохранить» и «Сбросить» блокируются для не-прекурсоров.

Для Яруса 0 (прекурсоры) ползунки характеристик работают как раньше.

### 1.4. Исправление: учёт переопределённых прекурсоров

**Проблема:** Если прекурсор (Ярус 0) переопределён в `material_traits.json` (например, Опора: `density=1000`, все остальные оси = 0), то при расчёте характеристик соединений (например, Протий = 10 × Опора) использовались **хардкодные** значения из `BasePrecursorTraits` (Density=1000, Conductivity=150, ThermalResistance=350...), а не переопределённые пользователем.

**Исправление:** Метод `ComputeFromPrecursorsStatic` получил второй параметр `liveRegistry: MaterialTraitRegistry?`. Когда он передан, для каждого ингредиента рецепта сначала проверяются характеристики из живого реестра (с учётом переопределений), и только при отсутствии — хардкодные `BasePrecursorTraits`.

Затронутые файлы:
- `src/Izotope.Core/Blueprints/MaterialTraitRegistry.cs` — новый overload `ComputeFromPrecursorsStatic(substance, liveRegistry)`
- `src/Izotope.Server/Features/Materials/RecipeFileStore.cs` — LoadAndApply, Save, Reset передают `MaterialTraitRegistry.Default`

---

## 2. Изменённые файлы

| Файл | Изменения |
|---|---|
| `src/Izotope.Core/Simulation/RecipeRegistry.cs` | SetOverride/RemoveOverride/HasOverride |
| `src/Izotope.Core/Blueprints/MaterialTraitRegistry.cs` | ComputeFromPrecursorsStatic с liveRegistry |
| `src/Izotope.Server/Features/Materials/RecipeFileStore.cs` | **Новый**: хранение переопределений рецептов |
| `src/Izotope.Server/Features/Materials/RecipeEndpoint.cs` | **Новый**: PUT/DELETE /api/dev/recipes |
| `src/Izotope.Server/Features/Materials/MaterialTraitEndpoint.cs` | recipeOverridden в Describe |
| `src/Izotope.Server/Program.cs` | Регистрация RecipeFileStore и API |
| `src/Izotope.Constructors/Program.cs` | Регистрация RecipeFileStore и API |
| `src/Izotope.Server/wwwroot/material-lab.js` | Редактор рецепта, traits read-only для соединений |
| `src/Izotope.Server/wwwroot/material-lab.css` | Стили для рецепта и read-only полей |
| `src/Izotope.Server/Data/material_traits.json` | Переопределения 8 прекурсоров |
| `src/Izotope.Server/Data/recipe_overrides.json` | **Новый**: переопределения рецептов |

---

## 3. Коммиты

```
4fb351d fix(core): use overridden precursor traits when computing compound stats
b4abd78 fix(material-lab): traits read-only for compounds, clear broken material overrides
79e5329 feat(material-lab): add interactive recipe editor with sliders for all tiers
```

---

## 4. Проверка

- `dotnet build` — ✅
- `dotnet test` — 144/144 ✅
- `dotnet run --project src/Izotope.Constructors` — порт 5180, страницы загружаются ✅
- Genesis Conservation check — предсуществующий FAIL в Эпохе 2 (не связан)
- API /api/dev/recipes — PUT/DELETE работают ✅
- Переопределённый рецепт Протия (10×Опора) даёт Density=1000, остальное 0 ✅
