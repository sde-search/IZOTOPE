var MAX_CELLS = 48;
var MAX_MASS = (1n << 128n) - 1n;
var TIER_TITLES = ['Ярус 0 — прекурсоры', 'Ярус 1 — соединения', 'Ярус 2 — материалы', 'Ярус 3 — конгломераты'];

var materials = [];
var materialById = {};
var propertyCatalog = [];
var state = { nextId: 1, cells: [], properties: [] };
var currentId = '';

// Экранирует и текст, и кавычки: значение годится и для разметки, и для атрибута.
function escapeHtml(s) {
  return String(s).replace(/[&<>"']/g, function (c) {
    return ({ '&': '&amp;', '<': '&lt;', '>': '&gt;', '"': '&quot;', "'": '&#39;' })[c];
  });
}

function setStatus(text) {
  document.getElementById('statusPill').textContent = text;
}

function idemKey() {
  return (window.crypto && crypto.randomUUID) ? crypto.randomUUID() : String(Date.now());
}

function materialOf(id) {
  return materialById[id] || materials[0] || { ledgerId: 201, name: '#201', tier: 2 };
}

// Имя вещества — латиница с тировым префиксом (T1_compound00). Номер — запасной вариант.
function substanceLabel(id) {
  var material = materialById[Number(id)];
  return (material && material.name) || ('#' + id);
}

// 1 ячейка, 2 ячейки, 5 ячеек.
function cellsWord(count) {
  var mod10 = count % 10;
  var mod100 = count % 100;
  if (mod10 === 1 && mod100 !== 11) return 'ячейка';
  if (mod10 >= 2 && mod10 <= 4 && (mod100 < 12 || mod100 > 14)) return 'ячейки';
  return 'ячеек';
}

// Строка цифр → нормализованная строка или null, если это не положительная масса UInt128.
function normalizeMass(text) {
  var s = String(text == null ? '' : text).trim();
  if (!/^[0-9]+$/.test(s)) return null;
  var value = BigInt(s);
  if (value <= 0n || value > MAX_MASS) return null;
  return s.replace(/^0+(?=\d)/, '');
}

function massText(value) {
  if (value === null || value === undefined || value === '') return '0';
  return String(value);
}

function propertyById(id) {
  return propertyCatalog.find(function (p) { return p.id === id; });
}

function propertySubstances(property) {
  return ((property && property.substances) || []).map(Number);
}

function cellMass(cell) {
  return normalizeMass(cell.mass);
}

function propertyState(property) {
  var ids = propertySubstances(property);
  var cells = state.cells.filter(function (cell) {
    return ids.indexOf(Number(cell.ledgerId)) !== -1 && cellMass(cell) !== null;
  });
  var satisfied = ids.length > 0 && ids.every(function (id) {
    return state.cells.some(function (cell) {
      return Number(cell.ledgerId) === id && cellMass(cell) !== null;
    });
  });
  return { ids: ids, count: cells.length, satisfied: satisfied };
}

// ---------- Ячейки ----------

function substanceOptions(selectedId) {
  var html = '';
  for (var tier = 0; tier <= 3; tier++) {
    var group = materials.filter(function (m) { return m.tier === tier; });
    if (!group.length) continue;
    html += '<optgroup label="' + escapeHtml(TIER_TITLES[tier]) + '">';
    group.forEach(function (m) {
      var selected = Number(selectedId) === Number(m.ledgerId) ? ' selected' : '';
      html += '<option value="' + m.ledgerId + '"' + selected + '>' +
        escapeHtml('#' + m.ledgerId + ' ' + m.name) + '</option>';
    });
    html += '</optgroup>';
  }
  return html;
}

function addCell() {
  if (state.cells.length >= MAX_CELLS) {
    setStatus('В чертеже не больше ' + MAX_CELLS + ' ячеек.');
    return;
  }
  var id = state.nextId++;
  state.cells.push({
    id: id,
    label: 'Ячейка ' + id,
    ledgerId: Number(materialOf(null).ledgerId),
    mass: '1'
  });
  renderCells();
  renderProperties();
  schedulePreview();
}

