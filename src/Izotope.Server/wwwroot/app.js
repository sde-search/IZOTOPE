/**
 * Диагностический web-клиент для обзора сгенерированного мира IZOTOPE.
 * Запрашивает /api/world/overview и отображает состояние мира.
 */
async function loadOverview() {
  const content = document.getElementById('content');
  content.innerHTML = '<p class="loading">Загрузка...</p>';

  try {
    const res = await fetch('/api/world/overview');
    if (!res.ok) {
      throw new Error(`HTTP ${res.status}: ${res.statusText}`);
    }
    const data = await res.json();
    render(data);
  } catch (err) {
    content.innerHTML = `<p class="empty-state">Ошибка: ${escapeHtml(err.message)}</p>`;
  }
}

function render(data) {
  const parts = [];

  // Статус мира
  if (data.isWorldGenerated) {
    parts.push(
      `<div class="world-status"><span class="label">Статус мира:</span> ` +
      `<span class="value">Сгенерирован</span></div>`
    );
  } else {
    parts.push(
      `<div class="world-status"><span class="label">Статус мира:</span> ` +
      `<span style="color:#f85149;font-weight:600;">Мир ещё не создан</span></div>`
    );
  }

  // Закон сохранения материи
  if (data.conservationSummary) {
    const cs = data.conservationSummary;
    const balanceStatus = cs.isBalanced
      ? '<span style="color:#3fb950;font-weight:600;">Баланс сходится ✓</span>'
      : '<span style="color:#f85149;font-weight:600;">ДИСБАЛАНС ✗</span>';

    parts.push(
      `<div class="conservation">` +
      `<h2>Закон сохранения материи</h2>` +
      `<div class="conservation-grid">` +
      `<div class="conservation-item">` +
        `<label>Всего эмитировано (BIG_BANG)</label>` +
        `<span class="value">${formatInt(cs.totalEmitted)}</span>` +
      `</div>` +
      `<div class="conservation-item">` +
        `<label>Выделено сущностям</label>` +
        `<span class="value">${formatInt(cs.allocatedToEntities)}</span>` +
      `</div>` +
      `<div class="conservation-item">` +
        `<label>Остаток (FREE_SPACE)</label>` +
        `<span class="value">${formatInt(cs.remainingFreeSpace)}</span>` +
      `</div>` +
      `<div class="conservation-item">` +
        `<label>Статус</label>` +
        `<span>${balanceStatus}</span>` +
      `</div>` +
      `</div>`
    );

    // Таблица распределения по шаблонам
    if (cs.allocatedByTemplate && cs.allocatedByTemplate.length > 0) {
      parts.push(renderTable(
        ['Шаблон', 'Количество', 'Выделено материи'],
        cs.allocatedByTemplate.map(a => [
          escapeHtml(a.templateName),
          formatInt(a.entityCount),
          formatInt(a.allocatedMass)
        ])
      ));
    }
    parts.push('</div>');
  }

  // Координаты корабля
  if (data.playerShip) {
    parts.push(
      `<div class="coords">` +
      `<div class="coord-item"><label>ID корабля</label><br><span>${escapeHtml(data.playerShip.entityId)}</span></div>` +
      `<div class="coord-item"><label>X</label><br><span>${formatInt(data.playerShip.x)}</span></div>` +
      `<div class="coord-item"><label>Y</label><br><span>${formatInt(data.playerShip.y)}</span></div>` +
      `</div>`
    );
  }

  // Таблица сущностей
  parts.push('<h2>Сущности по шаблонам</h2>');
  if (data.entityTemplateCounts && data.entityTemplateCounts.length > 0) {
    parts.push(renderTable(
      ['Шаблон', 'Количество'],
      data.entityTemplateCounts.map(e => [escapeHtml(e.templateName), formatInt(e.count)])
    ));
  } else {
    parts.push('<p class="empty-state">Нет данных о сущностях</p>');
  }

  // Таблица вещества
  parts.push('<h2>Распределение вещества</h2>');
  if (data.substanceLocations && data.substanceLocations.length > 0) {
    parts.push(renderTable(
      ['Сущность', 'X', 'Y', 'Вещество', 'Количество'],
      data.substanceLocations.map(s => [
        escapeHtml(s.entityName),
        formatInt(s.x),
        formatInt(s.y),
        escapeHtml(s.substanceName),
        escapeHtml(s.amount)
      ])
    ));
  } else {
    parts.push('<p class="empty-state">Нет данных о веществе</p>');
  }

  document.getElementById('content').innerHTML = parts.join('\n');
}

function renderTable(headers, rows) {
  const thead = headers.map(h => `<th>${h}</th>`).join('');
  const tbody = rows.map(r => `<tr>${r.map(c => `<td>${c}</td>`).join('')}</tr>`).join('');
  return `<table><thead><tr>${thead}</tr></thead><tbody>${tbody}</tbody></table>`;
}

function formatInt(n) {
  if (typeof n === 'bigint') return n.toString();
  if (typeof n === 'number') return Number.isInteger(n) ? n.toLocaleString('ru-RU') : n.toString();
  return String(n);
}

function escapeHtml(str) {
  const div = document.createElement('div');
  div.appendChild(document.createTextNode(str));
  return div.innerHTML;
}

// Загружаем при старте
loadOverview();