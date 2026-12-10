'use strict';

// Страница «Схема сборки»: статическая цепочка уровней и три живых примера.
// Все числа берутся из API текущего мира. Пустой ответ или ошибка превью
// не роняют страницу: карточка пишет «нет свойства» / «нет чертежа».

var state = {
  properties: [],
  mechanics: [],
  blueprints: [],
  materials: [],
  ship: null,        // превью выбранного корабля (/api/dev/blueprints/{id})
  shipId: '',        // id из списка чертежей
  shipError: '',     // текст ошибки списка/превью
  apiErrors: []
};

var FUEL_TEXT = '101'; // Protium: топливо по умолчанию

function byId(id) {
  return document.getElementById(id);
}

function escapeHtml(value) {
  return String(value == null ? '' : value).replace(/[&<>"']/g, function (ch) {
    return ({ '&': '&amp;', '<': '&lt;', '>': '&gt;', '"': '&quot;', "'": '&#39;' })[ch];
  });
}

// Большие целые удобнее читать с пробелами: 50000 → 50 000.
function fmtBig(value) {
  var text = value === null || value === undefined ? '' : String(value).trim();
  if (!/^\d+$/.test(text)) return text;
  return text.replace(/\B(?=(\d{3})+(?!\d))/g, ' ');
}

function formatValue(value) {
  if (value === null || value === undefined || value === '') return '—';
  var text = String(value);
  if (/^\d+$/.test(text)) return fmtBig(text);
  if (text.length > 42) return text.slice(0, 39) + '…';
  return text;
}

function percent(permille) {
  var value = Number(permille);
  if (!isFinite(value)) return '—';
  return (value / 10).toFixed(1).replace('.0', '') + '%';
}

function normalizeKey(value) {
  return String(value == null ? '' : value).trim().toLowerCase();
}

function setStatus(text) {
  var node = byId('flowStatus');
  if (node) node.textContent = text;
}

// --- API ---------------------------------------------------------------

async function getJson(url) {
  try {
    var response = await fetch(url, { headers: { Accept: 'application/json' } });
    var body = null;
    try {
      body = await response.json();
    } catch (error) {
      body = null;
    }
    if (!response.ok) {
      return { __error: (body && (body.error || body.title)) || ('HTTP ' + response.status) };
    }
    return body;
  } catch (error) {
    return { __error: 'API недоступен' };
  }
}

function listOf(body, key) {
  if (Array.isArray(body)) return body;
  if (body && typeof body === 'object' && key && Array.isArray(body[key])) return body[key];
  return [];
}

function pickShip(list) {
  var withRole = list.filter(function (item) {
    return Array.isArray(item.roles) && item.roles.indexOf('player_start') >= 0;
  });
  if (withRole.length) return withRole[0];

  var ships = list.filter(function (item) {
    return normalizeKey(item.category) === 'ship';
  });
  return ships.length ? ships[0] : null;
}

async function loadShip() {
  state.ship = null;
  state.shipId = '';
  state.shipError = '';

  var chosen = pickShip(state.blueprints);
  if (!chosen) {
    state.shipError = 'нет чертежа';
    return;
  }

  state.shipId = chosen.blueprintId || '';
  if (!state.shipId) {
    state.shipError = 'у чертежа нет id';
    return;
  }

  var detail = await getJson('/api/dev/blueprints/' + encodeURIComponent(state.shipId));
  if (detail && detail.__error) {
    // Превью может ответить 400 с {error}: показываем текст, не падаем.
    state.shipError = String(detail.__error);
    return;
  }
  if (!detail || typeof detail !== 'object') {
    state.shipError = 'пустой ответ превью';
    return;
  }
  state.ship = detail;
}

// --- Общие помощники отрисовки ----------------------------------------

function materialName(ledgerId) {
  var found = null;
  state.materials.forEach(function (item) {
    if (found) return;
    if (String(item.ledgerId) === String(ledgerId)) found = item;
  });
  return found && found.name ? found.name : ('#' + ledgerId);
}

function findProperty(key) {
  var hit = null;
  state.properties.forEach(function (property) {
    if (hit) return;
    if (normalizeKey(property.reader) === key) hit = property;
  });
  return hit;
}

function findMechanic(key) {
  var hit = null;
  state.mechanics.forEach(function (mechanic) {
    if (hit) return;
    if (normalizeKey(mechanic.key) === key) hit = mechanic;
  });
  return hit;
}

