/**
 * IZOTOPE — техническая карта галактики (Canvas, зум, тултип координат, прокладка курса).
 */

var KIND_STAR = 0;
var KIND_ROCKY = 1;
var KIND_GAS = 2;
var KIND_SHIP = 3;
var KIND_BUILT = 4;

var KIND_LABELS = {
  0: 'Звезда',
  1: 'Каменная планета',
  2: 'Газовая планета',
  3: 'Корабль игрока',
  4: 'Постройка игрока',
};

var state = {
  points: [],       // [id, kind, name, x, y]
  waves: [],        // активные волны сканера/чата
  densityCache: {}, // ledgerId -> { cellSize, label, totalMass, cells, hotspots }
  entityCache: {},  // entityId -> Promise<детали карточки из /api/world/entity/{id}>
  density: null,    // текущий загруженный слой плотности
  hotspots: [],     // очаги редкостей [x, y, radius, kind]
  bounds: { minX: -5000000, maxX: 5000000, minY: -5000000, maxY: 5000000 },
  speed: 42,
  ship: null,       // { x, y, targetX, targetY, isInTransit, speed, currentTurn, remainingDistance, estimatedTicks }
  apiKey: '',
  shipEntityId: '',
  adminKey: '',
  ownedObjects: [], // сущности игрока из /api/mechanics/objects
  ownedMap: {},     // entityId (строка) -> объект списка
  ownedLoaded: false,
  camX: 0,
  camY: 0,
  scale: 0.0001,    // pixels per world unit
  hovered: null,
  selected: null,
  dragging: false,
  dragMoved: false,
  dragStartX: 0,
  dragStartY: 0,
  camStartX: 0,
  camStartY: 0,
};

var canvas = document.getElementById('galaxyCanvas');
var ctx = canvas.getContext('2d');

var iconBitmaps = {};
var iconLoadsLeft = 0;

function beginIconFrame() {
  iconLoadsLeft = 24;
}

function contactIcon(entityId) {
  return '<img src="/api/icon/' + entityId + '" width="16" height="16" class="game-icon" alt="" style="vertical-align:middle;margin-right:4px;">';
}

function drawMapIcon(entityId, sx, sy, size, allowFetch) {
  var bmp = iconBitmaps[entityId];
  if (bmp && bmp !== 'loading' && bmp !== 'bad') {
    ctx.drawImage(bmp, sx - size / 2, sy - size / 2, size, size);
    return true;
  }
  if (allowFetch && bmp !== 'bad' && bmp !== 'loading' && iconLoadsLeft > 0) {
    iconLoadsLeft--;
    iconBitmaps[entityId] = 'loading';
    fetch('/api/icon/' + entityId).then(function(r) {
      var type = r.headers.get('content-type') || '';
      if (!r.ok || type.indexOf('image/png') !== 0) {
        iconBitmaps[entityId] = 'bad';
        return null;
      }
      return r.blob();
    }).then(function(blob) {
      if (!blob) return null;
      return createImageBitmap(blob);
    }).then(function(bitmap) {
      if (!bitmap) return;
      iconBitmaps[entityId] = bitmap;
      draw();
    }).catch(function() {
      iconBitmaps[entityId] = 'bad';
    });
  }
  return false;
}

function fmt(n) {
  return Math.round(n).toLocaleString('ru-RU');
}

function escapeHtml(s) {
  var d = document.createElement('div');
  d.appendChild(document.createTextNode(String(s)));
  return d.innerHTML;
}

// Большие целые приходят строками (UInt128): группируем цифры, не пересчитывая в Number.
function fmtBig(value) {
  var s = value === null || value === undefined ? '' : String(value).trim();
  if (!/^\d+$/.test(s)) return s;
  return s.replace(/\B(?=(\d{3})+(?!\d))/g, ' ');
}

// Карточка состава: чертёж, строки «имя — количество», итоговая масса.
// Чистая функция от ответа /api/world/entity/{id}: её проверяет jsdom-тест.
function compositionHtml(details) {
  if (!details || details.error) {
    return '<div class="composition-note">состав недоступен</div>';
  }

  var html = '<div class="composition-blueprint">Чертёж: ' +
    escapeHtml(details.blueprintId || '—') + '</div>';

  var lines = details.composition || [];
  if (lines.length === 0) {
    html += '<div class="composition-note">состав не заполнен</div>';
  } else {
    html += '<ul class="composition-list">';
    for (var i = 0; i < lines.length; i++) {
      var line = lines[i] || {};
      html += '<li class="composition-row" data-ledger="' + escapeHtml(line.ledgerId || '') + '">' +
        '<span class="composition-name">' + escapeHtml(line.name || ('#' + line.ledgerId)) + '</span>' +
        ' — ' +
        '<span class="composition-amount">' + escapeHtml(fmtBig(line.amount)) + ' квант</span></li>';
    }
    html += '</ul>';
  }

  html += '<div class="composition-total">Итого масса, квант: ' +
    escapeHtml(fmtBig(details.totalMass || '0')) + '</div>';
  return html;
}

// Детали сущности запрашиваются один раз на id; ошибка не кэшируется, чтобы клик пробовал снова.
function requestEntityDetails(entityId) {
  var key = String(entityId);
  if (state.entityCache[key]) return state.entityCache[key];

  var request = fetch('/api/world/entity/' + encodeURIComponent(key))
    .then(function(res) {
      if (res.status === 404) return { error: 'объект не найден на сервере' };
      if (!res.ok) return { error: 'состав недоступен (HTTP ' + res.status + ')' };
      return res.json();
    })
    .catch(function() {
      return { error: 'состав недоступен: нет связи с сервером' };
    })
    .then(function(details) {
      if (details && details.error) delete state.entityCache[key];
      return details;
    });

  state.entityCache[key] = request;
  return request;
}

