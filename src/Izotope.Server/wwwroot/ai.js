// IZOTOPE — страница «Искусственный интеллект» (`/ai.html`).
// Программа поведения объекта с механизмом ai: полёт, добыча, ожидание.

var AI_MAX_STEPS = 20;

var AI = {
  apiKey: '',
  entityId: '',
  status: null,
  statusNote: '',
  objects: [],
  objectsNote: '',
  loading: false,
  busy: false,
  message: '',
  messageKind: 'info',
  draft: { name: 'Программа', repeat: false, steps: [] }
};

function aiEscape(value) {
  return String(value === null || value === undefined ? '' : value).replace(/[&<>"']/g, function (c) {
    return ({ '&': '&amp;', '<': '&lt;', '>': '&gt;', '"': '&quot;', "'": '&#39;' })[c];
  });
}

function aiSetMessage(text, kind) {
  AI.message = text || '';
  AI.messageKind = kind || 'info';
  var box = document.getElementById('aiMsg');
  if (!box) return;
  box.textContent = AI.message;
  box.className = 'ai-msg ' + AI.messageKind;
}

async function aiResolveKey() {
  if (AI.apiKey) return AI.apiKey;
  try {
    var saved = window.localStorage.getItem('izo_api_key') || '';
    if (saved) {
      AI.apiKey = saved;
      return saved;
    }
  } catch (err) {
    // localStorage может быть недоступен
  }
  try {
    var res = await fetch('/api/auth/dev-key');
    if (res.ok) {
      var data = await res.json();
      if (data && data.apiKey) {
        AI.apiKey = String(data.apiKey);
        try { window.localStorage.setItem('izo_api_key', AI.apiKey); } catch (err) {}
        return AI.apiKey;
      }
    }
  } catch (err) {
    // dev-key недоступен — работаем без него
  }
  return '';
}

async function aiApi(path, options) {
  var res = await fetch(path, options || {});
  var data = null;
  try { data = await res.json(); } catch (err) { data = null; }
  return { ok: res.ok, status: res.status, data: data || {} };
}

function aiAuthHeaders(extra) {
  var headers = { Authorization: 'Bearer ' + (AI.apiKey || '') };
  if (extra) {
    for (var key in extra) {
      if (Object.prototype.hasOwnProperty.call(extra, key)) headers[key] = extra[key];
    }
  }
  return headers;
}

function aiErrorText(res, fallback) {
  var data = res && res.data ? res.data : {};
  var error = data.error ? String(data.error) : '';
  if (res && res.status === 401) {
    return 'Ключ не принят (401). Войдите на мостике.' + (error ? ' ' + error : '');
  }
  if (res && res.status === 403) {
    return 'Доступ запрещён (403).' + (error ? ' ' + error : '');
  }
  if (error) return error;
  return (fallback || 'Ошибка запроса.') + (res && res.status ? ' (HTTP ' + res.status + ')' : '');
}

function aiShowNoKey() {
  AI.status = null;
  AI.statusNote = 'Нет API-ключа. Войдите на мостике.';
  aiSetMessage('Нужен API-ключ: войдите на мостике, чтобы управлять ИИ.', 'err');
  aiRenderStatus();
  aiRenderAutomatable();
}

function aiCurrentEntityId() {
  var input = document.getElementById('aiEntityId');
  var value = input ? input.value.trim() : '';
  return value || AI.entityId || '';
}

function aiMiningProperties() {
  var props = (AI.status && Array.isArray(AI.status.automatableProperties))
    ? AI.status.automatableProperties
    : [];
  return props.filter(function (prop) {
    return String(prop && prop.reader ? prop.reader : '').indexOf('mining.') === 0;
  });
}

