(function () {
  'use strict';

  var AUTO_INTERVAL_MS = 5000;
  var state = { key: '', sources: [], busy: false, pending: false, timer: null, lastLines: [] };

  function byId(id) { return document.getElementById(id); }

  function setAuthState(text, ok) {
    var el = byId('adminAuthState');
    if (!el) return;
    el.textContent = text || '';
    el.style.color = ok ? '#4cff9c' : '#ff7484';
  }

  function setStatus(text, cls) {
    var el = byId('logStatus');
    if (!el) return;
    el.textContent = text || '';
    el.className = 'logs-status' + (cls ? ' ' + cls : '');
  }

  function setCount(text) {
    var el = byId('logCount');
    if (el) el.textContent = text || '';
  }

  function currentSource() {
    var sel = byId('logSource');
    return sel ? sel.value : '';
  }

  function currentLines() {
    var sel = byId('logLines');
    var value = sel ? Number(sel.value) : 200;
    return Number.isFinite(value) && value > 0 ? value : 200;
  }

  async function api(path) {
    var res = await fetch(path, { headers: { 'X-Admin-Key': state.key } });
    var data = await res.json().catch(function () { return {}; });
    if (!res.ok) throw new Error((data && data.error) || ('HTTP ' + res.status));
    return data;
  }

  function renderSources(sources) {
    var sel = byId('logSource');
    if (!sel) return;
    var previous = sel.value;
    state.sources = sources || [];
    if (!state.sources.length) {
      sel.innerHTML = '<option value="">Нет источников</option>';
      return;
    }
    sel.innerHTML = state.sources.map(function (s) {
      var env = s.env ? ' [' + s.env + ']' : '';
      var missing = s.kind === 'file' && s.exists === false ? ' (нет файла)' : '';
      return '<option value="' + escapeAttr(s.id) + '" data-kind="' + escapeAttr(s.kind) + '">' +
        escapeText(s.title || s.id) + env + missing + '</option>';
    }).join('');
    var keep = state.sources.some(function (s) { return s.id === previous; }) ? previous : state.sources[0].id;
    sel.value = keep;
  }

  function escapeAttr(value) {
    return String(value == null ? '' : value)
      .replace(/&/g, '&amp;').replace(/"/g, '&quot;').replace(/</g, '&lt;').replace(/>/g, '&gt;');
  }

  function escapeText(value) {
    return String(value == null ? '' : value)
      .replace(/&/g, '&amp;').replace(/</g, '&lt;').replace(/>/g, '&gt;');
  }

  function renderResult(data) {
    var out = byId('logOutput');
    var lines = (data && Array.isArray(data.lines)) ? data.lines : [];
    state.lastLines = lines;
    if (out) out.textContent = lines.join('\n');
    var countText = 'Строк: ' + (data && data.count != null ? data.count : lines.length);
    if (data && data.linesLimit) countText += ' из лимита ' + data.linesLimit;
    if (data && data.truncated) countText += ' · вывод обрезан';
    setCount(countText);
    if (data && data.error) {
      setStatus('Ошибка: ' + data.error, 'err');
    } else {
      setStatus('Обновлено: ' + new Date().toLocaleTimeString('ru-RU'), 'ok');
    }
  }

  async function loadSources() {
    if (!state.key) return;
    try {
      var data = await api('/api/admin/logs/sources');
      renderSources((data && data.sources) || []);
      setAuthState('Ключ принят. Источников: ' + state.sources.length, true);
      if (currentSource()) await loadLogs();
    } catch (err) {
      setAuthState('Ошибка доступа: ' + err.message, false);
      setStatus('Ошибка: ' + err.message, 'err');
    }
  }

  async function loadLogs() {
    if (!state.key) return;
    if (state.busy) {
      state.pending = true;
      return;
    }
    var source = currentSource();
    if (!source) {
      setStatus('Выберите источник логов.', 'err');
      return;
    }
    state.busy = true;
    try {
      var url = '/api/admin/logs?source=' + encodeURIComponent(source) + '&lines=' + encodeURIComponent(String(currentLines()));
      var data = await api(url);
      renderResult(data);
    } catch (err) {
      setStatus('Ошибка: ' + err.message, 'err');
      var out = byId('logOutput');
      if (out) out.textContent = '';
      setCount('');
    } finally {
      state.busy = false;
      if (state.pending) {
        state.pending = false;
        loadLogs();
      }
    }
  }

  function setAutoTimer(enabled) {
    if (state.timer) {
      clearInterval(state.timer);
      state.timer = null;
    }
    if (enabled) {
      state.timer = setInterval(function () {
        if (!state.busy && state.key) loadLogs();
      }, AUTO_INTERVAL_MS);
    }
  }

  function applyKey(key) {
    state.key = key || '';
    var input = byId('adminKey');
    if (input) input.value = state.key;
    try {
      if (state.key) localStorage.setItem('izo_admin_key', state.key);
    } catch (e) {}
    if (state.key) {
      loadSources();
    } else {
      setAuthState('Введите ключ администратора.', false);
    }
  }

  function loadAutoKey() {
    return fetch('/api/admin/auto-key')
      .then(function (res) { return res.ok ? res.json() : null; })
      .then(function (data) { return data && data.adminKey ? data.adminKey : ''; })
      .catch(function () { return ''; });
  }

  function bind() {
    byId('adminConnect').addEventListener('click', function () {
      var key = byId('adminKey').value.trim();
      applyKey(key);
    });
    byId('adminForget').addEventListener('click', function () {
      state.key = '';
      try { localStorage.removeItem('izo_admin_key'); } catch (e) {}
      byId('adminKey').value = '';
      setAuthState('Ключ очищен.', false);
      setStatus('Введите ключ администратора.', '');
      setCount('');
      var out = byId('logOutput');
      if (out) out.textContent = '';
    });
    byId('logSource').addEventListener('change', function () { loadLogs(); });
    byId('logLines').addEventListener('change', function () { loadLogs(); });
    byId('logRefresh').addEventListener('click', function () { loadLogs(); });
    byId('logAuto').addEventListener('change', function (ev) {
      setAutoTimer(!!ev.target.checked);
    });
  }

  bind();
  var saved = '';
  try { saved = localStorage.getItem('izo_admin_key') || ''; } catch (e) {}
  if (saved) {
    applyKey(saved);
  } else {
    setAuthState('Загрузка ключа администратора...', true);
  }
  loadAutoKey().then(function (autoKey) {
    if (autoKey) {
      applyKey(autoKey);
      setAuthState('Ключ администратора установлен автоматически.', true);
    } else if (!saved) {
      setAuthState('Введите ключ администратора.', false);
    }
  });
})();