// Догружает состав в уже нарисованную карточку и не трогает её, если выбор сменился.
function renderSelectionComposition(point) {
  var entityId = point[0];
  requestEntityDetails(entityId).then(function(details) {
    if (!state.selected || state.selected[0] !== entityId) return;
    var holder = document.getElementById('selectionComposition');
    if (!holder) return;
    holder.className = 'composition-slot';
    holder.innerHTML = compositionHtml(details);
  });
}

function worldToScreen(wx, wy) {
  return {
    x: (wx - state.camX) * state.scale + canvas.width / 2,
    y: (wy - state.camY) * state.scale + canvas.height / 2,
  };
}

function screenToWorld(sx, sy) {
  return {
    x: (sx - canvas.width / 2) / state.scale + state.camX,
    y: (sy - canvas.height / 2) / state.scale + state.camY,
  };
}

function calcTravel(tx, ty) {
  if (!state.ship) return null;
  var dx = tx - state.ship.x;
  var dy = ty - state.ship.y;
  var dist = Math.hypot(dx, dy);
  var sp = state.ship.speed || state.speed || 42;
  var hours = sp > 0 ? Math.ceil(dist / sp) : 0;
  var days = (hours / 24).toFixed(1);
  return { dist: Math.round(dist), hours: hours, days: days };
}

function resizeCanvas() {
  var rect = canvas.parentElement.getBoundingClientRect();
  canvas.width = Math.max(300, Math.floor(rect.width));
  canvas.height = Math.max(200, Math.floor(rect.height));
  draw();
}

function fitAll() {
  var b = state.bounds;
  var w = Math.max(1000, b.maxX - b.minX);
  var h = Math.max(1000, b.maxY - b.minY);
  state.camX = (b.minX + b.maxX) / 2;
  state.camY = (b.minY + b.maxY) / 2;
  state.scale = Math.min((canvas.width * 0.9) / w, (canvas.height * 0.9) / h);
  draw();
}

function findShipPoint() {
  var first = null;
  for (var i = 0; i < state.points.length; i++) {
    if (state.points[i][1] !== KIND_SHIP) continue;
    if (!first) first = state.points[i];
    if (state.shipEntityId && String(state.points[i][0]) === String(state.shipEntityId)) {
      return state.points[i];
    }
  }
  return first;
}

function focusShip() {
  if (!state.ship || !Number.isFinite(state.ship.x) || !Number.isFinite(state.ship.y)) {
    var fallback = findShipPoint();
    if (fallback && Number.isFinite(fallback[3]) && Number.isFinite(fallback[4])) {
      state.ship = state.ship || {};
      state.ship.x = fallback[3];
      state.ship.y = fallback[4];
    } else {
      fitAll();
      return;
    }
  }
  state.camX = state.ship.x;
  state.camY = state.ship.y;
  state.scale = Math.min(canvas.width, canvas.height) / 40000;
  draw();
}

function zoomBy(factor, anchorSx, anchorSy) {
  var sx = typeof anchorSx === 'number' ? anchorSx : canvas.width / 2;
  var sy = typeof anchorSy === 'number' ? anchorSy : canvas.height / 2;
  var before = screenToWorld(sx, sy);
  var next = state.scale * factor;
  state.scale = Math.max(0.00004, Math.min(0.5, next));
  state.camX = before.x - (sx - canvas.width / 2) / state.scale;
  state.camY = before.y - (sy - canvas.height / 2) / state.scale;
  draw();
}

function shouldDrawPlanets() {
  if (document.getElementById('chkAlwaysPlanets').checked) return true;
  var viewWidthWorld = canvas.width / state.scale;
  return viewWidthWorld < 450000;
}

