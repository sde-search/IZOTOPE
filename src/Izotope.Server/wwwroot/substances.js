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

function renderRows(rows) {
  if (!rows.length) return '<p class="empty-state">Нет проводок.</p>';
  var body = rows.map(function(row) {
    var mark = row.tier === 'compound'
      ? '<span class="status-warn">синтез</span>'
      : (row.balanced ? '<span class="status-ok">сходится</span>' : '<span class="status-danger">дисбаланс</span>');
    return '<tr><td>' + escapeHtml(row.ledgerId) + '</td><td>' + escapeHtml(row.name) + '</td><td>' +
      formatInt(row.created) + '</td><td>' + formatInt(row.free) + '</td><td>' + formatInt(row.vault) +
      '</td><td>' + formatInt(row.entropy) + '</td><td>' + mark + '</td></tr>';
  }).join('');
  return '<table><thead><tr><th>Ledger</th><th>Вещество</th><th>Создано</th><th>Свободно</th><th>Сейф</th><th>Энтропия</th><th>Баланс</th></tr></thead><tbody>' +
    body + '</tbody></table>';
}

async function loadLedger() {
  var el = document.getElementById('ledgerContent');
  try {
    var res = await fetch('/api/world/substances');
    if (!res.ok) throw new Error('HTTP ' + res.status);
    var rows = await res.json();
    var precursors = rows.filter(function(r) { return r.tier === 'precursor'; });
    var compounds = rows.filter(function(r) { return r.tier === 'compound'; });
    el.innerHTML =
      '<h2>Прекурсоры</h2>' + renderRows(precursors) +
      '<h2>Соединения</h2><p class="service-note">Создано — дебет синтеза. Масса соединений лежит на сущностях, не на свободном фоне.</p>' +
      renderRows(compounds);
  } catch (err) {
    el.innerHTML = '<p class="empty-state">Ошибка: ' + escapeHtml(err.message) + '</p>';
  }
}

loadLedger();
