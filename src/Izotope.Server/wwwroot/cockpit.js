/**
 * IZOTOPE — вкладка «Мостик корабля» (чистый, понятный статус корабля, дистанции, топлива и антенны).
 */

var COCKPIT = {
  glyph: null,
  antenna: null,
  fuel: null,
  cargo: null,
  events: [],
  scan: null,
};

async function loadCockpit() {
  var el = document.getElementById('cockpitContent');
  if (!el) return;
  if (!document.getElementById('shipBanner')) {
    el.innerHTML = buildCockpitHtml();
  }

  if (!IZOTOPE.player || !IZOTOPE.apiKey) {
    COCKPIT.cargo = null;
    renderDisconnected();
    renderCargo();
    refreshCraftPanelSafe();
    return;
  }

  try {
    var headers = { 'Authorization': 'Bearer ' + IZOTOPE.apiKey };
    COCKPIT.cargo = null;
    var quad = await Promise.all([
      fetch('/api/glyphs/self', { headers: headers }),
      fetch('/api/antenna/status', { headers: headers }),
      fetch('/api/events?limit=200', { headers: headers }),
      fetch('/api/ship/fuel', { headers: headers }),
      fetch('/api/ship/cargo', { headers: headers }),
    ]);
    if (quad[0].ok) COCKPIT.glyph = await quad[0].json();
    if (quad[1].ok) COCKPIT.antenna = await quad[1].json();
    if (quad[2].ok) COCKPIT.events = await quad[2].json();
    if (quad[3].ok) COCKPIT.fuel = await quad[3].json();
    if (quad[4].ok) COCKPIT.cargo = await quad[4].json();
  } catch (e) {
    setFeedback('navFeedback', 'Нет связи с сервером: ' + e.message, 'err');
  }

  renderBanner();
  renderShipInfo();
  renderNavControls();
  renderAntenna();
  renderEvents();
  fillResources();
  renderCargo();
  refreshCraftPanelSafe();
}

function refreshCraftPanelSafe() {
  if (typeof window.refreshCraftPanel === 'function') {
    window.refreshCraftPanel();
  }
}

function renderDisconnected() {
  var banner = document.getElementById('shipBanner');
  if (banner) banner.innerHTML = '<span class="banner-pill pill-idle">НЕТ АВТОРИЗАЦИИ</span> <span>Введите ключ API вверху страницы.</span>';
  var info = document.getElementById('shipInfo');
  if (info) info.innerHTML = '<p class="empty-state">Нет ключа. Корабль молчит.</p>';
}

function renderBanner() {
  var banner = document.getElementById('shipBanner');
  if (!banner || !COCKPIT.glyph) return;
  var g = COCKPIT.glyph;
  var f = COCKPIT.fuel;
  var a = COCKPIT.antenna;

  var statusPill = g.inTransit
    ? '<span class="banner-pill pill-fly">В ПОЛЁТЕ</span>'
    : '<span class="banner-pill pill-idle">В ДРЕЙФЕ</span>';

  var distText = '— (стоит на месте)';
  if (g.inTransit) {
    var rem = Number(g.remainingDistance || 0);
    var estH = Number(g.estimatedHours || 0);
    var days = (estH / 24).toFixed(1);
    distText = '<strong>' + formatInt(rem) + ' ед.</strong> (~' + formatInt(estH) + ' ч / ' + days + ' сут.)';
  }

  var fuelText = '—';
  if (f) {
    var rate = f.inTransit
      ? '−' + formatInt(Number(f.burnPerHour)) + '/ч'
      : (Number(f.harvestPerHour) > 0 ? '+' + formatInt(Number(f.harvestPerHour)) + '/ч' : 'полный');
    fuelText = '<strong>' + formatInt(Number(f.protium)) + '</strong> / ' + formatInt(Number(f.tankCapacity)) + ' (' + rate + ')';
  }

  var antText = a
    ? escapeHtml(antennaLabel(a.mode)) + ' · ' + (a.online ? '<span class="status-ok">ONLINE</span>' : '<span class="status-warn">перестройка до #' + formatInt(a.offlineUntilTurn) + '</span>')
    : '—';

  var speed = Number(g.maxSpeed || g.speed || 42);
  banner.innerHTML =
    portraitImg(null, 48) +
    '<div class="banner-item">' + statusPill + '<span class="banner-turn">Ход #' + formatInt(g.currentTurn) + '</span></div>' +
    '<div class="banner-item"><label>До цели:</label><span>' + distText + '</span></div>' +
    '<div class="banner-item"><label>Скорость:</label><span>' + formatInt(speed) +
      ' ' + escapeHtml(g.speedUnit || 'ед./ч') + '</span></div>' +
    '<div class="banner-item"><label>Топливо:</label><span>' + fuelText + '</span></div>' +
    '<div class="banner-item"><label>Антенна:</label><span>' + antText + '</span></div>';
}