function draw() {
  var w = canvas.width;
  var h = canvas.height;
  ctx.fillStyle = '#06090f';
  ctx.fillRect(0, 0, w, h);

  var showStars = document.getElementById('chkStars').checked;
  var showRocky = document.getElementById('chkRocky').checked;
  var showGas = document.getElementById('chkGas').checked;
  var drawPlanets = shouldDrawPlanets();

  var halfW = w / 2 / state.scale;
  var halfH = h / 2 / state.scale;
  var minX = state.camX - halfW - 2000;
  var maxX = state.camX + halfW + 2000;
  var minY = state.camY - halfH - 2000;
  var maxY = state.camY + halfH + 2000;

  drawGrid(minX, maxX, minY, maxY);

  // Тепловой слой плотности ресурсов (под звёздами и планетами)
  if (document.getElementById('chkDensity').checked && state.density && state.density.cells) {
    drawDensityLayer(minX, maxX, minY, maxY);
  }

  // Очаги редких веществ (QuantumRift / SupernovaScar)
  if (document.getElementById('chkHotspots').checked && state.hotspots.length > 0) {
    drawHotspots();
  }

  // Мягкое галактическое ядро и центральное «око» (сверхмассивный центр в (0, 0))
  var center = worldToScreen(0, 0);
  var coreGlowR = 950000 * state.scale;
  if (coreGlowR > 6) {
    var grad = ctx.createRadialGradient(center.x, center.y, 0, center.x, center.y, coreGlowR);
    grad.addColorStop(0, 'rgba(255, 224, 150, 0.28)');
    grad.addColorStop(0.35, 'rgba(255, 175, 80, 0.10)');
    grad.addColorStop(1, 'rgba(255, 140, 40, 0)');
    ctx.fillStyle = grad;
    ctx.beginPath();
    ctx.arc(center.x, center.y, coreGlowR, 0, Math.PI * 2);
    ctx.fill();
  }
  var eyeR = 45000 * state.scale;
  if (eyeR > 2.5) {
    ctx.fillStyle = '#030408';
    ctx.beginPath();
    ctx.arc(center.x, center.y, eyeR, 0, Math.PI * 2);
    ctx.fill();
    ctx.strokeStyle = 'rgba(255, 200, 110, 0.6)';
    ctx.lineWidth = 1.4;
    ctx.stroke();
  }

  beginIconFrame();
  var starCoreR = state.scale > 0.004 ? 4.2 : (state.scale > 0.0008 ? 2.8 : 1.7);
  var starGlowR = state.scale > 0.004 ? 11.0 : (state.scale > 0.0008 ? 6.5 : 3.6);
  var planetSize = state.scale > 0.01 ? 2.6 : 1.8;
  var showLabels = (w / state.scale) < 60000;

  // 1. Сначала планеты (спокойнее по яркости, чтобы звёзды всегда доминировали сверху)
  if (drawPlanets && (showRocky || showGas)) {
    for (var j = 0; j < state.points.length; j++) {
      var pl = state.points[j];
      var k = pl[1];
      if (k !== KIND_ROCKY && k !== KIND_GAS) continue;
      if (k === KIND_ROCKY && !showRocky) continue;
      if (k === KIND_GAS && !showGas) continue;
      if (pl[3] < minX || pl[3] > maxX || pl[4] < minY || pl[4] > maxY) continue;
      var sp = worldToScreen(pl[3], pl[4]);
      var planetIcon = Math.max(10, planetSize * 5);
      if (!drawMapIcon(pl[0], sp.x, sp.y, planetIcon, showLabels || state.scale > 0.002)) {
        ctx.fillStyle = k === KIND_ROCKY ? '#9e7356' : '#4f8fd6';
        ctx.beginPath();
        ctx.arc(sp.x, sp.y, planetSize, 0, Math.PI * 2);
        ctx.fill();
      }
      if (showLabels) {
        ctx.fillStyle = '#8098b5';
        ctx.font = '10px JetBrains Mono, monospace';
        ctx.fillText(pl[2], sp.x + 5, sp.y + 3);
      }
    }
  }

  // 2. Звёзды поверх планет: мягкий золотой ореол + яркое бело-жёлтое ядро
  if (showStars) {
    for (var i = 0; i < state.points.length; i++) {
      var p = state.points[i];
      if (p[1] !== KIND_STAR) continue;
      if (p[3] < minX || p[3] > maxX || p[4] < minY || p[4] > maxY) continue;
      var s = worldToScreen(p[3], p[4]);
      var starIcon = Math.max(12, starCoreR * 3);
      if (!drawMapIcon(p[0], s.x, s.y, starIcon, showLabels || state.scale > 0.002)) {
        ctx.fillStyle = 'rgba(255, 190, 64, 0.24)';
        ctx.beginPath();
        ctx.arc(s.x, s.y, starGlowR, 0, Math.PI * 2);
        ctx.fill();

        ctx.fillStyle = '#fff5cc';
        ctx.beginPath();
        ctx.arc(s.x, s.y, starCoreR, 0, Math.PI * 2);
        ctx.fill();
      }

      if (showLabels) {
        ctx.fillStyle = '#ffe999';
        ctx.font = 'bold 11px JetBrains Mono, monospace';
        ctx.fillText(p[2], s.x + starCoreR + 5, s.y - 4);
      }
    }
  }

  // Построенные объекты игроков (корабли, базы, модули): треугольник
  for (var bIdx = 0; bIdx < state.points.length; bIdx++) {
    var bp = state.points[bIdx];
    if (bp[1] !== KIND_BUILT) continue;
    if (bp[3] < minX || bp[3] > maxX || bp[4] < minY || bp[4] > maxY) continue;
    var bs = worldToScreen(bp[3], bp[4]);
    if (!drawMapIcon(bp[0], bs.x, bs.y, 12, showLabels || state.scale > 0.002)) {
      ctx.fillStyle = '#e0b05a';
      ctx.beginPath();
      ctx.moveTo(bs.x, bs.y - 5);
      ctx.lineTo(bs.x + 5, bs.y + 4);
      ctx.lineTo(bs.x - 5, bs.y + 4);
      ctx.closePath();
      ctx.fill();
    }
    if (showLabels) {
      ctx.fillStyle = '#e0b05a';
      ctx.font = '10px JetBrains Mono, monospace';
      ctx.fillText(bp[2], bs.x + 7, bs.y + 3);
    }
  }

  // Корабль, сканер и маршруты
  if (state.ship && Number.isFinite(state.ship.x) && Number.isFinite(state.ship.y)) {
    var sh = worldToScreen(state.ship.x, state.ship.y);

    // Круг сканера (15000 ед.)
    var scanPx = 15000 * state.scale;
    if (scanPx > 3 && scanPx < 3000) {
      ctx.strokeStyle = 'rgba(76, 255, 156, 0.28)';
      ctx.lineWidth = 1;
      ctx.setLineDash([4, 4]);
      ctx.beginPath();
      ctx.arc(sh.x, sh.y, scanPx, 0, Math.PI * 2);
      ctx.stroke();
      ctx.setLineDash([]);
    }

    // Активный курс
    if (state.ship.isInTransit && state.ship.targetX !== null) {
      var tg = worldToScreen(state.ship.targetX, state.ship.targetY);
      ctx.strokeStyle = '#4cff9c';
      ctx.lineWidth = 1.6;
      ctx.setLineDash([6, 4]);
      ctx.beginPath();
      ctx.moveTo(sh.x, sh.y);
      ctx.lineTo(tg.x, tg.y);
      ctx.stroke();
      ctx.setLineDash([]);
    }

    // Предпросмотр выбранной цели
    if (state.selected && state.selected[1] !== KIND_SHIP) {
      var sel = worldToScreen(state.selected[3], state.selected[4]);
      ctx.strokeStyle = 'rgba(255, 211, 110, 0.75)';
      ctx.lineWidth = 1.2;
      ctx.setLineDash([3, 4]);
      ctx.beginPath();
      ctx.moveTo(sh.x, sh.y);
      ctx.lineTo(sel.x, sel.y);
      ctx.stroke();
      ctx.setLineDash([]);

      ctx.strokeStyle = '#ffd36e';
      ctx.lineWidth = 1.5;
      ctx.beginPath();
      ctx.arc(sel.x, sel.y, 8, 0, Math.PI * 2);
      ctx.stroke();
    }

    // Маркер корабля
    ctx.strokeStyle = '#4cff9c';
    ctx.lineWidth = 2;
    ctx.beginPath();
    ctx.moveTo(sh.x - 8, sh.y); ctx.lineTo(sh.x + 8, sh.y);
    ctx.moveTo(sh.x, sh.y - 8); ctx.lineTo(sh.x, sh.y + 8);
    ctx.stroke();
    ctx.beginPath();
    ctx.arc(sh.x, sh.y, 4, 0, Math.PI * 2);
    ctx.stroke();
  }

  // Активные летящие волны сканера и физического чата
  for (var wIdx = 0; wIdx < state.waves.length; wIdx++) {
    var wv = state.waves[wIdx];
    if (typeof wv.originX !== 'number' || typeof wv.originY !== 'number') continue;
    var orig = worldToScreen(wv.originX, wv.originY);
    var curPx = wv.currentRadius * state.scale;
    var maxPx = wv.maxRadius * state.scale;
    var isChat = wv.kind === 'chat_message';
    var full = (wv.angleEnd - wv.angleStart) >= 360;
    var a1 = (wv.angleStart * Math.PI) / 180;
    var a2 = full ? (Math.PI * 2) : (wv.angleEnd * Math.PI) / 180;

    if (maxPx > 2) {
      ctx.strokeStyle = isChat ? 'rgba(196, 120, 255, 0.22)' : 'rgba(80, 210, 255, 0.20)';
      ctx.lineWidth = 1;
      ctx.setLineDash([3, 4]);
      ctx.beginPath();
      ctx.arc(orig.x, orig.y, maxPx, full ? 0 : a1, full ? Math.PI * 2 : a2);
      ctx.stroke();
      ctx.setLineDash([]);
    }
    if (curPx > 1) {
      ctx.strokeStyle = isChat ? 'rgba(210, 140, 255, 0.85)' : 'rgba(90, 225, 255, 0.85)';
      ctx.lineWidth = 2;
      ctx.beginPath();
      ctx.arc(orig.x, orig.y, curPx, full ? 0 : a1, full ? Math.PI * 2 : a2);
      ctx.stroke();
    }
  }

  // Подсветка под курсором
  if (state.hovered) {
    var hv = worldToScreen(state.hovered[3], state.hovered[4]);
    ctx.strokeStyle = '#ffffff';
    ctx.lineWidth = 1.3;
    ctx.beginPath();
    ctx.arc(hv.x, hv.y, 7, 0, Math.PI * 2);
    ctx.stroke();
  }
}