function aiRenderStatus() {
  var box = document.getElementById('aiStatus');
  if (!box) return;
  var st = AI.status;
  if (!st) {
    box.innerHTML = '<div class="ai-hint">' +
      aiEscape(AI.statusNote || (AI.loading ? 'Загрузка статуса...' : 'Статус не загружен.')) +
      '</div>';
    return;
  }

  var html = '';
  if (st.hasAiProperty === false) {
    html += '<div class="ai-warning" id="aiHint">У объекта нет свойства с ключом ai. ' +
      'Добавьте свойство „Искусственный интеллект“ с ключом ai на чертёж в конструкторе.</div>';
  }

  var rows = [];
  if (st.entityId !== undefined && st.entityId !== null && String(st.entityId) !== '') {
    rows.push('<div><span class="ai-k">Сущность:</span> ' + aiEscape(st.entityId) + '</div>');
  }
  rows.push('<div><span class="ai-k">Свойство ai:</span> ' +
    (st.hasAiProperty ? '<span class="ai-ok">есть</span>' : '<span class="ai-bad">нет</span>') + '</div>');
  rows.push('<div><span class="ai-k">Включена:</span> ' + (st.enabled ? 'да' : 'нет') + '</div>');
  rows.push('<div><span class="ai-k">Статус:</span> ' + aiEscape(st.status || '—') + '</div>');
  if (st.message) {
    rows.push('<div><span class="ai-k">Сообщение:</span> ' + aiEscape(st.message) + '</div>');
  }
  var total = Number(st.stepsTotal || 0);
  if (total > 0) {
    var index = Number(st.stepIndex || 0);
    if (!isFinite(index) || index < 0) index = 0;
    var human = Math.min(index + 1, total);
    rows.push('<div><span class="ai-k">Шаг:</span> ' + human + ' / ' + total + '</div>');
  }
  if (st.lastTickTurn !== undefined && st.lastTickTurn !== null) {
    rows.push('<div><span class="ai-k">Последний тик:</span> ' + aiEscape(st.lastTickTurn) + '</div>');
  }
  if (!st.program) {
    rows.push('<div class="ai-hint">Программа не задана.</div>');
  }

  box.innerHTML = html + '<div class="ai-status-grid">' + rows.join('') + '</div>';
}

function aiRenderAutomatable() {
  var box = document.getElementById('aiAutomatable');
  if (!box) return;
  var props = (AI.status && Array.isArray(AI.status.automatableProperties))
    ? AI.status.automatableProperties
    : [];
  if (!props.length) {
    box.innerHTML = '<div class="ai-hint">Автоматизируемых свойств нет. ' +
      'Отметьте галочкой «Доступно для ИИ» в <a href="/property-lab.html">конструкторе свойств</a>.</div>';
    return;
  }
  box.innerHTML = '<ul class="ai-prop-list">' + props.map(function (prop) {
    var title = prop.title || prop.id || prop.reader || '—';
    var parts = '<span>' + aiEscape(title) + '</span>';
    if (prop.reader) parts += '<span class="ai-muted">' + aiEscape(prop.reader) + '</span>';
    if (prop.id) parts += '<span class="ai-muted">(' + aiEscape(prop.id) + ')</span>';
    return '<li>' + parts + '</li>';
  }).join('') + '</ul>';
}

function aiRenderObjects() {
  var box = document.getElementById('aiObjects');
  if (!box) return;
  if (AI.objectsNote) {
    box.innerHTML = '<div class="ai-hint">' + aiEscape(AI.objectsNote) + '</div>';
    return;
  }
  var list = Array.isArray(AI.objects) ? AI.objects : [];
  if (!list.length) {
    box.innerHTML = '<div class="ai-hint">Нет объектов со свойством ИИ.</div>';
    return;
  }
  box.innerHTML = list.map(function (obj) {
    var id = String(obj.id);
    var name = obj.name || obj.displayName || ('Объект #' + id);
    var kind = obj.isShip ? 'корабль' : (obj.templateName || 'объект');
    var meta = kind + ' · #' + id + ' · X ' + obj.x + ', Y ' + obj.y;
    var active = String(AI.entityId || '') === id;
    return '<button type="button" class="ai-object-item' + (active ? ' active' : '') +
      '" data-ai-object="' + aiEscape(id) + '">' +
      '<span class="ai-object-name">' + aiEscape(name) + '</span>' +
      '<span class="ai-object-meta">' + aiEscape(meta) + '</span></button>';
  }).join('');
  box.querySelectorAll('[data-ai-object]').forEach(function (btn) {
    btn.addEventListener('click', function () {
      var id = btn.getAttribute('data-ai-object');
      var found = list.filter(function (o) { return String(o.id) === String(id); })[0];
      var name = found ? (found.name || found.displayName || '') : '';
      selectAiObject(id, name);
    });
  });
}

