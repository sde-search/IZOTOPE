(function () {
  var VERSION_FALLBACK = '0.0.0';

  function ensureStyle() {
    if (document.getElementById('appVersionStyle')) return;
    var style = document.createElement('style');
    style.id = 'appVersionStyle';
    style.textContent =
      '.app-version{display:block;width:100%;box-sizing:border-box;margin-top:auto;padding:4px 10px 8px;' +
      'text-align:right;color:#7fa8a0;font:12px/1.4 "JetBrains Mono",monospace;opacity:.85;' +
      'user-select:none;pointer-events:none}';
    (document.head || document.documentElement).appendChild(style);
  }

  function render(version, commit) {
    version = version || VERSION_FALLBACK;
    commit = commit || '';
    ensureStyle();
    var badge = document.getElementById('appVersionBadge');
    if (!badge) {
      badge = document.createElement('div');
      badge.id = 'appVersionBadge';
      badge.className = 'app-version';
      badge.title = 'Версия IZOTOPE';
      badge.setAttribute('role', 'contentinfo');
      (document.body || document.documentElement).appendChild(badge);
    }
    badge.setAttribute('data-version', version);
    badge.setAttribute('data-commit', commit);
    badge.textContent = 'v' + version + (commit ? ' · ' + commit : '');
    var adminVersion = document.getElementById('adminVersion');
    if (adminVersion) adminVersion.textContent = version + (commit ? ' · ' + commit : '');
  }

  window.IZOTOPE_VERSION = VERSION_FALLBACK;
  window.IZOTOPE_COMMIT = '';
  window.loadIzotopeVersion = function () {
    return fetch('/api/version', { cache: 'no-store' })
      .then(function (res) { return res.ok ? res.json() : null; })
      .then(function (data) {
        var version = data && data.version ? String(data.version) : VERSION_FALLBACK;
        var commit = data && data.commitShort
          ? String(data.commitShort)
          : (data && data.commit ? String(data.commit).slice(0, 7) : '');
        window.IZOTOPE_VERSION = version;
        window.IZOTOPE_COMMIT = commit;
        render(version, commit);
        return version;
      })
      .catch(function () {
        render(VERSION_FALLBACK, '');
        return VERSION_FALLBACK;
      });
  };

  if (document.readyState === 'loading') {
    document.addEventListener('DOMContentLoaded', window.loadIzotopeVersion);
  } else {
    window.loadIzotopeVersion();
  }
})();
