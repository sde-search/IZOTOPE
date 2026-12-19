/**
 * IZOTOPE — блок «Производство» на мостике корабля (механика craft.t1/t2/t3).
 * 1 станок = 1 производство: без очереди и отмены.
 */

var CRAFT = {
  blueprints: [],
  plan: null,
  status: null,
  shipId: '',
  message: '',
  messageKind: 'info',
  submitting: false,
  countdown: null,
};

var craftRefreshToken = 0;
var craftCountdownTimer = null;

function craftApiKey() {
  try {
    if (window.IZOTOPE && window.IZOTOPE.apiKey) return window.IZOTOPE.apiKey;
    return window.localStorage.getItem('izo_api_key') || '';
  } catch (error) {
    return '';
  }
}

function craftStr(value, fallback) {
  if (value === null || value === undefined) return fallback === undefined ? '' : fallback;
  return String(value);
}

function craftAuthHeaders(extra) {
  var headers = { Authorization: 'Bearer ' + craftApiKey() };
  if (extra) {
    for (var key in extra) {
      if (Object.prototype.hasOwnProperty.call(extra, key)) headers[key] = extra[key];
    }
  }
  return headers;
}

async function craftApi(path, options) {
  var res = await fetch(path, options || {});
  var data = null;
  try { data = await res.json(); } catch (error) { data = null; }
  return { ok: res.ok, status: res.status, data: data || {} };
}

function setCraftMessage(text, kind) {
  CRAFT.message = text || '';
  CRAFT.messageKind = kind || 'info';
  var box = document.getElementById('craftMessage');
  if (!box) return;
  if (!craftApiKey()) {
    box.textContent = 'Войдите на мостике, чтобы управлять производством.';
    box.className = 'action-feedback info';
    return;
  }
  box.textContent = CRAFT.message;
  box.className = 'action-feedback ' + CRAFT.messageKind;
}

function syncCraftSelect(disabled) {
  var select = document.getElementById('craftBlueprintSelect');
  if (!select) return;
  var signature = CRAFT.blueprints.map(function (blueprint) {
    return craftStr(blueprint.blueprintId) + '|' + craftStr(blueprint.name) + '|' + craftStr(blueprint.category);
  }).join('\n');
  if (select.dataset.craftSignature !== signature) {
    var previous = select.value;
    select.innerHTML = CRAFT.blueprints.map(function (blueprint) {
      return '<option value="' + escapeHtml(craftStr(blueprint.blueprintId)) + '">' +
        escapeHtml(craftStr(blueprint.name, blueprint.blueprintId)) +
        (blueprint.category ? ' · ' + escapeHtml(craftStr(blueprint.category)) : '') +
        '</option>';
    }).join('');
    select.dataset.craftSignature = signature;
    var keepPrevious = CRAFT.blueprints.some(function (blueprint) {
      return craftStr(blueprint.blueprintId) === previous;
    });
    if (keepPrevious) select.value = previous;
  }
  select.disabled = !!disabled || CRAFT.blueprints.length === 0;
}

