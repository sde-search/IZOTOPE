
var state = { shipId: '', blueprints: [], plan: null };

function initBuildButton() {
  var slot = byId('buildButtonSlot');
  if (!slot) return;
  slot.innerHTML = uiButton({
    id: 'buildButton',
    action: 'buildOrder',
    icon: 'build',
    label: 'Построить',
    primary: true,
    disabled: true
  });
}

initBuildButton();

function byId(id) { return document.getElementById(id); }

function escapeHtml(value) {
  return String(value).replace(/[&<>"']/g, function (ch) {
    return ({ '&': '&amp;', '<': '&lt;', '>': '&gt;', '"': '&quot;', "'": '&#39;' })[ch];
  });
}

function apiKey() {
  try { return window.localStorage.getItem('izo_api_key') || ''; } catch (error) { return ''; }
}

function authHeaders(extra) {
  var headers = Object.assign({ Authorization: 'Bearer ' + apiKey() }, extra || {});
  return headers;
}

function setMessage(text, isError) {
  var box = byId('message');
  box.textContent = text || '';
  box.className = isError ? 'error' : '';
}

async function api(path, options) {
  var res = await fetch(path, options || {});
  var data = null;
  try { data = await res.json(); } catch (error) { data = null; }
  return { ok: res.ok, status: res.status, data: data || {} };
}

function blueprintName(blueprint) {
  return blueprint.displayName || blueprint.name || blueprint.blueprintId;
}

async function load() {
  if (!apiKey()) {
    byId('keyMissing').hidden = false;
    return;
  }

  byId('app').hidden = false;
  byId('statusPanel').hidden = false;

  var me = await api('/api/auth/me', { headers: authHeaders() });
  if (!me.ok) {
    setMessage('Ключ не принят. Войдите на мостике.', true);
    return;
  }

  state.shipId = String(me.data.shipEntityId || '');
  await loadBlueprints();
  await loadStatus();
}

async function loadBlueprints() {
  var res = await api('/api/blueprints', { headers: authHeaders() });
  if (!res.ok) {
    setMessage((res.data && res.data.error) || 'Не удалось загрузить чертежи.', true);
    return;
  }

  state.blueprints = (res.data || []).filter(function (blueprint) {
    return blueprint.category === 'Ship' || blueprint.category === 'Base';
  });

  var select = byId('blueprintSelect');
  select.innerHTML = state.blueprints.map(function (blueprint) {
    return '<option value="' + escapeHtml(blueprint.blueprintId) + '">' +
      escapeHtml(blueprintName(blueprint)) + ' · ' + escapeHtml(blueprint.category) +
      '</option>';
  }).join('');

  if (!state.blueprints.length) {
    setMessage('Нет чертежей Ship или Base.', true);
    return;
  }

  select.onchange = loadPlan;
  await loadPlan();
}

async function loadPlan() {
  var blueprintId = byId('blueprintSelect').value;
  if (!blueprintId) return;

  var url = '/api/mechanics/construction/plan?entityId=' + encodeURIComponent(state.shipId) +
    '&blueprintId=' + encodeURIComponent(blueprintId);
  var res = await api(url, { headers: authHeaders() });
  if (!res.ok) {
    state.plan = null;
    byId('planRows').innerHTML = '';
    byId('planSummary').textContent = '';
    byId('planReasons').textContent = '';
    byId('buildButton').disabled = true;
    setMessage((res.data && res.data.error) || 'План не получен.', true);
    return;
  }

  state.plan = res.data;
  setMessage('');
  renderPlan(res.data);
}

function renderPlan(plan) {
  byId('planRows').innerHTML = (plan.required || []).map(function (item) {
    return '<tr>' +
      '<td>' + escapeHtml(item.name) + '</td>' +
      '<td class="num">' + escapeHtml(item.minMass) + '</td>' +
      '<td class="num">' + escapeHtml(item.available) + '</td>' +
      '<td class="' + (item.enough ? 'ok' : 'bad') + '">' + (item.enough ? 'да' : 'нет') + '</td>' +
      '<td><input class="amount" data-ledger="' + escapeHtml(item.ledgerId) +
        '" type="number" min="' + escapeHtml(item.minMass) + '" value="' + escapeHtml(item.minMass) + '"></td>' +
      '</tr>';
  }).join('');

  byId('planReasons').innerHTML = (plan.reasons || []).map(function (reason) {
    return '<div>' + escapeHtml(reason) + '</div>';
  }).join('');

  byId('buildButton').disabled = !plan.canBuild;
  byId('planRows').querySelectorAll('input.amount').forEach(function (input) {
    input.addEventListener('input', updateTotals);
  });
  updateTotals();
}

function components() {
  var result = {};
  byId('planRows').querySelectorAll('input.amount').forEach(function (input) {
    result[input.dataset.ledger] = String(input.value || '').trim();
  });
  return result;
}