function renderShipInfo() {
  var block = document.getElementById('shipInfo');
  if (!block || !COCKPIT.glyph) return;
  var g = COCKPIT.glyph;
  var target = '';
  if (g.courseMode === 'heading' && g.headingDeg !== null && g.headingDeg !== undefined) {
    target = '<div class="panel-row"><label>Курс (азимут)</label><span class="status-warn">' +
      formatInt(g.headingDeg) + '° · осталось ' + formatInt(g.remainingHours || 0) + ' ч</span></div>';
  } else if (g.targetGlyph) {
    target = '<div class="panel-row"><label>Цель</label>' + glyphUnit(g.targetGlyph, true) + '</div>';
  }

  var distRow = g.inTransit
    ? '<div class="panel-row"><label>До цели</label><span class="big-metric">' +
        formatInt(Number(g.remainingDistance || 0)) + ' ед.</span></div>' +
      '<div class="panel-row"><label>Время в пути</label><span>~' +
        formatInt(Number(g.estimatedHours || 0)) + ' ч (' + (Number(g.estimatedHours || 0) / 24).toFixed(1) + ' сут.) · ' +
        formatInt(g.speed || 42) + ' ед/ч</span></div>'
    : '<div class="panel-row"><label>Движение</label><span class="status-ok">Стоит в дрейфе</span></div>';

  var speed = Number(g.maxSpeed || g.speed || 42);
  var speedStat = uiStat({
    icon: g.speedIcon || 'speed',
    label: 'Максимальная скорость',
    value: formatInt(speed),
    unit: g.speedUnit || 'ед./ч',
    hint: 'Любое направление 0–359°, точность 1°. Скорость от угла не зависит.',
    tone: 'accent'
  });

  block.innerHTML =
    '<div class="panel-row"><label>Текущий сектор</label>' + glyphUnit(g.glyph, g.explored) + '</div>' +
    target + distRow + speedStat;
}

function renderNavControls() {
  var locked = !!(COCKPIT.glyph && COCKPIT.glyph.inTransit);
  ['flyBtn', 'navGlyph', 'headingBtn', 'navHeadingDeg', 'navHeadingHours'].forEach(function(id) {
    var el = document.getElementById(id);
    if (el) el.disabled = locked;
  });
  var lockNotice = document.getElementById('navLockNotice');
  if (lockNotice) {
    lockNotice.style.display = locked ? 'block' : 'none';
  }
}

