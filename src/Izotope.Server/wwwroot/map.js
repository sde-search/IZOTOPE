/**
 * IZOTOPE — техническая карта галактики (Canvas, зум, тултип координат, прокладка курса).
 */

var KIND_STAR = 0;
var KIND_ROCKY = 1;
var KIND_GAS = 2;
var KIND_SHIP = 3;

var KIND_LABELS = {
  0: 'Звезда',
  1: 'Каменная планета',
  2: 'Газовая планета',
  3: 'Корабль игрока',
};

var state = {
  points: [],       // [id, kind, name, x, y]
  waves: [],        // активные волны сканера/чата
  bounds: { minX: -5000000, maxX: 5000000, minY: -5000000, maxY: 5000000 },
  speed: 42,
  ship: null,       // { x, y, targetX, targetY, isInTransit, speed, currentTurn, remainingDistance, estimatedTicks }
  apiKey: '',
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

function fmt(n) {
  return Math.round(n).toLocaleString('ru-RU');
}

function escapeHtml(s) {
  var d = document.createElement('div');
  d.appendChild(document.createTextNode(String(s)));
  return d.innerHTML;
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

function focusShip() {
  if (!state.ship) { fitAll(); return; }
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
      ctx.fillStyle = k === KIND_ROCKY ? '#9e7356' : '#4f8fd6';
      ctx.beginPath();
      ctx.arc(sp.x, sp.y, planetSize, 0, Math.PI * 2);
      ctx.fill();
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

      ctx.fillStyle = 'rgba(255, 190, 64, 0.24)';
      ctx.beginPath();
      ctx.arc(s.x, s.y, starGlowR, 0, Math.PI * 2);
      ctx.fill();

      ctx.fillStyle = '#fff5cc';
      ctx.beginPath();
      ctx.arc(s.x, s.y, starCoreR, 0, Math.PI * 2);
      ctx.fill();

      if (showLabels) {
        ctx.fillStyle = '#ffe999';
        ctx.font = 'bold 11px JetBrains Mono, monospace';
        ctx.fillText(p[2], s.x + starCoreR + 5, s.y - 4);
      }
    }
  }

  // Корабль, сканер и маршруты
  if (state.ship) {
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
    info.textContent = 'Кликните по звезде или планете на карте.';
    actions.style.display = 'none';
    return;
  }

  var p = state.selected;
  var tr = calcTravel(p[3], p[4]);
  info.innerHTML =
    '<strong>' + escapeHtml(p[2]) + '</strong><br>' +
    'Тип: ' + escapeHtml(KIND_LABELS[p[1]] || 'Объект') + '<br>' +
    'X: ' + fmt(p[3]) + '<br>' +
    'Y: ' + fmt(p[4]) +
    (tr ? '<br>Дистанция: ' + fmt(tr.dist) + ' ед.<br>Время пути: ~' + fmt(tr.hours) + ' ч (' + tr.days + ' сут.)' : '');

  if (p[1] === KIND_SHIP) {
    actions.style.display = 'none';
  } else {
    actions.style.display = 'block';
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
  var status = state.ship.isInTransit
    ? 'В ПУТИ → (' + fmt(state.ship.targetX) + ', ' + fmt(state.ship.targetY) + ')<br>Осталось: ' +
      fmt(Number(state.ship.remainingDistance)) + ' ед. (~' + fmt(state.ship.estimatedTicks) + ' ч)'
    : 'ДРЕЙФ';
  el.innerHTML =
    'X: ' + fmt(state.ship.x) + ', Y: ' + fmt(state.ship.y) + '<br>' +
    'Скорость: ' + fmt(state.ship.speed) + ' ед/ч<br>' + status;
}

async function resolveApiKey() {
  var saved = localStorage.getItem('izo_api_key');
  if (saved) {
    var check = await fetch('/api/auth/me', { headers: { Authorization: 'Bearer ' + saved } });
    if (check.ok) { state.apiKey = saved; return; }
  }
  var res = await fetch('/api/auth/dev-key');
  if (res.ok) {
    var d = await res.json();
    if (d.apiKey) {
      state.apiKey = d.apiKey;
      localStorage.setItem('izo_api_key', d.apiKey);
    }
  }
}

async function refreshShip() {
  if (!state.apiKey) return;
  var res = await fetch('/api/navigation/status', {
    headers: { Authorization: 'Bearer ' + state.apiKey },
  });
  if (!res.ok) return;
  var d = await res.json();
  state.ship = {
    x: d.currentX,
    y: d.currentY,
    targetX: d.targetX,
    targetY: d.targetY,
    isInTransit: d.isInTransit,
    speed: d.speed,
    currentTurn: d.currentTurn,
    remainingDistance: d.remainingDistance,
    estimatedTicks: d.estimatedTicks,
  };
  // Обновляем точку корабля в общем списке
  for (var i = 0; i < state.points.length; i++) {
    if (state.points[i][1] === KIND_SHIP) {
      state.points[i][3] = d.currentX;
      state.points[i][4] = d.currentY;
      break;
    }
  }
  renderShipHud();
  renderSelection();
  try {
    var wRes = await fetch('/api/scan/waves');
    if (wRes.ok) state.waves = await wRes.json();
  } catch {}
  draw();
}

async function plotSelectedCourse() {
  if (!state.selected || !state.apiKey) return;
  var msg = document.getElementById('courseMsg');
  try {
    var res = await fetch('/api/navigation/course', {
      method: 'POST',
      headers: {
        'Content-Type': 'application/json',
        Authorization: 'Bearer ' + state.apiKey,
      },
      body: JSON.stringify({ targetX: state.selected[3], targetY: state.selected[4] }),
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

  var res = await fetch('/api/world/map');
  var data = await res.json();
  state.points = data.points || [];
  if (data.bounds) state.bounds = data.bounds;
  if (data.defaultSpeed) state.speed = data.defaultSpeed;

  var stars = 0, rocky = 0, gas = 0;
  for (var i = 0; i < state.points.length; i++) {
    var k = state.points[i][1];
    if (k === KIND_STAR) stars++;
    else if (k === KIND_ROCKY) rocky++;
    else if (k === KIND_GAS) gas++;
  }
  document.getElementById('mapStats').innerHTML =
    'Звёзд: ' + fmt(stars) + '<br>Каменных: ' + fmt(rocky) + '<br>Газовых: ' + fmt(gas);

  await refreshShip();
  await syncMapClock(false);
  setInterval(renderMapClock, 1000);
  setInterval(function() { syncMapClock(true); }, 30000);
  if (state.ship) focusShip();
  else fitAll();
}

init();
