var AXES = [
  ['density', 'Плотность', 'чем массивнее корпус, тем медленнее'],
  ['conductivity', 'Проводимость', 'проводит сигналы'],
  ['thermalResistance', 'Теплостойкость', 'держит жар'],
  ['shielding', 'Экранирование', 'держит удары'],
  ['energyOutput', 'Энергоотдача', 'даёт тягу и мощность'],
  ['quantumFactor', 'Квантовый фактор', 'экзотика'],
  ['bioCompatibility', 'Биосовместимость', 'пригоден для жизни'],
  ['decayPower', 'Распад', 'разрушает связи']
];
var AXIS_NAMES = {}; AXES.forEach(function(a) { AXIS_NAMES[a[0]] = a[1]; });
var AXIS_HINTS = {}; AXES.forEach(function(a) { AXIS_HINTS[a[0]] = a[2]; });

var properties = [];
var substances = [];
// null — ничего не выбрано; '' — новый черновик; 'prop_x' — существующее
var selectedId = null;

function axisName(id) { return AXIS_NAMES[id] || id; }

function selected() {
  if (!selectedId) return null;
  return properties.find(function(p) { return p.id === selectedId; }) || null;
}

function setStatus(text) {
  var el = document.getElementById('status');
  if (el) el.textContent = text;
}

function escapeHtml(s) {
  return String(s).replace(/[&<>"']/g, function(c) {
    return ({ '&': '&amp;', '<': '&lt;', '>': '&gt;', '"': '&quot;', "'": '&#39;' })[c];
  });
}

