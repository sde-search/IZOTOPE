// IZOTOPE — панель выбранного объекта на карте (/map.html).
// Вкладки: обзор (/api/world/entity/{id}), ИИ (iframe /ai.html?...&embed=1),
// добыча (/api/mechanics/mining/status|settings) и трюм-топливо
// (/api/ship/cargo|fuel?entityId=). Доступ к настройкам — только для своих объектов.

var ObjectPanel = {
  entityId: '',
  tab: 'overview',
  ownedObjects: []
};

function opEscape(value) {
  return String(value === null || value === undefined ? '' : value).replace(/[&<>"']/g, function (c) {
    return ({ '&': '&amp;', '<': '&lt;', '>': '&gt;', '"': '&quot;', "'": '&#39;' })[c];
  });
}

function opGlyphHtml(glyph) {
  if (!glyph) return '—';
  if (typeof glyphUnit === 'function') return glyphUnit(glyph);
  return '<span class="glyph-unit"><span class="glyph-badge">' + opEscape(glyph) + '</span></span>';
}

function opFmtBig(value) {
  return value === null || value === undefined ? '' : String(value).trim();
}

function opFormatMilli(value) {
  var raw = String(value === null || value === undefined ? '0' : value).trim();
  if (!/^-?\d+$/.test(raw)) return raw || '0';
  var negative = raw.charAt(0) === '-';
  if (negative) raw = raw.slice(1);
  while (raw.length < 4) raw = '0' + raw;
  var whole = raw.slice(0, raw.length - 3);
  var frac = raw.slice(-3);
  return (negative ? '-' : '') + whole + '.' + frac;
}

function opState() {
  return (typeof window !== 'undefined' && window.state) ? window.state : {};
}

function objectPanelIsOwned(entityId) {
  var st = opState();
  var map = (st && st.ownedMap) ? st.ownedMap : {};
  var key = String(entityId === null || entityId === undefined ? '' : entityId);
  if (map[key]) return true;
  // Список ещё не загрузился или упал: не блокируем вкладки, сервер проверит доступ.
  if (st && st.ownedLoaded) return false;
  return !!(st && st.ship);
}

function opApiKey() {
  var st = opState();
  if (st && st.apiKey) return String(st.apiKey);
  try {
    return window.localStorage.getItem('izo_api_key') || '';
  } catch (err) {
    return '';
  }
}

function opErrorText(status, data, fallback) {
  var error = data && data.error ? String(data.error) : '';
  if (status === 401) return 'Ключ не принят (401).' + (error ? ' ' + error : '');
  if (status === 403) return 'Доступ запрещён (403).' + (error ? ' ' + error : '');
  if (error) return error;
  return (fallback || 'Ошибка запроса.') + (status ? ' (HTTP ' + status + ')' : '');
}

function opReasonText(code) {
  var names = {
    disabled: 'добыча выключена',
    not_covered: 'нет покрытия',
    zero_rate: 'ставка 0',
    no_target: 'нет цели',
    out_of_range: 'вне радиуса',
    zero_distance_factor: 'нулевой фактор дистанции',
    no_substance: 'вещество не выбрано',
    target_no_substance: 'в цели нет вещества',
    cargo_full: 'трюм полон',
    no_destination: 'нет назначения'
  };
  var raw = String(code === null || code === undefined ? '' : code);
  var label = names[raw];
  return label ? (label + ' (' + raw + ')') : raw;
}

async function opGetJson(url, auth) {
  var headers = {};
  if (auth) {
    var key = opApiKey();
    if (key) headers.Authorization = 'Bearer ' + key;
  }
  var res;
  try {
    res = await fetch(url, Object.keys(headers).length ? { headers: headers } : {});
  } catch (err) {
    return { error: 'Нет связи: ' + (err && err.message ? err.message : err) };
  }
  var data = null;
  try { data = await res.json(); } catch (e) { data = null; }
  if (!res.ok) {
    return { status: res.status, error: opErrorText(res.status, data, 'Ошибка запроса.') };
  }
  return { data: data || {} };
}

function openObjectPanel(entityId) {
  var id = String(entityId === null || entityId === undefined ? '' : entityId).trim();
  if (!id) return;
  ObjectPanel.entityId = id;
  var panel = document.getElementById('objectPanel');
  if (!panel) return;
  panel.style.display = 'flex';
  panel.setAttribute('aria-hidden', 'false');

  var st = opState();
  var title = document.getElementById('objectPanelTitle');
  if (title) {
    var info = (st && st.ownedMap) ? st.ownedMap[id] : null;
    var name = info ? (info.name || info.displayName || '') : '';
    if (!name && st && st.selected && String(st.selected[0]) === id) name = st.selected[2] || '';
    if (!name) name = 'Объект #' + id;
    title.textContent = name;
  }

  var select = document.getElementById('myObjectsSelect');
  if (select) {
    for (var i = 0; i < select.options.length; i++) {
      if (select.options[i].value === id) { select.value = id; break; }
    }
  }

  objectPanelSelectTab('overview');
}

