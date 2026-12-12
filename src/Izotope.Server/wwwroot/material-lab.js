

// Ключи осей фиксированы в коде. Подпись приходит с API и правится отдельно.
var FIELDS = ['density', 'conductivity', 'thermalResistance', 'shielding', 'energyOutput', 'quantumFactor', 'bioCompatibility', 'decayPower'];

var AXIS_TITLES = {};
var AXES = [];

var TIER_TITLES = ['Ярус 0 — прекурсоры', 'Ярус 1 — соединения', 'Ярус 2 — материалы', 'Ярус 3 — конгломераты'];
var TOTAL_BUDGET = 1000;
var materials = [];
var byId = {};
var selectedId = 1;
var _sliderMuting = false; // предохранитель от циклических вызовов для traits

// ─── Рецепты: какие ингредиенты доступны для каждого яруса ───
var RECIPE_INGREDIENTS = {
  1: [1, 2, 3, 4, 5, 6, 7, 8],                                  // Ярус 1 ← прекурсоры (1..8)
  2: [101, 102, 103, 104, 105, 106, 107, 108, 109, 110, 111, 112], // Ярус 2 ← Ярус 1 (101..112)
  3: [201, 202, 203, 204, 205, 206, 207, 208, 209, 210, 211, 212, 213, 214, 215, 216], // Ярус 3 ← Ярус 2 (201..216)
};

// Бюджет рецепта (сумма количеств ингредиентов)
function recipeBudget(tier) {
  return tier === 3 ? 100 : 10;
}

var _recipeSliderMuting = false; // предохранитель для ползунков рецепта

function titleOf(id) {
  return byId[id]?.name || ('#' + id);
}

// Названия веществ приходят с API: экранируем их перед вставкой в разметку.
function escapeHtml(s) {
  return String(s).replace(/[&<>"']/g, function(c) {
    return ({ '&': '&amp;', '<': '&lt;', '>': '&gt;', '"': '&quot;', "'": '&#39;' })[c];
  });
}

function setStatus(text) {
  document.getElementById('status').textContent = text;
}

// ─── Имена характеристик: ключ осей фиксирован, подпись настраивается ───

function defaultAxisTitle(key) {
  var index = FIELDS.indexOf(key);
  if (index < 0) return key;
  return 'axis' + String(index).padStart(2, '0');
}

function axisTitle(key) {
  return AXIS_TITLES[key] || defaultAxisTitle(key);
}

function axisRow(key) {
  for (var i = 0; i < AXES.length; i++) {
    if (AXES[i] && AXES[i].key === key) return AXES[i];
  }
  return null;
}

async function reloadAxes() {
  AXIS_TITLES = {};
  try {
    var res = await fetch('/api/dev/trait-axes');
    var data = res.ok ? await res.json() : null;
    if (Array.isArray(data)) {
      AXES = data;
      data.forEach(function(axis) {
        if (axis && axis.key) AXIS_TITLES[axis.key] = axis.title;
      });
      return;
    }
  } catch (err) {
    // сервер недоступен — работаем на дефолтных axisNN
  }
  AXES = FIELDS.map(function(key) {
    var title = defaultAxisTitle(key);
    return { key: key, title: title, defaultTitle: title, overridden: false };
  });
}

// ─── Имя вещества: префикс T{n}_ фиксирован, правится только хвост ───

function nameIdempotencyKey() {
  return crypto.randomUUID ? crypto.randomUUID() : String(Date.now());
}

function validateNamePart(part) {
  if (!part) return 'Имя не может быть пустым';
  if (part.length > 40) return 'Имя длиннее 40 символов';
  if (!/^[A-Za-z0-9_-]+$/.test(part)) {
    return 'Допустимы только латинские буквы, цифры, дефис и подчёркивание';
  }
  return '';
}

function renderNameBlock(row) {
  var prefix = row.prefix || '';
  var editable = row.editable || '';
  return '<div class="field name-field">' +
    '<div class="label-wrap"><label for="namePart">Имя</label></div>' +
    '<div class="name-row">' +
    '<span class="name-prefix" id="namePrefix">' + escapeHtml(prefix) + '</span>' +
    '<input id="namePart" type="text" maxlength="40" autocomplete="off" value="' + escapeHtml(editable) + '">' +
    '</div>' +
    '<div class="name-actions">' +
    '<button class="accent" type="button" onclick="saveName()">Сохранить имя</button>' +
    (row.nameOverridden ? '<button type="button" onclick="resetName()">Сбросить имя</button>' : '') +
    '</div>' +
    '<small>Меняется только часть после ' + escapeHtml(prefix) + '. До 40 символов: латиница, цифры, - и _.</small>' +
    '</div>';
}