function shipCells() {
  return state.ship && Array.isArray(state.ship.cells)
    ? state.ship.cells
    : [];
}

function channelOf(detail, key) {
  if (!detail || !Array.isArray(detail.channels)) return null;
  var hit = null;
  detail.channels.forEach(function (channel) {
    if (hit) return;
    if (normalizeKey(channel.key) === key) hit = channel;
  });
  return hit;
}

function shareOf(cell, propertyId) {
  if (!cell || !Array.isArray(cell.shares)) return null;
  var hit = null;
  cell.shares.forEach(function (share) {
    if (hit) return;
    if (share.propertyId === propertyId) hit = share;
  });
  return hit ? hit.sharePermille : null;
}

function paramRows(property, mechanic) {
  var rows = [];
  var params = (property && property.params) || {};
  var known = {};

  (mechanic && Array.isArray(mechanic.parameters) ? mechanic.parameters : []).forEach(function (field) {
    known[field.name] = true;
    var value = params[field.name] !== undefined ? params[field.name] : field.defaultValue;
    rows.push({
      name: field.name,
      title: field.title || field.name,
      value: value,
      unit: field.unit || '',
      note: field.description || ''
    });
  });

  Object.keys(params).forEach(function (name) {
    if (known[name]) return;
    rows.push({ name: name, title: name, value: params[name], unit: '', note: '' });
  });

  return rows;
}

function paramsHtml(rows) {
  if (!rows.length) return '<div class="empty">параметров нет</div>';
  return '<div class="kv-list">' + rows.map(function (row) {
    return '<div class="kv-row" data-param="' + escapeHtml(row.name || '') + '">' +
      '<span class="kv-key">' + escapeHtml(row.title) + '</span>' +
      '<span class="kv-val">' + escapeHtml(formatValue(row.value)) +
      (row.unit ? ' <span class="unit">' + escapeHtml(row.unit) + '</span>' : '') + '</span>' +
      '<span class="kv-note">' + escapeHtml(row.note) + '</span>' +
      '</div>';
  }).join('') + '</div>';
}

function chipsHtml(property) {
  var list = property && Array.isArray(property.substances) ? property.substances : [];
  if (!list.length) return '<div class="empty">вещества не заданы</div>';
  return '<div class="flow-mini">' + list.map(function (id) {
    return '<span class="chip">' + escapeHtml(materialName(id)) +
      '<small>' + escapeHtml(id) + '</small></span>';
  }).join('') + '</div>';
}

function cellsTable(cells, propertyId) {
  if (!cells.length) return '<div class="empty">нет подходящих ячеек</div>';
  var withShare = !!propertyId;

  var html = '<table class="cell-table"><thead><tr>' +
    '<th>Ячейка</th><th>Вещество</th><th class="num">Масса, квант</th>' +
    (withShare ? '<th class="num">Доля</th>' : '') +
    '</tr></thead><tbody>';

  cells.forEach(function (cell) {
    var name = materialName(cell.ledgerId);
    var label = cell.label ? String(cell.label) : '';
    var cellText = '#' + (cell.id !== null && cell.id !== undefined ? cell.id : '?');
    if (label && label !== name) cellText += ' · ' + label;

    html += '<tr><td>' + escapeHtml(cellText) + '</td>' +
      '<td>' + escapeHtml(name) +
      ' <span class="unit">' + escapeHtml(cell.ledgerId) + '</span></td>' +
      '<td class="num">' + escapeHtml(fmtBig(cell.mass)) + '</td>';
    if (withShare) {
      var share = shareOf(cell, propertyId);
      html += '<td class="num">' + (share === null ? '—' : escapeHtml(percent(share))) + '</td>';
    }
    html += '</tr>';
  });

  return html + '</tbody></table>';
}

function totalsHtml(rows) {
  return '<ul class="totals">' + rows.map(function (row) {
    return '<li data-total="' + escapeHtml(row.key) + '">' +
      '<span>' + escapeHtml(row.label) + '</span>' +
      '<b>' + escapeHtml(row.value) + '</b>' +
      (row.unit ? '<span class="unit">' + escapeHtml(row.unit) + '</span>' : '') +
      '</li>';
  }).join('') + '</ul>';
}