function renderCraft() {
  var panel = document.getElementById('craftPanel');
  if (!panel) return;
  var select = document.getElementById('craftBlueprintSelect');
  var rows = document.getElementById('craftRows');
  var reasonsBox = document.getElementById('craftReasons');
  var fuelBox = document.getElementById('craftFuel');
  var statusBox = document.getElementById('craftStatus');
  var button = document.getElementById('craftButton');
  var messageBox = document.getElementById('craftMessage');
  if (!select || !rows || !reasonsBox || !fuelBox || !statusBox || !button || !messageBox) return;

  var hasKey = !!craftApiKey();
  if (!hasKey) {
    CRAFT.blueprints = [];
    CRAFT.plan = null;
    CRAFT.status = null;
  }

  var plan = CRAFT.plan;
  var order = CRAFT.status && CRAFT.status.order ? CRAFT.status.order : null;
  var busy = !!order || !!(plan && plan.busy) || !!CRAFT.submitting;

  syncCraftSelect(!hasKey || busy);

  if (!plan || !plan.required) {
    rows.innerHTML = '';
  } else {
    rows.innerHTML = plan.required.map(function (item) {
      return '<tr>' +
        '<td>' + escapeHtml(craftStr(item.name)) + '</td>' +
        '<td class="num">' + escapeHtml(craftStr(item.need, '0')) + '</td>' +
        '<td class="num">' + escapeHtml(craftStr(item.available, '0')) + '</td>' +
        '<td class="' + (item.enough ? 'ok' : 'bad') + '">' + (item.enough ? 'да' : 'нет') + '</td>' +
        '</tr>';
    }).join('');
  }

  if (plan && plan.reasons && plan.reasons.length) {
    reasonsBox.innerHTML = plan.reasons.map(function (reason) {
      return '<div>' + escapeHtml(craftStr(reason)) + '</div>';
    }).join('');
  } else {
    reasonsBox.innerHTML = '';
  }

  var fuel = plan && plan.fuel;
  if (fuel) {
    var fuelText = 'Топливо ' + craftStr(fuel.name || fuel.substance) +
      ': есть ' + craftStr(fuel.available, '0') +
      ' / нужно ' + craftStr(fuel.perHour, '0') + ' / ч';
    var fuelShort = fuel.enough === false;
    if (fuelShort) fuelText += ' — остановлен: нет топлива';
    fuelBox.className = 'craft-fuel' + (fuelShort ? ' craft-warn' : '');
    fuelBox.textContent = fuelText;
  } else {
    fuelBox.className = 'craft-fuel';
    fuelBox.textContent = '';
  }

  if (order) {
    var countdown = syncCraftCountdown(order);
    statusBox.innerHTML =
      '<div class="craft-order">' +
        '<div class="craft-order-name">' + escapeHtml(craftStr(order.name || order.blueprintId)) +
          (order.category ? ' · ' + escapeHtml(craftStr(order.category)) : '') + '</div>' +
        uiStat({
          icon: 'build',
          label: 'Прогресс',
          value: craftStr(order.progress, '0') + ' / ' + craftStr(order.totalMass, '0'),
          unit: 'квант'
        }) +
        '<div class="panel-row"><label>Осталось</label><span id="craftRemaining">' +
          escapeHtml(formatDuration(craftSecondsLeft(countdown))) + '</span></div>' +
        (order.effectiveRate !== undefined && order.effectiveRate !== null
          ? '<div class="panel-row"><label>Скорость</label><span>' +
              escapeHtml(craftStr(order.effectiveRate)) + ' / ч</span></div>'
          : '') +
        (order.blocked
          ? '<div class="craft-blocked">Остановлен: нет топлива' +
              (order.blockReason ? ' (' + escapeHtml(craftStr(order.blockReason)) + ')' : '') +
              '</div>'
          : '') +
      '</div>';
    startCraftCountdownTimer();
  } else if (hasKey && CRAFT.status) {
    CRAFT.countdown = null;
    stopCraftCountdownTimer();
    statusBox.innerHTML = '<div class="craft-idle">Станок свободен.</div>';
  } else {
    CRAFT.countdown = null;
    stopCraftCountdownTimer();
    statusBox.innerHTML = '';
  }

  button.disabled = !hasKey || busy || !(plan && plan.canCraft);

  if (!hasKey) {
    messageBox.textContent = 'Войдите на мостике, чтобы управлять производством.';
    messageBox.className = 'action-feedback info';
  } else {
    messageBox.textContent = CRAFT.message || '';
    messageBox.className = 'action-feedback ' + (CRAFT.messageKind || 'info');
  }
}

function craftCountdownKey(order) {
  return craftStr(order.blueprintId) + '|' + craftStr(order.progress) + '|' +
    craftStr(order.remainingHours) + '|' + (order.blocked ? '1' : '0');
}

