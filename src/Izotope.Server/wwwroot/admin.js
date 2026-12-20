(function () {
  'use strict';

  var ENVS = [
    { name: 'test', title: 'TEST', serverPort: 7778, ctorPort: 5181 },
    { name: 'prod', title: 'PROD', serverPort: 7777, ctorPort: 5180 }
  ];
  var state = { key: '', overview: null, busy: false };

  function esc(value) {
    return String(value == null ? '' : value)
      .replace(/&/g, '&amp;').replace(/</g, '&lt;').replace(/>/g, '&gt;')
      .replace(/"/g, '&quot;').replace(/'/g, '&#39;');
  }

  function host() { return location.protocol + '//' + location.hostname; }

  function formatUptime(seconds) {
    if (seconds == null) return '—';
    var total = Math.max(0, Number(seconds));
    var d = Math.floor(total / 86400);
    var h = Math.floor((total % 86400) / 3600);
    var m = Math.floor((total % 3600) / 60);
    var sec = Math.floor(total % 60);
    if (d > 0) return d + ' д ' + h + ' ч ' + m + ' м';
    if (h > 0) return h + ' ч ' + m + ' м';
    if (m > 0) return m + ' м ' + sec + ' с';
    return sec + ' с';
  }

  function newIdem() {
    if (typeof window.izoIdempotencyKey === 'function') return window.izoIdempotencyKey();
    var rnd = Math.random().toString(16).slice(2) + Date.now().toString(16);
    return 'adm-' + rnd;
  }

  function feedback(text, cls) {
    var el = document.getElementById('adminFeedback');
    if (!el) return;
    el.textContent = text || '';
    el.className = 'admin-feedback ' + (cls || '');
  }

  function authState(text, ok) {
    var el = document.getElementById('adminAuthState');
    if (!el) return;
    el.textContent = text;
    el.style.color = ok ? '#4cff9c' : '#ff7484';
  }

  function renderLinks() {
    var box = document.getElementById('envLinks');
    if (!box) return;
    var links = [
      ['PROD · игровой сервер', '7777', host() + ':7777/'],
      ['TEST · игровой сервер', '7778', host() + ':7778/'],
      ['PROD · конструктор', '5180', host() + ':5180/constructors.html'],
      ['TEST · конструктор', '5181', host() + ':5181/constructors.html']
    ];
    box.innerHTML = links.map(function (l) {
      return '<a class="env-link" href="' + esc(l[2]) + '" target="_blank" rel="noopener">' +
        '<b>' + esc(l[1]) + '</b>' + esc(l[0]) + '</a>';
    }).join('');
  }

  function unitRow(envName, serviceKey, label, unit) {
    var buttons = ['start', 'stop', 'restart'].map(function (act) {
      var actionLabel = act === 'start' ? 'Старт' : (act === 'stop' ? 'Стоп' : 'Перезапуск');
      return '<button type="button" data-svc-action="' + esc(act) + '" data-env="' + esc(envName) +
        '" data-service="' + esc(serviceKey) + '">' + actionLabel + '</button>';
    }).join('');
    var uptime = unit.uptimeSeconds != null ? ' · аптайм ' + esc(formatUptime(unit.uptimeSeconds)) : '';
    return '<div class="unit-row"><strong>' + esc(label) + '</strong>' +
      '<span class="state ' + esc(unit.state) + '">' + esc(unit.unit) + ': ' + esc(unit.state) + '</span>' +
      '<span class="admin-note">' + uptime + '</span> ' + buttons + '</div>';
  }

  function jobBox(job) {
    if (!job) return '<div class="job-box">Пересборка мира ещё не запускалась.</div>';
    var cls = job.state === 'success' ? 'success' : (job.state === 'failed' ? 'failed' : 'running');
    var label = job.state === 'success' ? 'ГОТОВО' : (job.state === 'failed' ? 'ОШИБКА' : 'ВЫПОЛНЯЕТСЯ');
    return '<div class="job-box ' + cls + '">' + label + ' · ' + esc(job.step || '') +
      '\n' + esc(job.message || '') +
      '\nstarted: ' + esc(job.startedAt || '—') +
      (job.finishedAt ? '\nfinished: ' + esc(job.finishedAt) : '') + '</div>';
  }

  function envPanel(env, data) {
    var s = data.settings || {};
    var jobRunning = !!data.regenActive;
    return '<div class="env-panel" data-env-panel="' + esc(env.name) + '">' +
      '<h3>' + esc(env.title) + '<span class="tag ' + esc(env.name) + '">' + esc(env.name) + '</span></h3>' +
      '<div class="admin-note">deployed.sha: <code>' + esc(data.deployedSha || '—') + '</code></div>' +
      '<div class="admin-note">Версии: игра <strong>' + esc(data.server && data.server.version
        ? 'v' + data.server.version + (data.server.commitShort ? ' · ' + data.server.commitShort : '') : '—') +
        '</strong> · конструктор <strong>' + esc(data.constructors && data.constructors.version
        ? 'v' + data.constructors.version + (data.constructors.commitShort ? ' · ' + data.constructors.commitShort : '') : '—') +
        '</strong></div>' +
      (data.worldRebuiltAt
        ? '<div class="admin-note">Мир пересобран: ' + esc(data.worldRebuiltAt) +
          ' (назад ' + esc(formatUptime(data.sinceRebuildSeconds)) + ')</div>'
        : '') +
      unitRow(env.name, 'server', 'Игровой сервер', data.server) +
      unitRow(env.name, 'constructors', 'Конструктор', data.constructors) +
      '<div class="settings-grid">' +
        field(env.name, 'stars', 'Звёзд (1–5000)', s.stars) +
        field(env.name, 'planets', 'Планет (0–20000)', s.planets) +
        field(env.name, 'seed', 'Seed', s.seed) +
        field(env.name, 'starMass', 'Масса звезды', s.starMass) +
        field(env.name, 'planetMass', 'Масса планеты', s.planetMass) +
        field(env.name, 'starterProtium', 'Стартовый протий', s.starterProtium) +
      '</div>' +
      '<div class="admin-row">' +
        '<button type="button" data-save-settings="' + esc(env.name) + '">Сохранить настройки</button>' +
        '<button type="button" class="danger" data-regen="' + esc(env.name) + '"' +
          (jobRunning ? ' disabled' : '') + '>Пересобрать мир</button>' +
      '</div>' + jobBox(data.job) + '</div>';
  }

  function field(envName, name, label, value) {
    return '<label>' + esc(label) +
      '<input data-setting="' + esc(name) + '" data-env="' + esc(envName) + '" value="' + esc(value) + '" /></label>';
  }

  function highlightNotifyMode(mode) {
    var buttons = document.querySelectorAll('[data-notify-mode]');
    Array.prototype.forEach.call(buttons, function (btn) {
      if (mode && btn.dataset.notifyMode === mode) btn.classList.add('active');
      else btn.classList.remove('active');
    });
  }

  function renderNotifications(data) {
    var panel = document.getElementById('notificationsPanel');
    if (!panel) return;
    var envs = data && data.environments ? data.environments : null;
    var testN = envs && envs.test && envs.test.notifications ? envs.test.notifications : null;
    var prodN = envs && envs.prod && envs.prod.notifications ? envs.prod.notifications : null;
    if (!testN && !prodN) {
      panel.textContent = 'Нет данных.';
      highlightNotifyMode(null);
      return;
    }
    var testOn = !!(testN && testN.enabled);
    var prodOn = !!(prodN && prodN.enabled);
    panel.innerHTML =
      '<span class="notify-status ' + (testN ? (testOn ? 'on' : 'off') : 'off') + '" data-notify-status="test">TEST: ' +
        (testN ? (testOn ? 'включены' : 'выключены') : '—') + '</span>' +
      ' <span class="notify-status ' + (prodN ? (prodOn ? 'on' : 'off') : 'off') + '" data-notify-status="prod">PROD: ' +
        (prodN ? (prodOn ? 'включены' : 'выключены') : '—') + '</span>';
    if (!testN || !prodN) {
      highlightNotifyMode(null);
      return;
    }
    var mode = testOn && prodOn ? 'both' : (!testOn && !prodOn ? 'none' : (testOn ? 'test' : 'prod'));
    highlightNotifyMode(mode);
  }

  function renderOverview(data) {
    state.overview = data;
    var version = (data && data.version) || window.IZOTOPE_VERSION || '0.0.0';
    var commit = (data && data.commitShort) || window.IZOTOPE_COMMIT || '';
    var vEl = document.getElementById('adminVersion');
    if (vEl) vEl.textContent = version + (commit ? ' · ' + commit : '');
    renderNotifications(data);
    var box = document.getElementById('envPanels');
    if (!box) return;
    box.innerHTML = ENVS.map(function (env) {
      var ed = data && data.environments ? data.environments[env.name] : null;
      return ed ? envPanel(env, ed) : '<div class="env-panel"><h3>' + esc(env.title) + '</h3><p class="admin-note">Нет данных.</p></div>';
    }).join('');
  }

  async function api(method, path, body, idem) {
    var headers = { 'X-Admin-Key': state.key };
    if (idem) headers['Idempotency-Key'] = idem;
    if (body !== undefined) headers['Content-Type'] = 'application/json';
    var res = await fetch(path, {
      method: method,
      headers: headers,
      body: body === undefined ? undefined : JSON.stringify(body)
    });
    var data = await res.json().catch(function () { return {}; });
    if (!res.ok) throw new Error(data.error || ('HTTP ' + res.status));
    return data;
  }

  async function refresh() {
    if (!state.key || state.busy) return;
    try {
      var data = await api('GET', '/api/admin/overview');
      authState('Ключ принят. Окружение: ' + ((data && data.env) || '—'), true);
      renderOverview(data);
    } catch (err) {
      authState('Ошибка доступа: ' + err.message, false);
      feedback(err.message, 'err');
    }
  }

  function readSettings(envName) {
    function v(name) {
      var el = document.querySelector('[data-setting="' + name + '"][data-env="' + envName + '"]');
      return el ? el.value.trim() : '';
    }
    return {
      stars: Number(v('stars')), planets: Number(v('planets')), seed: Number(v('seed')),
      starMass: v('starMass'), planetMass: v('planetMass'), starterProtium: v('starterProtium')
    };
  }

  async function saveSettings(envName) {
    try {
      var data = await api('PUT', '/api/admin/settings/' + envName, readSettings(envName), newIdem());
      feedback('Настройки ' + envName + ' сохранены.', 'ok');
      await refresh();
      return data;
    } catch (err) {
      feedback('Ошибка сохранения: ' + err.message, 'err');
      throw err;
    }
  }

  async function controlService(envName, service, action) {
    try {
      var data = await api('POST', '/api/admin/service/' + envName + '/' + service + '/' + action, undefined, newIdem());
      feedback(data.message, 'ok');
      setTimeout(refresh, 1200);
    } catch (err) {
      feedback(err.message, 'err');
    }
  }

  function notifyBody(mode) {
    if (mode === 'test') return { test: true, prod: false };
    if (mode === 'prod') return { test: false, prod: true };
    if (mode === 'both') return { test: true, prod: true };
    if (mode === 'none') return { test: false, prod: false };
    return null;
  }

  async function saveNotifications(mode) {
    var body = notifyBody(mode);
    if (!body) return;
    try {
      var data = await api('PUT', '/api/admin/notifications', body, newIdem());
      feedback((data && data.message) || 'Настройки уведомлений сохранены.', 'ok');
      await refresh();
    } catch (err) {
      feedback('Ошибка сохранения уведомлений: ' + err.message, 'err');
    }
  }

  async function generateTestKey() {
    var input = document.getElementById('testPlayerKey');
    var meta = document.getElementById('testKeyMeta');
    if (!state.key) {
      feedback('Сначала подключите ключ администратора.', 'err');
      return;
    }
    try {
      var data = await api('POST', '/api/admin/test-keys', {}, newIdem());
      if (input) input.value = data.apiKey || '';
      if (meta) {
        meta.textContent = data.playerId
          ? ('Игрок ' + data.playerId + ' · ' + (data.displayName || '') + ' · корабль ' + data.shipEntityId)
          : '';
      }
      feedback('Ключ создан в test. Скопируйте — повторно сервер его не покажет.', 'ok');
    } catch (err) {
      feedback('Ошибка генерации ключа: ' + err.message, 'err');
    }
  }

  function copyTestKey() {
    var input = document.getElementById('testPlayerKey');
    var key = input ? String(input.value || '').trim() : '';
    if (!key) {
      feedback('Сначала сгенерируйте ключ.', 'err');
      return;
    }
    function done() { feedback('Ключ скопирован.', 'ok'); }
    if (navigator.clipboard && typeof navigator.clipboard.writeText === 'function') {
      navigator.clipboard.writeText(key).then(done).catch(function () {
        input.select();
        try { document.execCommand('copy'); done(); } catch (e) {
          feedback('Скопируйте ключ вручную.', 'err');
        }
      });
      return;
    }
    input.select();
    try { document.execCommand('copy'); done(); } catch (e) {
      feedback('Скопируйте ключ вручную.', 'err');
    }
  }

  async function regenerate(envName) {
    var confirmText = window.prompt('Пересборка мира ' + envName.toUpperCase() +
      ' сбросит сущности, игроков, леджер и события. Введите REGENERATE для продолжения:');
    if (confirmText !== 'REGENERATE') return;
    try {
      await api('POST', '/api/admin/world/' + envName + '/regenerate',
        { confirm: 'REGENERATE', settings: readSettings(envName) }, newIdem());
      feedback('Пересборка мира ' + envName + ' запущена...', 'ok');
      setTimeout(refresh, 1500);
    } catch (err) {
      feedback('Ошибка пересборки: ' + err.message, 'err');
    }
  }

  function bind() {
    document.getElementById('adminConnect').addEventListener('click', function () {
      state.key = document.getElementById('adminKey').value.trim();
      try { localStorage.setItem('izo_admin_key', state.key); } catch (e) {}
      refresh();
    });
    document.getElementById('adminForget').addEventListener('click', function () {
      state.key = '';
      try { localStorage.removeItem('izo_admin_key'); } catch (e) {}
      document.getElementById('adminKey').value = '';
      authState('Ключ очищен.', false);
      renderOverview(null);
    });
    document.getElementById('envPanels').addEventListener('click', function (ev) {
      var btn = ev.target.closest('button');
      if (!btn || !state.key) return;
      if (btn.dataset.svcAction) {
        controlService(btn.dataset.env, btn.dataset.service, btn.dataset.svcAction);
      } else if (btn.dataset.saveSettings) {
        saveSettings(btn.dataset.saveSettings).catch(function () {});
      } else if (btn.dataset.regen) {
        regenerate(btn.dataset.regen);
      }
    });
    document.addEventListener('click', function (ev) {
      var btn = ev.target && ev.target.closest ? ev.target.closest('[data-notify-mode]') : null;
      if (!btn || !state.key) return;
      saveNotifications(btn.dataset.notifyMode);
    });
    var gen = document.getElementById('testKeyGenerate');
    if (gen) gen.addEventListener('click', function () { generateTestKey(); });
    var copy = document.getElementById('testKeyCopy');
    if (copy) copy.addEventListener('click', function () { copyTestKey(); });
  }

  function applyKey(key) {
    state.key = key || '';
    document.getElementById('adminKey').value = state.key;
    try {
      if (state.key) localStorage.setItem('izo_admin_key', state.key);
    } catch (e) {}
    if (state.key) refresh();
  }

  function loadAutoKey() {
    return fetch('/api/admin/auto-key')
      .then(function (res) { return res.ok ? res.json() : null; })
      .then(function (data) { return data && data.adminKey ? data.adminKey : ''; })
      .catch(function () { return ''; });
  }

  renderLinks();
  bind();
  var saved = '';
  try { saved = localStorage.getItem('izo_admin_key') || ''; } catch (e) {}
  if (saved) {
    applyKey(saved);
  } else {
    authState('Загрузка ключа администратора...', true);
  }
  loadAutoKey().then(function (autoKey) {
    if (autoKey) {
      applyKey(autoKey);
      authState('Ключ администратора установлен автоматически.', true);
    } else if (!saved) {
      authState('Введите ключ администратора.', false);
    }
  });
  setInterval(function () { refresh(); }, 4000);
})();