function drawGrid(minX, maxX, minY, maxY) {
  var viewW = canvas.width / state.scale;
  var step = 1000;
  var steps = [1000, 5000, 10000, 50000, 100000, 500000, 1000000, 2000000];
  for (var i = 0; i < steps.length; i++) {
    if (viewW / steps[i] <= 12) { step = steps[i]; break; }
  }
  ctx.strokeStyle = 'rgba(40, 62, 95, 0.25)';
  ctx.lineWidth = 1;
  var startX = Math.floor(minX / step) * step;
  for (var gx = startX; gx <= maxX; gx += step) {
    var sx = worldToScreen(gx, 0).x;
    ctx.beginPath(); ctx.moveTo(sx, 0); ctx.lineTo(sx, canvas.height); ctx.stroke();
  }
  var startY = Math.floor(minY / step) * step;
  for (var gy = startY; gy <= maxY; gy += step) {
    var sy = worldToScreen(0, gy).y;
    ctx.beginPath(); ctx.moveTo(0, sy); ctx.lineTo(canvas.width, sy); ctx.stroke();
  }
}

function heatColor(t) {
  // t in [0..1] -> синий -> бирюзовый -> зелёный -> жёлтый -> красный
  var v = Math.max(0, Math.min(1, t));
  var r, g, b;
  if (v < 0.25) {
    var k = v / 0.25;
    r = Math.round(16 + k * 5);
    g = Math.round(50 + k * 85);
    b = Math.round(115 + k * 25);
  } else if (v < 0.5) {
    var k2 = (v - 0.25) / 0.25;
    r = Math.round(21 + k2 * 30);
    g = Math.round(135 + k2 * 55);
    b = Math.round(140 - k2 * 50);
  } else if (v < 0.75) {
    var k3 = (v - 0.5) / 0.25;
    r = Math.round(51 + k3 * 195);
    g = Math.round(190 + k3 * 15);
    b = Math.round(90 - k3 * 55);
  } else {
    var k4 = (v - 0.75) / 0.25;
    r = 255;
    g = Math.round(205 - k4 * 150);
    b = Math.round(35 + k4 * 10);
  }
  var alpha = 0.22 + v * 0.45;
  return 'rgba(' + r + ',' + g + ',' + b + ',' + alpha.toFixed(2) + ')';
}