function updateTotals() {
  if (!state.plan) return;
  var total = 0n;
  var valid = true;
  byId('planRows').querySelectorAll('input.amount').forEach(function (input) {
    var raw = String(input.value || '').trim();
    if (!/^[0-9]+$/.test(raw) || BigInt(raw) <= 0n) {
      valid = false;
      return;
    }
    total += BigInt(raw);
  });

  var rate = Number(state.plan.rate || 0);
  var ticks = valid && rate > 0 ? Number((total + BigInt(rate) - 1n) / BigInt(rate)) : 0;
  byId('planSummary').textContent =
    'масса: ' + total.toString() + ' квант' +
    ' · тиков: ' + ticks +
    ' · скорость: ' + state.plan.rate + ' квант/тик' +
    ' · радиус: ' + state.plan.radius + ' ед.' +
    ' · очередь: ' + state.plan.queue.used + '/' + state.plan.queue.max +
    ' · ' + state.plan.tickUnit;
  return { total: total, ticks: ticks, valid: valid };
}

async function buildOrder() {
  if (!state.plan) return;
  var payload = components();
  var actual = updateTotals();
  if (!actual.valid) {
    setMessage('Количество: положительное целое.', true);
    return;
  }

  for (var i = 0; i < state.plan.required.length; i++) {
    var item = state.plan.required[i];
    var value = payload[String(item.ledgerId)];
    if (!/^[0-9]+$/.test(value || '') || BigInt(value) < BigInt(item.minMass)) {
      setMessage('Не хватает вещества ' + item.name + ': нужно минимум ' + item.minMass + '.', true);
      return;
    }
  }

  var res = await api('/api/mechanics/construction/execute', {
    method: 'POST',
    headers: authHeaders({
      'Content-Type': 'application/json',
      'Idempotency-Key': izoIdempotencyKey()
    }),
    body: JSON.stringify({
      entityId: state.shipId,
      fields: { blueprintId: state.plan.blueprintId, components: payload }
    })
  });

  if (!res.ok) {
    setMessage((res.data && res.data.error) || 'Не удалось построить.', true);
    return;
  }

  setMessage('Заказ принят.');
  await loadPlan();
  await loadStatus();
}

async function loadStatus() {
  var res = await api(
    '/api/mechanics/construction/status?entityId=' + encodeURIComponent(state.shipId),
    { headers: authHeaders() });
  if (!res.ok) {
    byId('statusBox').textContent = (res.data && res.data.error) || 'Статус недоступен.';
    constructionCountdowns = {};
    stopConstructionCountdownTimer();
    return;
  }

  var data = res.data || {};
  var orders = data.orders || [];
  var unitSeconds = data.tickUnit === 'day' ? 86400 : 3600;
  var now = Date.now();
  constructionCountdowns = {};
  var entries = orders.map(function (order) {
    var ticks = parseRemainingTicks(order.remainingTicks);
    var seconds = null;
    if (ticks !== null) {
      seconds = ticks * unitSeconds;
      if (!isFinite(seconds) || seconds < 0) seconds = 0;
      if (seconds > Number.MAX_SAFE_INTEGER) seconds = Number.MAX_SAFE_INTEGER;
      constructionCountdowns[String(order.id)] = now + seconds * 1000;
    }
    return { order: order, ticks: ticks, seconds: seconds };
  });
  var hasCountdown = entries.some(function (entry) { return entry.ticks !== null; });

  byId('statusBox').innerHTML = entries.length
    ? entries.map(function (entry) {
        var order = entry.order;
        var countdownText = entry.ticks === null ? '—' : formatDuration(entry.seconds);
        return '<div class="order">' +
          '<div class="name">' + escapeHtml(order.name) + ' · ' + escapeHtml(order.id) + '</div>' +
          '<div class="meta">прогресс ' + escapeHtml(order.progress) + ' / ' +
          escapeHtml(order.totalMass) + ' · осталось ' + escapeHtml(order.remainingMass) +
          (order.targetEntityId ? ' · площадка ' + escapeHtml(order.targetEntityId) : '') +
          '</div>' +
          '<div class="order-countdown" data-order-id="' + escapeHtml(order.id) + '">до окончания: ' +
          escapeHtml(countdownText) + '</div>' +
          '</div>';
      }).join('')
    : '<div class="note">Очередь пуста.</div>';

  if (hasCountdown) {
    startConstructionCountdownTimer();
  } else {
    stopConstructionCountdownTimer();
  }
}

// Пустая строка/нет данных — таймера нет (null); прочее число ≥ 0, с клампом.
function parseRemainingTicks(raw) {
  if (raw === null || raw === undefined) return null;
  if (typeof raw === 'string' && raw.trim() === '') return null;
  var value = Number(raw);
  if (!isFinite(value) || value < 0) value = 0;
  value = Math.floor(value);
  if (value > Number.MAX_SAFE_INTEGER) value = Number.MAX_SAFE_INTEGER;
  return value;
}

var constructionCountdowns = {};
var constructionCountdownTimer = null;

function updateConstructionCountdowns() {
  var now = Date.now();
  document.querySelectorAll('.order-countdown').forEach(function (el) {
    var id = el.getAttribute('data-order-id');
    if (id === null || constructionCountdowns[id] === undefined) return;
    var left = Math.ceil((constructionCountdowns[id] - now) / 1000);
    if (!isFinite(left) || left < 0) left = 0;
    el.textContent = 'до окончания: ' + formatDuration(left);
  });
}

function startConstructionCountdownTimer() {
  if (constructionCountdownTimer === null) {
    constructionCountdownTimer = window.setInterval(updateConstructionCountdowns, 1000);
  }
}

function stopConstructionCountdownTimer() {
  if (constructionCountdownTimer !== null) {
    window.clearInterval(constructionCountdownTimer);
    constructionCountdownTimer = null;
  }
}

load();