// id попадает в JS-строку внутри HTML-атрибута onclick: сначала экранируем
// для JS (обратный слэш и апостроф), потом для HTML. Иначе апостроф в id
// сломает обработчик, а кавычка — атрибут.
function jsArg(value) {
  return escapeHtml(String(value).replace(/\\/g, '\\\\').replace(/'/g, "\\'"));
}

function renderList() {
  var box = document.getElementById('listPane');
  var activeNew = selectedId === '';
  box.innerHTML =
    '<button type="button" class="mat-item' + (activeNew ? ' active' : '') + '" onclick="selectDraft(\'\')">+ Черновик</button>' +
    '<div class="tier-title">Встроенные (с читателем)</div>' +
    properties.filter(function(p) { return !p.draft; }).map(function(p) {
      return '<button type="button" class="mat-item' + (p.id === selectedId ? ' active' : '') + '" onclick="selectDraft(\'' + jsArg(p.id) + '\')">' +
        escapeHtml(p.title) + '</button>';
    }).join('') +
    '<div class="tier-title">Черновики (без читателя)</div>' +
    properties.filter(function(p) { return p.draft; }).map(function(p) {
      return '<button type="button" class="mat-item' + (p.id === selectedId ? ' active' : '') + '" onclick="selectDraft(\'' + jsArg(p.id) + '\')">' +
        escapeHtml(p.title) + '</button>';
    }).join('');
}

function weightOf(prop, axis) {
  if (!prop) return 0;
  var row = (prop.starterWeights || []).find(function(w) { return w.axis === axis; });
  return row ? row.weight : 0;
}

function showDetail() {
  var ph = document.getElementById('placeholderBox');
  var box = document.getElementById('detailBox');
  var prop = selected();
  var isNew = selectedId === '';

  if (!prop && !isNew) {
    ph.style.display = 'block';
    box.style.display = 'none';
    return;
  }
  ph.style.display = 'none';
  box.style.display = 'block';

  if (isNew) {
    document.getElementById('cardTitle').textContent = '✎ Новое свойство';
    document.getElementById('cardFormula').textContent = '';
    document.getElementById('cardSubstances').textContent =
      'Дайте имя, выберите оси вещества и разложите 1000 между ними. Потом в чертеже назначите ячейки, которые кормят свойство.';
    document.getElementById('cardMode').textContent = '';
    return;
  }

  document.getElementById('cardTitle').textContent = (prop.draft ? '✎ ' : '✓ ') + prop.title;

  var parts = [];
  (prop.axes || []).forEach(function(a) {
    var w = weightOf(prop, a.axis);
    if (w === 0) return;
    var term = a.invert ? '(1000 − ' + axisName(a.axis) + ')' : axisName(a.axis);
    parts.push(term + ' × ' + w);
  });
  document.getElementById('cardFormula').textContent =
    parts.length ? prop.title + ' = ' + parts.join(' + ') + ' ÷ 1000' : prop.title + ' = 0 (нет осей)';

  var subLines = [];
  if (prop.axes && prop.axes.length) {
    subLines.push('Какие вещества дают эти оси (лучшие 4):');
    prop.axes.forEach(function(a) {
      var sorted = substances
        .filter(function(s) { return s.traits && s.traits[a.axis] !== undefined; })
        .sort(function(x, y) { return y.traits[a.axis] - x.traits[a.axis]; })
        .slice(0, 4)
        .map(function(s) { return s.name + ' (' + s.traits[a.axis] + ')'; });
      if (sorted.length) {
        var dir = a.invert ? 'чем меньше, тем сильнее' : 'чем больше, тем сильнее';
        subLines.push('  ' + axisName(a.axis) + ' (' + dir + '): ' + sorted.join(', '));
      }
    });
  }
  document.getElementById('cardSubstances').textContent = subLines.join('\n');

  var modeText = 'Режим: ' + (prop.mode || 'ratio');
  if (prop.mode === 'threshold') modeText += ', порог ' + (prop.threshold || 0);
  if (prop.draft) modeText += '. Черновик: метод хода ещё не написан, но свойство уже можно вешать на чертёж.';
  document.getElementById('cardMode').textContent = modeText;
}

function renderForm() {
  var prop = selected();
  var isNew = selectedId === '';
  document.getElementById('propTitle').value = (!isNew && prop) ? prop.title : '';

  var mode = (!isNew && prop) ? (prop.mode || 'ratio') : 'ratio';
  document.getElementById('propMode').value = mode;
  document.getElementById('thresholdField').style.display = mode === 'threshold' ? 'block' : 'none';
  document.getElementById('propThreshold').value = String((!isNew && prop) ? (prop.threshold || 0) : 0);

  var reset = !isNew && prop && prop.builtIn && prop.edited;
  var del = document.getElementById('deleteBtn');
  del.style.display = (reset || (!isNew && prop && prop.draft)) ? 'inline-block' : 'none';
  del.textContent = reset ? 'Вернуть исходные' : 'Удалить';

  document.getElementById('axesForm').innerHTML = AXES.map(function(row) {
    var axis = (!isNew && prop) ? (prop.axes || []).find(function(a) { return a.axis === row[0]; }) : null;
    var weight = axis ? weightOf(prop, row[0]) : 0;
    return '<div class="field">' +
      '<label class="axis-toggle"><input type="checkbox" data-axis="' + row[0] + '" ' +
        (axis ? 'checked' : '') + ' onchange="onAxisToggle(\'' + row[0] + '\')"> ' + row[1] +
        ' <small class="axis-help">' + row[2] + '</small></label>' +
      '<div class="inline">' +
        '<label class="tiny"><input type="checkbox" data-invert="' + row[0] + '" ' +
          (axis && axis.invert ? 'checked' : '') + '> наоборот</label>' +
        '<label class="tiny">вес <input type="number" data-weight="' + row[0] + '" min="0" max="1000" value="' + weight + '"' +
          ' oninput="updateWeightSum()"' + (axis ? '' : ' disabled') + '> / 1000</label>' +
      '</div></div>';
  }).join('');

  updateWeightSum();
}

// Сумма весов включённых осей. Сервер требует ровно 1000, поэтому игрок должен
// видеть остаток до сохранения, а не узнавать о нём из ошибки.
function weightSum() {
  var total = 0;
  AXES.forEach(function(row) {
    var box = document.querySelector('input[data-axis="' + row[0] + '"]');
    if (!box || !box.checked) return;
    var el = document.querySelector('input[data-weight="' + row[0] + '"]');
    total += Number(el ? el.value : 0) || 0;
  });
  return total;
}

function updateWeightSum() {
  var total = weightSum();
  var el = document.getElementById('weightSumDisplay');
  if (!el) return total;
  el.textContent = 'Сумма весов: ' + total + ' / 1000';
  el.className = total === 1000 ? 'sum-ok' : 'sum-bad';
  return total;
}

// Делит 1000 между включёнными осями. Неделимый остаток уходит первой оси,
// чтобы сумма осталась ровно 1000 и сохранение не упало на проверке сервера.
function distributeEvenly() {
  var checked = AXES.filter(function(row) {
    var box = document.querySelector('input[data-axis="' + row[0] + '"]');
    return box && box.checked;
  });
  if (!checked.length) {
    setStatus('Выберите хотя бы одну ось, чтобы разложить 1000.');
    return;
  }
  var share = Math.floor(1000 / checked.length);
  var remainder = 1000 - share * checked.length;
  checked.forEach(function(row, index) {
    var el = document.querySelector('input[data-weight="' + row[0] + '"]');
    if (el) el.value = String(share + (index === 0 ? remainder : 0));
  });
  updateWeightSum();
}

function onAxisToggle(axis) {
  var box = document.querySelector('input[data-axis="' + axis + '"]');
  var weight = document.querySelector('input[data-weight="' + axis + '"]');
  weight.disabled = !box.checked;
  if (!box.checked) weight.value = '0';
  var checked = AXES.filter(function(r) {
    var el = document.querySelector('input[data-axis="' + r[0] + '"]');
    return el && el.checked;
  });
  if (checked.length === 1) {
    var only = document.querySelector('input[data-weight="' + checked[0][0] + '"]');
    if (only) only.value = '1000';
  }
  updateWeightSum();
}

function toggleThreshold() {
  document.getElementById('thresholdField').style.display =
    document.getElementById('propMode').value === 'threshold' ? 'block' : 'none';
}

function selectDraft(id) {
  selectedId = id;
  renderList();
  showDetail();
  renderForm();
  setStatus('');
}

function collectAxes() {
  return AXES.filter(function(row) {
    var el = document.querySelector('input[data-axis="' + row[0] + '"]');
    return el && el.checked;
  }).map(function(row) {
    var inv = document.querySelector('input[data-invert="' + row[0] + '"]');
    return { axis: row[0], invert: !!(inv && inv.checked) };
  });
}

function collectWeights() {
  return collectAxes().map(function(axis) {
    var el = document.querySelector('input[data-weight="' + axis.axis + '"]');
    return { axis: axis.axis, weight: Number(el ? el.value : 0) || 0 };
  });
}

async function saveDraft() {
  var prop = selected();
  var title = document.getElementById('propTitle').value.trim();
  if (!title) { setStatus('Введите название свойства.'); return; }
  var axes = collectAxes();
  if (!axes.length) { setStatus('Выберите хотя бы одну ось.'); return; }
  var weights = collectWeights();
  var total = weights.reduce(function(sum, w) { return sum + w.weight; }, 0);
  if (total !== 1000) {
    setStatus('Сумма весов = ' + total + ', нужно ровно 1000');
    return;
  }
  var body = {
    title: title,
    mode: document.getElementById('propMode').value,
    threshold: Number(document.getElementById('propThreshold').value || 0),
    axes: axes,
    weights: weights
  };
  var updating = !!prop && (prop.draft || prop.builtIn);
  var url = updating ? '/api/dev/properties/' + encodeURIComponent(prop.id) : '/api/dev/properties';
  try {
    var res = await fetch(url, {
      method: updating ? 'PUT' : 'POST',
      headers: { 'Content-Type': 'application/json', 'Idempotency-Key': crypto.randomUUID() },
      body: JSON.stringify(body)
    });
    var data = await res.json();
    if (!res.ok) { setStatus(data.error || data.errors && data.errors[0] || 'Не сохранилось'); return; }
    setStatus('Сохранено: ' + data.id);
    await load();
    selectDraft(data.id);
  } catch (err) {
    setStatus('Ошибка сети: ' + err);
  }
}

async function deleteDraft() {
  var prop = selected();
  if (!prop || (!prop.draft && !prop.edited)) return;
  if (prop.draft) {
    if (!window.confirm('Удалить свойство «' + prop.title + '»? Это необратимо.')) return;
  } else if (prop.builtIn && prop.edited) {
    if (!window.confirm('Вернуть исходные настройки «' + prop.title + '»? Правки будут потеряны.')) return;
  }
  try {
    var res = await fetch('/api/dev/properties/' + encodeURIComponent(prop.id), {
      method: 'DELETE',
      headers: { 'Idempotency-Key': crypto.randomUUID() }
    });
    if (!res.ok) { setStatus('Не удалось удалить'); return; }
    await load();
    selectDraft(null);
  } catch (err) {
    setStatus('Ошибка сети: ' + err);
  }
}

var LOAD_ERROR = 'Не удалось загрузить свойства';

async function load() {
  var ok = true;
  try {
    var res = await fetch('/api/dev/properties');
    if (!res.ok) throw new Error('HTTP ' + res.status);
    var data = await res.json();
    properties = data.properties || [];
  } catch (err) {
    properties = [];
    ok = false;
    setStatus(LOAD_ERROR);
  }
  try {
    var mat = await fetch('/api/dev/materials');
    if (mat.ok) substances = await mat.json();
  } catch (err) {
    substances = [];
  }
  return ok;
}

load()
  .catch(function() { return false; })
  .then(function(ok) {
    // selectDraft() очищает статус, поэтому сообщение о сбое ставим после него.
    selectDraft(null);
    if (ok === false) setStatus(LOAD_ERROR);
  });