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

function renderDetail(prop) {
  var box = document.getElementById('detail');
  if (!prop) {
    box.innerHTML = '<p class="note">Черновик не даёт способности объекту. Когда появится читатель, свойство можно будет подключить в лаборатории чертежей и задать веса.</p>';
    return;
  }
  var axes = (prop.axes || []).map(function(a) {
    return '<div class="stat-row"><span>' + axisName(a.axis) + '</span><span>' + (a.invert ? 'больше оси — меньше свойство' : 'больше оси — больше свойство') + '</span></div>';
  }).join('');
  var weights = (prop.starterWeights || []).map(function(w) {
    return '<div class="stat-row"><span>' + axisName(w.axis) + '</span><span>' + w.weight + '</span></div>';
  }).join('');
  box.innerHTML =
    '<p class="note">' + (prop.draft ? 'Черновик. На чертёж не вешается.' : 'Читатель: ' + prop.reader + '. Роли слотов: ' + (prop.readRoles || []).join(', ') + '.') + '</p>' +
    axes +
    (weights ? '<div class="panel-title" style="margin-top:12px">Веса стартового корабля</div>' + weights : '');
}

function renderForm(prop) {
  var title = prop ? prop.title : '';
  var locked = prop && prop.builtIn;
  document.getElementById('editTitle').textContent = locked ? prop.title : (prop ? 'Черновик' : 'Новый черновик');
  document.getElementById('saveBtn').style.display = locked ? 'none' : 'inline-block';
  document.getElementById('deleteBtn').style.display = prop && prop.draft ? 'inline-block' : 'none';
  document.getElementById('editForm').innerHTML =
    '<label class="field">Название<input id="propTitle" ' + (locked ? 'disabled' : '') + ' value="' + title.replace(/"/g, '&quot;') + '"></label>' +
    AXES.map(function(row) {
      var axis = (prop && prop.axes || []).find(function(a) { return a.axis === row[0]; });
      return '<label class="field"><input type="checkbox" data-axis="' + row[0] + '" ' + (axis ? 'checked' : '') + (locked ? ' disabled' : '') + '> ' + row[1] +
        ' <input type="checkbox" data-invert="' + row[0] + '" ' + (axis && axis.invert ? 'checked' : '') + (locked ? ' disabled' : '') + '> наоборот</label>';
    }).join('');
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

async function saveDraft() {
  var prop = selected();
  var body = { title: document.getElementById('propTitle').value.trim(), axes: collectAxes() };
  var url = prop && prop.draft ? '/api/dev/properties/' + encodeURIComponent(prop.id) : '/api/dev/properties';
  var res = await fetch(url, {
    method: prop && prop.draft ? 'PUT' : 'POST',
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
  if (!prop || !prop.draft) return;
  var res = await fetch('/api/dev/properties/' + encodeURIComponent(prop.id), {
    method: 'DELETE',
    headers: { 'Idempotency-Key': crypto.randomUUID() }
  });
  if (!res.ok) { setStatus('Не удалось удалить'); return; }
  selectedId = '';
  await load();
  selectDraft('');
}

async function load() {
  var res = await fetch('/api/dev/properties');
  var data = await res.json();
  properties = data.properties || [];
}

load().then(function() { selectDraft(''); });