function closeObjectPanel() {
  var panel = document.getElementById('objectPanel');
  if (!panel) return;
  panel.style.display = 'none';
  panel.setAttribute('aria-hidden', 'true');
}

function objectPanelSelectTab(tab) {
  var name = String(tab || 'overview');
  ObjectPanel.tab = name;
  var buttons = document.querySelectorAll('[data-obj-tab]');
  for (var i = 0; i < buttons.length; i++) {
    var active = buttons[i].getAttribute('data-obj-tab') === name;
    if (active) buttons[i].classList.add('active');
    else buttons[i].classList.remove('active');
  }
  var body = document.getElementById('objectPanelBody');
  if (!body) return;
  if (name === 'ai') renderObjectAi(body);
  else if (name === 'mining') renderObjectMining(body);
  else if (name === 'cargo') renderObjectCargo(body);
  else renderObjectOverview(body);
}

async function renderObjectOverview(body) {
  var id = ObjectPanel.entityId;
  if (!id) return;
  body.innerHTML = '<div class="object-panel-hint">Загрузка обзора...</div>';
  var res;
  try {
    res = await fetch('/api/world/entity/' + encodeURIComponent(id));
  } catch (err) {
    if (ObjectPanel.entityId === id && ObjectPanel.tab === 'overview') {
      body.innerHTML = '<div class="object-panel-msg err">Нет связи с сервером.</div>';
    }
    return;
  }
  var data = null;
  try { data = await res.json(); } catch (e) { data = null; }
  if (ObjectPanel.entityId !== id || ObjectPanel.tab !== 'overview') return;
  if (!res.ok) {
    var error = (data && data.error) ? String(data.error) : ('Объект не найден (HTTP ' + res.status + ').');
    body.innerHTML = '<div class="object-panel-msg err">' + opEscape(error) + '</div>';
    return;
  }

  var d = data || {};
  var rows = [];
  rows.push('<div class="object-panel-row"><span class="object-panel-k">Имя:</span> ' + opEscape(d.name || '—') + '</div>');
  rows.push('<div class="object-panel-row"><span class="object-panel-k">Тип:</span> ' + opEscape(d.templateName || '—') + '</div>');
  rows.push('<div class="object-panel-row"><span class="object-panel-k">ID:</span> ' +
    opEscape(d.id !== undefined && d.id !== null ? d.id : id) + '</div>');
  rows.push('<div class="object-panel-row"><span class="object-panel-k">Сектор:</span> ' +
    opGlyphHtml(d.glyph) + '</div>');
  rows.push('<div class="object-panel-row"><span class="object-panel-k">Масса:</span> ' +
    opEscape(opFmtBig(d.totalMass) || '0') + ' квант</div>');
  rows.push('<div class="object-panel-row"><span class="object-panel-k">Чертёж:</span> ' +
    opEscape(d.blueprintId || '—') + '</div>');
  var props = Array.isArray(d.properties) ? d.properties : [];
  rows.push('<div class="object-panel-row"><span class="object-panel-k">Свойства:</span> ' +
    (props.length ? opEscape(props.join(', ')) : 'нет') + '</div>');

  var comp = Array.isArray(d.composition) ? d.composition : [];
  var compHtml;
  if (!comp.length) {
    compHtml = '<div class="object-panel-hint">Состав не заполнен.</div>';
  } else {
    compHtml = '<ul class="object-panel-list">' + comp.map(function (line) {
      line = line || {};
      return '<li class="object-panel-item"><span class="composition-name">' +
        opEscape(line.name || ('#' + line.ledgerId)) + '</span>' +
        '<span class="composition-amount">' + opEscape(opFmtBig(line.amount)) + '</span></li>';
    }).join('') + '</ul>';
  }

  body.innerHTML = '<div class="object-panel-grid">' + rows.join('') + '</div>' +
    '<div class="object-panel-title">Состав</div>' + compHtml;
}