async function reloadMaterials() {
  var res = await fetch('/api/dev/materials');
  materials = await res.json();
  byId = {};
  materials.forEach(function(m) { byId[m.ledgerId] = m; });
}

async function saveName() {
  var row = byId[selectedId];
  if (!row) return;

  var part = (document.getElementById('namePart').value || '').trim();
  var problem = validateNamePart(part);
  if (problem) { setStatus(problem); return; }

  var res = await fetch('/api/dev/materials/' + selectedId + '/name', {
    method: 'PUT',
    headers: {
      'Content-Type': 'application/json',
      'Idempotency-Key': nameIdempotencyKey()
    },
    body: JSON.stringify({ name: part })
  });
  var data = await res.json();
  if (!res.ok) {
    setStatus(data.error || (data.errors && data.errors[0]) || 'Имя не сохранилось');
    return;
  }

  await reloadMaterials();
  renderList();
  renderTree();
  renderForm();
  setStatus('Имя сохранено в Data/substance_names.json');
}

async function resetName() {
  var res = await fetch('/api/dev/materials/' + selectedId + '/name', {
    method: 'DELETE',
    headers: { 'Idempotency-Key': nameIdempotencyKey() }
  });
  var data = await res.json();
  if (!res.ok) {
    setStatus(data.error || 'Имя не сбросилось');
    return;
  }

  await reloadMaterials();
  renderList();
  renderTree();
  renderForm();
  setStatus('Имя сброшено к дефолтному');
}

function renderList() {
  var html = '';
  for (var tier = 0; tier <= 3; tier++) {
    html += '<div class="tier-title">' + TIER_TITLES[tier] + '</div>';
    materials.filter(function(m) { return m.tier === tier; }).forEach(function(m) {
      html += '<button type="button" class="mat-item' + (m.ledgerId === selectedId ? ' active' : '') +
        '" onclick="selectMaterial(' + m.ledgerId + ')">' +
        '<img src="/api/icon/-' + m.ledgerId + '" width="16" height="16" alt="">' +
        '<span>#' + m.ledgerId + ' ' + escapeHtml(m.name) + '</span>' +
        (m.overridden ? '<i class="dot-edit" title="Есть правка traits"></i>' : '') +
        (m.recipeOverridden ? '<i class="dot-recipe" title="Изменён рецепт"></i>' : '') +
        '</button>';
    });
  }
  document.getElementById('listPane').innerHTML = html;
}

function renderTreeNode(id, amount) {
  var row = byId[id];
  if (!row) return '';
  var kids = (row.inputs || []).map(function(inp) {
    return renderTreeNode(inp.ledgerId, inp.amount);
  }).join('');
  return '<li><button type="button" onclick="selectMaterial(' + id + ')">' +
    '<img src="/api/icon/-' + id + '" width="16" height="16" alt=""> ' +
    escapeHtml(titleOf(id)) +
    (amount ? ' <span class="amt">× ' + amount + '</span>' : '') +
    '</button>' + (kids ? '<ul>' + kids + '</ul>' : '') + '</li>';
}

function renderTree() {
  var row = byId[selectedId];
  document.getElementById('treeTitle').textContent = row ? titleOf(selectedId) : 'Состав';
  document.getElementById('tree').innerHTML = row ? renderTreeNode(selectedId, row.outputAmount) : '';
  var box = document.getElementById('precursors');
  if (!row || !row.precursors || !row.precursors.length) {
    box.innerHTML = '<p class="note">Прекурсор: это основание дерева, своего рецепта нет.</p>';
    return;
  }
  box.innerHTML = '<p class="note">Партия ' + row.batch + ' квантов раскладывается на прекурсоры:</p>' +
    row.precursors.map(function(p) {
      return '<div class="prec-row"><span>' + escapeHtml(titleOf(p.ledgerId)) + '</span><span>' + p.amount + '</span></div>';
    }).join('');
}

// ─── Ползунки с бюджетом 1000 ───

