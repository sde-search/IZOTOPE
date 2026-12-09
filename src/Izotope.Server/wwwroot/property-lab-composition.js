// Состав вещества и «Где используется» для конструктора свойств.
// Скрипт подключается до `/property-lab.js`: общие `materials`, `properties` и
// `selectedSubstances` объявлены там, а функции этого файла вызываются после загрузки данных.

// Глубина раскрытия рецепта: T3 → T2 → T1 → T0 с запасом.
var MAX_COMPOSITION_DEPTH = 5;

// Вещество, для которого показываем состав под селектом.
var previewLedgerId = null;

function tierTitle(tier) {
  return ['прекурсор', 'соединение', 'материал', 'конгломерат'][Number(tier)] || '';
}

function materialOf(id) {
  if (id == null) return null;
  return materials.find(function (m) { return Number(m.ledgerId) === Number(id); }) || null;
}

// Имена веществ берём из API: они английские (Protium, Anchor).
function substanceName(id) {
  if (id == null) return '?';
  var m = materialOf(id);
  return (m && m.name) ? m.name : ('#' + id);
}

// Единственная точка синхронизации: состав описывает вещество из списка выбора.
function syncPreviewFromPick() {
  var pick = document.getElementById('substancePick');
  previewLedgerId = pick && pick.value ? Number(pick.value) : null;
  renderComposition();
}

// Строка дерева: имя, тир, выход собственной партии ступени и количество частей.
function compositionRowHtml(name, tierLabel, outputLabel, amount, level) {
  var plain = name +
    (tierLabel ? ' ' + tierLabel : '') +
    (outputLabel ? ' · ' + outputLabel : '') +
    ' · ' + amount;
  return '<div class="comp-row l' + level + '" title="' + escapeHtml(plain) + '">' +
    '<span class="comp-name">' + escapeHtml(name) + '</span>' +
    (tierLabel ? ' <span class="comp-base">' + escapeHtml(tierLabel) + '</span>' : '') +
    (outputLabel ? ' · <span class="comp-batch">' + escapeHtml(outputLabel) + '</span>' : '') +
    ' · <span class="comp-amount">' + escapeHtml(amount) + '</span>' +
  '</div>';
}

// Рецепт деревом до прекурсоров. `visited` — вещества текущей ветки: цикл A → B → A
// обрывается, глубина ограничена `MAX_COMPOSITION_DEPTH`.
function compositionRows(inputs, depth, rows, visited) {
  if (depth > MAX_COMPOSITION_DEPTH) return;
  var level = Math.min(depth, MAX_COMPOSITION_DEPTH);

  inputs.forEach(function (input) {
    var rawId = input ? input.ledgerId : null;
    var child = rawId == null ? null : materialOf(rawId);
    var name = (child && child.name) ? child.name : (rawId == null ? '?' : '#' + rawId);
    var amount = (input && input.amount != null) ? input.amount : '?';
    var tier = child ? Number(child.tier) : null;
    var outputLabel = (tier > 0 && child.outputAmount) ? 'выход ' + child.outputAmount : '';

    rows.push(compositionRowHtml(name, tier == null ? '' : tierTitle(tier), outputLabel, amount, level));

    if (!child || !child.inputs || !child.inputs.length) return;
    var key = String(rawId);
    if (visited.has(key)) {
      rows.push('<div class="comp-row l' + Math.min(depth + 1, MAX_COMPOSITION_DEPTH) + '">' +
        '<span class="comp-base">цикл рецепта — дальше не раскрываем</span></div>');
      return;
    }
    var next = new Set(visited);
    next.add(key);
    compositionRows(child.inputs, depth + 1, rows, next);
  });
}

// Множитель точной партии: сколько выходов ступени нужно на одну точную партию.
function batchFactorLabel(batch, outputAmount) {
  var total = Number(batch);
  var output = Number(outputAmount);
  if (!total || !output || total % output !== 0) return '';
  return ' (' + (total / output) + ' × выход ' + output + ')';
}

// Точный итог прекурсоров на партию — поля `precursors` и `batch` из ответа API.
function precursorTotalsHtml(material) {
  var precursors = material.precursors || [];
  if (!precursors.length) return '';

  var batch = material.batch != null ? material.batch : material.outputAmount;
  var parts = precursors.map(function (pair) {
    var id = pair ? pair.ledgerId : null;
    var amount = (pair && pair.amount != null) ? pair.amount : '?';
    return escapeHtml(substanceName(id)) + ' ' + escapeHtml(amount);
  });
  return '<div class="preview-total">Итого на точную партию ' +
    escapeHtml(batch == null ? '?' : batch) +
    batchFactorLabel(batch, material.outputAmount) + ': ' + parts.join(', ') + '</div>';
}

// Заголовок с выходом корня, дерево рецепта и точный итог по прекурсорам.
function renderComposition() {
  var box = document.getElementById('substancePreview');
  if (!box) return;
  var material = previewLedgerId == null ? null : materialOf(previewLedgerId);
  if (!material) { box.innerHTML = ''; return; }

  var inputs = material.inputs || [];
  var tier = Number(material.tier);
  var tierLabel = tierTitle(tier);
  var rootOutput = material.outputAmount || material.batch;
  var id = material.ledgerId == null ? '?' : Number(material.ledgerId);

  var head = '<div class="preview-head">Состав · ' + escapeHtml(material.name || ('#' + id)) +
    ' (' + escapeHtml(id) +
    (tierLabel ? ' · ' + escapeHtml(tierLabel) : '') + ')' +
    (rootOutput ? ' · выход ' + escapeHtml(rootOutput) : '') + '</div>';

  var rows = [];
  if (!inputs.length) {
    rows.push('<div class="comp-row"><span class="comp-base">' +
      (tier === 0 ? 'чистый прекурсор, не собирается' : 'рецепт не найден') + '</span></div>');
  } else {
    compositionRows(inputs, 1, rows, new Set([String(material.ledgerId)]));
  }

  box.innerHTML = head + rows.join('') + precursorTotalsHtml(material);
}

// «Где используется»: в каких других свойствах уже есть это вещество.
function renderUsage() {
  var box = document.getElementById('usageBlock');
  if (!box) return;
  if (!selectedSubstances.length) {
    box.innerHTML = '<span class="usage-none">Добавьте вещество, чтобы увидеть, где оно уже используется.</span>';
    return;
  }

  box.innerHTML = selectedSubstances.map(function (id) {
    var others = properties.filter(function (property) {
      if (property.id === selectedId) return false;
      return (property.substances || []).some(function (substance) {
        return Number(substance) === Number(id);
      });
    });
    var list = others.length
      ? others.map(function (property) {
        return escapeHtml(property.title) + (property.draft ? ' <span class="usage-sub">(черновик)</span>' : '');
      }).join(', ')
      : '<span class="usage-none">больше нигде не используется</span>';
    return '<div class="usage-row"><span class="usage-name">' + escapeHtml(substanceName(id)) + '</span>: ' + list + '</div>';
  }).join('');
}