async function loadAiObjects() {
  var box = document.getElementById('aiObjects');
  if (!box) return;
  var key = await aiResolveKey();
  if (!key) {
    AI.objects = [];
    AI.objectsNote = 'Нужен API-ключ, чтобы загрузить ваши объекты.';
    aiRenderObjects();
    return;
  }
  try {
    var res = await aiApi('/api/mechanics/objects', { headers: aiAuthHeaders() });
    if (!res.ok) {
      AI.objects = [];
      AI.objectsNote = 'Не удалось загрузить объекты.';
      aiRenderObjects();
      return;
    }
    var list = res.data && Array.isArray(res.data.objects) ? res.data.objects : [];
    AI.objects = list.filter(function (obj) { return obj && obj.hasAi === true; });
    AI.objectsNote = '';
    aiRenderObjects();
  } catch (err) {
    AI.objects = [];
    AI.objectsNote = 'Не удалось загрузить объекты.';
    aiRenderObjects();
  }
}

async function selectAiObject(id, name) {
  var value = String(id === null || id === undefined ? '' : id).trim();
  if (!value) return;
  var input = document.getElementById('aiEntityId');
  if (input) input.value = value;
  AI.entityId = value;
  aiRenderObjects();
  await loadAiStatus(value);
  aiRenderObjects();
}

function aiStepTitle(type) {
  if (type === 'fly_to') return 'Полёт к координатам';
  if (type === 'mine') return 'Добыча';
  if (type === 'wait') return 'Ожидание';
  return String(type || 'Шаг');
}

function aiMineOptionsHtml(current) {
  var list = aiMiningProperties();
  var selected = current === null || current === undefined ? '' : String(current);
  var found = false;
  var html = list.map(function (prop) {
    var reader = String(prop.reader || '');
    if (reader === selected) found = true;
    return '<option value="' + aiEscape(reader) + '"' + (reader === selected ? ' selected' : '') + '>' +
      aiEscape(prop.title || reader) + ' (' + aiEscape(reader) + ')</option>';
  }).join('');
  if (!list.length && !selected) {
    html = '<option value="">— нет свойств добычи —</option>';
  } else if (selected && !found) {
    html += '<option value="' + aiEscape(selected) + '" selected>' + aiEscape(selected) + '</option>';
  }
  return { html: html, disabled: list.length === 0 };
}