function renderForm() {
  var row = byId[selectedId];
  var form = document.getElementById('editForm');
  document.getElementById('editTitle').textContent = row ? titleOf(selectedId) : 'Выберите вещество';
  if (!row) { form.innerHTML = ''; return; }

  var isPrecursor = row.tier === 0;
  var totalBudget = isPrecursor ? TOTAL_BUDGET : 0;

  form.innerHTML = renderNameBlock(row) + FIELDS.map(function(field) {
    var val = row.traits[field];
    var baseline = row.baseline[field];
    var isOverridden = val !== baseline;

    if (isPrecursor) {
      // Прекурсоры — редактируемые ползунки
      return '<div class="field">' +
        '<div class="label-wrap"><label for="f_' + field + '">' + escapeHtml(axisTitle(field)) + '</label><small>0–1000</small></div>' +
        '<div class="slider-row">' +
        '<input id="f_' + field + '" type="range" min="0" max="' + TOTAL_BUDGET + '" value="' + val +
        '" oninput="onSliderChange(\'' + field + '\')">' +
        '<input id="n_' + field + '" class="slider-num" type="number" min="0" max="1000" step="1" value="' + val +
        '" oninput="onNumberInput(\'' + field + '\')">' +
        '</div>' +
        (isOverridden
          ? '<small>расчёт: ' + baseline + '</small>'
          : '<small>расчётное</small>') +
        '</div>';
    } else {
      // Соединения — read-only, вычисляются из состава
      return '<div class="field field-ro">' +
        '<div class="label-wrap"><label>' + escapeHtml(axisTitle(field)) + '</label></div>' +
        '<div class="slider-row">' +
        '<span class="slider-val" style="color:var(--text-muted)">' + val + '</span>' +
        '</div>' +
        (isOverridden
          ? '<small>было: ' + baseline + '</small>'
          : '<small>из состава</small>') +
        '</div>';
    }
  }).join('') +
  (isPrecursor
    ? '<div class="field" style="border-top:1px solid var(--border-dim);padding-top:6px;margin-top:4px">' +
      '<div class="label-wrap"><label>Бюджет</label></div>' +
      '<div class="slider-row"><span class="total-budget" id="totalDisplay">1000</span><span class="slider-val">/ 1000</span></div>' +
      '<div class="budget-hint" id="budgetHint"></div>' +
    '</div>'
    : '') +
  renderRecipeEditor(row) +
  renderAxisNamesBlock();

  if (isPrecursor) updateTotal();
}

// ─── Блок имён характеристик ───

function renderAxisNamesBlock() {
  var fields = FIELDS.map(function(key) {
    var title = axisTitle(key);
    var axis = axisRow(key);
    var mark = axis && axis.overridden ? 'своё имя' : 'дефолт';
    return '<div class="field">' +
      '<div class="label-wrap"><label for="ax_' + key + '">' + escapeHtml(title) + '</label>' +
      '<small>' + escapeHtml(key) + '</small></div>' +
      '<input id="ax_' + key + '" type="text" maxlength="40" value="' + escapeHtml(title) + '">' +
      '<small>' + mark + '</small>' +
      '</div>';
  }).join('');

  return '<div class="recipe-section axis-names-section">' +
    '<div class="recipe-title">Имена характеристик</div>' +
    '<p class="note">Ключ в коде не меняется, меняется только подпись. Пустое имя не сохраняется.</p>' +
    fields +
    '<div style="display:flex; gap:8px; flex-wrap:wrap; margin-top:6px;">' +
    '<button class="accent" type="button" onclick="saveAxisNames()">Сохранить имена</button>' +
    '<button type="button" onclick="resetAxisNames()">Сбросить имена</button>' +
    '</div></div>';
}

async function saveAxisNames() {
  var values = [];
  for (var i = 0; i < FIELDS.length; i++) {
    var input = document.getElementById('ax_' + FIELDS[i]);
    var value = ((input && input.value) || '').trim();
    if (!value) { setStatus('Имя не может быть пустым'); return; }
    values.push({ key: FIELDS[i], title: value });
  }

  for (var j = 0; j < values.length; j++) {
    var key = values[j].key;
    if (values[j].title === AXIS_TITLES[key]) continue;
    var res = await fetch('/api/dev/trait-axes/' + key, {
      method: 'PUT',
      headers: {
        'Content-Type': 'application/json',
        'Idempotency-Key': nameIdempotencyKey()
      },
      body: JSON.stringify({ title: values[j].title })
    });
    var data = await res.json();
    if (!res.ok) { setStatus(data.error || 'Имя не сохранилось'); return; }
  }

  await reloadAxes();
  renderForm();
  setStatus('Имена характеристик сохранены в Data/trait_axis_names.json');
}