function renderAntenna() {
  var block = document.getElementById('antennaState');
  var a = COCKPIT.antenna;
  var inTransit = !!(COCKPIT.glyph && COCKPIT.glyph.inTransit);
  if (!block) return;
  if (!a) {
    block.innerHTML = '<p class="empty-state">Контур не отвечает</p>';
    return;
  }

  var lamp = a.online
    ? '<span class="lamp-on">ONLINE</span>'
    : '<span class="lamp-off">ПЕРЕСТРОЙКА (до хода #' + formatInt(a.offlineUntilTurn) + ')</span>';

  var canScan = a.online && (a.mode === 'receive' || a.mode === 'radar-passive' || a.mode === 'radar-active');
  var canTransmit = a.online && (a.mode === 'transmit' || a.mode === 'radar-active');
  var hint = !a.online
    ? 'Ждите 1 ход (или нажмите +1ч), пока антенна перестраивается.'
    : (canTransmit
        ? 'Можно запускать луч сканера и отправлять сообщения в эфир.'
        : (canScan ? 'Можно нажать «Сканер» или слушать входящие сигналы.' : 'Режим молчания: максимальный сбор топлива (+840/ч на стоянке).'));

  block.innerHTML =
    '<div class="panel-row"><label>Режим</label><strong>' + escapeHtml(antennaLabel(a.mode)) + '</strong></div>' +
    '<div class="panel-row"><label>Контур</label>' + lamp + '</div>' +
    '<div class="panel-row"><label>Дальность (круг)</label><span id="antennaRange">15 000 ед.</span></div>' +
    '<p class="hint-line">' + escapeHtml(hint) + '</p>';

  // Подсветка активного режима и блокировка дуплекса (radar-active) в полёте
  document.querySelectorAll('[data-antenna]').forEach(function(btn) {
    var m = btn.getAttribute('data-antenna');
    btn.classList.toggle('btn-active', m === a.mode);
    if (m === 'radar-active') {
      btn.disabled = inTransit;
      btn.title = inTransit ? 'Одновременный приём + передача доступны только на стоянке' : 'Одновременно приём и передача';
    }
  });

  var scanBtn = document.getElementById('scanBtn');
  if (scanBtn) {
    scanBtn.disabled = !canScan;
    scanBtn.title = canScan ? 'Просканировать ближний радиус' : 'Нужен ONLINE и режим Приём / Радар';
  }
  var pulseBtn = document.getElementById('pulseBtn');
  var chatBtn = document.getElementById('chatBtn');
  if (pulseBtn) {
    pulseBtn.disabled = !canTransmit;
    pulseBtn.title = canTransmit ? 'Запустить физический луч сканера (−100 протия)' : 'Нужен ONLINE и режим Передача или Импульс';
  }
  if (chatBtn) {
    chatBtn.disabled = !canTransmit;
    chatBtn.title = canTransmit ? 'Отправить сообщение волной (−100 протия)' : 'Нужен ONLINE и режим Передача или Импульс';
  }
}

function antennaLabel(mode) {
  var names = {
    silence: 'Молчание',
    receive: 'Приём',
    transmit: 'Передача',
    'radar-passive': 'Радар (пассив)',
    'radar-active': 'Импульс (приём+передача)',
  };
  return names[mode] || mode;
}

// Issue #19: protium (fill) включает установленную ячейку 101, cargoProtium — остаток сверх бака.
function fillResources() {
  var block = document.getElementById('resourcesBlock');
  if (!block) return;
  var f = COCKPIT.fuel;
  if (!f) {
    block.innerHTML = '<p class="empty-state">Нет данных о баке.</p>';
    return;
  }
  var prot = Number(f.protium || 0);
  var cap = Math.max(1, Number(f.tankCapacity || 10000));
  var pct = Math.min(100, Math.round((prot / cap) * 100));
  var cargoProtium = Number(f.cargoProtium || 0);
  var slag = Number(f.slag || 0);
  var flow = f.inTransit
    ? '<span class="status-warn">Расход −' + formatInt(Number(f.burnPerHour)) + ' / ч</span>'
    : (Number(f.harvestPerHour) > 0
        ? '<span class="status-ok">Сбор +' + formatInt(Number(f.harvestPerHour)) + ' / ч (от ближайшей звезды)</span>'
        : '<span class="status-ok">Бак полон</span>');

  block.innerHTML =
    '<div class="panel-row">' + substanceIconImg(101, 16) + ' <label>Протий в баке (101)</label><strong>' + formatInt(prot) + ' / ' + formatInt(cap) + ' (' + pct + '%)</strong></div>' +
    '<div class="fuel-bar"><div class="fuel-bar-fill" style="width:' + pct + '%"></div></div>' +
    '<div class="panel-row">' + substanceIconImg(101, 16) + ' <label>Протий в трюме (101)</label><span>' + formatInt(cargoProtium) + '</span></div>' +
    '<div class="panel-row"><label>Поток топлива</label>' + flow + '</div>' +
    '<div class="panel-row">' + substanceIconImg(216, 16) + ' <label>Шлак в трюме (216)</label><span>' + formatInt(slag) + '</span></div>';

  var pumpAmount = document.getElementById('fuelPumpAmount');
  var toTankBtn = document.getElementById('fuelToTankBtn');
  var toCargoBtn = document.getElementById('fuelToCargoBtn');
  var canPump = !!IZOTOPE.apiKey;
  if (pumpAmount) pumpAmount.disabled = !canPump;
  if (toTankBtn) toTankBtn.disabled = !canPump;
  if (toCargoBtn) toCargoBtn.disabled = !canPump;

  var silentBtn = document.getElementById('fastChargeBtn');
  if (silentBtn) {
    var canFastCharge = !f.inTransit && prot < cap && f.antennaMode !== 'silence';
    silentBtn.style.display = canFastCharge ? 'inline-block' : 'none';
  }
}

