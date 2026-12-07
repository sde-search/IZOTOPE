var RU = {
  1: 'Опора', 2: 'Поток', 3: 'Связь', 4: 'Граница', 5: 'Импульс', 6: 'Распад', 7: 'Сигнал', 8: 'Аномалия',
  101: 'Протий', 102: 'Аква', 103: 'Феррум', 104: 'Силиций', 105: 'Карбон', 106: 'Небулит', 107: 'Плазмит', 108: 'Изотоп',
  109: 'Эгида', 110: 'Катализатор', 111: 'Криоген', 112: 'Ксениум',
  201: 'Булдер', 202: 'Контур', 203: 'Литос', 204: 'Субстрат', 205: 'Вита', 206: 'Гелиос', 207: 'Полимер', 208: 'Сверхпроводник',
  209: 'Рад-ядро', 210: 'Аэрогель', 211: 'Биогель', 212: 'Синтез-газ', 213: 'Бронеплита', 214: 'Квантовая линза', 215: 'Гипертопливо', 216: 'Шлак',
  301: 'Звёздное ядро', 302: 'Корональная плазма', 303: 'Магнетаровая корка', 304: 'Пепел карлика', 305: 'Базальтовый реголит',
  306: 'Железная жила', 307: 'Силикатный песок', 308: 'Радиоактивный сланец', 309: 'Плодородный ил', 310: 'Вечная мерзлота',
  311: 'Облачный газ', 312: 'Штормовой аммиак', 313: 'Металлический водород', 314: 'Глубинный шлам', 315: 'Хондрит',
  316: 'Кометный лёд', 317: 'Межзвёздная пыль', 318: 'Орбитальный лом', 319: 'Ксенокристалл', 320: 'Споровый янтарь',
  321: 'Тахионный конденсат', 322: 'Осколок энтропии'
};

var FIELDS = [
  ['density', 'Плотность'],
  ['conductivity', 'Проводимость'],
  ['thermalResistance', 'Теплостойкость'],
  ['shielding', 'Экранирование'],
  ['energyOutput', 'Энергоотдача'],
  ['quantumFactor', 'Квантовый фактор'],
  ['bioCompatibility', 'Биосовместимость'],
  ['decayPower', 'Распад']
];

var TIER_TITLES = ['Ярус 0 — прекурсоры', 'Ярус 1 — соединения', 'Ярус 2 — материалы', 'Ярус 3 — конгломераты'];
var materials = [];
var byId = {};
var selectedId = 1;

function titleOf(id) {
  var row = byId[id];
  return (RU[id] || (row && row.name) || ('#' + id)) + ' · ' + (row ? row.name : id);
}

function setStatus(text) {
  document.getElementById('status').textContent = text;
}

function renderList() {
  var html = '';
  for (var tier = 0; tier <= 3; tier++) {
    html += '<div class="tier-title">' + TIER_TITLES[tier] + '</div>';
    materials.filter(function(m) { return m.tier === tier; }).forEach(function(m) {
      html += '<button type="button" class="mat-item' + (m.ledgerId === selectedId ? ' active' : '') +
        '" onclick="selectMaterial(' + m.ledgerId + ')">' +
        '<img src="/api/icon/-' + m.ledgerId + '" width="16" height="16" alt="">' +
        '<span>#' + m.ledgerId + ' ' + (RU[m.ledgerId] || m.name) + '</span>' +
        (m.overridden ? '<i class="dot-edit" title="Есть правка в файле"></i>' : '') +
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
    titleOf(id) +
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
      return '<div class="prec-row"><span>' + titleOf(p.ledgerId) + '</span><span>' + p.amount + '</span></div>';
    }).join('');
}

function renderForm() {
  var row = byId[selectedId];
  var form = document.getElementById('editForm');
  document.getElementById('editTitle').textContent = row ? titleOf(selectedId) : 'Выберите вещество';
  if (!row) { form.innerHTML = ''; return; }
  form.innerHTML = FIELDS.map(function(field) {
    return '<div class="field"><label for="f_' + field[0] + '">' + field[1] + '</label>' +
      '<input id="f_' + field[0] + '" type="number" min="0" max="1000" step="1" value="' + row.traits[field[0]] + '">' +
      '<small>расчётное: ' + row.baseline[field[0]] + '</small></div>';
  }).join('');
}

function selectMaterial(id) {
  selectedId = id;
  renderList();
  renderTree();
  renderForm();
  setStatus('');
}

function readForm() {
  var body = {};
  FIELDS.forEach(function(field) {
    body[field[0]] = Number(document.getElementById('f_' + field[0]).value);
  });
  return body;
}

function fillFromRecipe() {
  var row = byId[selectedId];
  if (!row || !row.inputs || !row.inputs.length) {
    setStatus('У прекурсора нет состава. Характеристики задаются напрямую.');
    return;
  }
  var total = 0;
  var sums = {};
  FIELDS.forEach(function(field) { sums[field[0]] = 0; });
  row.inputs.forEach(function(inp) {
    var child = byId[inp.ledgerId];
    total += inp.amount;
    FIELDS.forEach(function(field) {
      sums[field[0]] += inp.amount * child.traits[field[0]];
    });
  });
  FIELDS.forEach(function(field) {
    document.getElementById('f_' + field[0]).value = Math.floor(sums[field[0]] / total);
  });
  setStatus('Поля заполнены средним прямого рецепта. Сохраните, чтобы записать в файл.');
}

async function saveTraits() {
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

function replaceRow(data) {
  byId[data.ledgerId] = data;
  materials = materials.map(function(m) { return m.ledgerId === data.ledgerId ? data : m; });
}

async function init() {
  var res = await fetch('/api/dev/materials');
  materials = await res.json();
  materials.forEach(function(m) { byId[m.ledgerId] = m; });
  selectMaterial(201);
}

init();