async function resetAxisNames() {
  var targets = FIELDS.filter(function(key) {
    var axis = axisRow(key);
    return !!axis && axis.overridden === true;
  });
  if (!targets.length) { setStatus('Своих имён нет'); return; }

  for (var i = 0; i < targets.length; i++) {
    var res = await fetch('/api/dev/trait-axes/' + targets[i], {
      method: 'DELETE',
      headers: { 'Idempotency-Key': nameIdempotencyKey() }
    });
    var data = await res.json();
    if (!res.ok) { setStatus(data.error || 'Имя не сбросилось'); return; }
  }

  await reloadAxes();
  renderForm();
  setStatus('Имена характеристик сброшены к axisNN');
}

function updateTotal() {
  var total = 0;
  FIELDS.forEach(function(field) {
    total += Number(document.getElementById('f_' + field).value);
  });
  var el = document.getElementById('totalDisplay');
  el.textContent = String(total);
  el.className = total > TOTAL_BUDGET ? 'total-budget over' : 'total-budget';
  var hint = document.getElementById('budgetHint');
  if (hint) {
    hint.textContent = total > TOTAL_BUDGET ? 'Превышение: ' + total + ' из ' + TOTAL_BUDGET : '';
    hint.className = total > TOTAL_BUDGET ? 'budget-hint over' : 'budget-hint';
  }
}

function clampBudget(value, max) {
  var number = Number(value);
  if (!Number.isFinite(number)) return 0;
  return Math.max(0, Math.min(max, Math.trunc(number)));
}

function onSliderChange(changedField) {
  var slider = document.getElementById('f_' + changedField);
  var value = clampBudget(slider.value, TOTAL_BUDGET);
  slider.value = String(value);
  var number = document.getElementById('n_' + changedField);
  if (number) number.value = String(value);
  updateTotal();
}

function onNumberInput(changedField) {
  var number = document.getElementById('n_' + changedField);
  var value = clampBudget(number.value, TOTAL_BUDGET);
  number.value = String(value);
  var slider = document.getElementById('f_' + changedField);
  if (slider) slider.value = String(value);
  updateTotal();
}

function readForm() {
  var body = {};
  FIELDS.forEach(function(field) {
    body[field] = Number(document.getElementById('f_' + field).value);
  });
  return body;
}

function fillFromRecipe() {
  var row = byId[selectedId];
  if (row.tier !== 0) {
    setStatus('Характеристики соединений вычисляются из состава автоматически.');
    return;
  }
  if (!row || !row.inputs || !row.inputs.length) {
    setStatus('У прекурсора нет состава. Характеристики задаются напрямую.');
    return;
  }
  var total = 0;
  var sums = {};
  FIELDS.forEach(function(field) { sums[field] = 0; });
  row.inputs.forEach(function(inp) {
    var child = byId[inp.ledgerId];
    total += inp.amount;
    FIELDS.forEach(function(field) {
      sums[field] += inp.amount * child.traits[field];
    });
  });

  var vals = {};
  var rawSum = 0;
  FIELDS.forEach(function(field) {
    vals[field] = Math.floor(sums[field] / total);
    rawSum += vals[field];
  });

  // Нормируем к бюджету 1000
  if (rawSum > 0) {
    var scale = TOTAL_BUDGET / rawSum;
    var scaledTotal = 0;
    FIELDS.forEach(function(field, idx) {
      var v = idx === FIELDS.length - 1
        ? TOTAL_BUDGET - scaledTotal
        : Math.floor(vals[field] * scale);
      document.getElementById('f_' + field).value = v;
      document.getElementById('n_' + field).value = String(v);
      scaledTotal += v;
    });
  } else {
    FIELDS.forEach(function(field) {
      document.getElementById('f_' + field).value = 0;
      document.getElementById('n_' + field).value = '0';
    });
  }

  updateTotal();
  setStatus('Поля заполнены из состава и сведены к бюджету 1000. Сохраните, чтобы записать в файл.');
}

// ─── Редактор рецепта (состава) ───

