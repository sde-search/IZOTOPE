var MAX_CELLS = 48;
var MAX_MASS = 1000000000000000000000000000000n;
var MIN_SHARE = 10;
var TIER_TITLES = ['Ярус 0 — прекурсоры', 'Ярус 1 — соединения', 'Ярус 2 — материалы', 'Ярус 3 — конгломераты'];

var materials = [];
var materialById = {};
var propertyCatalog = [];
var mechanics = [];
var state = { nextId: 1, cells: [], properties: [], serverShares: {} };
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
  return izoIdempotencyKey();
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

function mechanicFor(key) {
  var normalized = String(key || '').trim().toLowerCase();
  if (!normalized) return null;
  return mechanics.find(function (m) { return m.key === normalized; }) || null;
}

function propertySubstances(property) {
  return ((property && property.substances) || []).map(Number);
}

function cellMass(cell) {
  return normalizeMass(cell.mass);
}

// Доля цели в веществе ячейки, промилле (1000 = 100%). Данные приходят с сервера.
function shareOf(cell, target) {
  if (Number(cell.ledgerId) === 216) return 0;
  var material = materialById[Number(cell.ledgerId)];
  var shares = (material && material.shares) || {};
  return Number(shares[String(target)] || 0);
}

function bestShare(cell, property) {
  var best = 0;
  propertySubstances(property).forEach(function (id) {
    best = Math.max(best, shareOf(cell, id));
  });
  return best;
}

function cellMassValue(cell) {
  var mass = cellMass(cell);
  return mass === null ? null : BigInt(mass);
}

