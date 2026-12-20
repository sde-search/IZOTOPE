'use strict';

// Страница админки: ссылки на 4 сервиса, ключ администратора и бейдж версии 0.0.N с хэшем.

const { describe, test } = require('node:test');
const assert = require('node:assert/strict');
const { createLab } = require('./harness');

describe('Админка', () => {
  test('показывает ссылки на test/prod игру и конструктор, поле ключа и версию 0.0.N с хэшем', async () => {
    const page = await createLab({ pageFile: 'admin.html', settleMs: 50 });
    const { window, document } = page;

    const hrefs = Array.from(document.querySelectorAll('#envLinks a')).map(a => a.getAttribute('href'));
    assert.equal(hrefs.length, 4);
    assert.ok(hrefs.some(h => h.includes(':7777/')));
    assert.ok(hrefs.some(h => h.includes(':7778/')));
    assert.ok(hrefs.some(h => h.includes(':5180/constructors.html')));
    assert.ok(hrefs.some(h => h.includes(':5181/constructors.html')));

    const sub = document.querySelector('.admin-sub');
    assert.match(sub.textContent, /единая админка для TEST и PROD/i);
    assert.match(sub.textContent, /:5180\/admin\.html/);

    const headings = Array.from(document.querySelectorAll('.admin-card h2')).map(h => h.textContent.trim());
    assert.ok(headings.includes('Сервисы'));
    assert.ok(!headings.includes('Страницы окружений'));
    const linkSection = document.getElementById('envLinks').closest('section');
    assert.ok(linkSection);
    assert.ok(!/Админка (TEST|PROD)/i.test(document.body.textContent));

    assert.ok(document.getElementById('adminKey'));
    assert.ok(document.getElementById('adminConnect'));
    assert.ok(document.getElementById('envPanels'));
    assert.match(document.getElementById('adminVersion').textContent, /0\.0\.42 · abcdef1/);

    const badge = document.getElementById('appVersionBadge');
    assert.ok(badge);
    assert.equal(badge.tagName, 'DIV');
    assert.equal(badge.className, 'app-version');
    assert.equal(badge.textContent, 'v0.0.42 · abcdef1');
    assert.equal(badge.getAttribute('data-version'), '0.0.42');
    assert.equal(badge.getAttribute('data-commit'), 'abcdef1');
    assert.equal(badge.getAttribute('href'), null);
    assert.equal(badge.querySelector('a'), null);
    const versionStyle = document.getElementById('appVersionStyle').textContent;
    assert.ok(!versionStyle.includes('position:fixed'));
    assert.ok(!versionStyle.includes('z-index'));

    page.dom.window.close();
  });

  test('карточка уведомлений показывает режим и отправляет PUT /api/admin/notifications', async () => {
    function envFixture(name, enabled) {
      const isTest = name === 'test';
      return {
        name,
        baseDir: '/opt/izotope/' + name,
        server: {
          unit: 'izotope-' + name + '-server',
          port: isTest ? 7778 : 7777,
          state: 'active',
          version: '0.0.42',
          commitShort: 'abcdef1',
          startedAt: '2026-12-17T00:00:00Z',
          uptimeSeconds: 10
        },
        constructors: {
          unit: 'izotope-' + name + '-constructors',
          port: isTest ? 5181 : 5180,
          state: 'active',
          version: '0.0.42',
          commitShort: 'abcdef1',
          startedAt: '2026-12-17T00:00:00Z',
          uptimeSeconds: 10
        },
        deployedSha: 'abc123',
        regenState: 'inactive',
        regenActive: false,
        worldRebuiltAt: null,
        sinceRebuildSeconds: null,
        settings: { stars: 40, planets: 10, seed: 1, starMass: '100', planetMass: '200', starterProtium: '300' },
        settingsErrors: [],
        job: null,
        notifications: { enabled: enabled, fileExists: true }
      };
    }

    const overview = {
      name: 'IZOTOPE',
      version: '0.0.42',
      commitShort: 'abcdef1',
      env: 'test',
      deployRoot: '/opt/izotope',
      environments: {
        test: envFixture('test', false),
        prod: envFixture('prod', true)
      }
    };
    const requests = [];

    const page = await createLab({
      pageFile: 'admin.html',
      settleMs: 100,
      beforeScripts(window) {
        window.fetch = async (url, opts) => {
          const target = String(url);
          const method = (opts && opts.method) || 'GET';
          if (target.includes('/api/admin/auto-key')) {
            return { ok: true, status: 200, json: async () => ({ adminKey: 'k' }) };
          }
          if (target.includes('/api/version')) {
            return {
              ok: true,
              status: 200,
              json: async () => ({
                name: 'IZOTOPE', version: '0.0.42',
                commit: 'abcdef1234567890abcdef1234567890abcdef12',
                commitShort: 'abcdef1', assemblyVersion: '0.0.42.0'
              })
            };
          }
          if (target.includes('/api/admin/overview')) {
            return { ok: true, status: 200, json: async () => overview };
          }
          if (target.includes('/api/admin/notifications') && method === 'PUT') {
            requests.push({
              method,
              url: target,
              body: opts && opts.body ? JSON.parse(opts.body) : null,
              headers: (opts && opts.headers) || {}
            });
            return { ok: true, status: 200, json: async () => ({ ok: true }) };
          }
          return { ok: true, status: 200, json: async () => ({}) };
        };
      }
    });
    const { window, document } = page;

    assert.ok(document.getElementById('notificationsCard'));
    const panel = document.getElementById('notificationsPanel');
    assert.match(panel.textContent, /TEST/);
    assert.match(panel.textContent, /PROD/);
    assert.match(document.getElementById('adminVersion').textContent, /0\.0\.42 · abcdef1/);
    const envHtml = document.getElementById('envPanels').textContent;
    assert.match(envHtml, /v0\.0\.42 · abcdef1/);

    const modes = ['test', 'prod', 'both', 'none'];
    const active = modes.filter(m => document.querySelector('[data-notify-mode="' + m + '"]').classList.contains('active'));
    assert.deepEqual(active, ['prod']);

    const prodButton = document.querySelector('[data-notify-mode="prod"]');
    prodButton.click();
    await new Promise(resolve => setTimeout(resolve, 50));

    assert.equal(requests.length, 1);
    assert.equal(requests[0].method, 'PUT');
    assert.match(requests[0].url, /\/api\/admin\/notifications$/);
    assert.deepEqual(requests[0].body, { test: false, prod: true });
    assert.ok(requests[0].headers['Idempotency-Key']);

    page.dom.window.close();
  });
});
