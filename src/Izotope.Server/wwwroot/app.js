/**
 * IZOTOPE — общий скрипт: авторизация, переключение вкладок, утилиты.
 */

// === Глобальное состояние ===
window.IZOTOPE = {
  player: null,  // { playerId, displayName, shipEntityId, keyPrefix }
  apiKey: localStorage.getItem('izo_api_key') || '',
};

// === Утилиты ===
function formatInt(n) {
  if (typeof n === 'bigint') return n.toString();
  if (typeof n === 'number') return Number.isInteger(n) ? n.toLocaleString('ru-RU') : n.toString();
  return String(n);
}

function escapeHtml(str) {
  const d = document.createElement('div');
  d.appendChild(document.createTextNode(str));
  return d.innerHTML;
}

function timestamp() {
  return new Date().toLocaleTimeString('ru-RU', { hour: '2-digit', minute: '2-digit', second: '2-digit' });
}

// === Переключение вкладок ===
function switchTab(name) {
  document.querySelectorAll('.tab-content').forEach(el => el.classList.remove('active'));
  document.querySelectorAll('.tab').forEach(el => el.classList.remove('active'));

  document.getElementById(name + 'Tab').classList.add('active');
  document.querySelector(`.tab[data-tab="${name}"]`).classList.add('active');

  if (name === 'overview') loadOverview();
  if (name === 'cockpit') loadCockpit();
}

// === Авторизация ===
async function login() {
  const key = document.getElementById('apiKeyInput').value.trim();
  if (!key) return;

  try {
    const res = await fetch('/api/auth/me', {
      headers: { 'Authorization': 'Bearer ' + key },
    });

    if (!res.ok) throw new Error('Unauthorized');

    const data = await res.json();
    IZOTOPE.player = data;
    IZOTOPE.apiKey = key;
    localStorage.setItem('izo_api_key', key);

    document.getElementById('apiKeyInput').style.display = 'none';
    document.getElementById('loginBtn').style.display = 'none';
    const status = document.getElementById('authStatus');
    status.style.display = 'inline';
    status.textContent = '✓ ' + (data.displayName || data.keyPrefix);
    document.getElementById('logoutBtn').style.display = 'inline-block';

    logEntry('Авторизация: вход по ключу ' + data.keyPrefix, 'ok');
    loadCockpit();
  } catch {
    logEntry('Ошибка: неверный ключ', 'err');
    alert('Ошибка авторизации: неверный или неактивный ключ');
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
  document.getElementById('apiKeyInput').value = '';

  logEntry('Авторизация: выход из системы', 'info');
  loadCockpit();
}

function initAuth() {
  const saved = localStorage.getItem('izo_api_key');
  if (saved) {
    document.getElementById('apiKeyInput').value = saved;
    login();
  }
}

// === Бортовой журнал (глобальный) ===
function logEntry(msg, cls = 'info') {
  const log = document.getElementById('logPanel');
  if (!log) return;
  const entry = document.createElement('div');
  entry.className = 'log-entry';
  entry.innerHTML = `<span class="log-time">[${timestamp()}]</span><span class="log-${cls}">${escapeHtml(msg)}</span>`;
  log.appendChild(entry);
  log.scrollTop = log.scrollHeight;
}

// === Старт ===
document.addEventListener('DOMContentLoaded', () => {
  initAuth();
  loadCockpit();
});