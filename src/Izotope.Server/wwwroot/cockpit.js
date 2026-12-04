/**
 * IZOTOPE — вкладка «Мостик корабля».
 */

async function loadCockpit() {
  var el = document.getElementById('cockpitContent');
  if (!el) return;
  el.innerHTML = buildCockpitHtml();

  var glyph = null;
  var antenna = null;
  var events = [];
  var fuel = null;
  if (IZOTOPE.player && IZOTOPE.apiKey) {
    try {
      var headers = { 'Authorization': 'Bearer ' + IZOTOPE.apiKey };
      var quad = await Promise.all([
        fetch('/api/glyphs/self', { headers: headers }),
        fetch('/api/antenna/status', { headers: headers }),
        fetch('/api/events?limit=200', { headers: headers }),
        fetch('/api/ship/fuel', { headers: headers }),
      ]);
      if (quad[0].ok) glyph = await quad[0].json();
      if (quad[1].ok) antenna = await quad[1].json();
      if (quad[2].ok) events = await quad[2].json();
      if (quad[3].ok) fuel = await quad[3].json();
    } catch (e) { /* тишина */ }
  }

  renderShipInfo(glyph);
  renderNavControls(glyph);
  renderAntenna(antenna);
  renderEvents(events);
  fillResources(fuel);
  fillSlots();
}

function renderShipInfo(glyph) {
  var block = document.getElementById('shipInfo');
  if (!block) return;
  if (!glyph) {
    block.innerHTML = '<p class="empty-state">Нет ключа. Корабль молчит.</p>';
    return;
  }
  var transit = glyph.inTransit
    ? '<span class="status-warn">В ПУТИ</span>'
    : '<span class="status-ok">ДРЕЙФ</span>';
  var target = '';
  if (glyph.courseMode === 'heading' && glyph.headingDeg !== null && glyph.headingDeg !== undefined) {
    target = '<div class="panel-row"><label>Азимут</label><span>' + formatInt(glyph.headingDeg) +
      '° (осталось ' + formatInt(glyph.remainingHours || 0) + ' ч)</span></div>';
  } else if (glyph.targetGlyph) {
    target = '<div class="panel-row"><label>Цель</label>' + glyphUnit(glyph.targetGlyph, true) + '</div>';
  }
  var distRow = '';
  if (glyph.inTransit) {
    var remDist = Number(glyph.remainingDistance || 0);
    var estH = Number(glyph.estimatedHours || 0);
    var days = (estH / 24).toFixed(1);
    distRow = '<div class="panel-row"><label>До цели</label><span class="status-warn">' +
      formatInt(remDist) + ' ед. (~' + formatInt(estH) + ' ч / ' + days + ' сут., ' + formatInt(glyph.speed || 42) + ' ед/ч)</span></div>';
  }
  block.innerHTML =
    '<div class="panel-row"><label>Сектор</label>' + glyphUnit(glyph.glyph, glyph.explored) + '</div>' +
    target +
    distRow +
    '<div class="panel-row"><label>Ход ' + formatInt(glyph.currentTurn) + '</label>' + transit + '</div>';
}

function renderNavControls(glyph) {
  var locked = !!(glyph && glyph.inTransit);
  ['flyBtn', 'navGlyph', 'headingBtn', 'navHeadingDeg', 'navHeadingHours'].forEach(function(id) {
    var el = document.getElementById(id);
    if (el) el.disabled = locked;
  });
}

function renderAntenna(antenna) {
  var block = document.getElementById('antennaState');
  if (!block) return;
  if (!antenna) {
    block.innerHTML = '<p class="empty-state">Контур не отвечает</p>';
    return;
  }
  var lamp = antenna.online
    ? '<span class="lamp-on">ONLINE</span>'
    : '<span class="lamp-off">OFFLINE</span>';
  block.innerHTML =
    '<div class="panel-row"><label>Режим</label><span>' + escapeHtml(antennaLabel(antenna.mode)) + '</span></div>' +
    '<div class="panel-row"><label>Контур</label>' + lamp + '</div>' +
    '<div class="panel-row"><label>До хода</label><span>' + formatInt(antenna.offlineUntilTurn) + '</span></div>' +
    '<div class="panel-row"><label>Дальность</label><span id="antennaRange">4000</span></div>';
}

function antennaLabel(mode) {
  var names = {
    silence: 'Молчание',
    receive: 'Приём',
    transmit: 'Передача',
    'radar-passive': 'Радар, пассив',
    'radar-active': 'Радар, актив',
  };
  return names[mode] || mode;
}

