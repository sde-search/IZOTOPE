var AXES = [
  ['density', 'Плотность'],
  ['conductivity', 'Проводимость'],
  ['thermalResistance', 'Теплостойкость'],
  ['shielding', 'Экранирование'],
  ['energyOutput', 'Энергоотдача'],
  ['quantumFactor', 'Квантовый фактор'],
  ['bioCompatibility', 'Биосовместимость'],
  ['decayPower', 'Распад']
];
var properties = [];
var selectedId = '';
var MODES = [
  ['ratio', 'Доля: тяга ячеек делится на массу объекта'],
  ['threshold', 'Порог: способность включается выше порога качества'],
  ['capacity', 'Ёмкость: доля ячеек от корпуса']
];

function axisName(id) {
  var row = AXES.find(function(a) { return a[0] === id; });
  return row ? row[1] : id;
}

function selected() {
  return properties.find(function(p) { return p.id === selectedId; }) || null;
}

function setStatus(text) {
  document.getElementById('status').textContent = text;
}

function renderList() {
  var box = document.getElementById('listPane');
  box.innerHTML = '<button type="button" class="mat-item' + (selectedId ? '' : ' active') + '" onclick="selectDraft(\'\')">+ Черновик</button>' +
    properties.map(function(p) {
      return '<button type="button" class="mat-item' + (p.id === selectedId ? ' active' : '') + '" onclick="selectDraft(\'' + p.id + '\')">' +
        p.title + (p.draft ? ' · черновик' : '') + '</button>';
    }).join('');
}

var ROLES = {
  hull: 'корпус',
  engine: 'двигатель',
  scanner: 'сканер',
  tank: 'бак',
  lifesupport: 'жизнеобеспечение',
  cargo: 'груз',
  shell: 'оболочка',
  utility: 'служебный слот'
};

function weightOf(prop, axis) {
  var row = (prop && prop.starterWeights || []).find(function(w) { return w.axis === axis; });
  return row ? row.weight : 0;
}

function renderDetail(prop) {
  var box = document.getElementById('detail');
  if (!prop) {
    box.innerHTML = '<p class="note">Нажмите «+ Черновик». Напишите имя, например «Старение», отметьте оси и разложите 1000 между ними.</p>';
    return;
  }
  var lines = (prop.axes || []).map(function(a) {
    var direction = a.invert ? 'чем ось больше, тем свойство меньше' : 'чем ось больше, тем свойство больше';
    return '<p class="note">' + axisName(a.axis) + ': ' + weightOf(prop, a.axis) + ' из 1000. ' + direction + '.</p>';
  }).join('');
  var roles = (prop.readRoles || []).map(function(role) { return ROLES[role] || role; });
  var where = roles.length ? '<p class="note">Смотрит слоты: ' + roles.join(', ') + '.</p>' : '';
  var mode = MODES.find(function(m) { return m[0] === (prop.mode || 'ratio'); });
  var modeLine = '<p class="note">Режим: ' + (mode ? mode[1] : prop.mode) +
    (prop.mode === 'threshold' ? '. Порог: ' + prop.threshold + '.' : '.') + '</p>';
  var fresh = prop.draft ? '<p class="note">Процесс можно поставить на чертёж. Объект, собранный по нему, получит этот процесс. Метод хода пишется отдельно.</p>' : '';
  box.innerHTML = lines + where + modeLine + fresh;
}