function renderCargo() {
  var block = document.getElementById('cargoBlock');
  if (!block) return;
  var cargo = COCKPIT.cargo;
  if (!cargo) {
    block.innerHTML = '<p class="empty-state">Нет данных о трюме.</p>';
    return;
  }
  var used = cargo.used === undefined || cargo.used === null ? '0' : String(cargo.used);
  var cap = cargo.capacity === undefined || cargo.capacity === null ? '0' : String(cargo.capacity);
  var lines = cargo.lines || [];
  var html = '<div class="cargo-summary' + (cargo.overCapacity ? ' warning' : '') + '">' +
    '<span class="cargo-summary-label">Занято</span>' +
    '<span class="cargo-summary-value">' + formatInt(used) + ' / ' + formatInt(cap) + '</span>' +
    '</div>';
  if (!lines.length) {
    html += '<p class="empty-state">Трюм пуст.</p>';
  } else {
    html += lines.map(function(line) {
      var ledgerId = Number(line.ledgerId);
      var amount = line.amount === undefined || line.amount === null || line.amount === ''
        ? '0'
        : String(line.amount);
      return '<div class="cargo-line">' + substanceIconImg(ledgerId, 16) +
        '<span class="cargo-name">' + escapeHtml(String(line.name || ledgerId)) + '</span>' +
        '<span class="cargo-amount">' + formatInt(amount) + '</span>' +
        '</div>';
    }).join('');
  }
  html += '<p class="cargo-hint">Топливо (протий) — в блоке «Топливо».</p>';
  block.innerHTML = html;
}

function renderEvents() {
  var log = document.getElementById('logPanel');
  if (!log) return;
  var events = COCKPIT.events || [];
  if (events.length === 0) {
    log.innerHTML = '<div class="log-entry"><span class="log-info">Событий пока нет.</span></div>';
    return;
  }
  log.innerHTML = events.map(function(ev) {
    var cls = (ev.kind === 'arrival' || ev.kind === 'echo') ? 'ok'
      : (ev.kind === 'fuel_empty' || ev.kind === 'scan_alert') ? 'err'
      : (ev.kind === 'antenna' ? 'warn' : 'info');
    return '<div class="log-entry"><span class="log-time">[' + escapeHtml(formatDateTime(ev.createdAt)) +
      ' | Ход #' + formatInt(ev.turn) + ']</span> <span class="log-' + cls + '">' + escapeHtml(ev.message) + '</span></div>';
  }).join('');
}

function setFeedback(id, text, cls) {
  var el = document.getElementById(id);
  if (!el) return;
  el.textContent = text;
  el.className = 'action-feedback ' + (cls || 'info');
}