function drawDensityLayer(minX, maxX, minY, maxY) {
  var d = state.density;
  var cs = d.cellSize;
  var cellPx = cs * state.scale;
  var cells = d.cells;
  for (var i = 0; i < cells.length; i++) {
    var c = cells[i];
    var wx = c[0] * cs;
    var wy = c[1] * cs;
    if (wx + cs < minX || wx > maxX || wy + cs < minY || wy > maxY) continue;
    var topL = worldToScreen(wx, wy);
    // Слегка нелинейная шкала (sqrt), чтобы хорошо читались и средние, и пиковые зоны
    var t = Math.sqrt(c[2] / 1000);
    ctx.fillStyle = heatColor(t);
    ctx.fillRect(topL.x, topL.y, Math.max(2, cellPx + 0.6), Math.max(2, cellPx + 0.6));
  }
}

function drawHotspots() {
  for (var i = 0; i < state.hotspots.length; i++) {
    var h = state.hotspots[i];
    var c = worldToScreen(h[0], h[1]);
    var rPx = h[2] * state.scale;
    if (rPx < 2) continue;
    var isRift = h[3] === 0;
    ctx.fillStyle = isRift ? 'rgba(180, 90, 255, 0.12)' : 'rgba(255, 110, 80, 0.12)';
    ctx.strokeStyle = isRift ? 'rgba(200, 120, 255, 0.65)' : 'rgba(255, 130, 95, 0.65)';
    ctx.lineWidth = 1.3;
    ctx.setLineDash([5, 4]);
    ctx.beginPath();
    ctx.arc(c.x, c.y, rPx, 0, Math.PI * 2);
    ctx.fill();
    ctx.stroke();
    ctx.setLineDash([]);
  }
}

async function loadDensity(ledgerId) {
  var key = String(ledgerId);
  if (state.densityCache[key]) {
    state.density = state.densityCache[key];
    state.hotspots = state.density.hotspots || state.hotspots;
    updateDensityHud();
    draw();
    return;
  }
  var hud = document.getElementById('densityHudText');
  if (hud) hud.textContent = 'Расчёт слоя...';
  try {
    var res = await fetch('/api/world/map/density?ledgerId=' + encodeURIComponent(key), {
      headers: mapAuthHeaders()
    });
    if (!res.ok) {
      if (hud) hud.textContent = 'Слой недоступен (HTTP ' + res.status + ').';
      return;
    }
    var data = await res.json();
    state.densityCache[key] = data;
    state.density = data;
    state.hotspots = data.hotspots || [];
    updateDensityHud();
    draw();
  } catch {}
}

function updateDensityHud() {
  var block = document.getElementById('densityHudBlock');
  var text = document.getElementById('densityHudText');
  var on = document.getElementById('chkDensity').checked;
  if (!block || !text) return;
  block.style.display = on ? 'block' : 'none';
  if (!on || !state.density) return;
  text.innerHTML =
    '<strong>' + escapeHtml(state.density.label) + '</strong><br>' +
    'Ячеек: ' + fmt(state.density.cells.length) + '<br>' +
    'Всего: ' + escapeHtml(state.density.totalMass);
}

function onDensityToggle() {
  var on = document.getElementById('chkDensity').checked;
  updateDensityHud();
  if (on) loadDensity(document.getElementById('densitySelect').value);
  else draw();
}

function onDensityChange() {
  document.getElementById('chkDensity').checked = true;
  loadDensity(document.getElementById('densitySelect').value);
}

function onHotspotsToggle() {
  var on = document.getElementById('chkHotspots').checked;
  if (on && state.hotspots.length === 0) {
    loadDensity(document.getElementById('densitySelect').value);
  } else {
    draw();
  }
}

function findNearest(sx, sy) {
  var maxDistPx = 12;
  var best = null;
  var bestD2 = maxDistPx * maxDistPx;
  var showStars = document.getElementById('chkStars').checked;
  var showRocky = document.getElementById('chkRocky').checked;
  var showGas = document.getElementById('chkGas').checked;
  var drawPlanets = shouldDrawPlanets();

  for (var i = 0; i < state.points.length; i++) {
    var p = state.points[i];
    var k = p[1];
    if (k === KIND_STAR && !showStars) continue;
    if (k === KIND_ROCKY && (!drawPlanets || !showRocky)) continue;
    if (k === KIND_GAS && (!drawPlanets || !showGas)) continue;
    var s = worldToScreen(p[3], p[4]);
    var dx = s.x - sx;
    var dy = s.y - sy;
    var d2 = dx * dx + dy * dy;
    if (d2 < bestD2) {
      bestD2 = d2;
      best = p;
    }
  }
  return best;
}

function updateTooltip(sx, sy) {
  var tip = document.getElementById('hoverTooltip');
  if (!state.hovered) {
    tip.style.display = 'none';
    return;
  }
  var p = state.hovered;
  var tr = calcTravel(p[3], p[4]);
  var travelHtml = tr && p[1] !== KIND_SHIP
    ? '<br>Дистанция: ' + fmt(tr.dist) + ' ед.<br>В пути: ~' + fmt(tr.hours) + ' ч (' + tr.days + ' сут.)'
    : '';
  tip.innerHTML =
    contactIcon(p[0]) +
    '<strong>' + escapeHtml(p[2]) + '</strong> (' + escapeHtml(KIND_LABELS[p[1]] || 'Объект') + ')' +
    '<br>X: ' + fmt(p[3]) + ' , Y: ' + fmt(p[4]) + travelHtml;
  tip.style.display = 'block';
  tip.style.left = Math.min(canvas.width - 240, sx + 14) + 'px';
  tip.style.top = Math.min(canvas.height - 90, sy + 14) + 'px';
}

