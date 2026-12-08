var NODE_SIZE = 116;
var CORNERS = {
  tl: { dx: 0, dy: 0, spawnX: -165, spawnY: -155, opp: 'br' },
  tr: { dx: NODE_SIZE, dy: 0, spawnX: 165, spawnY: -155, opp: 'bl' },
  bl: { dx: 0, dy: NODE_SIZE, spawnX: -165, spawnY: 155, opp: 'tr' },
  br: { dx: NODE_SIZE, dy: NODE_SIZE, spawnX: 165, spawnY: 155, opp: 'tl' }
};
var TIER_COLOR = ['#8f9aa3', '#4ea8b8', '#d48c46', '#a364c4'];
var TRAIT_ROWS = [
  ['density', 'Плотность'],
  ['conductivity', 'Проводимость'],
  ['thermalResistance', 'Теплостойкость'],
  ['shielding', 'Экранирование'],
  ['energyOutput', 'Энергоотдача'],
  ['quantumFactor', 'Квантовый фактор'],
  ['bioCompatibility', 'Биосовместимость'],
  ['decayPower', 'Распад']
];

var materials = [];
var materialById = {};
var ROLES = [
  ['', 'Роль слота'],
  ['hull', 'Корпус'],
  ['engine', 'Двигатель'],
  ['scanner', 'Сканер'],
  ['tank', 'Бак'],
  ['lifesupport', 'Жизнеобеспечение'],
  ['cargo', 'Груз'],
  ['shell', 'Оболочка'],
  ['utility', 'Служебный']
];
var propertyCatalog = [];
var state = { nextId: 1, nodes: [], links: [], properties: [] };
var currentId = '';
var selectedNodeId = null;
var linkMode = false;
var pendingCorner = null;
var pan = { x: 40, y: 40 };

function escapeHtml(s) {
  var d = document.createElement('div');
  d.appendChild(document.createTextNode(String(s)));
  return d.innerHTML;
}

function setStatus(text) {
  document.getElementById('statusPill').textContent = text;
}

function materialOf(id) {
  return materialById[id] || materials[0] || { ledgerId: 201, name: 'Bullder', tier: 2 };
}

function fillSubstanceSelect() {
  var sel = document.getElementById('nSubstance');
  sel.innerHTML = '';
  var titles = ['Ярус 0 — прекурсоры', 'Ярус 1', 'Ярус 2', 'Ярус 3'];
  for (var t = 0; t <= 3; t++) {
    var grp = document.createElement('optgroup');
    grp.label = titles[t];
    materials.filter(function(m) { return m.tier === t; }).forEach(function(m) {
      grp.appendChild(new Option('#' + m.ledgerId + ' ' + m.name, String(m.ledgerId)));
    });
    sel.appendChild(grp);
  }
}

function isCornerUsed(nodeId, corner) {
  return state.links.some(function(l) {
    return (l.fromNode === nodeId && l.fromCorner === corner) ||
      (l.toNode === nodeId && l.toCorner === corner);
  });
}

function addStandaloneNode() {
  var wrap = document.getElementById('canvasWrap').getBoundingClientRect();
  var offset = (state.nodes.length % 5) * 28;
  var id = state.nextId++;
  state.nodes.push({
    id: id,
    x: Math.round(wrap.width / 2 - NODE_SIZE / 2 - pan.x + offset),
    y: Math.round(wrap.height / 2 - NODE_SIZE / 2 - pan.y + offset),
    label: 'Слот ' + id,
    ledgerId: 201,
    role: ''
  });
  selectedNodeId = id;
  renderAll();
}

function onCornerClick(e, nodeId, corner) {
  e.stopPropagation();
  var existing = state.links.findIndex(function(l) {
    return (l.fromNode === nodeId && l.fromCorner === corner) ||
      (l.toNode === nodeId && l.toCorner === corner);
  });
  if (existing !== -1) {
    state.links.splice(existing, 1);
    renderAll();
    return;
  }
  if (linkMode) {
    if (!pendingCorner) {
      pendingCorner = { nodeId: nodeId, corner: corner };
      renderAll();
      return;
    }
    if (pendingCorner.nodeId !== nodeId) {
      state.links.push({
        fromNode: pendingCorner.nodeId,
        fromCorner: pendingCorner.corner,
        toNode: nodeId,
        toCorner: corner
      });
    }
    pendingCorner = null;
    renderAll();
    return;
  }
  var parent = state.nodes.find(function(n) { return n.id === nodeId; });
  var cfg = CORNERS[corner];
  var newId = state.nextId++;
  state.nodes.push({
    id: newId,
    x: parent.x + cfg.spawnX,
    y: parent.y + cfg.spawnY,
    label: 'Слот ' + newId,
    ledgerId: parent.ledgerId,
    role: ''
  });
  state.links.push({
    fromNode: nodeId,
    fromCorner: corner,
    toNode: newId,
    toCorner: cfg.opp
  });
  selectedNodeId = newId;
  renderAll();
}