function syncCraftCountdown(order) {
  var key = craftCountdownKey(order);
  if (CRAFT.countdown && CRAFT.countdown.key === key) return CRAFT.countdown;
  var hours = Number(order.remainingHours || 0);
  if (!isFinite(hours) || hours < 0) hours = 0;
  var blocked = !!order.blocked;
  var seconds = hours * 3600;
  if (!blocked && hours > 0 && window._clockState && window._clockState.enabled &&
      Number(window._clockState.nextMs) > Date.now()) {
    seconds = Math.ceil((Number(window._clockState.nextMs) - Date.now()) / 1000) +
      (hours - 1) * 3600;
  }
  if (!isFinite(seconds) || seconds < 0) seconds = 0;
  CRAFT.countdown = {
    key: key,
    blocked: blocked,
    seconds: seconds,
    deadlineMs: Date.now() + seconds * 1000,
  };
  return CRAFT.countdown;
}

function craftSecondsLeft(countdown) {
  if (!countdown) return 0;
  if (countdown.blocked) return Math.max(0, Math.ceil(countdown.seconds));
  var left = Math.ceil((countdown.deadlineMs - Date.now()) / 1000);
  return left > 0 ? left : 0;
}

function updateCraftCountdown() {
  var el = document.getElementById('craftRemaining');
  if (!el) return;
  el.textContent = formatDuration(craftSecondsLeft(CRAFT.countdown));
}

function startCraftCountdownTimer() {
  if (craftCountdownTimer === null) {
    craftCountdownTimer = window.setInterval(updateCraftCountdown, 1000);
  }
}

function stopCraftCountdownTimer() {
  if (craftCountdownTimer !== null) {
    window.clearInterval(craftCountdownTimer);
    craftCountdownTimer = null;
  }
}

async function loadCraftPlan(token) {
  var select = document.getElementById('craftBlueprintSelect');
  var blueprintId = select ? select.value : '';
  var key = craftApiKey();
  if (!key) return;
  if (!blueprintId) {
    CRAFT.plan = null;
    renderCraft();
    return;
  }

  var query = (CRAFT.shipId ? 'entityId=' + encodeURIComponent(CRAFT.shipId) + '&' : '') +
    'blueprintId=' + encodeURIComponent(blueprintId);
  var res = await craftApi('/api/mechanics/craft/plan?' + query, {
    headers: craftAuthHeaders()
  });
  if (token !== undefined && token !== craftRefreshToken) return;
  if (!res.ok) {
    CRAFT.plan = null;
    CRAFT.message = (res.data && res.data.error) || 'План производства не получен.';
    CRAFT.messageKind = 'err';
    renderCraft();
    return;
  }
  CRAFT.plan = res.data || {};
  renderCraft();
}

async function craftBlueprintChanged() {
  CRAFT.message = '';
  CRAFT.messageKind = '';
  CRAFT.plan = null;
  renderCraft();
  var token = ++craftRefreshToken;
  try {
    await loadCraftPlan(token);
  } catch (err) {
    if (token !== craftRefreshToken) return;
    CRAFT.message = 'Нет связи: ' + err.message;
    CRAFT.messageKind = 'err';
    renderCraft();
  }
}