function removeCell(id) {
  state.cells = state.cells.filter(function (cell) { return cell.id !== id; });
  renderCells();
  renderProperties();
  schedulePreview();
}

function renderCells() {
  var list = document.getElementById('cellList');
  var hint = document.getElementById('emptyHint');
  document.getElementById('cellCount').textContent = state.cells.length + ' ' + cellsWord(state.cells.length);
  hint.style.display = state.cells.length ? 'none' : 'flex';

  list.innerHTML = state.cells.map(function (cell) {
    return '' +
      '<div class="cell-row" data-cell="' + cell.id + '">' +
        '<div class="cell-head">#' + cell.id + ' · ' + escapeHtml(substanceLabel(cell.ledgerId)) + '</div>' +
        '<div class="cell-grid">' +
          '<input class="cell-label" type="text" data-cell-id="' + cell.id + '" maxlength="40" ' +
            'value="' + escapeHtml(cell.label) + '" aria-label="Метка ячейки">' +
          '<select class="cell-substance" data-cell-id="' + cell.id + '" aria-label="Вещество">' +
            substanceOptions(cell.ledgerId) +
          '</select>' +
          '<input class="cell-mass" type="text" inputmode="numeric" data-cell-id="' + cell.id + '" ' +
            'value="' + escapeHtml(massText(cell.mass)) + '" aria-label="Количество, кванты">' +
          '<button class="danger cell-remove" type="button" data-cell-id="' + cell.id + '" aria-label="Удалить ячейку">×</button>' +
        '</div>' +
      '</div>';
  }).join('');

  list.querySelectorAll('.cell-label').forEach(function (input) {
    input.addEventListener('input', function () {
      var cell = cellById(Number(input.dataset.cellId));
      if (cell) cell.label = input.value;
    });
  });
  list.querySelectorAll('.cell-substance').forEach(function (select) {
    select.addEventListener('change', function () {
      var cell = cellById(Number(select.dataset.cellId));
      if (!cell) return;
      cell.ledgerId = Number(select.value);
      var head = select.closest('.cell-row').querySelector('.cell-head');
      head.textContent = '#' + cell.id + ' · ' + substanceLabel(cell.ledgerId);
      renderProperties();
      schedulePreview();
    });
  });
  list.querySelectorAll('.cell-mass').forEach(function (input) {
    input.addEventListener('input', function () {
      var cell = cellById(Number(input.dataset.cellId));
      if (!cell) return;
      cell.mass = input.value;
      var raw = String(input.value).trim();
      if (raw && !/^[0-9]+$/.test(raw))
        setStatus('Количество в ячейке #' + cell.id + ': только цифры.');
      renderProperties();
      schedulePreview();
    });
  });
  list.querySelectorAll('.cell-remove').forEach(function (button) {
    button.addEventListener('click', function () {
      removeCell(Number(button.dataset.cellId));
    });
  });
}

function cellById(id) {
  return state.cells.find(function (cell) { return cell.id === id; });
}

// ---------- Свойства ----------