function buildCockpitHtml() {
  return '' +
    '<div id="shipBanner" class="ship-banner">Загрузка статуса корабля...</div>' +
    '<div class="cockpit-grid">' +
    '<section class="panel"><h3><span>01 // Статус и сектор</span></h3>' +
      '<div class="panel-body" id="shipInfo"><p class="empty-state">Загрузка...</p></div></section>' +
    '<section class="panel"><h3><span>02 // Курс</span></h3><div class="panel-body">' +
      '<div id="navLockNotice" class="lock-notice" style="display:none;">Корабль в полёте — новый курс заблокирован до прибытия или исчерпания топлива.</div>' +
      '<div class="input-group"><input type="text" id="navGlyph" placeholder="⟨глиф цели⟩" />' +
      uiButton({ id: 'flyBtn', action: 'navFly', icon: 'course', label: 'Лететь', primary: true }) + '</div>' +
      '<div class="input-group"><input type="number" id="navHeadingDeg" min="0" max="359" step="1" placeholder="Азимут 0–359°" style="max-width:140px;" />' +
      '<input type="number" id="navHeadingHours" min="1" max="720" step="1" value="24" placeholder="Часы" style="max-width:90px;" />' +
      uiButton({ id: 'headingBtn', action: 'navHeading', icon: 'heading', label: 'По азимуту' }) + '</div>' +
      '<div id="navFeedback" class="action-feedback"></div>' +
    '</div></section>' +
    '<section class="panel"><h3><span>03 // Антенна и связь</span></h3><div class="panel-body">' +
      '<div id="antennaState"><p class="empty-state">Загрузка...</p></div>' +
      '<div class="panel-actions">' +
        '<button data-antenna="silence" onclick="setAntenna(\'silence\')">Молчание</button>' +
        '<button data-antenna="receive" onclick="setAntenna(\'receive\')">Приём</button>' +
        '<button data-antenna="transmit" onclick="setAntenna(\'transmit\')">Передача</button>' +
        '<button data-antenna="radar-passive" onclick="setAntenna(\'radar-passive\')">Радар</button>' +
        '<button data-antenna="radar-active" onclick="setAntenna(\'radar-active\')">Импульс</button>' +
        uiButton({ id: 'scanBtn', action: 'scanSpace', icon: 'scan', label: 'Сканер', primary: true }) +
      '</div>' +
      '<div class="input-group">' +
        '<input type="number" id="beamStart" min="0" max="359" value="0" title="Угол начала луча" style="max-width:78px;" />' +
        '<input type="number" id="beamEnd" min="1" max="360" value="360" title="Угол конца луча (0–360 = круг)" style="max-width:78px;" />' +
        '<button type="button" id="pulseBtn" onclick="sendScanPulse()">Луч сканера</button>' +
      '</div>' +
      '<div class="input-group">' +
        '<input type="text" id="chatMsg" maxlength="280" placeholder="Сообщение в сектор луча (SOS и т.д.)..." />' +
        '<button type="button" id="chatBtn" onclick="sendChatWave()">В эфир</button>' +
      '</div>' +
      '<div id="antennaFeedback" class="action-feedback"></div>' +
      '<div class="scanner-list" id="scannerList"><p class="empty-state">Нажмите «Сканер» для ближнего обзора или «Луч сканера» для дальнего импульса.</p></div>' +
    '</div></section>' +
    '<section class="panel"><h3><span>04 // Топливо</span></h3><div class="panel-body">' +
      '<div id="resourcesBlock"></div>' +
      '<div class="input-group fuel-pump">' +
        '<input type="number" id="fuelPumpAmount" min="1" step="1" placeholder="Кванты Protium" style="max-width:140px;" />' +
        '<button type="button" id="fuelToTankBtn" onclick="fuelPump(\'to_tank\')">В бак</button>' +
        '<button type="button" id="fuelToCargoBtn" onclick="fuelPump(\'to_cargo\')">В трюм</button>' +
      '</div>' +
      '<div id="fuelPumpFeedback" class="action-feedback"></div>' +
      '<div class="panel-actions"><button id="fastChargeBtn" style="display:none;" onclick="setAntenna(\'silence\')">Перейти в Молчание (быстрый сбор +840/ч)</button></div>' +
    '</div></section>' +
    '<section class="panel"><h3><span>05 // Трюм</span></h3><div class="panel-body">' +
      '<div id="cargoBlock"><p class="empty-state">Загрузка...</p></div>' +
    '</div></section>' +
    '</div>' +
    '<div class="cockpit-bottom">' +
      '<section class="panel panel-log"><h3><span>06 // Постоянный журнал событий</span></h3>' +
        '<div class="log-panel" id="logPanel"><div class="log-entry"><span class="log-info">Загрузка журнала...</span></div></div>' +
      '</section>' +
      '<section class="panel panel-craft"><h3><span>07 // Производство</span></h3>' +
        '<div class="panel-body craft-body" id="craftPanel">' +
          '<div class="craft-field"><label for="craftBlueprintSelect">Чертёж</label>' +
            '<select id="craftBlueprintSelect" onchange="craftBlueprintChanged()" disabled></select></div>' +
          '<div id="craftFuel" class="craft-fuel"></div>' +
          '<div id="craftReasons" class="craft-reasons"></div>' +
          '<table class="craft-table">' +
            '<thead><tr><th>Вещество</th><th>Нужно</th><th>В трюме</th><th>Хватает</th></tr></thead>' +
            '<tbody id="craftRows"></tbody>' +
          '</table>' +
          '<div id="craftStatus" class="craft-status"></div>' +
          '<div class="craft-actions">' +
            uiButton({ id: 'craftButton', action: 'startCraft', icon: 'build', label: 'Крафт', primary: true, disabled: true }) +
          '</div>' +
          '<div id="craftMessage" class="action-feedback info">Войдите на мостике, чтобы управлять производством.</div>' +
        '</div>' +
      '</section>' +
    '</div>';
}

