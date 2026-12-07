var allBlueprints = [];
var selectedBpId = null;

function iconImg(entityId, size) {
  size = size || 16;
  return '<img src="/api/icon/' + entityId + '" width="' + size + '" height="' + size + '" class="game-icon" alt="">';
}

function iconIdForBlueprint(bp) {
  switch (bp.resultTemplate) {
    case 'PlayerShip': return -1001;
    case 'Star': return -301;
    case 'RockyPlanet': case 'GasPlanet': case 'Planet': return -305;
    case 'Container': return -1500;
    case 'Probe': return -1501;
    case 'Drone': return -1502;
    case 'Debris': return -318;
    case 'ShipModule':
      switch (bp.category) {
        case 'Hull': return -201;
        case 'Engine': return -208;
        case 'Scanner': return -202;
        case 'Tank': return -213;
        case 'LifeSupport': return -205;
        case 'CargoBay': return -1500;
        default: return -202;
      }
    case 'CelestialLayer':
      switch (bp.category) {
        case 'StarCore': return -301;
        case 'StarShell': return -302;
        case 'PlanetCore': return -305;
        case 'PlanetShell': return -311;
        default: return -301;
      }
    default: return 0;
  }
}

function escapeHtml(str) {
  if (str == null) return '';
  var d = document.createElement('div');
  d.appendChild(document.createTextNode(String(str)));
  return d.innerHTML;
}

function formatLedgers(ledgers) {
  if (!ledgers || ledgers.length === 0) return 'Любое';
  return ledgers.map(function(l) { return 'Ledger ' + escapeHtml(l); }).join(', ');
}

function formatMass(val) {
  if (val == null) return '-';
  var n = typeof val === 'string' ? BigInt(val) : BigInt(val);
  if (n === 0n) return '0';
  if (n === 340282366920938463463374607431768211455n) return 'без предела';
  if (n >= 1000000n) return (n / 1000000n).toString() + 'M';
  if (n >= 1000n) return (n / 1000n).toString() + 'K';
  return n.toString();
}

function renderBlueprint(bp) {
  var hasSlots = bp.slots && bp.slots.length > 0;
  var slotCount = hasSlots ? bp.slots.length : 0;
  var requiredCount = hasSlots ? bp.slots.filter(function(s) { return s.required; }).length : 0;
  var optionalCount = slotCount - requiredCount;

  var slotsHtml = '';
  if (hasSlots) {
    var rows = bp.slots.map(function(s) {
      var kindClass = s.kind === 'material' ? 'slot-mat' : 'slot-mod';
      var kindLabel = s.kind === 'material' ? 'MAT' : 'MOD';
      var reqClass = s.required ? 'slot-req' : 'slot-opt';
      var reqLabel = s.required ? 'обязательный' : 'опциональный';
      var extra = '';
      if (s.kind === 'material') {
        extra = '<tr><td colspan="4" style="padding:0.15rem 0.6rem 0.4rem;border:none;font-size:0.68rem;color:var(--text-dim);">' +
          'Разрешённые Ledger: ' + formatLedgers(s.allowedLedgers) +
          ' · масса: ' + formatMass(s.minMass) + ' .. ' + formatMass(s.maxMass) +
          '</td></tr>';
      } else if (s.acceptsCategory) {
        extra = '<tr><td colspan="4" style="padding:0.15rem 0.6rem 0.4rem;border:none;font-size:0.68rem;color:var(--text-dim);">' +
          'Принимает категорию: <strong>' + escapeHtml(s.acceptsCategory) + '</strong>' +
          '</td></tr>';
      }
      return '<tr><td><span class="' + kindClass + '">' + escapeHtml(s.slotId) + '</span></td>' +
        '<td><span class="' + kindClass + '">' + kindLabel + '</span></td>' +
        '<td><span class="' + reqClass + '">' + reqLabel + '</span></td></tr>' + extra;
    }).join('');
    slotsHtml =
      '<table><thead><tr><th>Слот</th><th>Тип</th><th>Обязательность</th></tr></thead><tbody>' + rows + '</tbody></table>';
  }

  var bpIconId = iconIdForBlueprint(bp);
  return '<div class="bp-card" id="bp-' + escapeHtml(bp.blueprintId) + '">' +
    '<div class="bp-header" onclick="toggleSlots(\'' + escapeHtml(bp.blueprintId) + '\')">' +
    iconImg(bpIconId, 16) + ' ' +
    '<span class="bp-id">' + escapeHtml(bp.displayName || bp.blueprintId) + '</span>' +
    (bp.displayName ? '<span class="bp-template">' + escapeHtml(bp.blueprintId) + '</span>' : '') +
    '<span class="bp-category">' + escapeHtml(bp.category) + '</span>' +
    '<span class="bp-template">→ ' + escapeHtml(bp.resultTemplate) + '</span>' +
    '<span class="bp-toggle" id="toggle-' + escapeHtml(bp.blueprintId) + '">▼ ' + slotCount + ' слотов (' + requiredCount + ' обяз. + ' + optionalCount + ' опц.)</span>' +
    '</div>' +
    '<div class="bp-slots' + (selectedBpId === bp.blueprintId ? ' open' : '') + '" id="slots-' + escapeHtml(bp.blueprintId) + '">' +
    slotsHtml +
    '</div>' +
    '</div>';
}