function renderProperties() {
  var box = document.getElementById('propertyEditor');
  document.getElementById('propertyCount').textContent = String(state.properties.length);

  var attached = state.properties.map(function (use) {
    var property = propertyById(use.propertyId);
    if (!property) {
      return '<div class="prop-item"><div class="stat-row"><span>' + escapeHtml(use.propertyId) + '</span>' +
        '<button class="danger" type="button" data-drop="' + escapeHtml(use.propertyId) + '">снять</button></div></div>';
    }
    var names = propertyState(property).ids.map(substanceLabel).join(', ');
    var status = propertyState(property);
    var mark = status.satisfied
      ? '<span class="prop-ok">заполнено</span>'
      : '<span class="prop-bad">не заполнено · обязательно</span>';
    return '<div class="prop-item">' +
      '<div class="stat-row"><span>' + escapeHtml(property.title) + ' ← ' + escapeHtml(names || '(вещества не выбраны)') + '</span>' +
        '<button class="danger" type="button" data-drop="' + escapeHtml(use.propertyId) + '">снять</button></div>' +
      '<div class="stat-row"><span>ячеек: ' + status.count + '</span>' + mark + '</div>' +
      '</div>';
  }).join('');

  var available = propertyCatalog.filter(function (p) {
    return !state.properties.some(function (use) { return use.propertyId === p.id; });
  });
  var options = available.map(function (p) {
    return '<option value="' + escapeHtml(p.id) + '">' + escapeHtml(p.title) + (p.draft ? ' · процесс' : '') + '</option>';
  }).join('');

  box.innerHTML = attached +
    '<div class="field"><select id="addProperty"><option value="">Подключить свойство</option>' + options + '</select></div>';

  box.querySelectorAll('button[data-drop]').forEach(function (button) {
    button.addEventListener('click', function () {
      state.properties = state.properties.filter(function (use) { return use.propertyId !== button.dataset.drop; });
      renderProperties();
      schedulePreview();
    });
  });

  var select = document.getElementById('addProperty');
  if (select) {
    select.addEventListener('change', function () {
      if (!select.value) return;
      state.properties.push({ propertyId: select.value });
      renderProperties();
      schedulePreview();
    });
  }
}

// ---------- Превью ----------

var previewTimer = 0;

function schedulePreview() {
  clearTimeout(previewTimer);
  previewTimer = setTimeout(refreshPreview, 250);
}

function requestBody(fallbackName) {
  return {
    blueprintId: currentId || null,
    name: document.getElementById('bpName').value.trim() || fallbackName,
    category: document.getElementById('bpCategory').value,
    nodes: state.cells.map(nodePayload),
    properties: state.properties.map(function (use) { return { propertyId: use.propertyId }; })
  };
}

function nodePayload(cell) {
  return {
    id: cell.id,
    label: String(cell.label || '').trim(),
    ledgerId: Number(cell.ledgerId),
    mass: cellMass(cell) || '0'
  };
}

function renderPreview(data) {
  var box = document.getElementById('previewStats');
  var stats = (data && (data.stats || data.objectStats)) || {};
  var html = '';
  html += '<div class="stat-row"><span>Ячеек</span><span>' + state.cells.length + '</span></div>';
  html += '<div class="stat-row"><span>Общая масса</span><span id="previewMass">' +
    escapeHtml(data && data.totalMass !== undefined ? data.totalMass : (stats.totalMass || '0')) + '</span></div>';

  var byLedger = (data && data.byLedger) || [];
  byLedger.forEach(function (row) {
    html += '<div class="stat-row"><span>' + escapeHtml(row.name || ('#' + row.ledgerId)) + '</span><span>' +
      escapeHtml(row.mass) + '</span></div>';
  });

  var roleStats = data && data.roleStatsAvailable === true;
  html += '<div class="stat-row"><span>Скорость</span><span id="previewSpeed">' +
    (roleStats ? escapeHtml(stats.maxSpeed) + ' ед/ч' : '—') + '</span></div>';
  html += '<div class="stat-row"><span>Бак</span><span>' +
    (roleStats ? escapeHtml(stats.tankCapacity || '0') : '—') + '</span></div>';
  html += '<div class="stat-row"><span>Сканер</span><span>' +
    (roleStats ? 'по составу' : '—') + '</span></div>';
  html += '<div class="stat-row"><span>Щит</span><span>' + escapeHtml(stats.shieldRating || 0) + '</span></div>';
  html += '<div class="stat-row"><span>Жизнеобеспечение</span><span>' + escapeHtml(stats.bioSupportRating || 0) + '</span></div>';
  html += '<div class="stat-row"><span>Расход топлива</span><span>' + escapeHtml(stats.fuelDeltaPermille || 0) + '‰</span></div>';
  if (!roleStats) {
    html += '<div class="note">Скорость, бак и сканер считаются по ролям слотов: нужны роли (двигатель/бак/сканер).</div>';
  }
  box.innerHTML = html;
}