function toggleLinkMode() {
  linkMode = !linkMode;
  pendingCorner = null;
  var btn = document.getElementById('btnLinkMode');
  btn.classList.toggle('active', linkMode);
  setStatus(linkMode
    ? 'Режим связи: два свободных угла на разных слотах.'
    : 'Клик по свободному углу добавляет слот. Клик по занятому углу снимает связь.');
  renderAll();
}

function deleteSelectedNode() {
  if (!selectedNodeId) return;
  state.nodes = state.nodes.filter(function(n) { return n.id !== selectedNodeId; });
  state.links = state.links.filter(function(l) {
    return l.fromNode !== selectedNodeId && l.toNode !== selectedNodeId;
  });
  selectedNodeId = null;
  renderAll();
}

function clearCanvas() {
  state = { nextId: 1, nodes: [], links: [], properties: [] };
  currentId = '';
  selectedNodeId = null;
  pendingCorner = null;
  renderAll();
  renderPropertyEditor();
}

function sumTraits() {
  var sum = {};
  TRAIT_ROWS.forEach(function(row) { sum[row[0]] = 0; });
  state.nodes.forEach(function(n) {
    var m = materialOf(n.ledgerId);
    TRAIT_ROWS.forEach(function(row) { sum[row[0]] += Number(m[row[0]] || 0); });
  });
  return sum;
}

function renderAll() {
  document.getElementById('emptyHint').style.display = state.nodes.length ? 'none' : 'flex';
  document.getElementById('worldLayer').style.transform = 'translate(' + pan.x + 'px,' + pan.y + 'px)';
  var layer = document.getElementById('nodesLayer');
  layer.innerHTML = '';
  state.nodes.forEach(function(n) {
    var mat = materialOf(n.ledgerId);
    var el = document.createElement('div');
    el.className = 'node' + (n.id === selectedNodeId ? ' selected' : '');
    el.dataset.id = String(n.id);
    el.style.left = n.x + 'px';
    el.style.top = n.y + 'px';
    el.style.borderColor = TIER_COLOR[mat.tier] || TIER_COLOR[2];
    el.innerHTML =
      '<div class="node-head">#' + n.id + ' · T' + mat.tier + '</div>' +
      '<div class="node-mat">' + escapeHtml(mat.name) + '</div>' +
      '<div class="node-foot">' + escapeHtml(n.label) + '</div>';
    Object.keys(CORNERS).forEach(function(c) {
      var used = isCornerUsed(n.id, c);
      var pending = pendingCorner && pendingCorner.nodeId === n.id && pendingCorner.corner === c;
      var dot = document.createElement('div');
      dot.className = 'corner ' + c + (used ? ' used' : '') + (pending ? ' pending' : '');
      dot.textContent = used ? '●' : '+';
      dot.addEventListener('mousedown', function(e) { e.stopPropagation(); });
      dot.addEventListener('click', function(e) { onCornerClick(e, n.id, c); });
      el.appendChild(dot);
    });
    el.addEventListener('mousedown', function(e) {
      e.stopPropagation();
      selectedNodeId = n.id;
      var startX = e.clientX, startY = e.clientY, origX = n.x, origY = n.y;
      renderInspector();
      document.querySelectorAll('.node').forEach(function(nd) { nd.classList.remove('selected'); });
      el.classList.add('selected');
      function onMove(ev) {
        n.x = Math.round(origX + (ev.clientX - startX));
        n.y = Math.round(origY + (ev.clientY - startY));
        el.style.left = n.x + 'px';
        el.style.top = n.y + 'px';
        renderLinks();
      }
      function onUp() {
        window.removeEventListener('mousemove', onMove);
        window.removeEventListener('mouseup', onUp);
      }
      window.addEventListener('mousemove', onMove);
      window.addEventListener('mouseup', onUp);
    });
    layer.appendChild(el);
  });
  renderLinks();
  renderInspector();
  renderSummary();
}