function renderSelection() {
  var info = document.getElementById('selectionInfo');
  var actions = document.getElementById('selectionActions');
  var btn = document.getElementById('plotCourseBtn');
  var msg = document.getElementById('courseMsg');
  msg.textContent = '';
  msg.className = 'hud-msg';

  if (!state.selected) {
    info.textContent = 'Кликните по звезде, планете или постройке на карте.';
    actions.style.display = 'none';
    btn.style.display = '';
    updateObjectPanelButton();
    return;
  }

  var p = state.selected;
  var tr = calcTravel(p[3], p[4]);
  info.innerHTML =
    contactIcon(p[0]) +
    '<strong>' + escapeHtml(p[2]) + '</strong><br>' +
    'Тип: ' + escapeHtml(KIND_LABELS[p[1]] || 'Объект') + '<br>' +
    'X: ' + fmt(p[3]) + '<br>' +
    'Y: ' + fmt(p[4]) +
    (tr ? '<br>Дистанция: ' + fmt(tr.dist) + ' ед.<br>Время пути: ~' + fmt(tr.hours) + ' ч (' + tr.days + ' сут.)' : '') +
    '<div id="selectionComposition" class="composition-slot composition-pending">Состав: загрузка…</div>';
  renderSelectionComposition(p);

  var aiLink = document.getElementById('aiSelectionLink');
  if (aiLink) aiLink.href = '/ai.html?entityId=' + encodeURIComponent(String(p[0]));
  updateObjectPanelButton();

  actions.style.display = 'block';
  if (p[1] === KIND_SHIP) {
    btn.style.display = 'none';
  } else {
    btn.style.display = '';
    btn.disabled = !!(state.ship && state.ship.isInTransit);
    btn.textContent = (state.ship && state.ship.isInTransit) ? 'Корабль уже в пути' : 'Проложить курс';
  }
}

function renderShipHud() {
  var el = document.getElementById('shipHud');
  var turnBadge = document.getElementById('turnBadge');
  if (!state.ship) {
    el.textContent = 'Нет данных (авторизация не пройдена).';
    return;
  }
  turnBadge.textContent = 'Ход ' + fmt(state.ship.currentTurn);
  var hasPos = Number.isFinite(state.ship.x) && Number.isFinite(state.ship.y);
  var status = state.ship.isInTransit
    ? 'В ПУТИ → (' + fmt(state.ship.targetX) + ', ' + fmt(state.ship.targetY) + ')<br>Осталось: ' +
      fmt(Number(state.ship.remainingDistance)) + ' ед. (~' + fmt(state.ship.estimatedTicks) + ' ч)'
    : 'ДРЕЙФ';
  el.innerHTML =
    (hasPos ? 'X: ' + fmt(state.ship.x) + ', Y: ' + fmt(state.ship.y) : 'Координаты скрыты (нужен X-Admin-Key)') + '<br>' +
    'Скорость: ' + fmt(state.ship.speed) + ' ед/ч<br>' + status;
}

async function resolveApiKey() {
  var saved = localStorage.getItem('izo_api_key');
  if (saved) {
    var check = await fetch('/api/auth/me', { headers: { Authorization: 'Bearer ' + saved } });
    if (check.ok) {
      state.apiKey = saved;
      try {
        var me = await check.json();
        if (me && me.shipEntityId) state.shipEntityId = String(me.shipEntityId);
      } catch (err) {}
      return;
    }
  }
  var res = await fetch('/api/auth/dev-key');
  if (res.ok) {
    var d = await res.json();
    if (d.apiKey) {
      state.apiKey = d.apiKey;
      localStorage.setItem('izo_api_key', d.apiKey);
      if (d.shipEntityId) state.shipEntityId = String(d.shipEntityId);
      else {
        var meRes = await fetch('/api/auth/me', { headers: { Authorization: 'Bearer ' + state.apiKey } });
        if (meRes.ok) {
          try {
            var me2 = await meRes.json();
            if (me2 && me2.shipEntityId) state.shipEntityId = String(me2.shipEntityId);
          } catch (err2) {}
        }
      }
    }
  }
}

function mapAuthHeaders() {
  var headers = {};
  if (state.adminKey) headers['X-Admin-Key'] = state.adminKey;
  if (state.apiKey) headers.Authorization = 'Bearer ' + state.apiKey;
  return headers;
}

async function resolveAdminKey() {
  try {
    var saved = localStorage.getItem('izo_admin_key');
    if (saved) {
      state.adminKey = String(saved);
      return state.adminKey;
    }
  } catch (err) {
    // localStorage недоступен
  }
  return '';
}

function updateObjectPanelButton() {
  var btn = document.getElementById('objectPanelBtn');
  if (!btn) return;
  if (!state.selected) {
    btn.style.display = 'none';
    return;
  }
  var id = String(state.selected[0]);
  var owned = typeof objectPanelIsOwned === 'function'
    ? objectPanelIsOwned(id)
    : !!state.ownedMap[id];
  btn.style.display = 'block';
  btn.textContent = owned ? 'Настройки объекта' : 'Обзор объекта';
}