async function refreshPreview() {
  var box = document.getElementById('previewStats');
  var stateEl = document.getElementById('previewState');
  if (!state.cells.length) {
    box.innerHTML = '<div class="note">Добавьте ячейки, чтобы увидеть массу и ТТХ.</div>';
    stateEl.textContent = '—';
    return;
  }
  try {
    var res = await fetch('/api/dev/blueprints/preview', {
      method: 'POST',
      headers: { 'Content-Type': 'application/json', 'Idempotency-Key': idemKey() },
      body: JSON.stringify(requestBody('Просмотр'))
    });
    var data = await res.json().catch(function () { return {}; });
    if (!res.ok) {
      stateEl.textContent = 'не заполнено';
      box.innerHTML = '<div class="note">' +
        escapeHtml((data.errors && data.errors[0]) || data.error || 'Превью не построено') + '</div>';
      return;
    }
    stateEl.textContent = 'готово';
    renderPreview(data);
  } catch (err) {
    stateEl.textContent = 'нет связи';
    box.innerHTML = '<div class="note">Сервер не ответил на превью.</div>';
  }
}

// ---------- Сохранение ----------

function validateLocal() {
  var errors = [];
  var name = document.getElementById('bpName').value.trim();
  if (name.length < 1 || name.length > 80)
    errors.push('Название чертежа: от 1 до 80 символов.');
  if (!state.cells.length)
    errors.push('Добавьте хотя бы одну ячейку.');
  if (state.cells.length > MAX_CELLS)
    errors.push('В чертеже от 1 до ' + MAX_CELLS + ' ячеек.');

  state.cells.forEach(function (cell) {
    var label = String(cell.label || '').trim();
    if (label.length < 1 || label.length > 40)
      errors.push('Метка ячейки #' + cell.id + ': от 1 до 40 символов.');
    var raw = String(cell.mass == null ? '' : cell.mass).trim();
    if (!/^[0-9]+$/.test(raw))
      errors.push('Количество в ячейке #' + cell.id + ': только цифры.');
    else if (cellMass(cell) === null)
      errors.push('Количество в ячейке #' + cell.id + ' должно быть больше нуля.');
  });

  state.properties.forEach(function (use) {
    var property = propertyById(use.propertyId);
    if (!property) return;
    var ids = propertySubstances(property);
    if (!ids.length) {
      errors.push('У свойства «' + property.title + '» не выбраны вещества.');
      return;
    }
    ids.forEach(function (id) {
      var filled = state.cells.some(function (cell) {
        return Number(cell.ledgerId) === id && cellMass(cell) !== null;
      });
      if (!filled)
        errors.push('В чертеже нет ячейки с веществом «' + substanceLabel(id) + '» и массой больше нуля.');
    });
  });

  return errors;
}

async function saveBlueprint() {
  var errors = validateLocal();
  if (errors.length) {
    setStatus(errors[0]);
    return;
  }
  var res = await fetch('/api/dev/blueprints', {
    method: 'PUT',
    headers: { 'Content-Type': 'application/json', 'Idempotency-Key': idemKey() },
    body: JSON.stringify(requestBody('Чертёж'))
  });
  var data = await res.json().catch(function () { return {}; });
  if (!res.ok) {
    setStatus((data.errors && data.errors[0]) || data.error || 'Не удалось сохранить');
    return;
  }
  currentId = data.blueprintId;
  setStatus('Сохранено: ' + data.blueprintId + '. Чертёж доступен в каталоге игры.');
  if (data.stats) renderPreview(data);
  await loadSaved();
}