function renderForm(prop) {
  var title = prop ? prop.title : '';
  document.getElementById('editTitle').textContent = prop ? prop.title : 'Новое свойство';
  var reset = prop && prop.builtIn && prop.edited;
  document.getElementById('deleteBtn').style.display = (reset || (prop && prop.draft)) ? 'inline-block' : 'none';
  document.getElementById('deleteBtn').textContent = reset ? 'Вернуть исходные' : 'Удалить';
  var mode = prop ? (prop.mode || 'ratio') : 'ratio';
  var threshold = prop ? (prop.threshold || 0) : 0;
  document.getElementById('editForm').innerHTML =
    '<label class="field">Название<input id="propTitle" value="' + title.replace(/"/g, '&quot;') + '" placeholder="Старение"></label>' +
    '<label class="field">Режим<select id="propMode">' + MODES.map(function(m) {
      return '<option value="' + m[0] + '"' + (m[0] === mode ? ' selected' : '') + '>' + m[1] + '</option>';
    }).join('') + '</select></label>' +
    '<label class="field">Порог (для режима «Порог»)<input id="propThreshold" type="number" min="0" max="1000" value="' + threshold + '"></label>' +
    AXES.map(function(row) {
      var axis = (prop && prop.axes || []).find(function(a) { return a.axis === row[0]; });
      var weight = axis ? weightOf(prop, row[0]) : 0;
      return '<label class="field"><input type="checkbox" data-axis="' + row[0] + '" ' + (axis ? 'checked' : '') + ' onchange="onAxisToggle(\'' + row[0] + '\')"> ' + row[1] +
        ' <input type="checkbox" data-invert="' + row[0] + '" ' + (axis && axis.invert ? 'checked' : '') + '> наоборот' +
        ' <input type="number" data-weight="' + row[0] + '" min="0" max="1000" value="' + weight + '"' + (axis ? '' : ' disabled') + '> из 1000</label>';
    }).join('');
}

function onAxisToggle(axis) {
  var box = document.querySelector('input[data-axis="' + axis + '"]');
  var weight = document.querySelector('input[data-weight="' + axis + '"]');
  weight.disabled = !box.checked;
  if (!box.checked)
    weight.value = '0';
  var checked = AXES.filter(function(row) { return document.querySelector('input[data-axis="' + row[0] + '"]').checked; });
  if (checked.length === 1)
    document.querySelector('input[data-weight="' + checked[0][0] + '"]').value = '1000';
}

function selectDraft(id) {
  selectedId = id;
  var prop = selected();
  renderList();
  renderDetail(prop);
  renderForm(prop);
  setStatus('');
}

function collectAxes() {
  return AXES.filter(function(row) {
    return document.querySelector('input[data-axis="' + row[0] + '"]').checked;
  }).map(function(row) {
    return { axis: row[0], invert: document.querySelector('input[data-invert="' + row[0] + '"]').checked };
  });
}

function collectWeights() {
  return collectAxes().map(function(axis) {
    return { axis: axis.axis, weight: Number(document.querySelector('input[data-weight="' + axis.axis + '"]').value || 0) };
  });
}

async function saveDraft() {
  var prop = selected();
  var body = {
    title: document.getElementById('propTitle').value.trim(),
    mode: document.getElementById('propMode').value,
    threshold: Number(document.getElementById('propThreshold').value || 0),
    axes: collectAxes(),
    weights: collectWeights()
  };
  var updating = prop && (prop.draft || prop.builtIn);
  var url = updating ? '/api/dev/properties/' + encodeURIComponent(prop.id) : '/api/dev/properties';
  var res = await fetch(url, {
    method: updating ? 'PUT' : 'POST',
    headers: { 'Content-Type': 'application/json', 'Idempotency-Key': crypto.randomUUID() },
    body: JSON.stringify(body)
  });
  var data = await res.json();
  if (!res.ok) { setStatus(data.error || 'Не сохранилось'); return; }
  setStatus('Сохранено: ' + data.id);
  await load();
  selectDraft(data.id);
}

async function deleteDraft() {
  var prop = selected();
  if (!prop || (!prop.draft && !prop.edited)) return;
  var keep = prop.builtIn ? prop.id : '';
  var res = await fetch('/api/dev/properties/' + encodeURIComponent(prop.id), {
    method: 'DELETE',
    headers: { 'Idempotency-Key': crypto.randomUUID() }
  });
  if (!res.ok) { setStatus('Не удалось удалить'); return; }
  selectedId = keep;
  await load();
  selectDraft(keep);
}

async function load() {
  var res = await fetch('/api/dev/properties');
  var data = await res.json();
  properties = data.properties || [];
}

load().then(function() { selectDraft(''); });