function buildCockpitHtml() {
  return '' +
    '<div class="cockpit-grid">' +
    '<section class="panel"><h3><span>01 // Сектор</span></h3><div class="panel-body" id="shipInfo"><p class="empty-state">Загрузка...</p></div></section>' +
    '<section class="panel"><h3><span>02 // Курс</span></h3><div class="panel-body">' +
    '<div class="input-group"><input type="text" id="navGlyph" placeholder="⟨глиф цели⟩" />' +
    '<button class="primary" id="flyBtn" onclick="navFly()">Лететь</button></div>' +
    '<div class="input-group"><input type="number" id="navHeadingDeg" min="0" max="359" step="1" placeholder="Азимут 0–359°" style="max-width:140px;" />' +
    '<input type="number" id="navHeadingHours" min="1" max="720" step="1" value="24" placeholder="Часы" style="max-width:90px;" />' +
    '<button id="headingBtn" onclick="navHeading()">По азимуту</button></div>' +
    '</div></section>' +
    '<section class="panel"><h3><span>03 // Антенна</span><span id="antennaSketch" class="mono">SKETCH</span></h3><div class="panel-body">' +
    '<div id="antennaState"><p class="empty-state">Загрузка...</p></div>' +
    '<div class="panel-actions">' +
    '<button data-antenna="silence" onclick="setAntenna(\'silence\')">Молчание</button>' +
    '<button data-antenna="receive" onclick="setAntenna(\'receive\')">Приём</button>' +
    '<button data-antenna="transmit" onclick="setAntenna(\'transmit\')">Передача</button>' +
    '<button data-antenna="radar-passive" onclick="setAntenna(\'radar-passive\')">Радар пассив</button>' +
    '<button data-antenna="radar-active" onclick="setAntenna(\'radar-active\')">Импульс</button>' +
    '<button onclick="scanSpace()">Сканер</button>' +
    '</div>' +
    '<div class="input-group">' +
    '<input type="number" id="beamStart" min="0" max="359" value="0" title="Угол начала луча" style="max-width:78px;" />' +
    '<input type="number" id="beamEnd" min="1" max="360" value="360" title="Угол конца луча (0–360 = круг)" style="max-width:78px;" />' +
    '<button type="button" onclick="sendScanPulse()">Луч сканера</button>' +
    '</div>' +
    '<div class="input-group">' +
    '<input type="text" id="chatMsg" maxlength="280" placeholder="Сообщение в сектор луча..." />' +
    '<button type="button" onclick="sendChatWave()">В эфир</button>' +
    '</div>' +
    '<div class="scanner-list" id="scannerList"><p class="empty-state">Сигнатур нет. Радар ещё не слушает космос.</p></div>' +
    '</div></section>' +
    '<section class="panel"><h3><span>04 // Трюм</span></h3><div class="panel-body">' +
    '<div id="resourcesBlock"></div>' +
    '<div class="panel-actions"><button onclick="logEntry(\'Копка топлива мертва. Альфа.\', \'info\')">Копить топливо</button></div>' +
    '<div id="slotsBlock"></div>' +
    '</div></section>' +
    '</div>' +
    '<section class="panel"><h3><span>05 // Журнал</span></h3>' +
    '<div class="log-panel" id="logPanel">' +
    '<div class="log-entry"><span class="log-time">[' + timestamp() + ']</span><span class="log-ok">Контур поднят. Вокруг никого.</span></div>' +
    '</div></section>';
}

function fillResources(fuel) {
  var block = document.getElementById('resourcesBlock');
  if (!block) return;
  var protText = 'бак не опрошен';
  var slagText = '0';
  var flowText = '';
  if (fuel) {
    protText = formatInt(Number(fuel.protium)) + ' / ' + formatInt(Number(fuel.tankCapacity));
    slagText = formatInt(Number(fuel.slag));
    if (fuel.inTransit && Number(fuel.burnPerHour) > 0)
      flowText = ' (−' + formatInt(Number(fuel.burnPerHour)) + '/ч)';
    else if (!fuel.inTransit && Number(fuel.harvestPerHour) > 0)
      flowText = ' (+' + formatInt(Number(fuel.harvestPerHour)) + '/ч)';
  }
  block.innerHTML =
    '<div class="panel-row"><label>Протий (101)</label><span>' + escapeHtml(protText + flowText) + '</span></div>' +
    '<div class="panel-row"><label>Шлак (216)</label><span>' + escapeHtml(slagText) + '</span></div>' +
    '<div class="panel-row"><label>Экипаж</label><span>1 / 1</span></div>' +
    '<div class="panel-row"><label>Еда / Вода</label><span>не считается</span></div>';
}