function aiRenderSteps() {
  var box = document.getElementById('aiSteps');
  if (!box) return;
  var steps = AI.draft.steps || [];
  if (!steps.length) {
    box.innerHTML = '<div class="ai-empty">Шагов пока нет. Добавьте шаг кнопками ниже.</div>';
    return;
  }

  box.innerHTML = steps.map(function (step, index) {
    var tools =
      '<button type="button" data-step-action="up" data-step-index="' + index + '" ' +
        'title="Вверх" aria-label="Вверх" onclick="moveAiStep(' + index + ', -1)">↑</button>' +
      '<button type="button" data-step-action="down" data-step-index="' + index + '" ' +
        'title="Вниз" aria-label="Вниз" onclick="moveAiStep(' + index + ', 1)">↓</button>' +
      '<button type="button" data-step-action="remove" data-step-index="' + index + '" ' +
        'title="Удалить" aria-label="Удалить" onclick="removeAiStep(' + index + ')">×</button>';

    var body = '';
    if (step.type === 'fly_to') {
      body = '<div class="ai-step-body">' +
        '<label>X<input type="text" data-step-field="x" value="' + aiEscape(step.x) + '" placeholder="0"></label>' +
        '<label>Y<input type="text" data-step-field="y" value="' + aiEscape(step.y) + '" placeholder="0"></label>' +
        '</div>';
    } else if (step.type === 'mine') {
      var options = aiMineOptionsHtml(step.property);
      body = '<div class="ai-step-body">' +
        '<label>Свойство добычи<select data-step-field="property"' +
          (options.disabled ? ' disabled' : '') + '>' + options.html + '</select></label>' +
        '</div>';
      if (options.disabled) {
        body += '<div class="ai-hint">Отметьте свойство добычи галочкой „Доступно для ИИ“ в конструкторе свойств.</div>';
      }
    } else if (step.type === 'wait') {
      body = '<div class="ai-step-body">' +
        '<label>Часы (1..720)<input type="number" min="1" max="720" data-step-field="hours" value="' +
          aiEscape(step.hours) + '"></label>' +
        '</div>';
    } else {
      body = '<div class="ai-step-body"><span class="ai-hint">Неизвестный шаг: ' +
        aiEscape(step.type) + '</span></div>';
    }

    return '<div class="ai-step" data-step-index="' + index + '" data-step-type="' + aiEscape(step.type) + '">' +
      '<div class="ai-step-head">' +
        '<span class="ai-step-num">Шаг ' + (index + 1) + '</span>' +
        '<span class="ai-step-type">' + aiEscape(aiStepTitle(step.type)) + '</span>' +
        '<span class="ai-step-tools">' + tools + '</span>' +
      '</div>' + body + '</div>';
  }).join('');

  box.querySelectorAll('[data-step-field]').forEach(function (el) {
    var sync = function () {
      var row = el.closest('.ai-step');
      if (!row) return;
      var index = Number(row.getAttribute('data-step-index'));
      var field = el.getAttribute('data-step-field');
      var step = AI.draft.steps[index];
      if (step) step[field] = el.value;
    };
    el.addEventListener('input', sync);
    el.addEventListener('change', sync);
  });
}

function aiDraftStep(step) {
  if (!step || typeof step !== 'object') return { type: '' };
  if (step.type === 'fly_to') {
    return {
      type: 'fly_to',
      x: step.x === null || step.x === undefined ? '' : String(step.x),
      y: step.y === null || step.y === undefined ? '' : String(step.y)
    };
  }
  if (step.type === 'mine') {
    return { type: 'mine', property: step.property === null || step.property === undefined ? '' : String(step.property) };
  }
  if (step.type === 'wait') {
    return { type: 'wait', hours: step.hours === null || step.hours === undefined ? '1' : String(step.hours) };
  }
  return { type: String(step.type || '') };
}

function aiApplyStatusToDraft(status) {
  var program = status && status.program ? status.program : null;
  var steps = program && Array.isArray(program.steps) ? program.steps.map(aiDraftStep) : [];
  AI.draft = {
    name: program && program.name !== null && program.name !== undefined ? String(program.name) : 'Программа',
    repeat: !!(program && program.repeat),
    steps: steps
  };

  var nameEl = document.getElementById('aiName');
  if (nameEl) nameEl.value = AI.draft.name;
  var repeatEl = document.getElementById('aiRepeat');
  if (repeatEl) repeatEl.checked = AI.draft.repeat;
  var enabledEl = document.getElementById('aiEnabled');
  if (enabledEl) enabledEl.checked = status ? status.enabled !== false : true;
  aiRenderSteps();
}