async function fuelPump(direction) {
  if (!IZOTOPE.apiKey) {
    setFeedback('fuelPumpFeedback', 'Войдите на мостике, чтобы перекачивать топливо.', 'warn');
    return;
  }
  var input = document.getElementById('fuelPumpAmount');
  var amount = input ? input.value.trim() : '';
  if (!/^\d+$/.test(amount) || /^0+$/.test(amount)) {
    setFeedback('fuelPumpFeedback', 'Введите количество квантов больше нуля.', 'warn');
    return;
  }
  try {
    var res = await fetch('/api/mechanics/tank/execute', {
      method: 'POST',
      headers: {
        'Content-Type': 'application/json',
        'Authorization': 'Bearer ' + IZOTOPE.apiKey,
        'Idempotency-Key': izoIdempotencyKey()
      },
      body: JSON.stringify({ fields: { direction: direction, amount: amount } }),
    });
    var data = await res.json().catch(function() { return {}; });
    if (!res.ok) {
      setFeedback('fuelPumpFeedback', data.error || ('Ошибка HTTP ' + res.status), 'err');
      return;
    }
    setFeedback('fuelPumpFeedback', direction === 'to_tank' ? 'Перекачано в бак.' : 'Перекачано в трюм.', 'ok');
    if (input) input.value = '';
    await refreshFuelAndCargo();
  } catch (err) {
    setFeedback('fuelPumpFeedback', 'Нет связи: ' + err.message, 'err');
  }
}

async function refreshFuelAndCargo() {
  var headers = { 'Authorization': 'Bearer ' + IZOTOPE.apiKey };
  var results = await Promise.all([
    fetch('/api/ship/fuel', { headers: headers }),
    fetch('/api/ship/cargo', { headers: headers }),
  ]);
  if (results[0].ok) COCKPIT.fuel = await results[0].json();
  if (results[1].ok) COCKPIT.cargo = await results[1].json();
  renderBanner();
  fillResources();
  renderCargo();
}