// ---------- Список сохранённых ----------

async function loadSaved() {
  var res = await fetch('/api/dev/blueprints');
  var list = res.ok ? await res.json().catch(function () { return []; }) : [];
  if (!Array.isArray(list)) list = [];
  document.getElementById('savedCount').textContent = String(list.length);
  var box = document.getElementById('savedList');
  box.innerHTML = '';
  if (!list.length) {
    box.innerHTML = '<div class="note">Пока нет сохранённых чертежей</div>';
    return;
  }
  list.forEach(function (bp) {
    var row = document.createElement('div');
    row.className = 'saved-item';
    row.innerHTML = '<button type="button" data-open="' + escapeHtml(bp.blueprintId) + '">' +
      escapeHtml(bp.name + ' · ' + bp.category) + '</button>' +
      '<button class="danger" type="button" data-delete="' + escapeHtml(bp.blueprintId) + '">×</button>';
    box.appendChild(row);
  });
  box.querySelectorAll('button[data-open]').forEach(function (button) {
    button.addEventListener('click', function () { openSaved(button.dataset.open); });
  });
  box.querySelectorAll('button[data-delete]').forEach(function (button) {
    button.addEventListener('click', function () { deleteSaved(button.dataset.delete); });
  });
}

async function openSaved(id) {
  var res = await fetch('/api/dev/blueprints/' + encodeURIComponent(id));
  if (!res.ok) {
    setStatus('Чертёж не открылся.');
    return;
  }
  var data = await res.json();
  currentId = data.blueprintId || id;
  document.getElementById('bpName').value = data.name || '';
  document.getElementById('bpCategory').value = data.category || 'Custom';
  state.cells = (data.nodes || []).map(function (node) {
    return {
      id: Number(node.id),
      label: node.label || ('Ячейка ' + node.id),
      ledgerId: Number(node.ledgerId),
      mass: massText(node.mass)
    };
  });
  state.properties = (data.properties || []).map(function (use) {
    return { propertyId: use.propertyId };
  });
  state.nextId = state.cells.reduce(function (max, cell) { return Math.max(max, cell.id); }, 0) + 1;
  renderCells();
  renderProperties();
  setStatus('Открыт ' + currentId + '. Общая масса: ' + massText(data.totalMass) + '.');
  if (data.stats) renderPreview(data);
  else await refreshPreview();
}

async function deleteSaved(id) {
  if (!window.confirm('Удалить чертёж ' + id + '?')) return;
  await fetch('/api/dev/blueprints/' + encodeURIComponent(id), {
    method: 'DELETE',
    headers: { 'Idempotency-Key': idemKey() }
  });
  if (currentId === id) currentId = '';
  await loadSaved();
  setStatus('Удалён ' + id + '.');
}

async function deleteCurrent() {
  if (!currentId) {
    setStatus('Сначала сохраните или откройте чертёж.');
    return;
  }
  await deleteSaved(currentId);
}

// ---------- Старт ----------

async function loadProperties() {
  var res = await fetch('/api/dev/properties');
  if (!res.ok) return;
  var payload = await res.json().catch(function () { return {}; });
  propertyCatalog = Array.isArray(payload && payload.properties) ? payload.properties : [];
}

async function loadMaterials() {
  var res = await fetch('/api/dev/blueprint-materials');
  if (!res.ok) return;
  var payload = await res.json().catch(function () { return []; });
  materials = Array.isArray(payload) ? payload : [];
  materials.sort(function (a, b) {
    return a.tier === b.tier
      ? String(a.name).localeCompare(String(b.name))
      : a.tier - b.tier;
  });
  materialById = {};
  materials.forEach(function (material) { materialById[Number(material.ledgerId)] = material; });
}

async function init() {
  await loadProperties();
  await loadMaterials();
  renderCells();
  renderProperties();
  await loadSaved();
  refreshPreview();
}

init();