function renderObjectAi(body) {
  var id = ObjectPanel.entityId;
  if (!objectPanelIsOwned(id)) {
    body.innerHTML = '<div class="object-panel-msg warn">Объект не ваш: настройки ИИ недоступны.</div>';
    return;
  }
  var src = '/ai.html?entityId=' + encodeURIComponent(id) + '&embed=1';
  body.innerHTML = '<iframe class="object-panel-frame" src="' + opEscape(src) + '" title="ИИ объекта"></iframe>';
}

function opChannelHtml(c) {
  c = c || {};
  var key = c.key || ('mining.t' + (c.tier !== undefined && c.tier !== null ? c.tier : ''));
  var parts = [];
  parts.push('<div class="object-panel-row"><span class="object-panel-k">Канал:</span> ' + opEscape(key) + '</div>');
  parts.push('<div class="object-panel-row"><span class="object-panel-k">Покрытие:</span> ' +
    (c.covered ? 'есть' : 'нет') + ', КПД ' + opEscape(c.efficiencyPermille) + '‰</div>');
  parts.push('<div class="object-panel-row"><span class="object-panel-k">Радиус:</span> ' +
    opEscape(c.radiusDays) + ' дн. (' + opEscape(c.radiusUnits) + ' ед.)</div>');

  var allowed = Array.isArray(c.allowedSubstances) ? c.allowedSubstances : [];
  var selectedValue = (c.selectedSubstance === null || c.selectedSubstance === undefined)
    ? '' : String(c.selectedSubstance);
  var options = '<option value="">— не выбрано —</option>' + allowed.map(function (s) {
    s = s || {};
    var id = (s.ledgerId === null || s.ledgerId === undefined) ? '' : String(s.ledgerId);
    var name = s.name ? String(s.name) : ('#' + id);
    return '<option value="' + opEscape(id) + '"' +
      (id !== '' && id === selectedValue ? ' selected' : '') + '>' +
      opEscape(id + ' · ' + name) + '</option>';
  }).join('');
  parts.push('<div class="object-panel-row"><span class="object-panel-k">Вещество:</span> ' +
    '<select class="mining-substance-select" data-mining-key="' + opEscape(key) +
    '" data-selected="' + opEscape(selectedValue) + '">' + options + '</select></div>');

  parts.push('<div class="object-panel-row"><span class="object-panel-k">Ставка (номинал):</span> ' +
    opEscape(c.nominalRatePerHour) + ' квант/ч</div>');
  var effMilli = (c.effectiveRateMilliPerHour !== undefined && c.effectiveRateMilliPerHour !== null)
    ? c.effectiveRateMilliPerHour : '0';
  parts.push('<div class="object-panel-row"><span class="object-panel-k">Ставка (сейчас):</span> ' +
    opEscape(opFormatMilli(effMilli)) + ' квант/ч</div>');
  var prog = c.progress || {};
  parts.push('<div class="object-panel-row"><span class="object-panel-k">Прогресс:</span> ' +
    opEscape(prog.permille !== undefined && prog.permille !== null ? prog.permille : 0) + '‰</div>');

  var t = c.target;
  if (t) {
    parts.push('<div class="object-panel-row"><span class="object-panel-k">Цель:</span> ' +
      opEscape(t.name || t.displayName || ('#' + (t.id !== undefined ? t.id : ''))) + ' (' +
      opEscape(t.templateName || '—') + ')' +
      (t.glyph ? ' · ' + opGlyphHtml(t.glyph) : '') + '</div>');
    parts.push('<div class="object-panel-row"><span class="object-panel-k">Дистанция:</span> ' +
      opEscape(t.distanceUnits) + ' ед., фактор ' + opEscape(t.distanceFactorPermille) + '‰, ' +
      (t.inRange ? 'в радиусе' : 'вне радиуса') + '</div>');
  } else {
    parts.push('<div class="object-panel-row"><span class="object-panel-k">Цель:</span> нет цели</div>');
  }

  var d = c.destination;
  if (d) {
    var kinds = { own_cargo: 'свой трюм', owner_ship_account: 'счёт корабля владельца', none: 'нет' };
    var kind = kinds[d.kind] ? kinds[d.kind] : opEscape(d.kind || '—');
    var dest = kind;
    if (d.kind !== 'none') {
      dest += d.limited
        ? (', свободно ' + opEscape(opFmtBig(d.free)) + ' / ' + opEscape(opFmtBig(d.capacity)))
        : ' (без лимита ёмкости)';
    }
    parts.push('<div class="object-panel-row"><span class="object-panel-k">Назначение:</span> ' + dest + '</div>');
  }

  var reasons = Array.isArray(c.blockedReasons) ? c.blockedReasons : [];
  if (reasons.length) {
    parts.push('<div class="object-panel-row"><span class="object-panel-k">Причины:</span> ' +
      opEscape(reasons.map(opReasonText).join(', ')) + '</div>');
  }
  return '<div class="object-panel-channel" data-mining-channel="' + opEscape(key) + '">' +
    parts.join('') + '</div>';
}

