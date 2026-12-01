/**
 * IZOTOPE — вкладка «Мостик корабля».
 */

async function loadCockpit() {
  var el = document.getElementById('cockpitContent');
  if (!el) return;
  el.innerHTML = buildCockpitHtml();

  var glyph = null;
  var antenna = null;
  if (IZOTOPE.player && IZOTOPE.apiKey) {
    try {
      var headers = { 'Authorization': 'Bearer ' + IZOTOPE.apiKey };
      var pair = await Promise.all([
        fetch('/api/glyphs/self', { headers: headers }),
        fetch('/api/antenna/status', { headers: headers }),
      ]);
      if (pair[0].ok) glyph = await pair[0].json();
      if (pair[1].ok) antenna = await pair[1].json();
    } catch (e) { /* тишина */ }
  }

  renderShipInfo(glyph);
  renderNavControls(glyph);
  renderAntenna(antenna);
  fillResources();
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
  var target = glyph.targetGlyph
    ? '<div class="panel-row"><label>Цель</label><span class="glyph-badge">' + escapeHtml(glyph.targetGlyph) + '</span></div>'
    : '';
  block.innerHTML =
    '<div class="panel-row"><label>Сектор</label><span class="glyph-badge">' + escapeHtml(glyph.glyph) + '</span></div>' +
    target +
    '<div class="panel-row"><label>Ход ' + formatInt(glyph.currentTurn) + '</label>' + transit + '</div>';
}

function renderNavControls(glyph) {
  var flyBtn = document.getElementById('flyBtn');
  var field = document.getElementById('navGlyph');
  if (!flyBtn || !field) return;
  var locked = glyph && glyph.inTransit;
  flyBtn.disabled = !!locked;
  field.disabled = !!locked;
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
    '<div class="input-group"><input type="text" id="navGlyph" placeholder="Глиф цели" />' +
    '<button class="primary" id="flyBtn" onclick="navFly()">Лететь</button></div>' +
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

function fillResources() {
  var block = document.getElementById('resourcesBlock');
  if (!block) return;
  block.innerHTML =
    '<div class="panel-row"><label>Протий</label><span>бак не опрошен</span></div>' +
    '<div class="panel-row"><label>Экипаж</label><span>1 / 1</span></div>' +
    '<div class="panel-row"><label>Еда</label><span>не считается</span></div>' +
    '<div class="panel-row"><label>Вода</label><span>не считается</span></div>';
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
    return '<div class="panel-row"><span class="glyph-badge">' + escapeHtml(c.glyph) + '</span>' +
      '<button type="button" onclick="useGlyph(this)" data-glyph="' + escapeHtml(c.glyph) + '">' + escapeHtml(kind) + '</button></div>';
  }).join('');
  logEntry('Радар: контактов ' + contacts.length + (data.exposed ? '. Ты светишься.' : '.'), 'ok');
}

function useGlyph(button) {
  var field = document.getElementById('navGlyph');
  if (!field || field.disabled) return;
  field.value = button.getAttribute('data-glyph') || '';
  logEntry('Глиф контакта подставлен в курс.', 'info');
}
