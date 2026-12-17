'use strict';

// Страница /logs.html: источники, запрос /api/admin/logs, рендер строк, авто-ключ, ошибки,
// и ссылка «Логи» на технических страницах.

const { describe, test } = require('node:test');
const assert = require('node:assert/strict');
const fs = require('node:fs');
const path = require('node:path');
const { JSDOM } = require('jsdom');
const { createLab, WWWROOT } = require('./harness');

const SOURCES = [
  { id: 'test-server', title: 'TEST · игровой сервер (journald)', kind: 'journal', env: 'test', unit: 'izotope-test-server', exists: true },
  { id: 'test-admin-job', title: 'TEST · admin_job.json', kind: 'file', env: 'test', unit: null, exists: false }
];

function jsonResponse(ok, status, body) {
  return { ok, status, json: async () => body };
}

describe('Страница логов', () => {
  test('загружает источники по авто-ключу, запрашивает лог и рисует строки', async () => {
    const requests = [];
    const page = await createLab({
      pageFile: 'logs.html',
      settleMs: 150,
      beforeScripts(window) {
        window.fetch = async (url, opts) => {
          const target = String(url);
          const headers = (opts && opts.headers) || {};
          if (target.includes('/api/admin/auto-key')) {
            return jsonResponse(true, 200, { adminKey: 'auto-key-1' });
          }
          if (target.includes('/api/admin/logs/sources')) {
            requests.push({ url: target, headers });
            return jsonResponse(true, 200, { sources: SOURCES });
          }
          if (target.includes('/api/admin/logs?')) {
            requests.push({ url: target, headers });
            const isJob = target.includes('source=test-admin-job');
            return jsonResponse(true, 200, isJob
              ? { source: 'test-admin-job', title: 'TEST · admin_job.json', lines: ['{"state":"success"}'], count: 1, linesLimit: 500, truncated: false }
              : { source: 'test-server', title: 'TEST · игровой сервер (journald)', lines: ['line-a', 'line-b', 'line-c'], count: 3, linesLimit: 200, truncated: false });
          }
          return jsonResponse(true, 200, {});
        };
      }
    });
    const { window, document } = page;

    assert.match(document.querySelector('h1').textContent, /IZOTOPE · Логи/);
    assert.match(document.querySelector('.admin-sub').textContent, /Единая страница логов TEST\/PROD/i);
    const back = document.querySelector('a[href="/admin.html"]');
    assert.ok(back);
    assert.match(back.textContent, /Админк/i);

    const select = document.getElementById('logSource');
    assert.equal(select.options.length, 2);
    assert.equal(select.value, 'test-server');
    assert.match(select.options[1].textContent, /нет файла/);

    assert.ok(requests.some(r => r.url.includes('/api/admin/logs?source=test-server&lines=200')));
    assert.equal(requests[0].headers['X-Admin-Key'], 'auto-key-1');
    assert.equal(document.getElementById('logOutput').textContent, 'line-a\nline-b\nline-c');
    assert.match(document.getElementById('logCount').textContent, /3/);
    assert.match(document.getElementById('logStatus').textContent, /Обновлено/);

    // Смена источника и числа строк перезапрашивает лог.
    select.value = 'test-admin-job';
    select.dispatchEvent(new window.Event('change'));
    const linesSelect = document.getElementById('logLines');
    linesSelect.value = '500';
    linesSelect.dispatchEvent(new window.Event('change'));
    await new Promise(resolve => setTimeout(resolve, 80));

    assert.ok(requests.some(r => r.url.includes('source=test-admin-job') && r.url.includes('lines=500')));
    assert.equal(document.getElementById('logOutput').textContent, '{"state":"success"}');

    // Автообновление включается и выключается без ошибок.
    const auto = document.getElementById('logAuto');
    auto.checked = true;
    auto.dispatchEvent(new window.Event('change'));
    auto.checked = false;
    auto.dispatchEvent(new window.Event('change'));

    page.dom.window.close();
  });

  test('показывает ошибку API и не падает', async () => {
    const page = await createLab({
      pageFile: 'logs.html',
      settleMs: 150,
      beforeScripts(window) {
        window.fetch = async (url) => {
          const target = String(url);
          if (target.includes('/api/admin/auto-key')) {
            return jsonResponse(true, 200, { adminKey: 'k' });
          }
          if (target.includes('/api/admin/logs/sources')) {
            return jsonResponse(true, 200, { sources: SOURCES });
          }
          if (target.includes('/api/admin/logs?')) {
            return jsonResponse(false, 500, { error: 'journalctl недоступен' });
          }
          return jsonResponse(true, 200, {});
        };
      }
    });
    const { document } = page;

    assert.match(document.getElementById('logStatus').textContent, /Ошибка/);
    assert.match(document.getElementById('logStatus').textContent, /journalctl недоступен/);
    assert.equal(document.getElementById('logOutput').textContent, '');

    page.dom.window.close();
  });

  test('технические страницы содержат ссылку «Логи» на /logs.html', () => {
    const pages = [
      'admin.html', 'flow.html', 'constructors.html', 'material-lab.html',
      'property-lab.html', 'blueprint-lab.html', 'index.html', 'map.html'
    ];
    for (const pageFile of pages) {
      const html = fs.readFileSync(path.join(WWWROOT, pageFile), 'utf8');
      const dom = new JSDOM(html);
      const links = Array.from(dom.window.document.querySelectorAll('a[href="/logs.html"]'));
      assert.ok(links.length >= 1, 'нет ссылки /logs.html на ' + pageFile);
      assert.ok(links.some(a => a.textContent.trim() === 'Логи'), 'подпись «Логи» на ' + pageFile);
      dom.window.close();
    }
  });
});