function fillSlots() {
  var block = document.getElementById('slotsBlock');
  if (!block) return;
  var slots = ['Корпус', 'Двигатель', 'Приёмник', 'Передатчик'];
  block.innerHTML = '<div class="slots-grid">' +
    slots.map(function(s) { return '<span class="slot-badge"><span class="slot-name">' + s + '</span></span>'; }).join('') +
    '</div>';
}

async function navFly() {
  var glyph = document.getElementById('navGlyph').value.trim();
  if (!glyph) { logEntry('Курс: глиф пуст', 'warn'); return; }
  try {
    var res = await fetch('/api/glyphs/course', {
      method: 'POST',
      headers: {
        'Content-Type': 'application/json',
        'Authorization': 'Bearer ' + IZOTOPE.apiKey,
        'Idempotency-Key': crypto.randomUUID(),
      },
      body: JSON.stringify({ glyph: glyph }),
    });
    var data = await res.json().catch(function() { return {}; });
    if (!res.ok) {
      logEntry('Курс: ' + (data.error || res.status), res.status === 409 ? 'warn' : 'err');
      return;
    }
    logEntry('Курс принят. Сектор цели скрыт глифом.', 'ok');
    loadCockpit();
  } catch (err) {
    logEntry('Курс: нет связи — ' + err.message, 'err');
  }
}

async function setAntenna(mode) {
  try {
    var res = await fetch('/api/antenna/mode', {
      method: 'POST',
      headers: {
        'Content-Type': 'application/json',
        'Authorization': 'Bearer ' + IZOTOPE.apiKey,
        'Idempotency-Key': crypto.randomUUID(),
      },
      body: JSON.stringify({ mode: mode }),
    });
    var data = await res.json().catch(function() { return {}; });
    if (!res.ok) {
      logEntry('Антенна: ' + (data.error || res.status), 'err');
      return;
    }
    logEntry('Антенна ушла на перестройку. Контур мёртв до следующего хода.', 'warn');
    loadCockpit();
  } catch (err) {
    logEntry('Антенна: нет связи — ' + err.message, 'err');
  }
}

function scanSpace() {
  loadScan();
}

async function loadScan() {
  var list = document.getElementById('scannerList');
  if (!list) return;
  if (!IZOTOPE.apiKey) {
    list.innerHTML = '<p class="empty-state">Нет ключа. Слушать нечем.</p>';
    return;
  }
  list.innerHTML = '<p class="empty-state">Слушаю...</p>';
  try {
    var res = await fetch('/api/scan', {
      headers: { 'Authorization': 'Bearer ' + IZOTOPE.apiKey },
    });
    var data = await res.json().catch(function() { return {}; });
    if (!res.ok) {
      list.innerHTML = '<p class="empty-state">' + escapeHtml(data.error || 'Радар молчит') + '</p>';
      return;
    }
    renderScan(data);
  } catch (err) {
    list.innerHTML = '<p class="empty-state">Нет связи</p>';
    logEntry('Радар: нет связи — ' + err.message, 'err');
  }
}

function renderScan(data) {
  var list = document.getElementById('scannerList');
  var range = document.getElementById('antennaRange');
  if (range) range.textContent = formatInt(data.radius);
  if (!list) return;
  if (!data.listening) {
    list.innerHTML = '<p class="empty-state">Контур не слушает. Нужны приём или радар, и не во время перестройки.</p>';
    logEntry(data.exposed ? 'Ты светишься, но сам не слышишь.' : 'Радар молчит.', 'info');
    return;
  }
  var contacts = data.contacts || [];
  if (contacts.length === 0) {
    list.innerHTML = '<p class="empty-state">Пусто. В этом радиусе никого.</p>';
    logEntry('Радар: тишина.', 'info');
    return;
  }
  list.innerHTML = contacts.map(function(c) {
    var kind = c.kind === 'unknown' ? 'неизвестно' : c.kind;
    return '<div class="panel-row">' + glyphUnit(c.glyph, c.explored) +
      '<button type="button" onclick="useGlyph(this)" data-glyph="' + escapeHtml(c.glyph) + '">' + escapeHtml(kind) + '</button></div>';
  }).join('');
  logEntry('Радар: контактов ' + contacts.length + (data.exposed ? '. Ты светишься.' : '.'), 'ok');
  refreshEventsOnly();
}

function renderEvents(events) {
  var log = document.getElementById('logPanel');
  if (!log) return;
  if (!events || events.length === 0) return;
  log.innerHTML = events.map(function(ev) {
    var cls = ev.kind === 'arrival' ? 'ok' : (ev.kind === 'antenna' ? 'warn' : 'info');
    return '<div class="log-entry"><span class="log-time">[' + escapeHtml(formatDateTime(ev.createdAt)) +
      ' | Ход ' + formatInt(ev.turn) + ']</span> <span class="log-' + cls + '">' + escapeHtml(ev.message) + '</span></div>';
  }).join('');
}

