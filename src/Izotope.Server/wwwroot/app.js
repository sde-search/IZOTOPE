/**
 * IZOTOPE — общий скрипт: авторизация, переключение вкладок, тики, утилиты.
 */

window.IZOTOPE = {
  player: null,
  apiKey: localStorage.getItem('izo_api_key') || '',
};

function formatInt(n) {
  if (typeof n === 'bigint') return n.toString();
  if (typeof n === 'number') return Number.isInteger(n) ? n.toLocaleString('ru-RU') : n.toString();
  return String(n);
}

function glyphUnit(glyph, explored) {
  var cls = explored ? 'glyph-badge glyph-explored' : 'glyph-badge';
  var cap = explored ? 'исследован' : 'один сектор';
  return '<span class="glyph-unit"><span class="' + cls + '">' + escapeHtml(glyph) +
    '</span><span class="glyph-caption">' + cap + '</span></span>';
}

function formatDateTime(iso) {
  if (!iso) return '';
  var d = new Date(iso);
  if (isNaN(d.getTime())) return iso;
  return d.toLocaleString('ru-RU', {
    day: '2-digit', month: '2-digit', year: 'numeric',
    hour: '2-digit', minute: '2-digit', second: '2-digit',
  });
}

function escapeHtml(str) {
  const d = document.createElement('div');
  d.appendChild(document.createTextNode(str));
  return d.innerHTML;
}

// ======= Иконки и портреты =======

function iconImg(entityId, size, className) {
  size = size || 16;
  return '<img src="/api/icon/' + entityId + '" width="' + size + '" height="' + size +
    '" class="game-icon ' + (className || '') + '" loading="lazy" alt="">';
}

function substanceIconImg(ledgerId, size) {
  size = size || 32;
  return '<img src="/api/icons/substance/' + ledgerId + '" width="' + size + '" height="' + size +
    '" class="game-icon" loading="lazy" alt="">';
}

function portraitImg(playerId, size) {
  size = size || 64;
  var path = playerId ? '/api/player/' + playerId + '/portrait' : '/api/player/portrait';
  return '<img src="' + path + '" width="' + size + '" height="' + size +
    '" class="portrait-icon" loading="lazy" alt="">';
}

function timestamp() {
  return new Date().toLocaleTimeString('ru-RU', { hour: '2-digit', minute: '2-digit', second: '2-digit' });
}

function switchTab(name) {
  document.querySelectorAll('.tab-content').forEach(function(el) { el.classList.remove('active'); });
  document.querySelectorAll('.tab').forEach(function(el) { el.classList.remove('active'); });
  document.getElementById(name + 'Tab').classList.add('active');
  document.querySelector('.tab[data-tab="' + name + '"]').classList.add('active');
  if (name === 'overview') loadOverview();
  if (name === 'cockpit') loadCockpit();
}

async function login(silent) {
  var key = document.getElementById('apiKeyInput').value.trim();
  if (!key) return false;
  try {
    var res = await fetch('/api/auth/me', { headers: { 'Authorization': 'Bearer ' + key } });
    if (!res.ok) throw new Error('Unauthorized');
    var data = await res.json();
    IZOTOPE.player = data;
    IZOTOPE.apiKey = key;
    localStorage.setItem('izo_api_key', key);
    document.getElementById('apiKeyInput').style.display = 'none';
    document.getElementById('loginBtn').style.display = 'none';
    var status = document.getElementById('authStatus');
    status.style.display = 'inline';
    status.textContent = '\u2713 ' + (data.displayName || data.keyPrefix);
    document.getElementById('logoutBtn').style.display = 'inline-block';
    document.getElementById('tickPanel').style.display = 'inline-flex';
    logEntry('Авторизация: вход по ключу ' + data.keyPrefix, 'ok');
    loadCockpit();
    return true;
  } catch {
    if (!silent) {
      logEntry('Ошибка: неверный ключ', 'err');
      alert('Ошибка авторизации: неверный или неактивный ключ');
    }
    return false;
  }
}