function lineHtml(label, value) {
  return '<p class="example-line"><b>' + escapeHtml(label) + ':</b> ' + escapeHtml(value) + '</p>';
}

// --- Пример A. Топливо -------------------------------------------------

function tankCapacity(tankProperty, tankMechanic) {
  var channel = state.ship ? channelOf(state.ship, 'tank') : null;
  if (channel && channel.value !== null && channel.value !== undefined) {
    return { value: channel.value, unit: channel.unit || 'квант', source: 'канал tank на чертеже корабля' };
  }

  if (tankProperty && tankProperty.params && tankProperty.params.capacity !== undefined) {
    return { value: tankProperty.params.capacity, unit: 'квант', source: 'параметр capacity свойства tank' };
  }

  var field = null;
  (tankMechanic && Array.isArray(tankMechanic.parameters) ? tankMechanic.parameters : []).forEach(function (item) {
    if (!field && normalizeKey(item.name) === 'capacity') field = item;
  });
  if (field && field.defaultValue !== undefined) {
    return { value: field.defaultValue, unit: field.unit || 'квант', source: 'умолчание механики tank' };
  }

  return null;
}

function renderFuel() {
  var body = byId('fuelBody');
  var tag = byId('fuelTag');
  if (!body) return;

  var fuelProperty = findProperty('fuel');
  var tankProperty = findProperty('tank');
  var fuelMechanic = findMechanic('fuel');
  var tankMechanic = findMechanic('tank');
  var property = fuelProperty || tankProperty;

  if (!property) {
    tag.textContent = 'нет свойства';
    body.innerHTML = '<div class="empty">нет свойства fuel или tank</div>';
    return;
  }

  var key = normalizeKey(property.reader);
  var mechanic = findMechanic(key);
  tag.textContent = 'reader: ' + key;

  // Параметры топливного закона: умолчания механики fuel, поверх — свойство fuel.
  var fuelParams = {};
  if (fuelMechanic) {
    fuelMechanic.parameters.forEach(function (item) {
      if (item.defaultValue !== undefined) fuelParams[item.name] = item.defaultValue;
    });
  }
  if (fuelProperty && fuelProperty.params) {
    Object.keys(fuelProperty.params).forEach(function (name) {
      fuelParams[name] = fuelProperty.params[name];
    });
  }
  var hasFuelLaw = !!(fuelMechanic || fuelProperty);

  function fuelValue(name) {
    if (!hasFuelLaw || fuelParams[name] === undefined) return '—';
    return formatValue(fuelParams[name]);
  }

  var html = lineHtml('Свойство', property.title + ' · ' + property.id + ' · канал ' + key);
  if (fuelProperty && tankProperty && fuelProperty.id !== tankProperty.id) {
    html += lineHtml('Бак', tankProperty.title + ' · ' + tankProperty.id + ' · канал tank');
  }
  if (property.description) {
    html += '<p class="example-note">' + escapeHtml(property.description) + '</p>';
  }
  html += '<div class="example-sub">Параметры</div>' + paramsHtml(paramRows(property, mechanic));
  html += '<div class="example-sub">Вещества</div>' + chipsHtml(property);

  var fuelIds = [FUEL_TEXT];
  if (tankProperty && Array.isArray(tankProperty.substances)) {
    tankProperty.substances.forEach(function (id) { fuelIds.push(String(id)); });
  }
  if (fuelProperty && Array.isArray(fuelProperty.substances)) {
    fuelProperty.substances.forEach(function (id) { fuelIds.push(String(id)); });
  }

  var cells = shipCells().filter(function (cell) {
    return fuelIds.indexOf(String(cell.ledgerId)) >= 0;
  });

  html += '<div class="example-sub">Ячейки корабля: топливо и бак</div>';
  if (!state.ship) {
    html += '<div class="empty">' + escapeHtml(state.shipError || 'нет чертежа') + '</div>';
  } else {
    html += cellsTable(cells, property.id);
  }

  var capacity = tankCapacity(tankProperty, tankMechanic);
  html += '<div class="example-sub">Итог</div>' + totalsHtml([
    {
      key: 'capacity',
      label: 'Ёмкость бака',
      value: capacity ? formatValue(capacity.value) : '—',
      unit: capacity ? capacity.unit : ''
    },
    { key: 'burn', label: 'Расход в час', value: fuelValue('burn_per_hour'), unit: 'квант/ч' },
    { key: 'harvest', label: 'Сбор на стоянке', value: fuelValue('harvest_silence'), unit: 'квант/ч' },
    { key: 'pulse', label: 'Цена импульса', value: fuelValue('pulse_cost'), unit: 'квант' }
  ]);

  var notes = [];
  notes.push('Закон топлива: механика fuel ' + (fuelMechanic ? 'подключена' : 'не подключена') +
    ', свойство fuel ' + (fuelProperty ? 'есть' : 'нет') + '.');
  if (capacity) notes.push('Ёмкость взята из: ' + capacity.source + '.');
  if (fuelValue('harvest_active') !== '—') {
    notes.push('При включённой антенне сбор ' + fuelValue('harvest_active') + ' квант/ч' +
      (fuelValue('receive_penalty_permille') !== '—'
        ? ', надбавка за приём ' + fuelValue('receive_penalty_permille') + ' ‰.'
        : '.'));
  }
  html += '<p class="example-note">' + escapeHtml(notes.join(' ')) + '</p>';

  body.innerHTML = html;
}