async function navFly() {
  var glyph = document.getElementById('navGlyph').value.trim();
  if (!glyph) { setFeedback('navFeedback', 'Вставьте глиф цели целиком.', 'warn'); return; }
  try {
    var res = await fetch('/api/glyphs/course', {
      method: 'POST',
      headers: { 'Content-Type': 'application/json', 'Authorization': 'Bearer ' + IZOTOPE.apiKey, 'Idempotency-Key': izoIdempotencyKey() },
      body: JSON.stringify({ glyph: glyph }),
    });
    var data = await res.json().catch(function() { return {}; });
    if (!res.ok) { setFeedback('navFeedback', data.error || ('Ошибка HTTP ' + res.status), 'err'); return; }
    setFeedback('navFeedback', 'Курс проложен! Корабль в полёте.', 'ok');
    await loadCockpit();
  } catch (err) {
    setFeedback('navFeedback', 'Нет связи: ' + err.message, 'err');
  }
}

async function navHeading() {
  var deg = parseInt(document.getElementById('navHeadingDeg').value, 10);
  var hrs = parseInt(document.getElementById('navHeadingHours').value, 10);
  if (isNaN(deg) || deg < 0 || deg > 359) { setFeedback('navFeedback', 'Введите угол от 0 до 359°.', 'warn'); return; }
  if (isNaN(hrs) || hrs < 1 || hrs > 720) { setFeedback('navFeedback', 'Введите часы от 1 до 720.', 'warn'); return; }
  try {
    var res = await fetch('/api/glyphs/heading', {
      method: 'POST',
      headers: { 'Content-Type': 'application/json', 'Authorization': 'Bearer ' + IZOTOPE.apiKey, 'Idempotency-Key': izoIdempotencyKey() },
      body: JSON.stringify({ headingDeg: deg, hours: hrs }),
    });
    var data = await res.json().catch(function() { return {}; });
    if (!res.ok) { setFeedback('navFeedback', data.error || ('Ошибка HTTP ' + res.status), 'err'); return; }
    setFeedback('navFeedback', 'Взят курс ' + deg + '° на ' + hrs + ' ч.', 'ok');
    await loadCockpit();
  } catch (err) {
    setFeedback('navFeedback', 'Нет связи: ' + err.message, 'err');
  }
}

async function setAntenna(mode) {
  try {
    var res = await fetch('/api/antenna/mode', {
      method: 'POST',
      headers: { 'Content-Type': 'application/json', 'Authorization': 'Bearer ' + IZOTOPE.apiKey, 'Idempotency-Key': izoIdempotencyKey() },
      body: JSON.stringify({ mode: mode }),
    });
    var data = await res.json().catch(function() { return {}; });
    if (!res.ok) { setFeedback('antennaFeedback', data.error || ('Ошибка HTTP ' + res.status), 'err'); return; }
    setFeedback('antennaFeedback', 'Режим «' + antennaLabel(mode) + '» задан. Перестройка 1 ход (до #' + data.offlineUntilTurn + ').', 'warn');
    await loadCockpit();
  } catch (err) {
    setFeedback('antennaFeedback', 'Нет связи: ' + err.message, 'err');
  }
}

async function scanSpace() {
  var list = document.getElementById('scannerList');
  if (!list || !IZOTOPE.apiKey) return;
  list.innerHTML = '<p class="empty-state">Сканирую...</p>';
  try {
    var res = await fetch('/api/scan', { headers: { 'Authorization': 'Bearer ' + IZOTOPE.apiKey } });
    var data = await res.json().catch(function() { return {}; });
    if (!res.ok) { setFeedback('antennaFeedback', data.error || 'Ошибка сканера', 'err'); return; }
    var range = document.getElementById('antennaRange');
    if (range) range.textContent = formatInt(data.radius) + ' ед.';
    if (!data.listening) {
      list.innerHTML = '<p class="empty-state">Контур не слушает. Нужны Приём/Радар и статус ONLINE.</p>';
      setFeedback('antennaFeedback', 'Радар не слушает (перестройка или неподходящий режим).', 'warn');
      return;
    }
    var contacts = data.contacts || [];
    if (contacts.length === 0) {
      list.innerHTML = '<p class="empty-state">В радиусе ' + formatInt(data.radius) + ' ед. контактов нет.</p>';
      setFeedback('antennaFeedback', 'Ближний скан: пусто.', 'info');
    } else {
      list.innerHTML = contacts.map(function(c) {
        var kind = c.kind === 'unknown' ? 'подставить цель' : c.kind;
        var iconId = c.entityId || 0;
        return '<div class="panel-row">' +
          iconImg(iconId, 16) + ' ' +
          glyphUnit(c.glyph, c.explored) +
          '<button type="button" onclick="useGlyph(this)" data-glyph="' + escapeHtml(c.glyph) + '">' + escapeHtml(kind) + '</button></div>';
      }).join('');
      setFeedback('antennaFeedback', 'Найдено контактов: ' + contacts.length + ' (новых открытий: ' + (data.newlyExplored || 0) + ').', 'ok');
    }
    await loadCockpit();
  } catch (err) {
    setFeedback('antennaFeedback', 'Нет связи: ' + err.message, 'err');
  }
}

