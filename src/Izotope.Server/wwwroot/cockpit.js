/**
 * IZOTOPE — вкладка «Мостик корабля».
 */

async function loadCockpit() {
  var el = document.getElementById('cockpitContent');
  if (!el) return;

  // Строим каркас
  el.innerHTML = buildCockpitHtml();

  var player = IZOTOPE.player;
  var overview = null;

  try {
    var res = await fetch('/api/world/overview');
    if (res.ok) overview = await res.json();
  } catch (e) { /* ignore */ }

  // Блок 1: Корабль и позиция
  var shipBlock = document.getElementById('shipInfo');
  if (shipBlock && overview && overview.playerShip) {
    var ps = overview.playerShip;
    var shipId = player ? player.shipEntityId : ps.entityId;
    shipBlock.innerHTML =
      '<div class="panel-row"><label>ID корабля</label><span class="highlight">' + escapeHtml('' + shipId) + '</span></div>' +
      '<div class="panel-row"><label>Шаблон</label><span>PlayerShip</span></div>' +
      '<div class="panel-row"><label>Координата X</label><span class="highlight">' + formatInt(ps.x) + '</span></div>' +
      '<div class="panel-row"><label>Координата Y</label><span class="highlight">' + formatInt(ps.y) + '</span></div>' +
      '<div class="panel-row"><label>Статус</label><span style="color:#3fb950;">В открытом космосе</span></div>';
  }

  // Блок 4: Ресурсы (заглушки)
  fillResources();
  fillSlots();
}

function buildCockpitHtml() {
  return '' +
    '<div class="cockpit-grid">' +

    // Блок 1 — Корабль
    '<div class="panel">' +
    '<h3>Корабль и позиция</h3>' +
    '<div id="shipInfo"><p class="empty-state">Загрузка...</p></div>' +
    '</div>' +

    // Блок 2 — Навигация
    '<div class="panel">' +
    '<h3>Перемещение (Навигация)</h3>' +
    '<div class="panel-row"><label>Цель X</label><input type="text" id="navX" class="panel-input" placeholder="X" /></div>' +
    '<div class="panel-row"><label>Цель Y</label><input type="text" id="navY" class="panel-input" placeholder="Y" /></div>' +
    '<div class="panel-actions">' +
    '<button class="primary" onclick="navFly()">Проложить курс / Лететь</button>' +
    '<button onclick="navStop()">Стоп</button>' +
    '</div>' +
    '</div>' +

    // Блок 3 — Сканер
    '<div class="panel">' +
    '<h3>Сканер пространства</h3>' +
    '<div class="panel-row"><label>Радиус</label><span>Базовый сканер — заглушка</span></div>' +
    '<div class="panel-actions"><button onclick="scanSpace()">Сканировать</button></div>' +
    '<div class="scanner-list" id="scannerList">' +
    '<p class="empty-state">Сигнатуры не обнаружены</p>' +
    '</div>' +
    '</div>' +

    // Блок 4 — Ресурсы
    '<div class="panel">' +
    '<h3>Ресурсы, топливо и экипаж</h3>' +
    '<div id="resourcesBlock"></div>' +
    '<div class="panel-actions">' +
    '<button onclick="logEntry(\'Система копки топлива не активна (Альфа v0.1)\', \'info\')">Копить топливо</button>' +
    '</div>' +
    '<div id="slotsBlock"></div>' +
    '</div>' +

    '</div>' + // конец cockpit-grid

    // Бортовой журнал
    '<div class="panel">' +
    '<h3>Бортовой журнал</h3>' +
    '<div class="log-panel" id="logPanel">' +
    '<div class="log-entry"><span class="log-time">[' + timestamp() + ']</span><span class="log-ok">Система инициализирована</span></div>' +
    '</div>' +
    '</div>';
}

function fillResources() {
  var block = document.getElementById('resourcesBlock');
  if (!block) return;
  block.innerHTML = '' +
    '<div class="panel-row"><label>Топливо (Компонент А)</label><span>∞ (Альфа v0.1)</span></div>' +
    '<div class="panel-row"><label>Топливо (Компонент Б)</label><span>∞ (Альфа v0.1)</span></div>' +
    '<div class="panel-row"><label>Экипаж</label><span>1 / 1 (Активен)</span></div>' +
    '<div class="panel-row"><label>Припасы (Еда)</label><span>∞ (Альфа v0.1)</span></div>' +
    '<div class="panel-row"><label>Припасы (Вода)</label><span>∞ (Альфа v0.1)</span></div>';
}

function fillSlots() {
  var block = document.getElementById('slotsBlock');
  if (!block) return;
  var slots = ['Hull: PrimordialMatter', 'Engine: PrimordialMatter', 'Scanner: PrimordialMatter', 'Crew: PrimordialMatter'];
  block.innerHTML = '<div class="panel-row" style="margin-top:0.5rem;"><label>Слоты корабля</label></div>' +
    '<div class="slots-grid">' +
    slots.map(function(s) { return '<span class="slot-badge"><span class="slot-name">' + s + '</span></span>'; }).join('') +
    '</div>';
}

// === Заглушки действий ===
function navFly() {
  var x = document.getElementById('navX').value || '?';
  var y = document.getElementById('navY').value || '?';
  logEntry('Навигация: задан курс (' + x + ', ' + y + ') — модуль перемещения в разработке', 'info');
}

function navStop() {
  logEntry('Навигация: получена команда СТОП — модуль перемещения в разработке', 'info');
}

function scanSpace() {
  logEntry('Сканер: запуск сканирования — модуль сканера в разработке', 'info');
}