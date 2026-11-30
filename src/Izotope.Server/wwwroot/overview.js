/**
 * IZOTOPE — вкладка «Обзор мира».
 */

async function loadOverview() {
  const el = document.getElementById('overviewContent');
  if (!el) return;
  el.innerHTML = '<p class="loading">Загрузка...</p>';

  try {
    const res = await fetch('/api/world/overview');
    if (!res.ok) throw new Error('HTTP ' + res.status);
    const data = await res.json();
    renderOverview(data, el);
  } catch (err) {
    el.innerHTML = `<p class="empty-state">Ошибка: ${escapeHtml(err.message)}</p>`;
  }
}

function renderOverview(data, el) {
  const parts = [];

  if (data.isWorldGenerated) {
    parts.push(
      '<div class="world-status"><span class="label">Статус мира:</span> ' +
      '<span class="value">Сгенерирован</span></div>'
    );
  } else {
    parts.push(
      '<div class="world-status"><span class="label">Статус мира:</span> ' +
      '<span style="color:#f85149;font-weight:600;">Мир ещё не создан</span></div>'
    );
  }

  // Закон сохранения
  if (data.conservationSummary) {
    var cs = data.conservationSummary;
    var balanceStatus = cs.isBalanced
      ? '<span style="color:#3fb950;font-weight:600;">Баланс сходится ✓</span>'
      : '<span style="color:#f85149;font-weight:600;">ДИСБАЛАНС ✗</span>';

    parts.push(
      '<div class="conservation">' +
      '<h2>Закон сохранения материи</h2>' +
      '<div class="conservation-grid">' +
      '<div class="conservation-item"><label>Всего эмитировано (BIG_BANG)</label><span class="value">' + formatInt(cs.totalEmitted) + '</span></div>' +
      '<div class="conservation-item"><label>Выделено сущностям</label><span class="value">' + formatInt(cs.allocatedToEntities) + '</span></div>' +
      '<div class="conservation-item"><label>Остаток (FREE_SPACE)</label><span class="value">' + formatInt(cs.remainingFreeSpace) + '</span></div>' +
      '<div class="conservation-item"><label>Статус</label>' + balanceStatus + '</div>' +
      '</div>'
    );

    if (cs.allocatedByTemplate && cs.allocatedByTemplate.length > 0) {
      parts.push(renderTable(
        ['Шаблон', 'Количество', 'Выделено материи'],
        cs.allocatedByTemplate.map(function(a) {
          return [escapeHtml(a.templateName), formatInt(a.entityCount), formatInt(a.allocatedMass)];
        })
      ));
    }
    parts.push('</div>');
  }

  // Координаты корабля
  if (data.playerShip) {
    parts.push(
      '<div class="coords">' +
      '<div class="coord-item"><label>ID корабля</label><br><span>' + escapeHtml(data.playerShip.entityId) + '</span></div>' +
      '<div class="coord-item"><label>X</label><br><span>' + formatInt(data.playerShip.x) + '</span></div>' +
      '<div class="coord-item"><label>Y</label><br><span>' + formatInt(data.playerShip.y) + '</span></div>' +
      '</div>'
    );
  }

  // Таблица сущностей
  parts.push('<h2>Сущности по шаблонам</h2>');
  if (data.entityTemplateCounts && data.entityTemplateCounts.length > 0) {
    parts.push(renderTable(
      ['Шаблон', 'Количество'],
      data.entityTemplateCounts.map(function(e) { return [escapeHtml(e.templateName), formatInt(e.count)]; })
    ));
  } else {
    parts.push('<p class="empty-state">Нет данных о сущностях</p>');
  }

  // Распределение вещества
  parts.push('<h2>Распределение вещества</h2>');
  if (data.substanceLocations && data.substanceLocations.length > 0) {
    parts.push(renderTable(
      ['Сущность', 'X', 'Y', 'Вещество', 'Количество'],
      data.substanceLocations.map(function(s) {
        return [escapeHtml(s.entityName), formatInt(s.x), formatInt(s.y), escapeHtml(s.substanceName), escapeHtml(s.amount)];
      })
    ));
  } else {
    parts.push('<p class="empty-state">Нет данных о веществе</p>');
  }

  el.innerHTML = parts.join('\n');
}

function renderTable(headers, rows) {
  var thead = headers.map(function(h) { return '<th>' + h + '</th>'; }).join('');
  var tbody = rows.map(function(r) { return '<tr>' + r.map(function(c) { return '<td>' + c + '</td>'; }).join('') + '</tr>'; }).join('');
  return '<table><thead><tr>' + thead + '</tr></thead><tbody>' + tbody + '</tbody></table>';
}