async function loadAiStatus(entityId) {
  var key = await aiResolveKey();
  if (!key) {
    aiShowNoKey();
    return null;
  }
  var id = entityId === undefined || entityId === null ? aiCurrentEntityId() : String(entityId).trim();
  if (!id) {
    AI.status = null;
    AI.statusNote = 'Укажите ID сущности.';
    aiSetMessage('Укажите ID сущности (корабль или станцию).', 'err');
    aiRenderStatus();
    aiRenderAutomatable();
    return null;
  }

  AI.entityId = id;
  var input = document.getElementById('aiEntityId');
  if (input && input.value.trim() !== id) input.value = id;
  aiRenderObjects();

  AI.loading = true;
  AI.statusNote = 'Загрузка статуса...';
  try {
    var res = await aiApi('/api/mechanics/ai/status?entityId=' + encodeURIComponent(id), {
      headers: aiAuthHeaders()
    });
    AI.loading = false;
    if (!res.ok) {
      var errorText = aiErrorText(res, 'Статус ИИ не получен.');
      AI.status = null;
      AI.statusNote = errorText;
      aiSetMessage(errorText, 'err');
      aiRenderStatus();
      aiRenderAutomatable();
      return res;
    }
    AI.status = res.data || {};
    AI.statusNote = '';
    aiApplyStatusToDraft(AI.status);
    aiRenderStatus();
    aiRenderAutomatable();
    return res;
  } catch (err) {
    AI.loading = false;
    var networkText = 'Нет связи: ' + (err && err.message ? err.message : err);
    AI.status = null;
    AI.statusNote = networkText;
    aiSetMessage(networkText, 'err');
    aiRenderStatus();
    aiRenderAutomatable();
    return null;
  }
}

async function loadAiFromInput() {
  var key = await aiResolveKey();
  if (!key) {
    aiShowNoKey();
    return;
  }
  var input = document.getElementById('aiEntityId');
  var id = input ? input.value.trim() : '';
  if (!id) {
    try {
      var me = await aiApi('/api/auth/me', { headers: aiAuthHeaders() });
      if (!me.ok) {
        var message = aiErrorText(me, 'Не удалось определить корабль.');
        AI.status = null;
        AI.statusNote = message;
        aiSetMessage(message, 'err');
        aiRenderStatus();
        return;
      }
      if (me.data && me.data.shipEntityId !== undefined && me.data.shipEntityId !== null) {
        id = String(me.data.shipEntityId);
      }
      if (input && id) input.value = id;
    } catch (err) {
      var network = 'Нет связи: ' + (err && err.message ? err.message : err);
      AI.status = null;
      AI.statusNote = network;
      aiSetMessage(network, 'err');
      aiRenderStatus();
      return;
    }
  }
  await loadAiStatus(id);
}

function addAiStep(type) {
  if (!AI.draft || !Array.isArray(AI.draft.steps)) {
    AI.draft = { name: 'Программа', repeat: false, steps: [] };
  }
  if (AI.draft.steps.length >= AI_MAX_STEPS) {
    aiSetMessage('В программе не больше ' + AI_MAX_STEPS + ' шагов.', 'warn');
    return;
  }
  var step;
  if (type === 'fly_to') {
    step = { type: 'fly_to', x: '', y: '' };
  } else if (type === 'mine') {
    var list = aiMiningProperties();
    step = { type: 'mine', property: list.length ? String(list[0].reader) : '' };
  } else if (type === 'wait') {
    step = { type: 'wait', hours: '1' };
  } else {
    return;
  }
  AI.draft.steps.push(step);
  aiRenderSteps();
}

function moveAiStep(index, delta) {
  var steps = AI.draft.steps || [];
  var target = index + delta;
  if (index < 0 || index >= steps.length || target < 0 || target >= steps.length) return;
  var moved = steps[index];
  steps[index] = steps[target];
  steps[target] = moved;
  aiRenderSteps();
}