function toggleSlots(bpId) {
  var el = document.getElementById('slots-' + bpId);
  if (!el) return;
  var isOpen = el.classList.toggle('open');
  selectedBpId = isOpen ? bpId : null;
  var toggle = document.getElementById('toggle-' + bpId);
  if (toggle) toggle.textContent = (isOpen ? '▲' : '▼') + ' ' +
    (el.querySelectorAll('tr').length - 1) + ' слотов';
}

function applyFilters() {
  var cat = document.getElementById('filterCategory').value;
  var kind = document.getElementById('filterKind').value;
  var query = document.getElementById('filterSearch').value.toLowerCase().trim();

  var filtered = allBlueprints.filter(function(bp) {
    if (cat && bp.category !== cat) return false;
    if (kind) {
      var hasKind = bp.slots && bp.slots.some(function(s) { return s.kind === kind; });
      if (!hasKind) return false;
    }
    if (query) {
      var name = (bp.displayName || '').toLowerCase();
      if (bp.blueprintId.toLowerCase().indexOf(query) < 0 &&
          bp.category.toLowerCase().indexOf(query) < 0 &&
          name.indexOf(query) < 0) return false;
    }
    return true;
  });

  var container = document.getElementById('blueprintList');
  var info = document.getElementById('countInfo');
  info.textContent = filtered.length + ' из ' + allBlueprints.length + ' чертежей';

  if (filtered.length === 0) {
    container.innerHTML = '<p class="empty-state">Нет чертежей, соответствующих фильтру.</p>';
    return;
  }

  var html = '';
  for (var i = 0; i < filtered.length; i++) {
    html += renderBlueprint(filtered[i]);
  }
  container.innerHTML = html;
}

function updateClock() {
  var el = document.getElementById('serverClock');
  if (!el) return;
  var now = new Date();
  el.textContent = '⏱ ' + now.toLocaleTimeString('ru-RU', { hour12: false });
}

async function loadBlueprints() {
  var container = document.getElementById('blueprintList');
  var info = document.getElementById('countInfo');
  var footer = document.getElementById('footerInfo');
  try {
    var res = await fetch('/api/blueprints');
    if (!res.ok) throw new Error('HTTP ' + res.status);
    allBlueprints = await res.json();

    // Собираем уникальные категории для фильтра
    var cats = {};
    for (var i = 0; i < allBlueprints.length; i++) {
      cats[allBlueprints[i].category] = true;
    }
    var sortedCats = Object.keys(cats).sort();
    var catSelect = document.getElementById('filterCategory');
    for (var j = 0; j < sortedCats.length; j++) {
      var opt = document.createElement('option');
      opt.value = sortedCats[j];
      opt.textContent = sortedCats[j] + ' (' + allBlueprints.filter(function(b) { return b.category === sortedCats[j]; }).length + ')';
      catSelect.appendChild(opt);
    }

    info.textContent = allBlueprints.length + ' чертежей загружено';
    footer.textContent = 'Всего чертежей: ' + allBlueprints.length + ' · Last updated: ' + new Date().toISOString();

    // Подсчитываем общее количество слотов
    var totalSlots = 0;
    var totalRequired = 0;
    for (var k = 0; k < allBlueprints.length; k++) {
      if (allBlueprints[k].slots) {
        totalSlots += allBlueprints[k].slots.length;
        totalRequired += allBlueprints[k].slots.filter(function(s) { return s.required; }).length;
      }
    }

    applyFilters();

    // Добавляем сводку наверх
    var summaryEl = document.createElement('p');
    summaryEl.className = 'bp-count';
    summaryEl.textContent = 'Сводка: ' + allBlueprints.length + ' чертежей · ' +
      totalSlots + ' слотов (из них ' + totalRequired + ' обязательных) · ' +
      sortedCats.length + ' категорий: ' + sortedCats.join(', ');
    info.parentNode.insertBefore(summaryEl, info.nextSibling);

  } catch (err) {
    container.innerHTML = '<p class="empty-state">Ошибка загрузки чертежей: ' + escapeHtml(err.message) + '</p>';
    info.textContent = 'Ошибка';
  }
}

// Часы
setInterval(updateClock, 1000);
updateClock();

loadBlueprints();