async function refreshCraftPanel() {
  var root = document.getElementById('craftPanel');
  if (!root) return;
  if (!craftApiKey()) {
    craftRefreshToken++;
    CRAFT.blueprints = [];
    CRAFT.plan = null;
    CRAFT.status = null;
    CRAFT.shipId = '';
    renderCraft();
    return;
  }

  var token = ++craftRefreshToken;
  try {
    var me = await craftApi('/api/auth/me', { headers: craftAuthHeaders() });
    if (token !== craftRefreshToken) return;
    if (!me.ok) {
      CRAFT.blueprints = [];
      CRAFT.plan = null;
      CRAFT.status = null;
      CRAFT.message = 'Ключ не принят. Войдите на мостике.';
      CRAFT.messageKind = 'err';
      renderCraft();
      return;
    }
    CRAFT.shipId = craftStr(me.data.shipEntityId || me.data.entityId);

    var entityQuery = CRAFT.shipId ? '?entityId=' + encodeURIComponent(CRAFT.shipId) : '';
    var results = await Promise.all([
      craftApi('/api/mechanics/craft/blueprints', { headers: craftAuthHeaders() }),
      craftApi('/api/mechanics/craft/status' + entityQuery, { headers: craftAuthHeaders() })
    ]);
    if (token !== craftRefreshToken) return;

    var bpRes = results[0];
    var stRes = results[1];

    if (bpRes.ok) {
      CRAFT.blueprints = (bpRes.data && bpRes.data.blueprints) || [];
    } else {
      CRAFT.blueprints = [];
      CRAFT.plan = null;
      CRAFT.message = (bpRes.data && bpRes.data.error) || 'Не удалось загрузить чертежи.';
      CRAFT.messageKind = 'err';
    }

    if (stRes.ok) {
      CRAFT.status = stRes.data || {};
    } else {
      CRAFT.status = null;
      if (!CRAFT.message) {
        CRAFT.message = (stRes.data && stRes.data.error) || 'Статус производства недоступен.';
        CRAFT.messageKind = 'err';
      }
    }

    if (!CRAFT.blueprints.length) CRAFT.plan = null;
    renderCraft();
    if (CRAFT.blueprints.length) {
      await loadCraftPlan(token);
    }
  } catch (err) {
    if (token !== craftRefreshToken) return;
    CRAFT.message = 'Нет связи: ' + err.message;
    CRAFT.messageKind = 'err';
    renderCraft();
  }
}

async function startCraft() {
  if (CRAFT.submitting) return;
  var key = craftApiKey();
  if (!key) {
    setCraftMessage('Войдите на мостике, чтобы управлять производством.', 'warn');
    return;
  }
  var plan = CRAFT.plan;
  if (!plan) {
    setCraftMessage('Сначала выберите чертёж.', 'warn');
    return;
  }
  if (!plan.canCraft) return;
  var select = document.getElementById('craftBlueprintSelect');
  var blueprintId = select ? select.value : '';
  if (!blueprintId) {
    setCraftMessage('Выберите чертёж.', 'warn');
    return;
  }

  var mechanicKey = craftStr(plan.mechanicKey);
  if (!mechanicKey) {
    setCraftMessage('Механика производства не определена.', 'err');
    return;
  }

  CRAFT.submitting = true;
  setCraftMessage('Отправка команды...', 'info');
  renderCraft();
  try {
    var res = await fetch('/api/mechanics/' + encodeURIComponent(mechanicKey) + '/execute', {
      method: 'POST',
      headers: craftAuthHeaders({
        'Content-Type': 'application/json',
        'Idempotency-Key': izoIdempotencyKey()
      }),
      body: JSON.stringify({
        entityId: CRAFT.shipId,
        fields: { blueprintId: blueprintId }
      })
    });
    var data = await res.json().catch(function () { return {}; });
    if (!res.ok) {
      CRAFT.submitting = false;
      setCraftMessage((data && data.error) || ('Ошибка HTTP ' + res.status), 'err');
      renderCraft();
      return;
    }
    CRAFT.submitting = false;
    setCraftMessage('Производство «' + craftStr(plan.blueprintName || blueprintId) + '» запущено.', 'ok');
    await refreshCraftPanel();
  } catch (err) {
    CRAFT.submitting = false;
    setCraftMessage('Нет связи: ' + err.message, 'err');
    renderCraft();
  }
}

window.refreshCraftPanel = refreshCraftPanel;
window.craftBlueprintChanged = craftBlueprintChanged;
window.startCraft = startCraft;
