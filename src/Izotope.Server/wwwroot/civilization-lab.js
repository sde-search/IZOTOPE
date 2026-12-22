'use strict';

// Issue #114: страница /civilization-lab.html — каталог NPC-цивилизаций
// (Data/civilizations.json) через /api/dev/civilizations. Чтение через GET,
// запись через POST/PUT/DELETE с Idempotency-Key (только конструктор 5180/5181).

var civilizations = [];
var selectedId = null;
var isNew = false;

var MAX_NAME = 80;
var MAX_GREETING = 280;
var MAX_DESCRIPTION = 2000;
var MAX_SYSTEM_PROMPT = 4000;
var MAX_DEV_COMMENT = 2000;
var MAX_TAGS = 10;

// Экранирует и текст, и кавычки: значение годится и для разметки, и для атрибута.
function escapeHtml(s) {
  return String(s == null ? '' : s).replace(/[&<>"']/g, function (c) {
    return ({ '&': '&amp;', '<': '&lt;', '>': '&gt;', '"': '&quot;', "'": '&#39;' })[c];
  });
}

function setStatus(text) {
  var el = document.getElementById('status');
  if (el) el.textContent = text || '';
}

function setValue(id, value) {
  var el = document.getElementById(id);
  if (el) el.value = value == null ? '' : String(value);
}

function valueOf(id) {
  var el = document.getElementById(id);
  return el ? String(el.value || '') : '';
}

function serverError(data, fallback) {
  if (data) {
    if (data.error) return String(data.error);
    if (Array.isArray(data.errors) && data.errors.length > 0) return data.errors.join('; ');
  }
  return fallback;
}

function parseTags(text) {
  var seen = {};
  var out = [];
  String(text || '').split(',').forEach(function (part) {
    var tag = part.trim();
    if (!tag) return;
    var key = tag.toLowerCase();
    if (seen[key]) return;
    seen[key] = true;
    out.push(tag);
  });
  return out;
}

function updateCivilizationCounters() {
  var name = valueOf('civName');
  var greeting = valueOf('civGreeting');
  var description = valueOf('civDescription');
  var systemPrompt = valueOf('civSystemPrompt');
  var devComment = valueOf('civDevComment');
  var tags = parseTags(valueOf('civTags'));

  var nameCount = document.getElementById('civNameCount');
  if (nameCount) nameCount.textContent = name.length + ' / ' + MAX_NAME;
  var greetingCount = document.getElementById('civGreetingCount');
  if (greetingCount) greetingCount.textContent = greeting.length + ' / ' + MAX_GREETING;
  var descriptionCount = document.getElementById('civDescriptionCount');
  if (descriptionCount) descriptionCount.textContent = description.length + ' / ' + MAX_DESCRIPTION;
  var promptCount = document.getElementById('civSystemPromptCount');
  if (promptCount) promptCount.textContent = systemPrompt.length + ' / ' + MAX_SYSTEM_PROMPT;
  var devCount = document.getElementById('civDevCommentCount');
  if (devCount) devCount.textContent = devComment.length + ' / ' + MAX_DEV_COMMENT;
  var tagsCount = document.getElementById('civTagsCount');
  if (tagsCount) tagsCount.textContent = tags.length + ' / ' + MAX_TAGS;

  var warning = document.getElementById('civPromptWarning');
  if (warning) {
    var emptyPrompt = systemPrompt.trim().length === 0;
    warning.textContent = emptyPrompt
      ? 'Системный промт пуст — цивилизация будет отвечать по шаблону.'
      : '';
    warning.style.display = emptyPrompt ? 'block' : 'none';
  }
}

function fillForm(civ) {
  civ = civ || {};
  setValue('civIdReadonly', civ.id || '');
  setValue('updatedAt', civ.updatedAt || '');
  setValue('civName', civ.name || '');
  setValue('civKind', civ.kind === 'planet' ? 'planet' : 'space');
  var enabled = document.getElementById('civEnabled');
  if (enabled) enabled.checked = civ.enabled !== false;
  setValue('civAttitude', civ.attitude || 'neutral');
  setValue('civGreeting', civ.greeting || '');
  setValue('civDescription', civ.description || '');
  setValue('civSystemPrompt', civ.systemPrompt || '');
  setValue('civDevComment', civ.devComment || '');
  setValue('civTags', Array.isArray(civ.tags) ? civ.tags.join(', ') : '');
  updateCivilizationCounters();
}

function readCivForm() {
  var enabled = document.getElementById('civEnabled');
  return {
    name: valueOf('civName'),
    kind: valueOf('civKind') || 'space',
    description: valueOf('civDescription'),
    systemPrompt: valueOf('civSystemPrompt'),
    devComment: valueOf('civDevComment'),
    enabled: enabled ? !!enabled.checked : true,
    greeting: valueOf('civGreeting'),
    attitude: valueOf('civAttitude') || 'neutral',
    tags: parseTags(valueOf('civTags'))
  };
}