function logout() {
  IZOTOPE.player = null;
  IZOTOPE.apiKey = '';
  localStorage.removeItem('izo_api_key');
  document.getElementById('apiKeyInput').style.display = 'inline';
  document.getElementById('loginBtn').style.display = 'inline';
  document.getElementById('authStatus').style.display = 'none';
  document.getElementById('logoutBtn').style.display = 'none';
  document.getElementById('tickPanel').style.display = 'none';
  document.getElementById('apiKeyInput').value = '';
  logEntry('Авторизация: выход из системы', 'info');
  loadCockpit();
}

async function fetchDevKey() {
  try {
    var res = await fetch('/api/auth/dev-key');
    if (res.ok) {
      var data = await res.json();
      if (data.apiKey) return data.apiKey;
    }
  } catch {}
  return '';
}

async function initAuth() {
  var saved = localStorage.getItem('izo_api_key');
  if (saved) {
    document.getElementById('apiKeyInput').value = saved;
    if (await login(true)) return;
    localStorage.removeItem('izo_api_key');
  }
  var devKey = await fetchDevKey();
  if (devKey) {
    document.getElementById('apiKeyInput').value = devKey;
    await login(true);
  }
}

function logEntry(msg, cls) {
  if (!cls) cls = 'info';
  var log = document.getElementById('logPanel');
  if (!log) return;
  var entry = document.createElement('div');
  entry.className = 'log-entry';
  entry.innerHTML = '<span class="log-time">[' + timestamp() + ']</span><span class="log-' + cls + '">' + escapeHtml(msg) + '</span>';
  log.appendChild(entry);
  log.scrollTop = log.scrollHeight;
}

async function doTick(n) {
  try {
    var res = await fetch('/api/admin/tick?count=' + n, {
      method: 'POST',
      headers: { 'Authorization': 'Bearer ' + IZOTOPE.apiKey },
    });
    if (!res.ok) throw new Error('HTTP ' + res.status);
    var data = await res.json();
    logEntry('Тик: +' + data.ticksProcessed + ' ч. Ход #' + data.currentTurn + ', перемещено кораблей: ' + data.shipsMoved + ', прибыло: ' + data.shipsArrived, 'ok');
    loadCockpit();
    syncServerClock();
  } catch (err) {
    logEntry('Ошибка тика: ' + err.message, 'err');
  }
}

var _clockState = { nextMs: 0, enabled: false, turn: null, syncing: false };

function formatClock(sec) {
  var s = Math.max(0, Math.floor(sec));
  var h = Math.floor(s / 3600);
  var m = Math.floor((s % 3600) / 60);
  var r = s % 60;
  var mm = (m < 10 ? '0' : '') + m;
  var rr = (r < 10 ? '0' : '') + r;
  return h > 0 ? (h + ':' + mm + ':' + rr) : (mm + ':' + rr);
}

function renderServerClock() {
  var el = document.getElementById('serverClock');
  if (!el) return;
  if (!_clockState.enabled || !_clockState.nextMs) {
    el.textContent = _clockState.turn !== null ? ('Ход ' + formatInt(_clockState.turn)) : '⏱ выкл';
    return;
  }
  var leftSec = Math.ceil((_clockState.nextMs - Date.now()) / 1000);
  if (leftSec <= 0) {
    el.textContent = '⏱ 00:00';
    if (!_clockState.syncing) syncServerClock(true);
    return;
  }
  el.textContent = '⏱ ' + formatClock(leftSec);
}

async function syncServerClock(refreshOnChange) {
  _clockState.syncing = true;
  try {
    var res = await fetch('/api/turns/clock');
    if (!res.ok) return;
    var data = await res.json();
    var prevTurn = _clockState.turn;
    _clockState.turn = data.currentTurn;
    _clockState.enabled = !!data.autoTickEnabled;
    _clockState.nextMs = data.nextTickUtc ? Date.parse(data.nextTickUtc) : 0;
    renderServerClock();
    if (refreshOnChange && prevTurn !== null && data.currentTurn !== prevTurn) {
      loadCockpit();
    }
  } catch {}
  finally {
    _clockState.syncing = false;
  }
}

document.addEventListener('DOMContentLoaded', function() {
  initAuth();
  loadCockpit();
  syncServerClock(false);
  setInterval(renderServerClock, 1000);
  setInterval(function() { syncServerClock(true); }, 30000);
});