function propertyState(property) {
  var ids = propertySubstances(property);
  var fed = state.cells.filter(function (cell) {
    return cellMass(cell) !== null && bestShare(cell, property) >= MIN_SHARE;
  });

  var cellsMass = 0n;
  var usefulMass = 0n;
  fed.forEach(function (cell) {
    var mass = cellMassValue(cell);
    var share = bestShare(cell, property);
    cellsMass += mass;
    usefulMass += mass * BigInt(share) / 1000n;
  });

  var satisfied = ids.length > 0 && ids.every(function (id) {
    return state.cells.some(function (cell) {
      return cellMass(cell) !== null && shareOf(cell, id) >= MIN_SHARE;
    });
  });

  var efficiency = cellsMass > 0n ? Number(usefulMass * 1000n / cellsMass) : 0;
  return {
    ids: ids,
    count: fed.length,
    satisfied: satisfied,
    cellsMass: cellsMass,
    usefulMass: usefulMass,
    efficiencyPermille: efficiency
  };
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

// Добавляет по ячейке на каждое вещество свойства, если оно ещё не покрыто.
function ensureCellsForProperty(property) {
  var added = 0;
  propertySubstances(property).forEach(function (substance) {
    if (state.cells.length >= MAX_CELLS) return;
    var covered = state.cells.some(function (cell) {
      return cellMass(cell) !== null
        && bestShare(cell, { substances: [substance] }) >= MIN_SHARE;
    });
    if (covered) return;

    var ledgerId = Number(substance);
    state.cells.push({
      id: state.nextId++,
      label: substanceLabel(substance),
      ledgerId: ledgerId,
      mass: '1',
      mode: 'fixed',
      random: defaultRandom(),
      qualityMode: false,
      quality: defaultQuality(ledgerId),
      sampleMass: null,
      sampleLedgerId: null
    });
    added++;
  });

  if (added > 0) {
    renderCells();
    renderProperties();
    renderBadges();
    schedulePreview();
    setStatus('Добавлено ячеек для свойства: ' + added);
  }
  return added;
}

var RANDOM_RULE_LABELS = {
  range: 'Диапазон (ОТ–ДО)',
  weighted: 'Значения с весами',
  choice: 'Выбор из вариантов'
};

function defaultRandom() {
  return { rule: 'range', min: '1', max: '10', step: '1', values: [] };
}

function randomFromNode(node) {
  var random = node.randomMass;
  if (!random) return null;
  return {
    rule: random.rule || 'range',
    min: random.min || '0',
    max: random.max || '0',
    step: random.step || '1',
    values: (random.values || []).map(function (item) {
      return { value: String(item.value || ''), weight: String(item.weight || '1') };
    })
  };
}

function randomValues(cell) {
  return (cell.random.values || []).filter(function (item) {
    return String(item.value || '').trim().length > 0;
  });
}

function randomPayload(cell) {
  var random = cell.random;
  return {
    rule: random.rule,
    min: random.min,
    max: random.max,
    step: random.step,
    values: random.rule === 'range' ? [] : randomValues(cell)
  };
}

function randomSummary(cell) {
  var random = cell.random;
  if (random.rule === 'range')
    return 'Диапазон ' + random.min + '…' + random.max + ' шаг ' + random.step;
  return RANDOM_RULE_LABELS[random.rule] + ': ' + randomValues(cell).map(function (item) {
    return item.value + (random.rule === 'weighted' ? '×' + item.weight : '');
  }).join(', ');
}

function defaultQuality(ledgerId) {
  return {
    rule: 'choice',
    options: [{ ledgerId: Number(ledgerId), weight: '1' }]
  };
}

function qualityFromNode(node) {
  var quality = node.randomSubstance;
  if (!quality) return null;
  return {
    rule: quality.rule || 'choice',
    options: (quality.options || []).map(function (item) {
      return {
        ledgerId: Number(item.ledgerId),
        weight: String(item.weight == null ? '1' : item.weight)
      };
    })
  };
}

function qualityPayload(cell) {
  var quality = cell.quality || defaultQuality(cell.ledgerId);
  return {
    rule: quality.rule,
    options: (quality.options || []).map(function (option) {
      return {
        ledgerId: Number(option.ledgerId),
        weight: String(option.weight || '1')
      };
    })
  };
}

function qualitySummary(cell) {
  var quality = cell.quality || { rule: 'choice', options: [] };
  if (quality.rule === 'weighted') {
    return (quality.options || []).map(function (option) {
      return substanceLabel(option.ledgerId) + '×' + String(option.weight || '1');
    }).join(', ');
  }
  return 'ИЛИ ' + (quality.options || []).map(function (option) {
    return substanceLabel(option.ledgerId);
  }).join(' / ');
}

function nextQualityLedger(cell) {
  var used = {};
  ((cell.quality && cell.quality.options) || []).forEach(function (option) {
    used[Number(option.ledgerId)] = true;
  });
  var free = materials.find(function (material) {
    return !used[Number(material.ledgerId)];
  });
  return free ? Number(free.ledgerId) : Number(cell.ledgerId);
}

function addCell() {
  if (state.cells.length >= MAX_CELLS) {
    setStatus('В чертеже не больше ' + MAX_CELLS + ' ячеек.');
    return;
  }
  var id = state.nextId++;
  var ledgerId = Number(materialOf(null).ledgerId);
  state.cells.push({
    id: id,
    label: 'Ячейка ' + id,
    ledgerId: ledgerId,
    mass: '1',
    mode: 'fixed',
    random: defaultRandom(),
    qualityMode: false,
    quality: defaultQuality(ledgerId),
    sampleMass: null,
    sampleLedgerId: null
  });
  renderCells();
  renderProperties();
  schedulePreview();
}

function removeCell(id) {
  state.cells = state.cells.filter(function (cell) { return cell.id !== id; });
  delete state.serverShares[id];
  renderCells();
  renderProperties();
  schedulePreview();
}

async function rollCellSample(id) {
  var cell = cellById(id);
  if (!cell || cell.mode !== 'random') return;
  if (!currentId) {
    setStatus('Сохраните чертёж, чтобы бросать примеры.');
    return;
  }
  var res = await fetch('/api/dev/blueprints/' + encodeURIComponent(currentId) +
    '/samples?count=1&seed=' + Date.now());
  var data = await res.json().catch(function () { return {}; });
  if (!res.ok || !data.samples || !data.samples.length) {
    setStatus(data.error || 'Не удалось получить пример.');
    return;
  }
  var sample = data.samples[0];
  var match = (sample.cells || []).find(function (item) { return Number(item.id) === id; });
  if (match) {
    cell.sampleMass = String(match.mass);
    if (match.ledgerId !== undefined && match.ledgerId !== null)
      cell.sampleLedgerId = Number(match.ledgerId);
    var el = document.getElementById('cellSample-' + id);
    if (el) el.textContent = sampleText(cell);
  }
}

function sampleText(cell) {
  if (cell.sampleMass == null) return '';
  return cell.sampleLedgerId == null
    ? String(cell.sampleMass)
    : substanceLabel(cell.sampleLedgerId) + ' · ' + String(cell.sampleMass);
}

function randomEditor(cell) {
  var random = cell.random;
  var isRange = random.rule === 'range';
  var fields = isRange
    ? '<div class="random-fields">' +
        '<label class="random-field">ОТ, квант<input class="random-min" type="text" data-cell-id="' + cell.id + '" value="' + escapeHtml(random.min) + '"></label>' +
        '<label class="random-field">ДО, квант<input class="random-max" type="text" data-cell-id="' + cell.id + '" value="' + escapeHtml(random.max) + '"></label>' +
        '<label class="random-field">ШАГ, квант<input class="random-step" type="text" data-cell-id="' + cell.id + '" value="' + escapeHtml(random.step) + '"></label>' +
      '</div>' +
      '<div class="random-note">Случайное целое от ОТ до ДО с шагом ШАГ.</div>' +
      '<div class="random-range"><span>ОТ</span><div class="random-range-track"><i></i></div><span>ДО</span></div>'
    : '<div class="random-values-list">' +
        (random.values || []).map(function (item, index) {
          return '<div class="random-value-row" data-index="' + index + '">' +
            '<input class="random-value" type="text" data-cell-id="' + cell.id + '" data-index="' + index + '" value="' + escapeHtml(item.value) + '" placeholder="значение">' +
            (random.rule === 'weighted'
              ? '<input class="random-weight" type="text" data-cell-id="' + cell.id + '" data-index="' + index + '" value="' + escapeHtml(item.weight) + '" placeholder="вес">'
              : '') +
            '<button class="random-remove" type="button" data-cell-id="' + cell.id + '" data-index="' + index + '">×</button>' +
          '</div>';
        }).join('') +
      '</div>' +
      '<button class="random-add" type="button" data-cell-id="' + cell.id + '">+ значение</button>' +
      '<div class="random-note">' + (random.rule === 'weighted'
        ? 'Чем больше вес, тем чаще выпадает значение.'
        : 'Все варианты равновероятны.') + '</div>';
  return '<div class="random-editor" data-random="' + cell.id + '">' +
    '<label class="random-field">Правило<select class="random-rule" data-cell-id="' + cell.id + '">' +
      Object.keys(RANDOM_RULE_LABELS).map(function (rule) {
        return '<option value="' + rule + '"' + (random.rule === rule ? ' selected' : '') + '>' +
          RANDOM_RULE_LABELS[rule] + '</option>';
      }).join('') + '</select></label>' +
    fields +
    '<div class="random-preview">Пример: <b id="cellSample-' + cell.id + '">' +
      (cell.sampleMass == null ? '—' : escapeHtml(sampleText(cell))) + '</b>' +
      '<button class="random-roll" type="button" data-cell-id="' + cell.id + '">Ещё бросок</button></div>' +
    '</div>';
}

function qualityEditor(cell) {
  var quality = cell.quality || defaultQuality(cell.ledgerId);
  var weighted = quality.rule === 'weighted';
  var rows = (quality.options || []).map(function (option, index) {
    return '<div class="quality-option-row" data-index="' + index + '">' +
      '<select class="quality-ledger" data-cell-id="' + cell.id + '" data-index="' + index + '">' +
        substanceOptions(option.ledgerId) +
      '</select>' +
      (weighted
        ? '<input class="quality-weight" type="text" data-cell-id="' + cell.id + '" data-index="' + index + '" value="' +
          escapeHtml(option.weight == null ? '1' : option.weight) + '" placeholder="вес">'
        : '') +
      '<button class="quality-remove" type="button" data-cell-id="' + cell.id + '" data-index="' + index + '">×</button>' +
      '</div>';
  }).join('');
  return '<div class="quality-editor" data-quality="' + cell.id + '">' +
    '<label class="random-field">Правило<select class="quality-rule" data-cell-id="' + cell.id + '">' +
      '<option value="choice"' + (quality.rule === 'choice' ? ' selected' : '') + '>Выбор вещества</option>' +
      '<option value="weighted"' + (weighted ? ' selected' : '') + '>Вещества с весами</option>' +
    '</select></label>' +
    '<div class="quality-options-list">' + rows + '</div>' +
    '<button class="quality-add" type="button" data-cell-id="' + cell.id + '">+ вещество</button>' +
    '<div class="quality-note">ИЛИ T2 — … / T3 — …: случайный выбор вещества при создании мира.</div>' +
    '</div>';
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
          '<label class="cell-mass-wrap"><span>Масса, квант</span>' +
            '<input class="cell-mass" type="text" inputmode="numeric" data-cell-id="' + cell.id + '" ' +
            'value="' + escapeHtml(massText(cell.mass)) + '" aria-label="Масса, квант"' +
            (cell.mode === 'random' ? ' disabled' : '') + '></label>' +
          '<button class="danger cell-remove" type="button" data-cell-id="' + cell.id + '" aria-label="Удалить ячейку">×</button>' +
        '</div>' +
        '<label class="cell-random-toggle"><input type="checkbox" data-cell-id="' + cell.id + '"' +
          (cell.mode === 'random' ? ' checked' : '') + '> случайная масса</label>' +
        '<label class="cell-quality-toggle"><input type="checkbox" data-cell-id="' + cell.id + '"' +
          (cell.qualityMode ? ' checked' : '') + '> случайное вещество</label>' +
        (cell.mode === 'random' ? randomEditor(cell) : '') +
        (cell.qualityMode ? qualityEditor(cell) : '') +
        '<div class="cell-badges" data-badges="' + cell.id + '"></div>' +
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
      var previousLedgerId = Number(cell.ledgerId);
      cell.ledgerId = Number(select.value);
      if (cell.quality && Array.isArray(cell.quality.options) && cell.quality.options.length === 1
        && Number(cell.quality.options[0].ledgerId) === previousLedgerId) {
        cell.quality.options[0].ledgerId = cell.ledgerId;
      }
      delete state.serverShares[cell.id];
      var head = select.closest('.cell-row').querySelector('.cell-head');
      head.textContent = '#' + cell.id + ' · ' + substanceLabel(cell.ledgerId);
      renderProperties();
      renderBadges();
      schedulePreview();
    });
  });
  list.querySelectorAll('.cell-mass').forEach(function (input) {
    input.addEventListener('input', function () {
      var cell = cellById(Number(input.dataset.cellId));
      if (!cell) return;
      cell.mass = input.value;
      delete state.serverShares[cell.id];
      var raw = String(input.value).trim();
      if (raw && !/^[0-9]+$/.test(raw))
        setStatus('Количество в ячейке #' + cell.id + ': только цифры.');
      renderProperties();
      renderBadges();
      schedulePreview();
    });
  });
  list.querySelectorAll('.cell-random-toggle input').forEach(function (input) {
    input.addEventListener('change', function () {
      var cell = cellById(Number(input.dataset.cellId));
      if (!cell) return;
      cell.mode = input.checked ? 'random' : 'fixed';
      if (cell.mode === 'random') cell.mass = cell.random.min || '1';
      cell.sampleMass = null;
      renderCells();
      renderProperties();
      schedulePreview();
    });
  });
  list.querySelectorAll('.random-rule').forEach(function (select) {
    select.addEventListener('change', function () {
      var cell = cellById(Number(select.dataset.cellId));
      if (!cell) return;
      cell.random.rule = select.value;
      renderCells();
      schedulePreview();
    });
  });
  list.querySelectorAll('.random-min, .random-max, .random-step').forEach(function (input) {
    input.addEventListener('input', function () {
      var cell = cellById(Number(input.dataset.cellId));
      if (!cell) return;
      if (input.classList.contains('random-min')) cell.random.min = input.value;
      if (input.classList.contains('random-max')) cell.random.max = input.value;
      if (input.classList.contains('random-step')) cell.random.step = input.value;
      cell.mass = cell.random.min || '0';
      cell.sampleMass = null;
      renderProperties();
      renderBadges();
      schedulePreview();
    });
  });
  list.querySelectorAll('.random-value, .random-weight').forEach(function (input) {
    input.addEventListener('input', function () {
      var cell = cellById(Number(input.dataset.cellId));
      if (!cell) return;
      var index = Number(input.dataset.index);
      if (!cell.random.values[index]) return;
      if (input.classList.contains('random-value')) cell.random.values[index].value = input.value;
      else cell.random.values[index].weight = input.value;
      cell.sampleMass = null;
      schedulePreview();
    });
  });
  list.querySelectorAll('.random-add').forEach(function (button) {
    button.addEventListener('click', function () {
      var cell = cellById(Number(button.dataset.cellId));
      if (!cell) return;
      cell.random.values.push({ value: '1', weight: '1' });
      renderCells();
      schedulePreview();
    });
  });
  list.querySelectorAll('.random-remove').forEach(function (button) {
    button.addEventListener('click', function () {
      var cell = cellById(Number(button.dataset.cellId));
      if (!cell) return;
      cell.random.values.splice(Number(button.dataset.index), 1);
      renderCells();
      schedulePreview();
    });
  });
  list.querySelectorAll('.random-roll').forEach(function (button) {
    button.addEventListener('click', function () {
      rollCellSample(Number(button.dataset.cellId));
    });
  });
  list.querySelectorAll('.cell-quality-toggle input').forEach(function (input) {
    input.addEventListener('change', function () {
      var cell = cellById(Number(input.dataset.cellId));
      if (!cell) return;
      cell.qualityMode = input.checked;
      if (cell.qualityMode) {
        if (!cell.quality || !Array.isArray(cell.quality.options) || !cell.quality.options.length)
          cell.quality = defaultQuality(cell.ledgerId);
        cell.sampleMass = null;
        cell.sampleLedgerId = null;
      }
      renderCells();
      renderBadges();
      schedulePreview();
    });
  });
  list.querySelectorAll('.quality-rule').forEach(function (select) {
    select.addEventListener('change', function () {
      var cell = cellById(Number(select.dataset.cellId));
      if (!cell) return;
      if (!cell.quality) cell.quality = defaultQuality(cell.ledgerId);
      cell.quality.rule = select.value;
      cell.sampleMass = null;
      cell.sampleLedgerId = null;
      renderCells();
      schedulePreview();
    });
  });
  list.querySelectorAll('.quality-ledger').forEach(function (select) {
    select.addEventListener('change', function () {
      var cell = cellById(Number(select.dataset.cellId));
      if (!cell || !cell.quality) return;
      var index = Number(select.dataset.index);
      if (!cell.quality.options[index]) return;
      cell.quality.options[index].ledgerId = Number(select.value);
      cell.sampleMass = null;
      cell.sampleLedgerId = null;
      renderBadges();
      schedulePreview();
    });
  });
  list.querySelectorAll('.quality-weight').forEach(function (input) {
    input.addEventListener('input', function () {
      var cell = cellById(Number(input.dataset.cellId));
      if (!cell || !cell.quality) return;
      var index = Number(input.dataset.index);
      if (!cell.quality.options[index]) return;
      cell.quality.options[index].weight = input.value;
      cell.sampleMass = null;
      cell.sampleLedgerId = null;
      renderBadges();
      schedulePreview();
    });
  });
  list.querySelectorAll('.quality-add').forEach(function (button) {
    button.addEventListener('click', function () {
      var cell = cellById(Number(button.dataset.cellId));
      if (!cell) return;
      if (!cell.quality) cell.quality = defaultQuality(cell.ledgerId);
      if (!Array.isArray(cell.quality.options)) cell.quality.options = [];
      cell.quality.options.push({ ledgerId: nextQualityLedger(cell), weight: '1' });
      cell.sampleMass = null;
      cell.sampleLedgerId = null;
      renderCells();
      schedulePreview();
    });
  });
  list.querySelectorAll('.quality-remove').forEach(function (button) {
    button.addEventListener('click', function () {
      var cell = cellById(Number(button.dataset.cellId));
      if (!cell || !cell.quality || !Array.isArray(cell.quality.options)) return;
      cell.quality.options.splice(Number(button.dataset.index), 1);
      cell.sampleMass = null;
      cell.sampleLedgerId = null;
      renderCells();
      schedulePreview();
    });
  });
  list.querySelectorAll('.cell-remove').forEach(function (button) {
    button.addEventListener('click', function () {
      removeCell(Number(button.dataset.cellId));
    });
  });

  renderBadges();
}

