/**
 * IZOTOPE — вкладка «Мостик корабля».
 */

async function loadCockpit() {
  var el = document.getElementById('cockpitContent');
  if (!el) return;
  el.innerHTML = buildCockpitHtml();

  var player = IZOTOPE.player;

  // Загружаем статус навигации
  var navStatus = null;
  if (player && IZOTOPE.apiKey) {
    try {
      var res = await fetch('/api/navigation/status', {
        headers: { 'Authorization': 'Bearer ' + IZOTOPE.apiKey },
      });
      if (res.ok) navStatus = await res.json();
    } catch (e) { /* ignore */ }
  }

  // Блок 1: Корабль и позиция
  renderShipInfo(navStatus);

  // Блок 2: Навигация
  renderNavControls(navStatus);

  // Блок 4: Ресурсы
  fillResources();
  fillSlots();
}

function renderShipInfo(nav) {
  var block = document.getElementById('shipInfo');
  if (!block) return;
  if (!nav) {
    block.innerHTML = '<p class="empty-state">Не авторизован или корабль не найден</p>';
    return;
  }
  var turnInfo = 'Час #' + nav.currentTurn;
  var statusHtml, statusColor;
  if (nav.isInTransit) {
    statusHtml = 'В пути → (' + formatInt(nav.targetX) + ', ' + formatInt(nav.targetY) + '), осталось ' + formatInt(nav.estimatedTicks) + ' ч.';
    statusColor = '#d29922';
  } else {
    statusHtml = 'В открытом космосе';
    statusColor = '#3fb950';
  }
  block.innerHTML =
    '<div class="panel-row"><label>ID корабля</label><span class="highlight">' + escapeHtml('' + nav.shipEntityId) + '</span></div>' +
    '<div class="panel-row"><label>Шаблон</label><span>PlayerShip</span></div>' +
    '<div class="panel-row"><label>Координата X</label><span class="highlight">' + formatInt(nav.currentX) + '</span></div>' +
    '<div class="panel-row"><label>Координата Y</label><span class="highlight">' + formatInt(nav.currentY) + '</span></div>' +
    '<div class="panel-row"><label>' + turnInfo + '</label><span style="color:' + statusColor + ';">' + escapeHtml(statusHtml) + '</span></div>';
}

function renderNavControls(nav) {
  var flyBtn = document.getElementById('flyBtn');
  var navX = document.getElementById('navX');
  var navY = document.getElementById('navY');
  if (!flyBtn) return;
  if (nav && nav.isInTransit) {
    flyBtn.disabled = true;
    navX.disabled = true;
    navY.disabled = true;
  } else {
    flyBtn.disabled = false;
    navX.disabled = false;
    navY.disabled = false;
  }
}

function buildCockpitHtml() {
  return '' +
    '<div class="cockpit-grid">' +

    '<div class="panel">' +
    '<h3>Корабль и позиция</h3>' +
    '<div id="shipInfo"><p class="empty-state">Загрузка...</p></div>' +
    '</div>' +

    '<div class="panel">' +
    '<h3>Перемещение (Навигация)</h3>' +
    '<div class="panel-row"><label>Цель X</label><input type="text" id="navX" class="panel-input" placeholder="X" /></div>' +
    '<div class="panel-row"><label>Цель Y</label><input type="text" id="navY" class="panel-input" placeholder="Y" /></div>' +
    '<div class="panel-actions">' +
    '<button class="primary" id="flyBtn" onclick="navFly()">Проложить курс / Лететь</button>' +
    '</div>' +
    '</div>' +

    '<div class="panel">' +
    '<h3>Сканер пространства</h3>' +
    '<div class="panel-row"><label>Радиус</label><span>Базовый сканер — заглушка</span></div>' +
    '<div class="panel-actions"><button onclick="scanSpace()">Сканировать</button></div>' +
    '<div class="scanner-list" id="scannerList">' +
    '<p class="empty-state">Сигнатуры не обнаружены</p>' +
    '</div>' +
    '</div>' +

    '<div class="panel">' +
    '<h3>Ресурсы, топливо и экипаж</h3>' +
    '<div id="resourcesBlock"></div>' +
    '<div class="panel-actions">' +
    '<button onclick="logEntry(\'Система копки топлива не активна (Альфа v0.1)\', \'info\')">Копить топливо</button>' +
    '</div>' +
    '<div id="slotsBlock"></div>' +
    '</div>' +

    '</div>' +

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

// === Действия ===
async function navFly() {
  var x = document.getElementById('navX').value;
  var y = document.getElementById('navY').value;
  if (!x || !y) { logEntry('Навигация: укажите целевую X и Y', 'warn'); return; }
  try {
    var res = await fetch('/api/navigation/course', {
      method: 'POST',
      headers: { 'Content-Type': 'application/json', 'Authorization': 'Bearer ' + IZOTOPE.apiKey },
      body: JSON.stringify({ targetX: parseInt(x), targetY: parseInt(y) }),
    });
    if (res.status === 409) {
      logEntry('Навигация: корабль уже в пути, смена курса невозможна (409)', 'warn');
    } else if (!res.ok) {
      var err = await res.json();
      logEntry('Навигация: ошибка — ' + (err.error || res.statusText), 'err');
    } else {
      var data = await res.json();
      logEntry('Навигация: курс проложен к (' + data.targetX + ', ' + data.targetY + ')', 'ok');
      loadCockpit();
    }
  } catch (err) {
    logEntry('Навигация: ошибка сети — ' + err.message, 'err');
  }
}

function scanSpace() {
  logEntry('Сканер: запуск сканирования — модуль сканера в разработке', 'info');
}