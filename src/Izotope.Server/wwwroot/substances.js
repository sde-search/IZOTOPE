function formatInt(n) {
  if (typeof n === 'bigint') return n.toString();
  if (typeof n === 'number') return Number.isInteger(n) ? n.toLocaleString('ru-RU') : n.toString();
  return String(n);
}

function escapeHtml(str) {
  var d = document.createElement('div');
  d.appendChild(document.createTextNode(str));
  return d.innerHTML;
}

function renderTierIcon(tier) {
  if (tier === 'tier0') return '<span style="color:#d48c46;" title="Прекурсор (T0)">⬡</span>';
  if (tier === 'tier1') return '<span style="color:#6e9c76;" title="Первичное соединение (T1)">▫</span>';
  if (tier === 'tier2') return '<span style="color:#4d9dc9;" title="Промышленный материал (T2)">◻</span>';
  if (tier === 'tier3') return '<span style="color:#9b6bc0;" title="Природный конгломерат (T3)">◆</span>';
  return '';
}

function renderSubstanceRows(rows) {
  if (!rows.length) return '<p class="empty-state">Нет проводок.</p>';
  var body = rows.map(function(row) {
    var mark = row.tier !== 'tier0'
      ? '<span class="status-warn">синтез</span>'
      : (row.balanced ? '<span class="status-ok">сходится</span>' : '<span class="status-danger">дисбаланс</span>');
    var prefix = renderTierIcon(row.tier);
    var nameOnly = row.name.indexOf('_') >= 0 ? row.name.split('_').slice(1).join('_') : row.name;
    return '<tr><td>' + escapeHtml(row.ledgerId) + '</td>' +
      '<td>' + substanceIconImg(row.ledgerId, 16) + ' ' + prefix + ' ' + escapeHtml(nameOnly) + '</td>' +
      '<td>' + formatInt(row.created) + '</td><td>' + formatInt(row.free) + '</td><td>' +
      formatInt(row.vault) + '</td><td>' + formatInt(row.entropy) + '</td><td>' + mark + '</td></tr>';
  }).join('');
  return '<table><thead><tr><th>Ledger</th><th>Вещество</th><th>Создано</th><th>Свободно</th><th>Сейф</th><th>Энтропия</th><th>Баланс</th></tr></thead><tbody>' +
    body + '</tbody></table>';
}

function renderBodySummary(rows) {
  if (!rows.length) return '<p class="empty-state">Нет данных по телам и средам.</p>';
  var body = rows.map(function(row) {
    return '<tr><td>' + escapeHtml(row.bodyKind) + '</td><td>' + escapeHtml(row.ledgerId) + '</td>' +
      '<td>' + substanceIconImg(row.ledgerId, 16) + ' ' + escapeHtml(row.substanceName) + '</td><td>' +
      formatInt(row.amount) + '</td></tr>';
  }).join('');
  return '<table><thead><tr><th>Вид тела / среды</th><th>Ledger</th><th>Конгломерат / материал</th><th>Квантов</th></tr></thead><tbody>' +
    body + '</tbody></table>';
}

async function loadLedger() {
  var el = document.getElementById('ledgerContent');
  try {
    var res = await fetch('/api/world/substances');
    if (!res.ok) throw new Error('HTTP ' + res.status);
    var data = await res.json();
    var rows = Array.isArray(data) ? data : (data.substances || []);
    var bodies = Array.isArray(data) ? [] : (data.byBodyKind || []);

    var t0 = rows.filter(function(r) { return r.tier === 'tier0'; });
    var t1 = rows.filter(function(r) { return r.tier === 'tier1'; });
    var t2 = rows.filter(function(r) { return r.tier === 'tier2'; });
    var t3 = rows.filter(function(r) { return r.tier === 'tier3'; });

    el.innerHTML =
      '<h2>Сводка по видам тел и сред</h2>' + renderBodySummary(bodies) +
      '<h2><span style="color:#d48c46;">⬡</span> Ярус 0 — Прекурсоры (1..8)</h2>' + renderSubstanceRows(t0) +
      '<h2><span style="color:#6e9c76;">▫</span> Ярус 1 — Первичные соединения (101..112)</h2>' + renderSubstanceRows(t1) +
      '<h2><span style="color:#4d9dc9;">◻</span> Ярус 2 — Промышленные материалы (201..216)</h2>' + renderSubstanceRows(t2) +
      '<h2><span style="color:#9b6bc0;">◆</span> Ярус 3 — Природные конгломераты (301..322)</h2>' + renderSubstanceRows(t3);
  } catch (err) {
    el.innerHTML = '<p class="empty-state">Ошибка: ' + escapeHtml(err.message) + '</p>';
  }
}

loadLedger();