async function refreshEventsOnly() {
  if (!IZOTOPE.apiKey) return;
  try {
    var res = await fetch('/api/events?limit=200', { headers: { 'Authorization': 'Bearer ' + IZOTOPE.apiKey } });
    if (res.ok) renderEvents(await res.json());
  } catch {}
}

async function navHeading() {
  var degRaw = document.getElementById('navHeadingDeg').value;
  var hrsRaw = document.getElementById('navHeadingHours').value;
  var deg = parseInt(degRaw, 10);
  var hrs = parseInt(hrsRaw, 10);
  if (isNaN(deg) || deg < 0 || deg > 359) { logEntry('Азимут: введите целое число 0–359°', 'warn'); return; }
  if (isNaN(hrs) || hrs < 1 || hrs > 720) { logEntry('Азимут: часы от 1 до 720', 'warn'); return; }
  try {
    var res = await fetch('/api/glyphs/heading', {
      method: 'POST',
      headers: {
        'Content-Type': 'application/json',
        'Authorization': 'Bearer ' + IZOTOPE.apiKey,
        'Idempotency-Key': crypto.randomUUID(),
      },
      body: JSON.stringify({ headingDeg: deg, hours: hrs }),
    });
    var data = await res.json().catch(function() { return {}; });
    if (!res.ok) {
      logEntry('Азимут: ' + (data.error || res.status), res.status === 409 ? 'warn' : 'err');
      return;
    }
    logEntry('Азимут ' + deg + '° на ' + hrs + ' ч принят.', 'ok');
    loadCockpit();
  } catch (err) {
    logEntry('Азимут: нет связи — ' + err.message, 'err');
  }
}

async function sendScanPulse() {
  var a1 = parseInt(document.getElementById('beamStart').value, 10);
  var a2 = parseInt(document.getElementById('beamEnd').value, 10);
  if (isNaN(a1) || isNaN(a2)) { logEntry('Луч: задайте углы 0–360°', 'warn'); return; }
  try {
    var res = await fetch('/api/scan/pulse', {
      method: 'POST',
      headers: {
        'Content-Type': 'application/json',
        'Authorization': 'Bearer ' + IZOTOPE.apiKey,
        'Idempotency-Key': crypto.randomUUID(),
      },
      body: JSON.stringify({ angleStart: a1, angleEnd: a2 }),
    });
    var data = await res.json().catch(function() { return {}; });
    if (!res.ok) { logEntry('Луч: ' + (data.error || res.status), 'err'); return; }
    logEntry('Импульс запущен (' + a1 + '°–' + a2 + '°, дальность ' + formatInt(data.maxRadius) + ', скорость ' + data.speed + ' ед/ч).', 'ok');
    refreshEventsOnly();
  } catch (err) {
    logEntry('Луч: нет связи — ' + err.message, 'err');
  }
}

async function sendChatWave() {
  var a1 = parseInt(document.getElementById('beamStart').value, 10);
  var a2 = parseInt(document.getElementById('beamEnd').value, 10);
  var msg = (document.getElementById('chatMsg').value || '').trim();
  if (!msg) { logEntry('Эфир: введите сообщение', 'warn'); return; }
  try {
    var res = await fetch('/api/scan/chat', {
      method: 'POST',
      headers: {
        'Content-Type': 'application/json',
        'Authorization': 'Bearer ' + IZOTOPE.apiKey,
        'Idempotency-Key': crypto.randomUUID(),
      },
      body: JSON.stringify({ angleStart: isNaN(a1) ? 0 : a1, angleEnd: isNaN(a2) ? 360 : a2, message: msg }),
    });
    var data = await res.json().catch(function() { return {}; });
    if (!res.ok) { logEntry('Эфир: ' + (data.error || res.status), 'err'); return; }
    document.getElementById('chatMsg').value = '';
    logEntry('Сообщение отправлено в эфир (дальность ' + formatInt(data.maxRadius) + ', скорость ' + data.speed + ' ед/ч).', 'ok');
    refreshEventsOnly();
  } catch (err) {
    logEntry('Эфир: нет связи — ' + err.message, 'err');
  }
}

function useGlyph(button) {
  var field = document.getElementById('navGlyph');
  if (!field || field.disabled) return;
  field.value = button.getAttribute('data-glyph') || '';
  logEntry('Глиф контакта подставлен в курс.', 'info');
}