// --- Пример B. Скорость ------------------------------------------------

function renderSpeed() {
  var body = byId('speedBody');
  var tag = byId('speedTag');
  if (!body) return;

  var property = findProperty('speed');
  if (!property) {
    tag.textContent = 'нет свойства';
    body.innerHTML = '<div class="empty">нет свойства speed</div>';
    return;
  }

  var key = normalizeKey(property.reader);
  var mechanic = findMechanic(key);
  tag.textContent = 'reader: ' + key;

  var html = lineHtml('Свойство', property.title + ' · ' + property.id + ' · канал ' + key);
  if (property.description) {
    html += '<p class="example-note">' + escapeHtml(property.description) + '</p>';
  }
  html += '<div class="example-sub">Параметры</div>' + paramsHtml(paramRows(property, mechanic));
  html += '<div class="example-sub">Вещества</div>' + chipsHtml(property);

  var cell = null;
  shipCells().forEach(function (item) {
    if (!cell && Number(item.ledgerId) === 101) cell = item;
  });

  html += '<div class="example-sub">Ячейка 101 на корабле</div>';
  if (!state.ship) {
    html += '<div class="empty">' + escapeHtml(state.shipError || 'нет чертежа') + '</div>';
  } else {
    html += cellsTable(cell ? [cell] : [], property.id);
  }

  var channel = state.ship ? channelOf(state.ship, 'speed') : null;
  html += '<div class="example-sub">Итог</div>' + totalsHtml([
    {
      key: 'usefulMass',
      label: 'Полезная масса',
      value: channel && channel.usefulMass !== undefined ? formatValue(channel.usefulMass) : '—',
      unit: 'квант'
    },
    {
      key: 'cellsMass',
      label: 'Масса ячеек',
      value: channel && channel.cellsMass !== undefined ? formatValue(channel.cellsMass) : '—',
      unit: 'квант'
    },
    {
      key: 'share',
      label: 'Покрытие канала',
      value: channel && channel.efficiencyPermille !== undefined ? percent(channel.efficiencyPermille) : '—',
      unit: ''
    },
    {
      key: 'value',
      label: 'Скорость',
      value: channel && channel.value !== undefined ? formatValue(channel.value) : '—',
      unit: channel && channel.unit ? channel.unit : 'ед./ч'
    }
  ]);

  if (!state.ship) {
    html += '<p class="example-note">Канал speed считается в превью чертежа — без чертежа корабля значения нет.</p>';
  }
  body.innerHTML = html;
}

// --- Пример C. Корабль -------------------------------------------------

function statusLabel(status) {
  var map = {
    active: 'работает',
    pending: 'нет механики',
    uncovered: 'не покрыто',
    draft: 'черновик'
  };
  return map[status] || status || '—';
}