async function renderObjectMining(body) {
  var id = ObjectPanel.entityId;
  if (!id) return;
  if (!objectPanelIsOwned(id)) {
    body.innerHTML = '<div class="object-panel-msg warn">Объект не ваш: настройки добычи недоступны.</div>';
    return;
  }
  body.innerHTML = '<div id="objectPanelMsg" class="object-panel-msg"></div>' +
    '<div class="object-panel-hint">Загрузка добычи...</div>';
  var answer = await opGetJson('/api/mechanics/mining/status?entityId=' + encodeURIComponent(id), true);
  if (ObjectPanel.entityId !== id || ObjectPanel.tab !== 'mining') return;
  if (answer.error) {
    body.innerHTML = '<div id="objectPanelMsg" class="object-panel-msg err">' + opEscape(answer.error) + '</div>';
    return;
  }

  var channels = Array.isArray(answer.data.channels) ? answer.data.channels : [];
  var enabled = channels.length > 0 && channels.every(function (c) { return !c || c.enabled !== false; });

  var html = '<div id="objectPanelMsg" class="object-panel-msg"></div>';
  html += '<label class="object-panel-toggle"><input type="checkbox" id="miningEnabledToggle"' +
    (enabled ? ' checked' : '') + (channels.length ? '' : ' disabled') + '> Добыча включена</label>';
  if (!channels.length) {
    html += '<div class="object-panel-hint">Нет свойств добычи.</div>';
  } else {
    html += channels.map(opChannelHtml).join('');
  }
  body.innerHTML = html;

  var toggle = document.getElementById('miningEnabledToggle');
  if (toggle) {
    toggle.addEventListener('change', function () {
      var next = !!toggle.checked;
      objectPanelSetMining(next, !next);
    });
  }
  var selects = document.querySelectorAll('.mining-substance-select');
  for (var i = 0; i < selects.length; i++) {
    (function (sel) {
      var previous = sel.getAttribute('data-selected') || '';
      sel.addEventListener('change', function () {
        objectPanelSetMiningSubstance(sel, previous || null);
      });
    })(selects[i]);
  }
}

function opMiningSettingError(msg, text, previous, enabled) {
  if (msg) {
    msg.className = 'object-panel-msg err';
    msg.textContent = text;
  }
  var chk = document.getElementById('miningEnabledToggle');
  if (chk) chk.checked = typeof previous === 'boolean' ? previous : !enabled;
}

async function objectPanelPutMining(payload, fallbackText, onError) {
  var id = ObjectPanel.entityId;
  if (!id) return;
  var msg = document.getElementById('objectPanelMsg');
  var key = opApiKey();
  if (!key) {
    onError(msg, 'Нужен API-ключ.');
    return;
  }
  var idem = '';
  try {
    idem = (typeof izoIdempotencyKey === 'function') ? izoIdempotencyKey() : '';
  } catch (err) {
    idem = '';
  }

  var body = Object.assign({ entityId: String(id) }, payload);
  var res;
  try {
    res = await fetch('/api/mechanics/mining/settings', {
      method: 'PUT',
      headers: {
        Authorization: 'Bearer ' + key,
        'Content-Type': 'application/json',
        'Idempotency-Key': idem
      },
      body: JSON.stringify(body)
    });
  } catch (err) {
    onError(msg, 'Нет связи: ' + (err && err.message ? err.message : err));
    return;
  }
  var data = null;
  try { data = await res.json(); } catch (e) { data = null; }
  if (!res.ok) {
    onError(msg, opErrorText(res.status, data, fallbackText));
    return;
  }
  if (ObjectPanel.tab === 'mining' && ObjectPanel.entityId === id) {
    objectPanelSelectTab('mining');
  }
}

async function objectPanelSetMining(enabled, previous) {
  await objectPanelPutMining(
    { enabled: !!enabled },
    'Не удалось изменить настройку добычи.',
    function (msg, text) { opMiningSettingError(msg, text, previous, enabled); });
}

async function objectPanelSetMiningSubstance(select, previous) {
  var value = select ? String(select.value || '') : '';
  var substance = value === '' ? null : Number(value);
  if (value !== '' && (!isFinite(substance) || substance <= 0)) return;
  var miningKey = select ? String(select.getAttribute('data-mining-key') || '') : '';
  await objectPanelPutMining(
    { substance: substance, key: miningKey },
    'Не удалось сохранить вещество добычи.',
    function (msg, text) {
      if (msg) {
        msg.className = 'object-panel-msg err';
        msg.textContent = text;
      }
      if (select) select.value = previous === null || previous === undefined ? '' : String(previous);
    });
}

