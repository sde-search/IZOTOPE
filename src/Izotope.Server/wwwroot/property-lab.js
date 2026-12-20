// Конструктор свойств: свойство — это список веществ.
// Ячейки чертежа с этими веществами кормят свойство; формула зависимости задаётся отдельно.
var properties = [];
var materials = [];
var mechanics = [];
var parameterValues = {};
// null — ничего не выбрано; '' — новый черновик; 'prop_x' — существующее
var selectedId = null;
// Отмеченные вещества текущей карточки (LedgerId числами, порядок выбора).
var selectedSubstances = [];

var LOAD_ERROR = 'Не удалось загрузить свойства';

function selected() {
  if (!selectedId) return null;
  return properties.find(function (p) { return p.id === selectedId; }) || null;
}

function setStatus(text) {
  var el = document.getElementById('status');
  if (el) el.textContent = text;
}

function escapeHtml(s) {
  return String(s).replace(/[&<>"']/g, function (c) {
    return ({ '&': '&amp;', '<': '&lt;', '>': '&gt;', '"': '&quot;', "'": '&#39;' })[c];
  });
}

// id попадает в JS-строку внутри HTML-атрибута onclick: сначала экранируем
// для JS (обратный слэш и апостроф), потом для HTML. Иначе апостроф в id
// сломает обработчик, а кавычка — атрибут.
function jsArg(value) {
  return escapeHtml(String(value).replace(/\\/g, '\\\\').replace(/'/g, "\\'"));
}

function renderList() {
  var box = document.getElementById('listPane');
  var activeNew = selectedId === '';
  box.innerHTML =
    '<button type="button" class="mat-item' + (activeNew ? ' active' : '') + '" onclick="selectDraft(\'\')">+ Свойство</button>' +
    '<div class="tier-title">Сохранённые свойства</div>' +
    properties.map(function (p) {
      var hint = p.description ? ' · ' + p.description.slice(0, 40) : '';
      return '<button type="button" class="mat-item' + (p.id === selectedId ? ' active' : '') + '" onclick="selectDraft(\'' + jsArg(p.id) + '\')">' +
        escapeHtml(p.title) + (p.reader ? ' · ' + escapeHtml(p.reader) : ' · без ключа') + (p.automatable ? ' · ИИ' : '') + escapeHtml(hint) + '</button>';
    }).join('');
}
function showDetail() {
  var ph = document.getElementById('placeholderBox');
  var box = document.getElementById('detailBox');
  var prop = selected();
  var isNew = selectedId === '';

  if (!prop && !isNew) {
    ph.style.display = 'block';
    box.style.display = 'none';
    return;
  }

  ph.style.display = 'none';
  box.style.display = 'block';

  document.getElementById('cardTitle').textContent = isNew
    ? 'Новое свойство'
    : prop.title;
}

// Крупная строка карточки: «Скорость ← Protium, Aqua».
function refreshFormula() {
  var el = document.getElementById('cardFormula');
  if (!el) return;
  var prop = selected();
  var isNew = selectedId === '';
  var typed = document.getElementById('propTitle');
  var title = typed && typed.value.trim()
    ? typed.value.trim()
    : (prop ? prop.title : 'Свойство');
  var names = selectedSubstances.map(substanceName);
  el.textContent = title + ' ← ' + (names.length ? names.join(', ') : '(вещества не выбраны)');
}

function renderSelected() {
  var box = document.getElementById('selectedSubstances');
  if (!box) return;
  if (!selectedSubstances.length) {
    box.innerHTML = '<span class="chip empty">Ничего не выбрано</span>';
    renderUsage();
    return;
  }
  box.innerHTML = selectedSubstances.map(function (id) {
    return '<button type="button" class="chip" data-remove="' + Number(id) + '" title="Убрать" onclick="removeSubstance(' + Number(id) + ')">' +
      escapeHtml(substanceName(id)) + ' (' + Number(id) + ') ×</button>';
  }).join('');
  renderUsage();
}

// Список веществ выбранного тира: пересобирается при смене тира.
function renderSubstancePick() {
  var tierEl = document.getElementById('substanceTier');
  var pick = document.getElementById('substancePick');
  if (!tierEl || !pick) return;

  var tier = Number(tierEl.value) || 0;
  var previous = pick.value;
  var rows = materials
    .filter(function (m) { return Number(m.tier) === tier; })
    .sort(function (a, b) { return String(a.name).localeCompare(String(b.name)); });

  pick.innerHTML = rows.length
    ? rows.map(function (m) {
      var id = Number(m.ledgerId);
      return '<option value="' + id + '">' + escapeHtml(m.name) + ' (' + id + ')</option>';
    }).join('')
    : '<option value="">— в этом тире пусто —</option>';

  if (previous && pick.querySelector('option[value="' + previous + '"]')) pick.value = previous;

  syncPreviewFromPick();
}

// «Добавить» кладёт выбранное вещество в карточку. Повтор дубля не создаёт.
function addSubstance() {
  var pick = document.getElementById('substancePick');
  if (!pick || !pick.value) { setStatus('В этом тире нет веществ.'); return; }

  var id = Number(pick.value);
  if (selectedSubstances.indexOf(id) !== -1) { setStatus('Уже добавлено.'); return; }

  selectedSubstances.push(id);
  previewLedgerId = id;
  renderSelected();
  refreshFormula();
  renderComposition();
  setStatus('');
}

// «×» на чипе убирает вещество из карточки.
function removeSubstance(id) {
  var num = Number(id);
  var index = selectedSubstances.indexOf(num);
  if (index !== -1) selectedSubstances.splice(index, 1);

  // Состав показывал это вещество: превью возвращается к тому, что в списке выбора,
  // чтобы виджеты не расходились.
  if (previewLedgerId != null && Number(previewLedgerId) === num) syncPreviewFromPick();

  renderSelected();
  refreshFormula();
  setStatus('');
}

// Открыли карточку: селект встаёт на первое вещество карточки, состав — за ним.
// Нет валидных веществ — превью пустое, чужой состав с прошлой карточки не остаётся.
function focusCardSubstance() {
  var tierEl = document.getElementById('substanceTier');
  var pick = document.getElementById('substancePick');
  var first = selectedSubstances.length ? materialOf(selectedSubstances[0]) : null;

  if (!first) {
    renderSubstancePick();
    previewLedgerId = null;
    renderComposition();
    return;
  }

  tierEl.value = String(Number(first.tier) || 0);
  renderSubstancePick();
  var firstId = String(Number(first.ledgerId));
  if (pick.querySelector('option[value="' + firstId + '"]')) pick.value = firstId;
  syncPreviewFromPick();
}

function renderForm() {
  var prop = selected();
  var isNew = selectedId === '';

  var titleInput = document.getElementById('propTitle');
  titleInput.value = (!isNew && prop) ? prop.title : '';
  document.getElementById('propKey').value = (!isNew && prop) ? (prop.reader || '') : '';
  document.getElementById('propDescription').value = (!isNew && prop) ? (prop.description || '') : '';
  document.getElementById('propAutomatable').checked = (!isNew && prop) ? prop.automatable === true : false;
  parameterValues = (!isNew && prop && prop.params) ? Object.assign({}, prop.params) : {};
  selectedSubstances = (!isNew && prop)
    ? (prop.substances || []).map(Number)
    : [];

  var del = document.getElementById('deleteBtn');
  del.style.display = (!isNew && prop) ? 'inline-block' : 'none';
  del.textContent = 'Удалить';

  renderConsumerHints();
  updateConsumerStatus();
  renderMechanicFields(false);
  focusCardSubstance();
  renderSelected();
  refreshFormula();
}

function selectDraft(id) {
  selectedId = id;
  renderList();
  var prop = selected();
  if (!prop && id !== '') {
    showDetail();
    setStatus('');
    return;
  }
  showDetail();
  renderForm();
  setStatus('');
}

async function saveDraft() {
  var prop = selected();
  var title = document.getElementById('propTitle').value.trim();
  var reader = document.getElementById('propKey').value.trim().toLowerCase();
  if (!title) { setStatus('Введите название свойства.'); return; }
  if (!selectedSubstances.length) { setStatus('Выберите хотя бы одно вещество.'); return; }
  if (reader && !/^[a-z0-9_.-]{1,40}$/.test(reader)) {
    setStatus('Ключ: только a-z, 0-9, _, ., - (до 40 символов).');
    return;
  }

  var body = {
    title: title,
    reader: reader,
    description: document.getElementById('propDescription').value.trim(),
    automatable: !!document.getElementById('propAutomatable').checked,
    params: schemaParams(),
    substances: selectedSubstances.slice()
  };
  var updating = !!prop;
  var url = updating ? '/api/dev/properties/' + encodeURIComponent(prop.id) : '/api/dev/properties';
  try {
    var res = await fetch(url, {
      method: updating ? 'PUT' : 'POST',
      headers: { 'Content-Type': 'application/json', 'Idempotency-Key': izoIdempotencyKey() },
      body: JSON.stringify(body)
    });
    var data = await res.json();
    if (!res.ok) { setStatus(data.error || data.errors && data.errors[0] || 'Не сохранилось'); return; }
    setStatus('Сохранено: ' + data.id);
    await load();
    selectDraft(data.id);
  } catch (err) {
    setStatus('Ошибка сети: ' + err);
  }
}

async function deleteDraft() {
  var prop = selected();
  if (!prop) return;
  if (!window.confirm('Удалить свойство «' + prop.title + '»? Это необратимо.')) return;
  try {
    var res = await fetch('/api/dev/properties/' + encodeURIComponent(prop.id), {
      method: 'DELETE',
      headers: { 'Idempotency-Key': izoIdempotencyKey() }
    });
    if (!res.ok) { setStatus('Не удалось удалить'); return; }
    await load();
    selectDraft(null);
  } catch (err) {
    setStatus('Ошибка сети: ' + err);
  }
}

function renderConsumerHints() {
  var list = document.getElementById('consumerHints');
  if (!list) return;
  list.innerHTML = mechanics.map(function (m) {
    return '<option value="' + escapeHtml(m.key) + '">' + escapeHtml(m.key + ' — ' + m.title) + '</option>';
  }).join('');
}

function mechanicByKey(key) {
  var normalized = String(key || '').trim().toLowerCase();
  return mechanics.find(function (m) { return m.key === normalized; }) || null;
}

function schemaParams() {
  var mechanic = mechanicByKey(document.getElementById('propKey').value);
  // Механика ещё не появилась (или ключ чужой): параметры не теряем.
  if (!mechanic) return Object.assign({}, parameterValues);
  var result = {};
  (mechanic.parameters || []).forEach(function (p) {
    result[p.name] = parameterValues[p.name] === undefined
      ? (p.defaultValue || '')
      : parameterValues[p.name];
  });
  return result;
}

function updateConsumerStatus() {
  var el = document.getElementById('consumerStatus');
  if (!el) return;
  var key = document.getElementById('propKey').value.trim().toLowerCase();
  if (!key) {
    el.textContent = 'Ключ не задан: свойство-черновик.';
    return;
  }
  var mechanic = mechanicByKey(key);
  el.textContent = mechanic
    ? 'Механика: ' + mechanic.title + ' (' + mechanic.description + ').'
    : 'Потребителя нет: ключ сохранён, механики пока нет.';
}

function tryRandomSpec(value) {
  var text = String(value == null ? '' : value).trim();
  if (text[0] !== '{') return null;
  try {
    var spec = JSON.parse(text);
    return spec && typeof spec.rule === 'string' ? spec : null;
  } catch (error) {
    return null;
  }
}

function defaultRandomSpec() {
  return { rule: 'range', min: '1', max: '10', step: '1', values: [] };
}

function randomExample(spec) {
  var seed = Date.now();
  if (spec.rule === 'range') {
    var min = Number(spec.min || 0), max = Number(spec.max || 0), step = Math.max(1, Number(spec.step || 1));
    var steps = Math.floor((max - min) / step) + 1;
    return String(min + (seed % Math.max(1, steps)) * step);
  }
  var values = spec.values || [];
  if (!values.length) return '—';
  if (spec.rule === 'choice') return String(values[seed % values.length].value);
  var total = values.reduce(function (sum, item) { return sum + Number(item.weight || 0); }, 0);
  if (total <= 0) return '—';
  var point = seed % total;
  var cursor = 0;
  for (var i = 0; i < values.length; i++) {
    cursor += Number(values[i].weight || 0);
    if (point < cursor) return String(values[i].value);
  }
  return String(values[values.length - 1].value);
}

var RANDOM_RULE_LABELS = {
  range: 'Диапазон (ОТ–ДО)',
  weighted: 'Значения с весами',
  choice: 'Выбор из вариантов'
};

function randomEditorHtml(name, spec, unit) {
  var isRange = spec.rule === 'range';
  var fields = isRange
    ? '<div class="random-fields">' +
        '<label class="random-field">ОТ' + (unit ? ', ' + escapeHtml(unit) : '') + '<input data-random-min="' + escapeHtml(name) + '" type="text" value="' + escapeHtml(spec.min || '') + '"></label>' +
        '<label class="random-field">ДО' + (unit ? ', ' + escapeHtml(unit) : '') + '<input data-random-max="' + escapeHtml(name) + '" type="text" value="' + escapeHtml(spec.max || '') + '"></label>' +
        '<label class="random-field">ШАГ' + (unit ? ', ' + escapeHtml(unit) : '') + '<input data-random-step="' + escapeHtml(name) + '" type="text" value="' + escapeHtml(spec.step || '1') + '"></label>' +
      '</div>' +
      '<div class="random-note">Случайное целое от ОТ до ДО с шагом ШАГ.</div>' +
      '<div class="random-range"><span>ОТ</span><div class="random-range-track"><i></i></div><span>ДО</span></div>'
    : '<div class="random-values-list">' +
        (spec.values || []).map(function (item, index) {
          return '<div class="random-value-row" data-index="' + index + '">' +
            '<input data-random-value="' + escapeHtml(name) + '" data-index="' + index + '" type="text" value="' + escapeHtml(item.value || '') + '" placeholder="значение">' +
            (spec.rule === 'weighted'
              ? '<input data-random-weight="' + escapeHtml(name) + '" data-index="' + index + '" type="text" value="' + escapeHtml(item.weight || '1') + '" placeholder="вес">'
              : '') +
            '<button type="button" data-random-remove="' + escapeHtml(name) + '" data-index="' + index + '">×</button>' +
          '</div>';
        }).join('') +
      '</div>' +
      '<button type="button" data-random-add="' + escapeHtml(name) + '">+ значение</button>' +
      '<div class="random-note">' + (spec.rule === 'weighted'
        ? 'Чем больше вес, тем чаще выпадает значение.'
        : 'Все варианты равновероятны.') + '</div>';
  return '<div class="random-editor" data-random-editor="' + escapeHtml(name) + '">' +
    '<label class="random-field">Правило<select data-random-rule="' + escapeHtml(name) + '">' +
      Object.keys(RANDOM_RULE_LABELS).map(function (rule) {
        return '<option value="' + rule + '"' + (spec.rule === rule ? ' selected' : '') + '>' +
          RANDOM_RULE_LABELS[rule] + '</option>';
      }).join('') + '</select></label>' +
    fields +
    '<div class="random-preview">Пример: <b data-random-example="' + escapeHtml(name) + '">' +
      escapeHtml(randomExample(spec)) + '</b>' +
      '<button type="button" data-random-roll="' + escapeHtml(name) + '">Ещё бросок</button></div>' +
    '</div>';
}

function renderMechanicFields(reset) {
  var box = document.getElementById('mechanicParams');
  if (!box) return;
  var mechanic = mechanicByKey(document.getElementById('propKey').value);
  var parameters = (mechanic && mechanic.parameters) || [];
  if (!parameters.length) {
    // Механики нет: значения из файла не трогаем, иначе сохранение их сотрёт.
    box.innerHTML = '';
    return;
  }

  if (reset) parameterValues = {};
  var filtered = {};
  parameters.forEach(function (p) {
    filtered[p.name] = parameterValues[p.name] === undefined
      ? (p.defaultValue || '')
      : parameterValues[p.name];
  });
  parameterValues = filtered;

  box.innerHTML = '<div class="tier-title">Параметры механики</div>' + parameters.map(function (p) {
    var value = parameterValues[p.name] === undefined ? (p.defaultValue || '') : parameterValues[p.name];
    var spec = p.kind === 'number' ? tryRandomSpec(value) : null;
    if (spec) parameterValues[p.name] = JSON.stringify(spec);
    var control;
    if (p.kind === 'select') {
      var labels = p.optionLabels || [];
      control = '<select data-param="' + escapeHtml(p.name) + '">' +
        (p.options || []).map(function (option, index) {
          return '<option value="' + escapeHtml(option) + '"' +
            (option === value ? ' selected' : '') + '>' +
            escapeHtml(labels[index] || option) + '</option>';
        }).join('') + '</select>';
    } else if (p.kind === 'number') {
      control = '<label class="note"><input type="checkbox" data-random-toggle="' + escapeHtml(p.name) + '"' +
        (spec ? ' checked' : '') + '> случайно</label>' +
        '<input data-param="' + escapeHtml(p.name) + '" type="text" value="' +
          escapeHtml(spec ? (spec.min || '0') : value) + '" placeholder="' + escapeHtml(p.defaultValue || '') + '"' +
          (spec ? ' disabled' : '') + '>' +
        (p.unit ? '<span class="unit">' + escapeHtml(p.unit) + '</span>' : '') +
        (spec ? randomEditorHtml(p.name, spec, p.unit || '') : '');
    } else if (p.kind === 'ledger') {
      var substances = materials.slice().sort(function (a, b) {
        return Number(a.ledgerId) - Number(b.ledgerId);
      });
      control = '<select data-param="' + escapeHtml(p.name) + '">' +
        substances.map(function (m) {
          var id = String(Number(m.ledgerId));
          return '<option value="' + id + '"' + (id === String(value) ? ' selected' : '') + '>' +
            escapeHtml(m.name) + ' (' + id + ')</option>';
        }).join('') + '</select>';
    } else {
      control = '<input data-param="' + escapeHtml(p.name) + '" type="text" value="' + escapeHtml(value) +
        '" placeholder="' + escapeHtml(p.defaultValue || '') + '">';
    }
    return '<label class="field"><span>' + escapeHtml(p.title) + ' (' + escapeHtml(p.name) + ')</span>' +
      control +
      '<span class="note">' + escapeHtml(p.description || '') + '</span></label>';
  }).join('');

  box.querySelectorAll('[data-random-toggle]').forEach(function (toggle) {
    toggle.addEventListener('change', function () {
      var name = toggle.dataset.randomToggle;
      if (toggle.checked) {
        parameterValues[name] = JSON.stringify(defaultRandomSpec());
      } else {
        var spec = tryRandomSpec(parameterValues[name]);
        parameterValues[name] = spec ? (spec.min || '0') : '0';
      }
      renderMechanicFields(false);
      scheduleSpeedCalc();
    });
  });

  function updateRandom(name, mutate) {
    var spec = tryRandomSpec(parameterValues[name]) || defaultRandomSpec();
    mutate(spec);
    parameterValues[name] = JSON.stringify(spec);
    var example = box.querySelector('[data-random-example="' + name + '"]');
    if (example) example.textContent = 'пример: ' + randomExample(spec);
    scheduleSpeedCalc();
  }

  box.querySelectorAll('[data-random-rule]').forEach(function (select) {
    select.addEventListener('change', function () {
      updateRandom(select.dataset.randomRule, function (spec) { spec.rule = select.value; });
      renderMechanicFields(false);
    });
  });
  box.querySelectorAll('[data-random-min], [data-random-max], [data-random-step]').forEach(function (input) {
    input.addEventListener('input', function () {
      var name = input.dataset.randomMin || input.dataset.randomMax || input.dataset.randomStep;
      updateRandom(name, function (spec) {
        if (input.dataset.randomMin) spec.min = input.value;
        if (input.dataset.randomMax) spec.max = input.value;
        if (input.dataset.randomStep) spec.step = input.value;
      });
    });
  });
  box.querySelectorAll('[data-random-value], [data-random-weight]').forEach(function (input) {
    input.addEventListener('input', function () {
      var name = input.dataset.randomValue || input.dataset.randomWeight;
      updateRandom(name, function (spec) {
        var item = spec.values[Number(input.dataset.index)];
        if (!item) return;
        if (input.dataset.randomValue) item.value = input.value;
        else item.weight = input.value;
      });
    });
  });
  box.querySelectorAll('[data-random-add]').forEach(function (button) {
    button.addEventListener('click', function () {
      var name = button.dataset.randomAdd;
      updateRandom(name, function (spec) { spec.values.push({ value: '1', weight: '1' }); });
      renderMechanicFields(false);
    });
  });
  box.querySelectorAll('[data-random-remove]').forEach(function (button) {
    button.addEventListener('click', function () {
      var name = button.dataset.randomRemove;
      updateRandom(name, function (spec) { spec.values.splice(Number(button.dataset.index), 1); });
      renderMechanicFields(false);
    });
  });
  box.querySelectorAll('[data-random-roll]').forEach(function (button) {
    button.addEventListener('click', function () {
      var name = button.dataset.randomRoll;
      var spec = tryRandomSpec(parameterValues[name]) || defaultRandomSpec();
      var example = box.querySelector('[data-random-example="' + name + '"]');
      if (example) example.textContent = randomExample(spec);
    });
  });

  box.querySelectorAll('[data-param]').forEach(function (control) {
    control.addEventListener(control.tagName === 'SELECT' ? 'change' : 'input', function () {
      parameterValues[control.dataset.param] = control.value;
      scheduleSpeedCalc();
    });
  });

  if (mechanic && mechanic.key === 'speed') {
    box.insertAdjacentHTML('beforeend',
      '<div class="tier-title">Скорость, ед./ч</div>' +
      '<div class="note">Скорость — расстояние в единицах за час. Направление любое, 0–359°, скорость от угла не зависит; точность направления 1°.</div>' +
      '<div class="note">Скорость, ед./ч:</div>' +
      '<label class="field"><span>Полезная масса</span>' +
      '<input id="speedCalcUseful" type="text" value="1000"></label>' +
      '<label class="field"><span>Масса корабля</span>' +
      '<input id="speedCalcMass" type="text" value="1000"></label>' +
      '<label class="field"><span>Общая масса</span>' +
      '<input id="speedCalcTotalMass" type="text" value="1000"></label>' +
      '<label class="field"><span>Масса груза</span>' +
      '<input id="speedCalcCargo" type="text" value="0"></label>' +
      '<div class="note" id="speedCalcShip">Груз и общая масса подставляются с корабля, если мостик уже открыт. Закон делит на всю массу, включая груз. Нет полезной массы — скорость 0.</div>' +
      '<div class="note" id="speedCalcResult">—</div>');
    ['speedCalcUseful', 'speedCalcMass', 'speedCalcTotalMass', 'speedCalcCargo'].forEach(function (id) {
      var input = document.getElementById(id);
      if (input) input.addEventListener('input', scheduleSpeedCalc);
    });
    scheduleSpeedCalc();
    applyShipSpeedSample();
  }
}

async function applyShipSpeedSample() {
  var cargo = document.getElementById('speedCalcCargo');
  var total = document.getElementById('speedCalcTotalMass');
  var mass = document.getElementById('speedCalcMass');
  var note = document.getElementById('speedCalcShip');
  if (!cargo || !total || !mass) return;
  var key = '';
  try { key = localStorage.getItem('izo_api_key') || ''; } catch (err) { key = ''; }
  if (!key) return;
  try {
    var res = await fetch('/api/ship/fuel', { headers: { Authorization: 'Bearer ' + key } });
    var data = await res.json().catch(function () { return {}; });
    if (!res.ok || data.cargoMass == null || data.cargoMass === '' || data.totalMass == null || data.totalMass === '') {
      if (note) note.textContent = 'Груз корабля не прочитан. Массы можно ввести вручную.';
      return;
    }
    cargo.value = String(data.cargoMass);
    total.value = String(data.totalMass);
    if ((parameterValues.mass_mode || 'total') === 'total')
      mass.value = String(data.totalMass);
    if (note) note.textContent = 'Груз и общая масса взяты с корабля игрока. Полезная масса задаётся здесь.';
    scheduleSpeedCalc();
  } catch (err) {
    if (note) note.textContent = 'Груз корабля не прочитан. Массы можно ввести вручную.';
  }
}

var speedCalcTimer = 0;

function scheduleSpeedCalc() {
  clearTimeout(speedCalcTimer);
  speedCalcTimer = setTimeout(runSpeedCalc, 250);
}

async function runSpeedCalc() {
  var result = document.getElementById('speedCalcResult');
  if (!result || !mechanicByKey('speed')) return;
  var body = {
    params: schemaParams(),
    usefulMass: document.getElementById('speedCalcUseful').value.trim(),
    mass: document.getElementById('speedCalcMass').value.trim(),
    totalMass: document.getElementById('speedCalcTotalMass').value.trim(),
    cargoMass: document.getElementById('speedCalcCargo').value.trim(),
    seed: Date.now()
  };
  try {
    var res = await fetch('/api/dev/mechanics/speed/calc', {
      method: 'POST',
      headers: { 'Content-Type': 'application/json' },
      body: JSON.stringify(body)
    });
    var data = await res.json().catch(function () { return {}; });
    if (!res.ok) {
      result.textContent = data.error || 'Не удалось посчитать.';
      return;
    }
    result.textContent = 'Скорость, ед./ч: ' + data.speed;
  } catch (err) {
    result.textContent = 'Ошибка сети: ' + err;
  }
}

async function seedExamples() {
  if (!window.confirm('Загрузить примеры свойств? Существующие не перезаписываются.')) return;
  try {
    var res = await fetch('/api/dev/properties/seed-examples', {
      method: 'POST',
      headers: { 'Idempotency-Key': izoIdempotencyKey() }
    });
    var data = await res.json();
    if (!res.ok) { setStatus(data.error || 'Не удалось загрузить примеры'); return; }
    await load();
    selectDraft(null);
    setStatus('Добавлено примеров: ' + (data.seeded || 0));
  } catch (err) {
    setStatus('Ошибка сети: ' + err);
  }
}

async function clearAll() {
  if (!window.confirm('Удалить все свойства? Это необратимо.')) return;
  try {
    var res = await fetch('/api/dev/properties/clear-all', {
      method: 'POST',
      headers: { 'Idempotency-Key': izoIdempotencyKey() }
    });
    var data = await res.json();
    if (!res.ok) { setStatus(data.error || 'Не удалось очистить'); return; }
    await load();
    selectDraft(null);
    setStatus('Удалено свойств: ' + (data.cleared || 0));
  } catch (err) {
    setStatus('Ошибка сети: ' + err);
  }
}

async function load() {
  var ok = true;
  try {
    var res = await fetch('/api/dev/properties');
    if (!res.ok) throw new Error('HTTP ' + res.status);
    var data = await res.json();
    properties = data.properties || [];
  } catch (err) {
    properties = [];
    ok = false;
    setStatus(LOAD_ERROR);
  }
  try {
    var mat = await fetch('/api/dev/materials');
    if (mat.ok) materials = await mat.json();
  } catch (err) {
    materials = [];
  }
  try {
    var mech = await fetch('/api/dev/mechanics');
    if (mech.ok) {
      var payload = await mech.json();
      mechanics = Array.isArray(payload) ? payload : [];
    }
  } catch (err) {
    mechanics = [];
  }
  renderConsumerHints();
  updateConsumerStatus();
  return ok;
}

// Ввод в поле названия сразу меняет крупную строку «Название ← вещества».
document.getElementById('propTitle').addEventListener('input', refreshFormula);
document.getElementById('propKey').addEventListener('input', function () {
  parameterValues = {};
  updateConsumerStatus();
  renderMechanicFields(true);
});
document.getElementById('substanceTier').addEventListener('change', renderSubstancePick);
document.getElementById('substancePick').addEventListener('change', syncPreviewFromPick);
document.getElementById('substanceAdd').addEventListener('click', addSubstance);

load()
  .catch(function () { return false; })
  .then(function (ok) {
    // selectDraft() очищает статус, поэтому сообщение о сбое ставим после него.
    selectDraft(null);
    renderSubstancePick();
    if (ok === false) setStatus(LOAD_ERROR);
  });