function findCivilization(id) {
  for (var i = 0; i < civilizations.length; i++) {
    if (civilizations[i].id === id) return civilizations[i];
  }
  return null;
}

function upsertCivilization(saved) {
  for (var i = 0; i < civilizations.length; i++) {
    if (civilizations[i].id === saved.id) {
      civilizations[i] = saved;
      return;
    }
  }
  civilizations.push(saved);
}

function renderCivilizationList() {
  var listEl = document.getElementById('civList');
  if (!listEl) return;
  var queryEl = document.getElementById('civSearch');
  var kindEl = document.getElementById('civKindFilter');
  var enabledEl = document.getElementById('civEnabledFilter');
  var query = queryEl ? queryEl.value.trim().toLowerCase() : '';
  var kindFilter = kindEl ? kindEl.value : 'all';
  var enabledFilter = enabledEl ? enabledEl.value : 'all';

  var visible = civilizations.filter(function (civ) {
    if (kindFilter !== 'all' && civ.kind !== kindFilter) return false;
    if (enabledFilter === 'true' && !civ.enabled) return false;
    if (enabledFilter === 'false' && civ.enabled) return false;
    if (query) {
      var hay = ((civ.name || '') + ' ' + (civ.id || '') + ' ' + (civ.tags || []).join(' ')).toLowerCase();
      if (hay.indexOf(query) < 0) return false;
    }
    return true;
  });

  var countEl = document.getElementById('civCount');
  if (countEl) {
    countEl.textContent = visible.length === civilizations.length
      ? civilizations.length + ' цивилизаций'
      : 'Показано: ' + visible.length + ' из ' + civilizations.length;
  }

  if (visible.length === 0) {
    listEl.innerHTML = '<div class="civ-empty">' +
      (civilizations.length === 0 ? 'Каталог пуст. Создайте первую цивилизацию.' : 'Ничего не найдено по фильтрам.') +
      '</div>';
    return;
  }

  var html = '';
  visible.forEach(function (civ) {
    var kindLabel = civ.kind === 'planet' ? 'ПЛАНЕТАРНАЯ' : 'ЗВЁЗДНАЯ';
    var statusClass = civ.enabled ? 'civ-badge-on' : 'civ-badge-off';
    var statusText = civ.enabled ? 'ВКЛ' : 'ВЫКЛ';
    var active = selectedId && civ.id === selectedId ? ' active' : '';
    html += '<div class="civ-item' + active + '" data-id="' + escapeHtml(civ.id) + '" onclick="selectCivilization(this.dataset.id)">' +
      '<div class="civ-item-top">' +
      '<span class="civ-item-name">' + escapeHtml(civ.name) + '</span>' +
      '<span class="civ-badge civ-badge-kind">' + kindLabel + '</span>' +
      '<span class="civ-badge ' + statusClass + '">' + statusText + '</span>' +
      '</div>' +
      '<div class="civ-item-id">' + escapeHtml(civ.id) + '</div>' +
      '</div>';
  });
  listEl.innerHTML = html;
}

function selectCivilization(id) {
  var found = findCivilization(id);
  if (!found) return;
  selectedId = found.id;
  isNew = false;
  fillForm(found);
  renderCivilizationList();
  setStatus('');
}

function newCivilization() {
  selectedId = null;
  isNew = true;
  fillForm({ kind: 'space', enabled: true, attitude: 'neutral', tags: [] });
  renderCivilizationList();
  setStatus('Новая цивилизация — заполните поля и нажмите «Сохранить».');
  var nameEl = document.getElementById('civName');
  if (nameEl && typeof nameEl.focus === 'function') nameEl.focus();
}

async function loadCivilizations() {
  try {
    var res = await fetch('/api/dev/civilizations');
    var data = await res.json().catch(function () { return {}; });
    if (!res.ok) {
      setStatus(serverError(data, 'Не удалось загрузить каталог (' + res.status + ')'));
      return civilizations;
    }
    civilizations = Array.isArray(data.civilizations) ? data.civilizations : [];
    return civilizations;
  } catch (err) {
    setStatus('Ошибка сети: ' + (err && err.message ? err.message : String(err)));
    return civilizations;
  }
}