async function renderObjectCargo(body) {
  var id = ObjectPanel.entityId;
  if (!id) return;
  if (!objectPanelIsOwned(id)) {
    body.innerHTML = '<div class="object-panel-msg warn">Объект не ваш: трюм и топливо недоступны.</div>';
    return;
  }
  body.innerHTML = '<div class="object-panel-hint">Загрузка трюма и топлива...</div>';
  var answers = await Promise.all([
    opGetJson('/api/ship/cargo?entityId=' + encodeURIComponent(id), true),
    opGetJson('/api/ship/fuel?entityId=' + encodeURIComponent(id), true)
  ]);
  if (ObjectPanel.entityId !== id || ObjectPanel.tab !== 'cargo') return;
  var cargo = answers[0] || {};
  var fuel = answers[1] || {};
  var html = '<div class="object-panel-title">Трюм</div>';
  if (cargo.error) {
    html += '<div class="object-panel-msg err">' + opEscape(cargo.error) + '</div>';
  } else {
    var cd = cargo.data || {};
    html += '<div class="object-panel-row"><span class="object-panel-k">Занято:</span> ' +
      opEscape(opFmtBig(cd.used) || '0') + ' / ' + opEscape(opFmtBig(cd.capacity) || '0') + ' квант' +
      (cd.overCapacity ? ' — переполнен' : '') + '</div>';
    var lines = Array.isArray(cd.lines) ? cd.lines : [];
    if (!lines.length) {
      html += '<div class="object-panel-hint">Трюм пуст.</div>';
    } else {
      html += '<ul class="object-panel-list">' + lines.map(function (line) {
        line = line || {};
        return '<li class="object-panel-item"><span class="composition-name">' +
          opEscape(line.name || ('#' + line.ledgerId)) + '</span>' +
          '<span class="composition-amount">' + opEscape(opFmtBig(line.amount)) + '</span></li>';
      }).join('') + '</ul>';
    }
  }
  html += '<div class="object-panel-title">Топливо</div>';
  if (fuel.error) {
    html += '<div class="object-panel-msg err">' + opEscape(fuel.error) + '</div>';
  } else {
    var fd = fuel.data || {};
    html += '<div class="object-panel-row"><span class="object-panel-k">Протий:</span> ' +
      opEscape(opFmtBig(fd.protium) || '0') + ' / ' + opEscape(opFmtBig(fd.tankCapacity) || '0') + '</div>';
      // Issue #19: панель показывает только fill; установленный Protium 101 в ответе /api/ship/fuel не отображается.
    html += '<div class="object-panel-row"><span class="object-panel-k">Шлак:</span> ' +
      opEscape(opFmtBig(fd.slag) || '0') + '</div>';
    html += '<div class="object-panel-row"><span class="object-panel-k">Расход:</span> ' +
      opEscape(opFmtBig(fd.burnPerHour) || '0') + ' / ч</div>';
    html += '<div class="object-panel-row"><span class="object-panel-k">Сбор:</span> ' +
      opEscape(opFmtBig(fd.harvestPerHour) || '0') + ' / ч</div>';
    html += '<div class="object-panel-row"><span class="object-panel-k">В пути:</span> ' +
      (fd.inTransit ? 'да' : 'нет') + '</div>';
  }
  body.innerHTML = html;
}

function initObjectPanelListeners() {
  var closeBtn = document.getElementById('objectPanelClose');
  if (closeBtn) closeBtn.addEventListener('click', closeObjectPanel);

  document.querySelectorAll('[data-obj-tab]').forEach(function (btn) {
    btn.addEventListener('click', function () {
      objectPanelSelectTab(btn.getAttribute('data-obj-tab'));
    });
  });

  var openBtn = document.getElementById('objectPanelBtn');
  if (openBtn) {
    openBtn.addEventListener('click', function () {
      var st = opState();
      if (st && st.selected) openObjectPanel(st.selected[0]);
    });
  }

  var select = document.getElementById('myObjectsSelect');
  if (select) {
    select.addEventListener('change', function () {
      if (select.value) openObjectPanel(select.value);
    });
  }

  document.addEventListener('keydown', function (e) {
    if (!e || e.key !== 'Escape') return;
    var panel = document.getElementById('objectPanel');
    if (panel && panel.style.display !== 'none') closeObjectPanel();
  });
}

initObjectPanelListeners();