function renderLinks() {
  var svg = document.getElementById('linksLayer');
  svg.innerHTML = '';
  state.links.forEach(function(l) {
    var a = state.nodes.find(function(n) { return n.id === l.fromNode; });
    var b = state.nodes.find(function(n) { return n.id === l.toNode; });
    if (!a || !b) return;
    var line = document.createElementNS('http://www.w3.org/2000/svg', 'line');
    line.setAttribute('x1', a.x + CORNERS[l.fromCorner].dx);
    line.setAttribute('y1', a.y + CORNERS[l.fromCorner].dy);
    line.setAttribute('x2', b.x + CORNERS[l.toCorner].dx);
    line.setAttribute('y2', b.y + CORNERS[l.toCorner].dy);
    line.setAttribute('stroke', '#d48c46');
    line.setAttribute('stroke-width', '2');
    line.setAttribute('stroke-dasharray', '6 3');
    svg.appendChild(line);
  });
}

function renderInspector() {
  var node = state.nodes.find(function(n) { return n.id === selectedNodeId; });
  document.getElementById('selNodeId').textContent = node ? '#' + node.id : '—';
  document.getElementById('nodeEmpty').style.display = node ? 'none' : 'block';
  document.getElementById('nodeInspector').style.display = node ? 'block' : 'none';
  if (!node) return;
  document.getElementById('nLabel').value = node.label;
  document.getElementById('nSubstance').value = String(node.ledgerId);
  document.getElementById('nRole').value = node.role || '';
}

var previewTimer = 0;

function renderSummary() {
  document.getElementById('bpTopology').textContent = state.nodes.length + ' слотов / ' + state.links.length + ' связей';
  var sum = sumTraits();
  document.getElementById('totalStats').innerHTML = TRAIT_ROWS.map(function(row) {
    return '<div class="stat-row"><span>' + row[1] + '</span><span>' + sum[row[0]] + '</span></div>';
  }).join('');
  clearTimeout(previewTimer);
  previewTimer = setTimeout(refreshObjectStats, 200);
}

function renderObjectStats(stats, scores) {
  var box = document.getElementById('objectStats');
  if (!stats && (!scores || !scores.length)) { box.innerHTML = ''; return; }
  var props = (scores || []).map(function(p) {
    var mark = p.pending ? ' · ждёт метод хода' : (p.active ? '' : ' · нет способности');
    return '<div class="stat-row"><span>' + p.title + '</span><span>' + p.score + mark + '</span></div>';
  }).join('');
  if (!stats) { box.innerHTML = props; return; }
  box.innerHTML = props +
    '<div class="stat-row"><span>Скорость объекта</span><span>' + stats.maxSpeed + ' ед/ч</span></div>' +
    '<div class="stat-row"><span>Щит</span><span>' + stats.shieldRating + '</span></div>' +
    '<div class="stat-row"><span>Жизнеобеспечение</span><span>' + stats.bioSupportRating + '</span></div>' +
    '<div class="stat-row"><span>Расход топлива</span><span>' + stats.fuelDeltaPermille + '‰</span></div>' +
    '<div class="stat-row"><span>Бак</span><span>' + stats.tankCapacity + '</span></div>';
}

async function refreshObjectStats() {
  if (!state.nodes.length) { renderObjectStats(null); return; }
  var body = {
    name: document.getElementById('bpName').value.trim() || 'Просмотр',
    category: document.getElementById('bpCategory').value,
    nodes: state.nodes.map(nodePayload),
    links: state.links,
    properties: state.properties
  };
  try {
    var res = await fetch('/api/dev/blueprints/preview', {
      method: 'POST',
      headers: {
        'Content-Type': 'application/json',
        'Idempotency-Key': crypto.randomUUID ? crypto.randomUUID() : String(Date.now())
      },
      body: JSON.stringify(body)
    });
    if (!res.ok) return;
    var data = await res.json();
    renderObjectStats(data.objectStats, data.properties);
  } catch (err) {}
}