async function loadOwnedObjects() {
  var select = document.getElementById('myObjectsSelect');
  state.ownedObjects = [];
  state.ownedMap = {};
  state.ownedLoaded = false;
  if (select) select.innerHTML = '<option value="">— выберите —</option>';
  if (!state.apiKey) {
    updateObjectPanelButton();
    return;
  }
  try {
    var res = await fetch('/api/mechanics/objects', {
      headers: { Authorization: 'Bearer ' + state.apiKey }
    });
    if (!res.ok) {
      updateObjectPanelButton();
      return;
    }
    var data = await res.json();
    var list = data && Array.isArray(data.objects) ? data.objects : [];
    state.ownedLoaded = true;
    for (var i = 0; i < list.length; i++) {
      var o = list[i];
      if (!o || o.id === undefined || o.id === null) continue;
      var id = String(o.id);
      if (o.isShip && !state.shipEntityId) state.shipEntityId = id;
      state.ownedObjects.push(o);
      state.ownedMap[id] = o;
      if (!select) continue;
      var label = o.name || o.displayName || ('Объект #' + id);
      if (o.isShip) label += ' · корабль';
      else if (o.templateName) label += ' · ' + o.templateName;
      if (o.hasAi) label += ' · ИИ';
      var option = document.createElement('option');
      option.value = id;
      option.textContent = label;
      select.appendChild(option);
    }
  } catch (err) {
    // сеть недоступна — карта продолжает работать без списка объектов
  }
  updateObjectPanelButton();
}

async function refreshShip() {
  if (!state.apiKey) return;
  var res = await fetch('/api/navigation/status', {
    headers: mapAuthHeaders(),
  });
  if (!res.ok) return;
  var d = await res.json();
  var prev = state.ship || {};
  var hasCoords = typeof d.currentX === 'number' && typeof d.currentY === 'number';
  var shipPoint = findShipPoint();
  var fallbackX = shipPoint && Number.isFinite(shipPoint[3]) ? shipPoint[3] : prev.x;
  var fallbackY = shipPoint && Number.isFinite(shipPoint[4]) ? shipPoint[4] : prev.y;
  state.ship = {
    x: hasCoords ? d.currentX : fallbackX,
    y: hasCoords ? d.currentY : fallbackY,
    targetX: typeof d.targetX === 'number' ? d.targetX : prev.targetX,
    targetY: typeof d.targetY === 'number' ? d.targetY : prev.targetY,
    isInTransit: d.isInTransit,
    speed: d.speed,
    currentTurn: d.currentTurn,
    remainingDistance: d.remainingDistance,
    estimatedTicks: d.estimatedTicks,
  };
  if (!hasCoords && !state.adminKey) {
    var hint = document.getElementById('mapKeyHint');
    if (hint) hint.textContent = "Сырые координаты волн скрыты без X-Admin-Key; корабль показан по точке карты.";
  }
  // Обновляем точку корабля в общем списке (только при наличии сырых координат)
  if (hasCoords) {
    for (var i = 0; i < state.points.length; i++) {
      if (state.points[i][1] === KIND_SHIP) {
        state.points[i][3] = d.currentX;
        state.points[i][4] = d.currentY;
        if (d.currentGlyph) state.points[i][6] = d.currentGlyph;
        break;
      }
    }
  }
  renderShipHud();
  renderSelection();
  try {
    var wRes = await fetch('/api/scan/waves', {
      headers: mapAuthHeaders(),
    });
    if (wRes.ok) state.waves = await wRes.json();
  } catch {}
  draw();
}

async function plotSelectedCourse() {
  if (!state.selected || !state.apiKey) return;
  var msg = document.getElementById('courseMsg');
  var glyph = state.selected[6];
  if (!glyph) {
    msg.className = 'hud-msg err';
    msg.textContent = 'У выбранной точки нет глифа сектора.';
    return;
  }
  try {
    var idem = '';
    try {
      if (typeof uiIdempotencyKey === 'function') idem = uiIdempotencyKey();
      else if (typeof izoIdempotencyKey === 'function') idem = izoIdempotencyKey();
    } catch (err) {
      idem = '';
    }
    if (!idem) {
      msg.className = 'hud-msg err';
      msg.textContent = 'Не удалось создать Idempotency-Key для курса.';
      return;
    }
    var selectedId = String(state.selected[0]);
    var owned = state.ownedMap ? state.ownedMap[selectedId] : null;
    var payload = { glyph: glyph };
    if (owned && owned.hasSpeed) payload.entityId = selectedId;
    var res = await fetch('/api/glyphs/course', {
      method: 'POST',
      headers: {
        'Content-Type': 'application/json',
        Authorization: 'Bearer ' + state.apiKey,
        'Idempotency-Key': idem,
      },
      body: JSON.stringify(payload),
    });
    var d = await res.json().catch(function() { return {}; });
    if (!res.ok) {
      msg.className = 'hud-msg err';
      msg.textContent = d.error || ('HTTP ' + res.status);
      return;
    }
    msg.className = 'hud-msg ok';
    msg.textContent = 'Курс проложен!';
    await refreshShip();
  } catch (err) {
    msg.className = 'hud-msg err';
    msg.textContent = 'Ошибка: ' + err.message;
  }
}

async function mapTick(n) {
  if (!state.apiKey) return;
  var res = await fetch('/api/admin/tick?count=' + n, {
    method: 'POST',
    headers: { Authorization: 'Bearer ' + state.apiKey },
  });
  if (res.ok) {
    await refreshShip();
    await syncMapClock(false);
  }
}

var mapClock = { nextMs: 0, enabled: false, turn: null, syncing: false };

function fmtClock(sec) {
  var s = Math.max(0, Math.floor(sec));
  var h = Math.floor(s / 3600);
  var m = Math.floor((s % 3600) / 60);
  var r = s % 60;
  var mm = (m < 10 ? '0' : '') + m;
  var rr = (r < 10 ? '0' : '') + r;
  return h > 0 ? (h + ':' + mm + ':' + rr) : (mm + ':' + rr);
}