async function sendScanPulse() {
  var a1 = parseInt(document.getElementById('beamStart').value, 10);
  var a2 = parseInt(document.getElementById('beamEnd').value, 10);
  if (isNaN(a1) || isNaN(a2)) { setFeedback('antennaFeedback', 'Задайте углы 0–360°.', 'warn'); return; }
  try {
    var res = await fetch('/api/scan/pulse', {
      method: 'POST',
      headers: { 'Content-Type': 'application/json', 'Authorization': 'Bearer ' + IZOTOPE.apiKey, 'Idempotency-Key': izoIdempotencyKey() },
      body: JSON.stringify({ angleStart: a1, angleEnd: a2 }),
    });
    var data = await res.json().catch(function() { return {}; });
    if (!res.ok) { setFeedback('antennaFeedback', data.error || ('Ошибка HTTP ' + res.status), 'err'); return; }
    setFeedback('antennaFeedback', 'Луч сканера запущен (' + a1 + '°–' + a2 + '°, дальность ' + formatInt(data.maxRadius) + ' ед., ' + data.speed + ' ед/ч). Эхо придёт в журнал.', 'ok');
    await loadCockpit();
  } catch (err) {
    setFeedback('antennaFeedback', 'Нет связи: ' + err.message, 'err');
  }
}

async function sendChatWave() {
  var a1 = parseInt(document.getElementById('beamStart').value, 10);
  var a2 = parseInt(document.getElementById('beamEnd').value, 10);
  var msg = (document.getElementById('chatMsg').value || '').trim();
  if (!msg) { setFeedback('antennaFeedback', 'Введите текст сообщения.', 'warn'); return; }
  try {
    var res = await fetch('/api/scan/chat', {
      method: 'POST',
      headers: { 'Content-Type': 'application/json', 'Authorization': 'Bearer ' + IZOTOPE.apiKey, 'Idempotency-Key': izoIdempotencyKey() },
      body: JSON.stringify({ angleStart: isNaN(a1) ? 0 : a1, angleEnd: isNaN(a2) ? 360 : a2, message: msg }),
    });
    var data = await res.json().catch(function() { return {}; });
    if (!res.ok) { setFeedback('antennaFeedback', data.error || ('Ошибка HTTP ' + res.status), 'err'); return; }
    document.getElementById('chatMsg').value = '';
    setFeedback('antennaFeedback', 'Сообщение отправлено волной (' + formatInt(data.maxRadius) + ' ед., ' + data.speed + ' ед/ч).', 'ok');
    await loadCockpit();
  } catch (err) {
    setFeedback('antennaFeedback', 'Нет связи: ' + err.message, 'err');
  }
}

function useGlyph(button) {
  var field = document.getElementById('navGlyph');
  if (!field) return;
  field.value = button.getAttribute('data-glyph') || '';
  setFeedback('navFeedback', 'Глиф цели подставлен. Нажмите «Лететь».', 'info');
}

// Автообновление мостика при возврате на вкладку (например, после прокладки курса на /map.html)
window.addEventListener('focus', function() {
  if (IZOTOPE.apiKey) loadCockpit();
});
document.addEventListener('visibilitychange', function() {
  if (!document.hidden && IZOTOPE.apiKey) loadCockpit();
});