function nodePayload(n) {
  return { id: n.id, label: n.label, ledgerId: n.ledgerId, role: n.role || '', x: n.x, y: n.y };
}

async function saveBlueprint() {
  if (!state.nodes.length) {
    setStatus('Добавьте хотя бы один слот.');
    return;
  }
  var body = {
    blueprintId: currentId || null,
    name: document.getElementById('bpName').value.trim(),
    category: document.getElementById('bpCategory').value,
    nodes: state.nodes.map(nodePayload),
    links: state.links,
    properties: state.properties
  };
  var res = await fetch('/api/dev/blueprints', {
    method: 'PUT',
    headers: {
      'Content-Type': 'application/json',
      'Idempotency-Key': (crypto.randomUUID ? crypto.randomUUID() : String(Date.now()))
    },
    body: JSON.stringify(body)
  });
  var data = await res.json();
  if (!res.ok) {
    setStatus(data.error || 'Не удалось сохранить');
    return;
  }
  currentId = data.blueprintId;
  setStatus('Сохранено: ' + data.blueprintId + '. Чертёж доступен в каталоге игры.');
  await loadSaved();
}

async function loadSaved() {
  var res = await fetch('/api/dev/blueprints');
  var list = res.ok ? await res.json() : [];
  document.getElementById('savedCount').textContent = list.length;
  var box = document.getElementById('savedList');
  box.innerHTML = '';
  if (!list.length) {
    box.innerHTML = '<div class="note">Пока нет сохранённых чертежей</div>';
    return;
  }
  list.forEach(function(bp) {
    var row = document.createElement('div');
    row.className = 'saved-item';
    var title = document.createElement('button');
    title.type = 'button';
    title.textContent = bp.name + ' · ' + bp.category;
    title.onclick = function() { openSaved(bp.blueprintId); };
    var del = document.createElement('button');
    del.type = 'button';
    del.className = 'danger';
    del.textContent = '×';
    del.onclick = function() { deleteSaved(bp.blueprintId); };
    row.appendChild(title);
    row.appendChild(del);
    box.appendChild(row);
  });
}

async function openSaved(id) {
  var res = await fetch('/api/dev/blueprints/' + encodeURIComponent(id));
  if (!res.ok) return;
  var data = await res.json();
  currentId = data.blueprintId;
  document.getElementById('bpName').value = data.name;
  document.getElementById('bpCategory').value = data.category;
  state.nodes = data.nodes || [];
  state.links = data.links || [];
  state.properties = data.properties || [];
  state.nextId = state.nodes.reduce(function(max, n) { return Math.max(max, n.id); }, 0) + 1;
  selectedNodeId = state.nodes.length ? state.nodes[0].id : null;
  renderAll();
  renderPropertyEditor();
  setStatus('Открыт ' + data.blueprintId);
}

async function deleteSaved(id) {
  await fetch('/api/dev/blueprints/' + encodeURIComponent(id), {
    method: 'DELETE',
    headers: { 'Idempotency-Key': (crypto.randomUUID ? crypto.randomUUID() : String(Date.now())) }
  });
  if (currentId === id) currentId = '';
  await loadSaved();
}

document.getElementById('nLabel').addEventListener('input', function(e) {
  var n = state.nodes.find(function(x) { return x.id === selectedNodeId; });
  if (!n) return;
  n.label = e.target.value;
  var card = document.querySelector('.node[data-id="' + n.id + '"] .node-foot');
  if (card) card.textContent = n.label;
});
document.getElementById('nSubstance').addEventListener('change', function(e) {
  var n = state.nodes.find(function(x) { return x.id === selectedNodeId; });
  if (!n) return;
  n.ledgerId = Number(e.target.value);
  renderAll();
});
document.getElementById('nRole').addEventListener('change', function(e) {
  var n = state.nodes.find(function(x) { return x.id === selectedNodeId; });
  if (!n) return;
  n.role = e.target.value;
  renderAll();
});
document.getElementById('canvasWrap').addEventListener('mousedown', function(e) {
  if (e.target !== document.getElementById('canvasWrap') && e.target !== document.getElementById('worldLayer')) return;
  var startX = e.clientX, startY = e.clientY, origX = pan.x, origY = pan.y;
  function onMove(ev) {
    pan.x = origX + (ev.clientX - startX);
    pan.y = origY + (ev.clientY - startY);
    document.getElementById('worldLayer').style.transform = 'translate(' + pan.x + 'px,' + pan.y + 'px)';
  }
  function onUp() {
    window.removeEventListener('mousemove', onMove);
    window.removeEventListener('mouseup', onUp);
  }
  window.addEventListener('mousemove', onMove);
  window.addEventListener('mouseup', onUp);
});