function removeAiStep(index) {
  var steps = AI.draft.steps || [];
  if (index < 0 || index >= steps.length) return;
  steps.splice(index, 1);
  aiRenderSteps();
}

function buildAiProgram() {
  var nameEl = document.getElementById('aiName');
  var name = nameEl ? nameEl.value.trim() : '';
  if (!name) throw new Error('Введите название программы.');
  if (name.length > 80) throw new Error('Название программы — не длиннее 80 символов.');

  var steps = AI.draft.steps || [];
  if (!steps.length) throw new Error('Добавьте хотя бы один шаг программы.');
  if (steps.length > AI_MAX_STEPS) throw new Error('В программе не больше ' + AI_MAX_STEPS + ' шагов.');

  var result = [];
  for (var i = 0; i < steps.length; i++) {
    var step = steps[i];
    var label = 'Шаг ' + (i + 1) + ' (' + aiStepTitle(step.type) + ')';
    if (step.type === 'fly_to') {
      var rawX = String(step.x === null || step.x === undefined ? '' : step.x).trim();
      var rawY = String(step.y === null || step.y === undefined ? '' : step.y).trim();
      if (!/^-?\d+$/.test(rawX) || !/^-?\d+$/.test(rawY)) {
        throw new Error(label + ': координаты X и Y — целые числа.');
      }
      var x = Number(rawX);
      var y = Number(rawY);
      if (!Number.isSafeInteger(x) || !Number.isSafeInteger(y)) {
        throw new Error(label + ': координаты вне допустимого диапазона.');
      }
      result.push({ type: 'fly_to', x: x, y: y });
    } else if (step.type === 'mine') {
      var property = String(step.property === null || step.property === undefined ? '' : step.property).trim();
      if (!property) throw new Error(label + ': выберите свойство добычи.');
      result.push({ type: 'mine', property: property });
    } else if (step.type === 'wait') {
      var rawHours = String(step.hours === null || step.hours === undefined ? '' : step.hours).trim();
      if (!/^\d+$/.test(rawHours)) {
        throw new Error(label + ': часы — целое число от 1 до 720.');
      }
      var hours = Number(rawHours);
      if (!Number.isSafeInteger(hours) || hours < 1 || hours > 720) {
        throw new Error(label + ': часы — целое число от 1 до 720.');
      }
      result.push({ type: 'wait', hours: hours });
    } else {
      throw new Error(label + ': неизвестный тип шага.');
    }
  }

  var repeatEl = document.getElementById('aiRepeat');
  return { name: name, repeat: !!(repeatEl && repeatEl.checked), steps: result };
}

async function saveAiProgram() {
  if (AI.busy) return;
  var key = await aiResolveKey();
  if (!key) {
    aiShowNoKey();
    return;
  }
  var entityId = aiCurrentEntityId();
  if (!entityId) {
    aiSetMessage('Укажите ID сущности (корабль или станцию).', 'err');
    return;
  }
  var program;
  try {
    program = buildAiProgram();
  } catch (err) {
    aiSetMessage(err && err.message ? err.message : String(err), 'err');
    return;
  }

  AI.busy = true;
  var enabledEl = document.getElementById('aiEnabled');
  var enabled = enabledEl ? !!enabledEl.checked : true;
  try {
    var res = await aiApi('/api/mechanics/ai/program', {
      method: 'PUT',
      headers: aiAuthHeaders({
        'Content-Type': 'application/json',
        'Idempotency-Key': izoIdempotencyKey()
      }),
      body: JSON.stringify({ entityId: entityId, program: program, enabled: enabled })
    });
    if (!res.ok) {
      aiSetMessage(aiErrorText(res, 'Не удалось сохранить программу.'), 'err');
      return;
    }
    aiSetMessage(enabled ? 'Программа сохранена и запущена.' : 'Программа сохранена (на паузе).', 'ok');
    await loadAiStatus(entityId);
  } catch (err) {
    aiSetMessage('Нет связи: ' + (err && err.message ? err.message : err), 'err');
  } finally {
    AI.busy = false;
  }
}

