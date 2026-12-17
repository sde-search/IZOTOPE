(function () {
  var VERSION_FALLBACK = '1';

  function ensureStyle() {
    if (document.getElementById('appVersionStyle')) return;
    var style = document.createElement('style');
    style.id = 'appVersionStyle';
    style.textContent =
      '.app-version{position:fixed;right:10px;bottom:8px;z-index:9999;display:inline-flex;align-items:center;gap:4px;' +
      'padding:2px 7px;border:1px solid #2a4a5a;border-radius:4px;background:rgba(8,20,28,.88);' +
      'color:#8fd6c8;font:12px/1.4 "JetBrains Mono",monospace;text-decoration:none;opacity:.92}' +
      '.app-version:hover{color:#4cff9c;border-color:#4cff9c}';
    (document.head || document.documentElement).appendChild(style);
  }

  function render(version) {
    ensureStyle();
    var badge = document.getElementById('appVersionBadge');
    if (!badge) {
      badge = document.createElement('a');
      badge.id = 'appVersionBadge';
      badge.className = 'app-version';
      badge.href = '/admin.html';
      badge.title = 'Версия IZOTOPE и страница администрирования';
      document.body.appendChild(badge);
    }
    badge.setAttribute('data-version', version);
    badge.textContent = 'v' + version + ' · админка';
  }

  window.IZOTOPE_VERSION = VERSION_FALLBACK;
  window.loadIzotopeVersion = function () {
    return fetch('/api/version')
      .then(function (res) { return res.ok ? res.json() : null; })
      .then(function (data) {
        var version = data && data.version ? String(data.version) : VERSION_FALLBACK;
        window.IZOTOPE_VERSION = version;
        render(version);
        return version;
      })
      .catch(function () {
        render(VERSION_FALLBACK);
        return VERSION_FALLBACK;
      });
  };

  if (document.readyState === 'loading') {
    document.addEventListener('DOMContentLoaded', window.loadIzotopeVersion);
  } else {
    window.loadIzotopeVersion();
  }
})();
