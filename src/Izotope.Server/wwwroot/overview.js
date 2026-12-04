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

  parts.push(
    '<p class="service-note">Служебные страницы: <a href="/map.html">Карта галактики</a> · <a href="/substances.html">Реестр 58 веществ</a></p>'
  );

  if (data.isWorldGenerated) {
    parts.push(
      '<div class="world-status"><span class="label">Статус мира</span> ' +
      '<span class="value status-ok">ПУСТОТА ДЕРЖИТ ФОРМУ</span></div>'
    );
  } else {
    parts.push(
      '<div class="world-status"><span class="label">Статус мира</span> ' +
      '<span class="status-danger">МИР ЕЩЁ НЕ СОЗДАН</span></div>'
    );
  }

  // Закон сохранения
  if (data.conservationSummary) {
    var cs = data.conservationSummary;
    var balanceStatus = cs.isBalanced
      ? '<span class="status-ok">БАЛАНС СХОДИТСЯ</span>'
      : '<span class="status-danger">ДИСБАЛАНС</span>';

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
      '<div class="coords" id="playerGlyphBlock">' +
      '<div class="coord-item"><label>Корабль</label><br><span>' + escapeHtml(data.playerShip.entityId) + '</span></div>' +
      '<div class="coord-item"><label>Сектор</label><br><span id="playerGlyph">сектор скрыт</span></div>' +
      '<p class="service-note"><a href="/substances.html">Реестр веществ</a>. Служебная страница, не мостик.</p>' +
      '</div>'
    );
  }

  // Таблица сущностей
  parts.push('<h2>Сущности по шаблонам</h2>');
  parts.push('<p class="service-note">Служебная карта. Не канал связи.</p>');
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
  if (data.playerShip) loadPlayerGlyph();
}

async function loadPlayerGlyph() {
  var slot = document.getElementById('playerGlyph');
  if (!slot || !IZOTOPE.apiKey) return;
  try {
    var res = await fetch('/api/glyphs/self', {
      headers: { 'Authorization': 'Bearer ' + IZOTOPE.apiKey },
    });
    if (!res.ok) return;
    var data = await res.json();
    slot.innerHTML = data.glyph ? glyphUnit(data.glyph) : 'сектор скрыт';
  } catch { /* сектор остаётся скрытым */ }
}

function renderTable(headers, rows) {
  var thead = headers.map(function(h) { return '<th>' + h + '</th>'; }).join('');
  var tbody = rows.map(function(r) { return '<tr>' + r.map(function(c) { return '<td>' + c + '</td>'; }).join('') + '</tr>'; }).join('');
  return '<table><thead><tr>' + thead + '</tr></thead><tbody>' + tbody + '</tbody></table>';
}