function renderRecipeEditor(row) {
  var tier = row.tier;
  if (tier === 0) {
    return '<div class="recipe-section"><div class="recipe-title">Рецепт (состав)</div>' +
      '<p class="note">Базовый прекурсор, рецепта нет.</p></div>';
  }

  var budget = recipeBudget(tier);
  var ingIds = RECIPE_INGREDIENTS[tier] || [];
  if (!ingIds.length) return '';

  // Собираем текущие значения из row.inputs
  var inputMap = {};
  (row.inputs || []).forEach(function(inp) {
    inputMap[inp.ledgerId] = inp.amount;
  });

  var html = '<div class="recipe-section">' +
    '<div class="recipe-title">Рецепт (состав' +
    (row.recipeOverridden ? ' <span class="recipe-overridden">* изменён</span>' : '') +
    ')</div>';

  ingIds.forEach(function(id) {
    var val = inputMap[id] || 0;
    var label = byId[id]?.name || ('#' + id);
    html += '<div class="field">' +
      '<div class="label-wrap"><label for="r_' + id + '">' + escapeHtml(label) + '</label></div>' +
      '<div class="slider-row">' +
      '<input id="r_' + id + '" type="range" min="0" max="' + budget + '" value="' + val +
      '" oninput="onRecipeSlider(' + id + ', ' + budget + ')">' +
      '<input id="rn_' + id + '" class="slider-num" type="number" min="0" max="' + budget + '" step="1" value="' + val +
      '" oninput="onRecipeNumber(' + id + ', ' + budget + ')">' +
      '</div></div>';
  });

  html += '<div class="field" style="border-top:1px solid var(--border-dim);padding-top:6px;margin-top:4px">' +
    '<div class="label-wrap"><label>Сумма</label></div>' +
    '<div class="slider-row"><span class="total-budget" id="recipeTotalDisplay">' + budget + '</span>' +
    '<span class="slider-val">/ ' + budget + '</span></div>' +
    '<div class="budget-hint" id="recipeHint"></div></div>' +
    '<div style="display:flex; gap:8px; flex-wrap:wrap; margin-top:6px;">' +
    '<button class="accent" type="button" onclick="saveRecipe()">Применить рецепт</button>' +
    (row.recipeOverridden ? '<button type="button" onclick="resetRecipe()">Сбросить рецепт</button>' : '') +
    '</div></div>';

  return html;
}

function readRecipeForm() {
  var row = byId[selectedId];
  var tier = row.tier;
  var ingIds = RECIPE_INGREDIENTS[tier] || [];
  var inputs = [];
  ingIds.forEach(function(id) {
    var val = Number(document.getElementById('r_' + id).value);
    if (val > 0) {
      inputs.push([id, val]);
    }
  });
  return inputs;
}

function updateRecipeTotal() {
  var row = byId[selectedId];
  var tier = row.tier;
  var budget = recipeBudget(tier);
  var ingIds = RECIPE_INGREDIENTS[tier] || [];
  var total = 0;
  ingIds.forEach(function(id) {
    total += Number(document.getElementById('r_' + id).value);
  });
  var el = document.getElementById('recipeTotalDisplay');
  if (el) {
    el.textContent = String(total);
    el.className = total > budget ? 'total-budget over' : 'total-budget';
  }
  var hint = document.getElementById('recipeHint');
  if (hint) {
    hint.textContent = total > budget ? 'Превышение: ' + total + ' из ' + budget : '';
    hint.className = total > budget ? 'budget-hint over' : 'budget-hint';
  }
}

function onRecipeSlider(changedId, budget) {
  var slider = document.getElementById('r_' + changedId);
  var value = clampBudget(slider.value, budget);
  slider.value = String(value);
  var number = document.getElementById('rn_' + changedId);
  if (number) number.value = String(value);
  updateRecipeTotal();
}

function onRecipeNumber(changedId, budget) {
  var number = document.getElementById('rn_' + changedId);
  var value = clampBudget(number.value, budget);
  number.value = String(value);
  var slider = document.getElementById('r_' + changedId);
  if (slider) slider.value = String(value);
  updateRecipeTotal();
}