function cellById(id) {
  return state.cells.find(function (cell) { return cell.id === id; });
}

function applyServerCells(data) {
  if (!data || !Array.isArray(data.cells)) return;
  var map = {};
  data.cells.forEach(function (cell) {
    map[Number(cell.id)] = Array.isArray(cell.shares) ? cell.shares : [];
    var local = cellById(Number(cell.id));
    if (local && (cell.sampleMass !== undefined || cell.sampleLedgerId !== undefined)) {
      if (cell.sampleMass !== undefined) local.sampleMass = cell.sampleMass;
      if (cell.sampleLedgerId !== undefined) {
        local.sampleLedgerId = cell.sampleLedgerId == null ? null : Number(cell.sampleLedgerId);
      }
      var el = document.getElementById('cellSample-' + local.id);
      if (el) el.textContent = local.sampleMass == null ? '—' : sampleText(local);
    }
  });
  state.serverShares = map;
  renderBadges();
}

function qualityBadge(cell) {
  if (!cell || !cell.qualityMode) return '';
  return '<span class="badge scatter quality">качество · ' +
    escapeHtml(qualitySummary(cell)) + '</span>';
}

// Бейджи под количеством: доля каждого свойства и полезная масса, иначе «балласт».
function renderBadges() {
  var attached = state.properties
    .map(function (use) { return propertyById(use.propertyId); })
    .filter(Boolean);

  document.querySelectorAll('#cellList .cell-badges').forEach(function (box) {
    var id = Number(box.dataset.badges);
    var cell = cellById(id);
    if (!cell || cellMass(cell) === null) {
      box.innerHTML = qualityBadge(cell);
      return;
    }

    var shares = state.serverShares[id];
    if (!shares) {
      shares = [];
      attached.forEach(function (property) {
        var share = bestShare(cell, property);
        if (share < MIN_SHARE) return;
        var useful = cellMassValue(cell) * BigInt(share) / 1000n;
        shares.push({
          propertyId: property.id,
          title: property.title,
          sharePermille: share,
          usefulMass: useful.toString()
        });
      });
    }

    var scatter = (cell.mode === 'random'
      ? '<span class="badge scatter">разброс · ' + escapeHtml(randomSummary(cell)) + '</span>'
      : '') + qualityBadge(cell);
    if (Number(cell.ledgerId) === 216) {
      box.innerHTML = scatter + '<span class="badge ballast">шлак не материал, пока не расщеплён</span>';
      return;
    }
    if (!shares.length) {
      box.innerHTML = scatter + '<span class="badge ballast">балласт</span>';
      return;
    }

    box.innerHTML = scatter + shares.map(function (share) {
      return '<span class="badge">' + escapeHtml(share.title) + ': ' +
        (Number(share.sharePermille) / 10) + '% (' + escapeHtml(share.usefulMass) + ' полезных)</span>';
    }).join('');
  });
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
    var status = propertyState(property);
    var names = status.ids.map(substanceLabel).join(', ');
    var mark = status.satisfied
      ? '<span class="prop-ok">выполнено</span>'
      : '<span class="prop-bad">не заполнено (нужно ≥ 1%)</span>';
    var coverage = (status.efficiencyPermille / 10);
    var coverageText = (status.satisfied && status.efficiencyPermille === 0)
      ? '<1%'
      : coverage + '%';
    var key = String(property.reader || '').trim().toLowerCase();
    var mechanic = mechanicFor(key);
    var channelText = !key
      ? 'канал: не задан'
      : (mechanic ? 'канал: ' + key + ' → ' + mechanic.title : 'без потребителя');
    var paramsSource = property.parameterSamples || property.params || {};
    var paramsText = Object.keys(paramsSource).map(function (name) {
      return name + '=' + paramsSource[name];
    }).join(', ');
    return '<div class="prop-item">' +
      '<div class="stat-row"><span>' + escapeHtml(property.title) + ' ← ' + escapeHtml(names || '(вещества не выбраны)') + '</span>' +
        '<button class="danger" type="button" data-drop="' + escapeHtml(use.propertyId) + '">снять</button></div>' +
      '<div class="stat-row"><span>ячеек: ' + status.count + ' · покрытие: ' + coverageText +
        ' · полезная масса: ' + status.usefulMass.toString() + ' из ' + status.cellsMass.toString() +
        ' · обязательно: </span>' + mark + '</div>' +
      '<div class="stat-row"><span>' + escapeHtml(channelText) + '</span></div>' +
      (paramsText ? '<div class="stat-row"><span>параметры: ' + escapeHtml(paramsText) + '</span></div>' : '') +
      (property.description ? '<div class="note">свойство: ' + escapeHtml(property.description) + '</div>' : '') +
      (mechanic && mechanic.description ? '<div class="note">механика: ' + escapeHtml(mechanic.description) + '</div>' : '') +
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
      state.serverShares = {};
      renderProperties();
      renderBadges();
      schedulePreview();
    });
  });

  var select = document.getElementById('addProperty');
  if (select) {
    select.addEventListener('change', function () {
      if (!select.value) return;
      var property = propertyById(select.value);
      state.properties.push({ propertyId: select.value });
      state.serverShares = {};
      var added = property ? ensureCellsForProperty(property) : 0;
      if (!added) {
        renderProperties();
        renderBadges();
        schedulePreview();
      }
    });
  }
}