async function controlAi(action) {
  if (AI.busy) return;
  var key = await aiResolveKey();
  if (!key) {
    aiShowNoKey();
    return;
  }
  var entityId = aiCurrentEntityId();
  if (!entityId) {
    aiSetMessage('Укажите ID сущности (корабль или станцию).', 'err');
    return;
  }
  AI.busy = true;
  try {
    var res = await aiApi('/api/mechanics/ai/control', {
      method: 'POST',
      headers: aiAuthHeaders({
        'Content-Type': 'application/json',
        'Idempotency-Key': izoIdempotencyKey()
      }),
      body: JSON.stringify({ entityId: entityId, action: action })
    });
    if (!res.ok) {
      aiSetMessage(aiErrorText(res, 'Не удалось выполнить управление программой.'), 'err');
      return;
    }
    var labels = { pause: 'Пауза.', resume: 'Продолжение.', restart: 'Перезапуск.' };
    aiSetMessage(labels[action] || 'Команда выполнена.', 'ok');
    await loadAiStatus(entityId);
  } catch (err) {
    aiSetMessage('Нет связи: ' + (err && err.message ? err.message : err), 'err');
  } finally {
    AI.busy = false;
  }
}

async function clearAiProgram() {
  if (AI.busy) return;
  if (!window.confirm('Очистить программу ИИ?')) return;
  var key = await aiResolveKey();
  if (!key) {
    aiShowNoKey();
    return;
  }
  var entityId = aiCurrentEntityId();
  if (!entityId) {
    aiSetMessage('Укажите ID сущности (корабль или станцию).', 'err');
    return;
  }
  AI.busy = true;
  try {
    var res = await aiApi('/api/mechanics/ai/program?entityId=' + encodeURIComponent(entityId), {
      method: 'DELETE',
      headers: aiAuthHeaders({ 'Idempotency-Key': izoIdempotencyKey() })
    });
    if (!res.ok) {
      aiSetMessage(aiErrorText(res, 'Не удалось очистить программу.'), 'err');
      return;
    }
    aiSetMessage('Программа очищена.', 'ok');
    await loadAiStatus(entityId);
  } catch (err) {
    aiSetMessage('Нет связи: ' + (err && err.message ? err.message : err), 'err');
  } finally {
    AI.busy = false;
  }
}

async function initAi() {
  aiRenderSteps();
  var params = new URLSearchParams(window.location.search || '');
  if (params.get('embed') === '1') document.body.classList.add('ai-embed');
  var urlEntity = (params.get('entityId') || '').trim();
  var input = document.getElementById('aiEntityId');
  if (urlEntity && input) input.value = urlEntity;

  var key = await aiResolveKey();
  if (!key) {
    aiShowNoKey();
    loadAiObjects();
    return;
  }
  loadAiObjects();

  var entityId = urlEntity;
  if (!entityId) {
    try {
      var me = await aiApi('/api/auth/me', { headers: aiAuthHeaders() });
      if (!me.ok) {
        var message = aiErrorText(me, 'Не удалось определить корабль.');
        AI.status = null;
        AI.statusNote = message;
        aiSetMessage(message, 'err');
        aiRenderStatus();
        aiRenderAutomatable();
        return;
      }
      if (me.data && me.data.shipEntityId !== undefined && me.data.shipEntityId !== null) {
        entityId = String(me.data.shipEntityId);
      }
      if (input && entityId) input.value = entityId;
    } catch (err) {
      var network = 'Нет связи: ' + (err && err.message ? err.message : err);
      AI.status = null;
      AI.statusNote = network;
      aiSetMessage(network, 'err');
      aiRenderStatus();
      aiRenderAutomatable();
      return;
    }
  }

  await loadAiStatus(entityId);
}

initAi();