async function saveRecipe() {
  var row = byId[selectedId];
  var budget = recipeBudget(row.tier);
  var ingIds = RECIPE_INGREDIENTS[row.tier] || [];
  var total = 0;
  ingIds.forEach(function(id) {
    var el = document.getElementById('r_' + id);
    if (el) total += Number(el.value);
  });
  if (total > budget) {
    setStatus('Распределено ' + total + ' из ' + budget + '. Уменьшите значения — сохранение заблокировано.');
    return;
  }
  var inputs = readRecipeForm();
  if (inputs.length === 0) {
    setStatus('Нужен хотя бы один ингредиент с количеством > 0');
    return;
  }

  var body = { inputs: inputs };
  var res = await fetch('/api/dev/recipes/' + selectedId, {
    method: 'PUT',
    headers: {
      'Content-Type': 'application/json',
      'Idempotency-Key': crypto.randomUUID ? crypto.randomUUID() : String(Date.now())
    },
    body: JSON.stringify(body)
  });
  var data = await res.json();
  if (!res.ok) { setStatus(data.error || 'Не сохранилось'); return; }

  // Обновляем данные вещества (traits пересчитались на бэкенде)
  var matRes = await fetch('/api/dev/materials');
  materials = await matRes.json();
  materials.forEach(function(m) { byId[m.ledgerId] = m; });
  renderList();
  renderTree();
  renderForm();
  setStatus('Рецепт сохранён в Data/recipe_overrides.json. Характеристики пересчитаны.');
}

async function resetRecipe() {
  var res = await fetch('/api/dev/recipes/' + selectedId, {
    method: 'DELETE',
    headers: { 'Idempotency-Key': crypto.randomUUID ? crypto.randomUUID() : String(Date.now()) }
  });
  var data = await res.json();
  if (!res.ok) { setStatus(data.error || 'Не сбросилось'); return; }

  // Обновляем данные вещества
  var matRes = await fetch('/api/dev/materials');
  materials = await matRes.json();
  materials.forEach(function(m) { byId[m.ledgerId] = m; });
  renderList();
  renderTree();
  renderForm();
  setStatus('Рецепт сброшен к расчётному из кода.');
}

async function saveTraits() {
  var row = byId[selectedId];
  if (row.tier !== 0) {
    setStatus('Характеристики соединений не редактируются — они вычисляются из состава. Меняйте рецепт.');
    return;
  }
  var total = 0;
  FIELDS.forEach(function(field) {
    total += Number(document.getElementById('f_' + field).value);
  });
  if (total > TOTAL_BUDGET) {
    setStatus('Распределено ' + total + ' из ' + TOTAL_BUDGET + '. Уменьшите значения — сохранение заблокировано.');
    return;
  }
  var body = readForm();
  var res = await fetch('/api/dev/materials/' + selectedId, {
    method: 'PUT',
    headers: {
      'Content-Type': 'application/json',
      'Idempotency-Key': crypto.randomUUID ? crypto.randomUUID() : String(Date.now())
    },
    body: JSON.stringify(body)
  });
  var data = await res.json();
  if (!res.ok) { setStatus(data.error || 'Не сохранилось'); return; }
  replaceRow(data);
  renderList();
  renderTree();
  renderForm();
  setStatus(data.overridden
    ? 'Записано в Data/material_traits.json. Игра уже использует эти числа.'
    : 'Совпадает с расчётом, отдельная правка в файле не нужна.');
}

async function resetTraits() {
  var row = byId[selectedId];
  if (row.tier !== 0) {
    setStatus('У соединений нет отдельных traits для сброса — они вычисляются из рецепта.');
    return;
  }
  var res = await fetch('/api/dev/materials/' + selectedId, {
    method: 'DELETE',
    headers: { 'Idempotency-Key': crypto.randomUUID ? crypto.randomUUID() : String(Date.now()) }
  });
  var data = await res.json();
  if (!res.ok) { setStatus(data.error || 'Не сбросилось'); return; }
  replaceRow(data);
  renderList();
  renderTree();
  renderForm();
  setStatus('Вернул расчётные характеристики.');
}

function selectMaterial(id) {
  selectedId = id;
  renderList();
  renderTree();
  renderForm();
  setStatus('');
}

function replaceRow(data) {
  byId[data.ledgerId] = data;
  materials = materials.map(function(m) { return m.ledgerId === data.ledgerId ? data : m; });
}

async function init() {
  var res = await fetch('/api/dev/materials');
  materials = await res.json();
  materials.forEach(function(m) { byId[m.ledgerId] = m; });
  await reloadAxes();
  selectMaterial(201);
}

init();