async function saveCivilization() {
  var payload = readCivForm();
  var editing = !!selectedId && !isNew;
  var url = editing ? '/api/dev/civilizations/' + encodeURIComponent(selectedId) : '/api/dev/civilizations';
  var method = editing ? 'PUT' : 'POST';
  setStatus('Сохранение…');
  try {
    var res = await fetch(url, {
      method: method,
      headers: {
        'Content-Type': 'application/json',
        'Idempotency-Key': izoIdempotencyKey()
      },
      body: JSON.stringify(payload)
    });
    var data = await res.json().catch(function () { return {}; });
    if (!res.ok) {
      setStatus(serverError(data, 'Не сохранилось (' + res.status + ')'));
      return null;
    }
    var saved = Object.assign({}, payload, data || {});
    if (!saved.id) saved.id = editing ? selectedId : '';
    upsertCivilization(saved);
    selectedId = saved.id;
    isNew = false;
    fillForm(saved);
    renderCivilizationList();
    setStatus('Сохранено: ' + (saved.name || saved.id));
    return saved;
  } catch (err) {
    setStatus('Ошибка сети: ' + (err && err.message ? err.message : String(err)));
    return null;
  }
}

async function duplicateCivilization() {
  if (!selectedId) {
    setStatus('Выберите цивилизацию для дублирования.');
    return null;
  }
  var base = findCivilization(selectedId);
  if (!base) {
    setStatus('Цивилизация не найдена в списке.');
    return null;
  }
  var suffix = ' (копия)';
  var baseName = String(base.name || '').slice(0, MAX_NAME - suffix.length);
  var payload = {
    name: baseName + suffix,
    kind: base.kind || 'space',
    description: base.description || '',
    systemPrompt: base.systemPrompt || '',
    devComment: base.devComment || '',
    enabled: base.enabled !== false,
    greeting: base.greeting || '',
    attitude: base.attitude || 'neutral',
    tags: Array.isArray(base.tags) ? base.tags.slice() : []
  };
  setStatus('Создание копии…');
  try {
    var res = await fetch('/api/dev/civilizations', {
      method: 'POST',
      headers: {
        'Content-Type': 'application/json',
        'Idempotency-Key': izoIdempotencyKey()
      },
      body: JSON.stringify(payload)
    });
    var data = await res.json().catch(function () { return {}; });
    if (!res.ok) {
      setStatus(serverError(data, 'Не удалось создать копию (' + res.status + ')'));
      return null;
    }
    var saved = Object.assign({}, payload, data || {});
    upsertCivilization(saved);
    selectedId = saved.id;
    isNew = false;
    fillForm(saved);
    renderCivilizationList();
    setStatus('Создана копия: ' + (saved.name || saved.id));
    return saved;
  } catch (err) {
    setStatus('Ошибка сети: ' + (err && err.message ? err.message : String(err)));
    return null;
  }
}

async function deleteCivilization() {
  if (!selectedId) {
    setStatus('Нечего удалять — цивилизация ещё не сохранена.');
    return false;
  }
  var current = findCivilization(selectedId);
  var label = current && current.name ? current.name : selectedId;
  if (!window.confirm('Удалить цивилизацию «' + label + '»?')) return false;
  try {
    var res = await fetch('/api/dev/civilizations/' + encodeURIComponent(selectedId), {
      method: 'DELETE',
      headers: {
        'Content-Type': 'application/json',
        'Idempotency-Key': izoIdempotencyKey()
      }
    });
    var data = await res.json().catch(function () { return {}; });
    if (!res.ok) {
      setStatus(serverError(data, 'Не удалилось (' + res.status + ')'));
      return false;
    }
    var removedId = selectedId;
    civilizations = civilizations.filter(function (civ) { return civ.id !== removedId; });
    selectedId = null;
    isNew = false;
    if (civilizations.length > 0) {
      selectedId = civilizations[0].id;
      fillForm(civilizations[0]);
    } else {
      fillForm({ kind: 'space', enabled: true, attitude: 'neutral', tags: [] });
    }
    renderCivilizationList();
    setStatus('Удалено: ' + removedId);
    return true;
  } catch (err) {
    setStatus('Ошибка сети: ' + (err && err.message ? err.message : String(err)));
    return false;
  }
}

async function init() {
  await loadCivilizations();
  if (civilizations.length > 0) {
    selectedId = civilizations[0].id;
    isNew = false;
    fillForm(civilizations[0]);
  } else {
    selectedId = null;
    isNew = true;
    fillForm({ kind: 'space', enabled: true, attitude: 'neutral', tags: [] });
  }
  renderCivilizationList();
  updateCivilizationCounters();
}

window.loadCivilizations = loadCivilizations;
window.selectCivilization = selectCivilization;
window.newCivilization = newCivilization;
window.saveCivilization = saveCivilization;
window.duplicateCivilization = duplicateCivilization;
window.deleteCivilization = deleteCivilization;
window.updateCivilizationCounters = updateCivilizationCounters;
window.renderCivilizationList = renderCivilizationList;

init();