function renderPropertyEditor() {
  var box = document.getElementById('propertyEditor');
  if (!box) return;
  var attached = state.properties.map(function(use) {
    var prop = propertyCatalog.find(function(p) { return p.id === use.propertyId; });
    var weights = (use.weights || []).map(function(w) {
      return '<label class="field">' + w.axis +
        '<input data-prop="' + use.propertyId + '" data-axis="' + w.axis + '" type="number" min="0" max="1000" value="' + w.weight + '"></label>';
    }).join('');
    var cells = state.nodes.map(function(n) {
      var on = (use.nodeIds || []).indexOf(n.id) !== -1;
      return '<label class="field"><input type="checkbox" data-cell="' + use.propertyId + '" data-node="' + n.id + '" ' + (on ? 'checked' : '') + '> #' + n.id + ' ' + n.label + '</label>';
    }).join('');
    return '<div class="stat-row"><span>' + (prop ? prop.title : use.propertyId) + '</span>' +
      '<button type="button" data-drop="' + use.propertyId + '">снять</button></div>' + weights +
      '<div class="note">Кормят свойство:</div>' + cells;
  }).join('');
  var options = propertyCatalog.filter(function(p) { return !state.properties.some(function(u) { return u.propertyId === p.id; }); })
    .map(function(p) { return '<option value="' + p.id + '">' + p.title + (p.draft ? ' · процесс' : '') + '</option>'; }).join('');
  box.innerHTML = attached +
    '<div class="field"><select id="addProperty"><option value="">Подключить свойство</option>' + options + '</select></div>';
  box.querySelectorAll('input[data-axis]').forEach(function(input) {
    input.addEventListener('change', function() {
      var use = state.properties.find(function(u) { return u.propertyId === input.dataset.prop; });
      var weight = use && use.weights.find(function(w) { return w.axis === input.dataset.axis; });
      if (weight) weight.weight = Number(input.value);
    });
  });
  box.querySelectorAll('input[data-cell]').forEach(function(box2) {
    box2.addEventListener('change', function() {
      var use = state.properties.find(function(u) { return u.propertyId === box2.dataset.cell; });
      if (!use) return;
      var id = Number(box2.dataset.node);
      use.nodeIds = use.nodeIds || [];
      if (box2.checked) {
        if (use.nodeIds.indexOf(id) === -1) use.nodeIds.push(id);
      } else {
        use.nodeIds = use.nodeIds.filter(function(x) { return x !== id; });
      }
      renderSummary();
    });
  });
  box.querySelectorAll('button[data-drop]').forEach(function(btn) {
    btn.addEventListener('click', function() {
      state.properties = state.properties.filter(function(u) { return u.propertyId !== btn.dataset.drop; });
      renderPropertyEditor();
      renderSummary();
    });
  });
  var select = document.getElementById('addProperty');
  if (select) select.addEventListener('change', function() {
    var prop = propertyCatalog.find(function(p) { return p.id === select.value; });
    if (!prop) return;
    state.properties.push({
      propertyId: prop.id,
      nodeIds: [],
      weights: (prop.starterWeights && prop.starterWeights.length ? prop.starterWeights : prop.axes.map(function(a, i) {
        return { axis: a.axis, weight: i === 0 ? 1000 : 0 };
      })).map(function(w) { return { axis: w.axis, weight: w.weight }; })
    });
    renderPropertyEditor();
    renderSummary();
  });
}

async function init() {
  var props = await fetch('/api/dev/properties');
  if (props.ok) {
    var payload = await props.json();
    propertyCatalog = payload.properties || [];
  }
  renderPropertyEditor();
  var res = await fetch('/api/dev/blueprint-materials');
  materials = res.ok ? await res.json() : [];
  materials.forEach(function(m) { materialById[m.ledgerId] = m; });
  fillSubstanceSelect();
  await loadSaved();
  renderAll();
}

init();