function renderMapClock() {
  var el = document.getElementById('mapClock');
  if (!el) return;
  if (!mapClock.enabled || !mapClock.nextMs) { el.textContent = '⏱ выкл'; return; }
  var left = Math.ceil((mapClock.nextMs - Date.now()) / 1000);
  if (left <= 0) {
    el.textContent = '⏱ 00:00';
    if (!mapClock.syncing) syncMapClock(true);
    return;
  }
  el.textContent = '⏱ ' + fmtClock(left);
}

async function syncMapClock(refreshOnChange) {
  mapClock.syncing = true;
  try {
    var res = await fetch('/api/turns/clock');
    if (!res.ok) return;
    var d = await res.json();
    var prev = mapClock.turn;
    mapClock.turn = d.currentTurn;
    mapClock.enabled = !!d.autoTickEnabled;
    mapClock.nextMs = d.nextTickUtc ? Date.parse(d.nextTickUtc) : 0;
    renderMapClock();
    if (refreshOnChange && prev !== null && d.currentTurn !== prev) {
      await refreshShip();
    }
  } catch {}
  finally {
    mapClock.syncing = false;
  }
}

canvas.addEventListener('wheel', function(e) {
  e.preventDefault();
  var rect = canvas.getBoundingClientRect();
  var factor = e.deltaY < 0 ? 1.25 : 1 / 1.25;
  zoomBy(factor, e.clientX - rect.left, e.clientY - rect.top);
}, { passive: false });

canvas.addEventListener('mousedown', function(e) {
  state.dragging = true;
  state.dragMoved = false;
  state.dragStartX = e.clientX;
  state.dragStartY = e.clientY;
  state.camStartX = state.camX;
  state.camStartY = state.camY;
  canvas.classList.add('dragging');
});

window.addEventListener('mouseup', function(e) {
  if (!state.dragging) return;
  state.dragging = false;
  canvas.classList.remove('dragging');
  if (!state.dragMoved) {
    var rect = canvas.getBoundingClientRect();
    var sx = e.clientX - rect.left;
    var sy = e.clientY - rect.top;
    if (sx >= 0 && sy >= 0 && sx <= canvas.width && sy <= canvas.height) {
      state.selected = findNearest(sx, sy);
      renderSelection();
      draw();
    }
  }
});

canvas.addEventListener('mousemove', function(e) {
  var rect = canvas.getBoundingClientRect();
  var sx = e.clientX - rect.left;
  var sy = e.clientY - rect.top;
  var wc = screenToWorld(sx, sy);
  document.getElementById('cursorCoords').textContent = 'X: ' + fmt(wc.x) + ' , Y: ' + fmt(wc.y);

  if (state.dragging) {
    var dx = e.clientX - state.dragStartX;
    var dy = e.clientY - state.dragStartY;
    if (Math.abs(dx) > 3 || Math.abs(dy) > 3) state.dragMoved = true;
    state.camX = state.camStartX - dx / state.scale;
    state.camY = state.camStartY - dy / state.scale;
    draw();
    return;
  }

  var prev = state.hovered;
  state.hovered = findNearest(sx, sy);
  updateTooltip(sx, sy);
  if (prev !== state.hovered) draw();
});

window.addEventListener('resize', resizeCanvas);

async function init() {
  resizeCanvas();
  await resolveApiKey();
  await resolveAdminKey();
  var tick1 = document.getElementById('mapTick1');
  var tick24 = document.getElementById('mapTick24');
  if (tick1) tick1.disabled = !state.adminKey;
  if (tick24) tick24.disabled = !state.adminKey;
  if (!state.adminKey && !state.apiKey) {
    var noKeyStats = document.getElementById('mapStats');
    if (noKeyStats) {
      noKeyStats.textContent = 'Нужен вход игрока или ключ админки (X-Admin-Key) в localStorage. Ключ — в /admin.html, поле izo_admin_key.';
    }
    return;
  }

  var res = await fetch('/api/world/map', {
    headers: mapAuthHeaders(),
  });
  if (!res.ok) {
    var statsEl = document.getElementById('mapStats');
    if (statsEl) {
      statsEl.textContent = "Карта недоступна (HTTP " + res.status + "). Проверьте ключ админки (X-Admin-Key в localStorage['izo_admin_key'], ключ — в /admin.html).";
    }
    return;
  }
  var data = await res.json();
  state.points = data.points || [];
  if (data.bounds) state.bounds = data.bounds;
  if (data.defaultSpeed) state.speed = data.defaultSpeed;

  var stars = 0, rocky = 0, gas = 0, built = 0;
  for (var i = 0; i < state.points.length; i++) {
    var k = state.points[i][1];
    if (k === KIND_STAR) stars++;
    else if (k === KIND_ROCKY) rocky++;
    else if (k === KIND_GAS) gas++;
    else if (k === KIND_BUILT) built++;
  }
  document.getElementById('mapStats').innerHTML =
    'Звёзд: ' + fmt(stars) + '<br>Каменных: ' + fmt(rocky) + '<br>Газовых: ' + fmt(gas) +
    '<br>Построек: ' + fmt(built);

  await Promise.all([refreshShip(), loadOwnedObjects()]);
  await syncMapClock(false);
  setInterval(renderMapClock, 1000);
  setInterval(function() { syncMapClock(true); }, 30000);
  // Стартовый вид — вся галактика: при приближении на корабле вокруг часто
  // пусто (ближайшая звезда бывает в сотнях тысяч единиц), и карта кажется пустой.
  fitAll();
}

init();