function shipPropertiesHtml(detail) {
  var scores = Array.isArray(detail.propertyScores) ? detail.propertyScores : [];
  if (!scores.length) {
    var uses = Array.isArray(detail.properties) ? detail.properties : [];
    if (!uses.length) return '<div class="empty">свойства не подключены</div>';
    return '<div class="flow-mini">' + uses.map(function (use) {
      var id = use.propertyId || use.PropertyId || '?';
      return '<span class="chip">' + escapeHtml(id) + '</span>';
    }).join('') + '</div>';
  }

  var html = '<table class="prop-table"><thead><tr>' +
    '<th>Свойство</th><th>Канал</th><th>Статус</th><th class="num">Полезная масса</th>' +
    '</tr></thead><tbody>';
  scores.forEach(function (item) {
    html += '<tr><td>' + escapeHtml(item.title) + '</td>' +
      '<td>' + escapeHtml(item.reader || '—') + '</td>' +
      '<td class="status-' + escapeHtml(item.status || '') + '">' +
      escapeHtml(statusLabel(item.status)) + '</td>' +
      '<td class="num">' + escapeHtml(formatValue(item.usefulMass)) + '</td></tr>';
  });
  return html + '</tbody></table>';
}

function channelTotals(detail) {
  var labels = { speed: 'Скорость', tank: 'Бак', cargo: 'Трюм' };
  return Object.keys(labels).map(function (key) {
    var channel = channelOf(detail, key);
    return {
      key: key,
      label: labels[key],
      value: channel && channel.value !== undefined ? formatValue(channel.value) : '—',
      unit: channel && channel.unit ? channel.unit : ''
    };
  });
}

function renderShip() {
  var body = byId('shipBody');
  var tag = byId('shipTag');
  if (!body) return;

  if (!state.shipId) {
    tag.textContent = 'нет чертежа';
    body.innerHTML = '<div class="empty">нет чертежа с ролью player_start или категорией Ship</div>';
    return;
  }

  var detail = state.ship;
  if (!detail) {
    tag.textContent = 'ошибка';
    body.innerHTML = '<div class="empty error-note">' +
      escapeHtml(state.shipError || 'чертёж недоступен') + '</div>';
    return;
  }

  var roles = Array.isArray(detail.roles) ? detail.roles : [];
  tag.textContent = (detail.category || 'Custom') + (roles.length ? ' · ' + roles.join(', ') : '');

  var html = lineHtml('Чертёж', (detail.name || '—') + ' · ' + (detail.blueprintId || state.shipId));
  html += lineHtml('Категория', detail.category || 'Custom');
  html += lineHtml('Роль', roles.length ? roles.join(', ') : 'нет');
  html += lineHtml('Масса', formatValue(detail.totalMass) + ' квант');
  html += '<div class="example-sub">Ячейки</div>' + cellsTable(shipCells(), '');
  html += '<div class="example-sub">Свойства</div>' + shipPropertiesHtml(detail);
  html += '<div class="example-sub">Итоги каналов</div>' + totalsHtml(channelTotals(detail));

  body.innerHTML = html;
}

// --- Запуск ------------------------------------------------------------

function paintIcons() {
  if (typeof uiIcon !== 'function') return;
  var icons = { fuelIcon: 'fuel', speedIcon: 'speed', shipIcon: 'ship' };
  Object.keys(icons).forEach(function (nodeId) {
    var node = byId(nodeId);
    if (node) node.innerHTML = uiIcon(icons[nodeId], 16);
  });
}

function summary() {
  var parts = [
    'Свойств: ' + state.properties.length,
    'Механик: ' + state.mechanics.length,
    'Чертежей: ' + state.blueprints.length
  ];
  if (state.ship) parts.push('корабль: ' + (state.ship.name || state.shipId));
  if (state.apiErrors.length) parts.push('API: ' + state.apiErrors.join('; '));
  return parts.join(' · ');
}

async function load() {
  setStatus('Читаю API…');
  state.apiErrors = [];

  var results = await Promise.all([
    getJson('/api/dev/properties'),
    getJson('/api/dev/mechanics'),
    getJson('/api/dev/blueprints'),
    getJson('/api/dev/materials')
  ]);

  var names = ['свойства', 'механики', 'чертежи', 'вещества'];
  results.forEach(function (body, index) {
    if (body && body.__error) {
      state.apiErrors.push(names[index] + ': ' + body.__error);
    }
  });

  state.properties = listOf(results[0], 'properties');
  state.mechanics = listOf(results[1]);
  state.blueprints = listOf(results[2]);
  state.materials = listOf(results[3]);

  await loadShip();
  renderFuel();
  renderSpeed();
  renderShip();
  setStatus(summary());
}

paintIcons();
load().catch(function (error) {
  setStatus('Ошибка загрузки: ' + (error && error.message ? error.message : 'неизвестно'));
});