// ---------- Превью ----------

var previewTimer = 0;

function schedulePreview() {
  clearTimeout(previewTimer);
  previewTimer = setTimeout(refreshPreview, 250);
}

function roleList() {
  return document.getElementById('bpRoles').value
    .split(',')
    .map(function (role) { return role.trim(); })
    .filter(function (role) { return role.length > 0; });
}

function requestBody(fallbackName) {
  return {
    blueprintId: currentId || null,
    name: document.getElementById('bpName').value.trim() || fallbackName,
    category: document.getElementById('bpCategory').value,
    roles: roleList(),
    nodes: state.cells.map(nodePayload),
    properties: state.properties.map(function (use) { return { propertyId: use.propertyId }; })
  };
}

function nodePayload(cell) {
  var payload = {
    id: cell.id,
    label: String(cell.label || '').trim(),
    ledgerId: Number(cell.ledgerId),
    mass: cell.mode === 'random' ? '0' : (cellMass(cell) || '0')
  };
  if (cell.mode === 'random') payload.randomMass = randomPayload(cell);
  if (cell.qualityMode) payload.randomSubstance = qualityPayload(cell);
  return payload;
}

function renderPreview(data) {
  var box = document.getElementById('previewStats');
  var stats = (data && (data.stats || data.objectStats)) || {};
  var html = '';
  html += '<div class="stat-row"><span>Ячеек</span><span>' + state.cells.length + '</span></div>';
  html += '<div class="stat-row"><span>Итого масса, квант</span><span id="previewMass">' +
    escapeHtml(data && data.totalMass !== undefined ? data.totalMass : (stats.totalMass || '0')) + '</span></div>';

  var byLedger = (data && data.byLedger) || [];
  byLedger.forEach(function (row) {
    html += '<div class="stat-row"><span>' + escapeHtml(row.name || ('#' + row.ledgerId)) + '</span><span>' +
      escapeHtml(row.mass) + '</span></div>';
  });

  var roleStats = data && data.roleStatsAvailable === true;
  html += '<div class="stat-row"><span>Скорость</span><span id="previewSpeed">' +
    (roleStats ? escapeHtml(stats.maxSpeed) + ' ед./ч' : '—') + '</span></div>';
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

  var channels = (data && Array.isArray(data.channels)) ? data.channels : [];
  html += '<div class="tier-title" style="margin-top:8px">Каналы объекта</div>';
  html += '<div class="note">Оценка канала — не итоговые ТТХ; окончательные числа появятся после постройки объекта.</div>';
  if (!channels.length) {
    html += '<div class="note">Каналов нет: у подключённых свойств пустые ключи.</div>';
  } else {
    channels.forEach(function (channel) {
      var pct = (Number(channel.efficiencyPermille) / 10);
      var value;
      if (channel.value === null || channel.value === undefined) {
        value = 'потребителя нет';
      } else if (channel.kind === 'flag') {
        value = channel.value ? 'да' : 'нет';
      } else {
        value = channel.value + (channel.unit ? ' ' + channel.unit : '');
      }
      var name = channel.key + (channel.title ? ' → ' + channel.title : '');
      html += '<div class="stat-row"><span>' + escapeHtml(name) + '</span><span>' +
        pct + '% · ' + escapeHtml(channel.usefulMass) + ' из ' + escapeHtml(channel.cellsMass) +
        ' · ' + escapeHtml(value) + '</span></div>';
    });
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
    applyServerCells(data);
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

  var roles = roleList();
  if (roles.length > 10)
    errors.push('Ролей не больше 10.');
  var seenRoles = {};
  roles.forEach(function (role) {
    if (!/^[a-z0-9_.-]{1,40}$/.test(role))
      errors.push('Роль «' + role + '»: только a-z, 0-9, _, ., - (до 40 символов).');
    else if (seenRoles[role])
      errors.push('Роль «' + role + '» повторяется.');
    else
      seenRoles[role] = true;
  });

  state.cells.forEach(function (cell) {
    var label = String(cell.label || '').trim();
    if (label.length < 1 || label.length > 40)
      errors.push('Метка ячейки #' + cell.id + ': от 1 до 40 символов.');
    if (cell.mode === 'random') {
      if (!['range', 'weighted', 'choice'].includes(cell.random.rule))
        errors.push('Ячейка #' + cell.id + ': неизвестное правило случайности.');
      if (cell.random.rule === 'range') {
        if (!/^[0-9]+$/.test(String(cell.random.min)) || !/^[0-9]+$/.test(String(cell.random.max)))
          errors.push('Ячейка #' + cell.id + ': min и max — целые числа.');
        if (!/^[0-9]+$/.test(String(cell.random.step)) || Number(cell.random.step) <= 0)
          errors.push('Ячейка #' + cell.id + ': шаг больше нуля.');
        if (Number(cell.random.min) <= 0 || Number(cell.random.min) > Number(cell.random.max))
          errors.push('Ячейка #' + cell.id + ': min больше нуля и не больше max.');
      } else if (!randomValues(cell).length) {
        errors.push('Ячейка #' + cell.id + ': нужен хотя бы один вариант.');
      } else if (randomValues(cell).some(function (item) {
        return !/^[0-9]+$/.test(item.value) || !/^[0-9]+$/.test(item.weight) || Number(item.weight) <= 0;
      })) {
        errors.push('Ячейка #' + cell.id + ': значения и веса — целые, веса больше нуля.');
      }
    } else {
      var raw = String(cell.mass == null ? '' : cell.mass).trim();
      if (!/^[0-9]+$/.test(raw))
        errors.push('Количество в ячейке #' + cell.id + ': только цифры.');
      else if (cellMass(cell) === null)
        errors.push('Количество в ячейке #' + cell.id + ' должно быть больше нуля.');
    }
    if (cell.qualityMode) {
      var quality = cell.quality || {};
      var options = Array.isArray(quality.options) ? quality.options : [];
      if (!['choice', 'weighted'].includes(quality.rule))
        errors.push('Ячейка #' + cell.id + ': неизвестное правило случайного вещества.');
      if (!options.length)
        errors.push('Ячейка #' + cell.id + ': добавьте хотя бы одно вещество для случайного выбора.');
      var usedLedgers = {};
      options.forEach(function (option) {
        var ledgerId = Number(option.ledgerId);
        if (!materialById[ledgerId])
          errors.push('Ячейка #' + cell.id + ': неизвестное вещество в случайном выборе.');
        var weight = String(option.weight == null ? '' : option.weight).trim();
        if (!/^[0-9]+$/.test(weight) || Number(weight) <= 0)
          errors.push('Ячейка #' + cell.id + ': веса веществ — целые числа больше нуля.');
        if (usedLedgers[ledgerId])
          errors.push('Ячейка #' + cell.id + ': вещество «' + substanceLabel(ledgerId) + '» повторяется в случайном выборе.');
        usedLedgers[ledgerId] = true;
      });
    }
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
        return cellMass(cell) !== null && shareOf(cell, id) >= MIN_SHARE;
      });
      if (!filled)
        errors.push('В чертеже нет ячейки, содержащей вещество «' + substanceLabel(id) + '» (минимум 1%).');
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
  applyServerCells(data);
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
  document.getElementById('bpRoles').value = (data.roles || []).join(', ');
  var sampleById = {};
  var sampleLedgerById = {};
  (data.cells || []).forEach(function (cell) {
    sampleById[Number(cell.id)] = cell.sampleMass;
    if (cell.sampleLedgerId !== undefined && cell.sampleLedgerId !== null)
      sampleLedgerById[Number(cell.id)] = Number(cell.sampleLedgerId);
  });
  state.cells = (data.nodes || []).map(function (node) {
    var random = randomFromNode(node);
    var quality = qualityFromNode(node);
    var nodeId = Number(node.id);
    var nodeLedgerId = Number(node.ledgerId);
    return {
      id: nodeId,
      label: node.label || ('Ячейка ' + node.id),
      ledgerId: nodeLedgerId,
      mass: massText(node.mass),
      mode: random ? 'random' : 'fixed',
      random: random || defaultRandom(),
      qualityMode: !!quality,
      quality: quality || defaultQuality(nodeLedgerId),
      sampleMass: sampleById[nodeId] || null,
      sampleLedgerId: sampleLedgerById[nodeId] || null
    };
  });
  state.properties = (data.properties || []).map(function (use) {
    return { propertyId: use.propertyId };
  });
  state.nextId = state.cells.reduce(function (max, cell) { return Math.max(max, cell.id); }, 0) + 1;
  state.serverShares = {};
  applyServerCells(data);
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
  if (currentId === id) {
    currentId = '';
    document.getElementById('bpRoles').value = '';
  }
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

async function loadMechanics() {
  var res = await fetch('/api/dev/mechanics');
  if (!res.ok) return;
  var payload = await res.json().catch(function () { return []; });
  mechanics = Array.isArray(payload) ? payload : [];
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
  await loadMechanics();
  await loadMaterials();
  renderCells();
  renderProperties();
  await loadSaved();
  refreshPreview();
}

init();
