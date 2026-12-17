'use strict';

// Страница админки: ссылки на 4 сервиса, ключ администратора и бейдж версии 1.

const { describe, test } = require('node:test');
const assert = require('node:assert/strict');
const { createLab } = require('./harness');

describe('Админка', () => {
  test('показывает ссылки на test/prod игру и конструктор, поле ключа и версию 1', async () => {
    const page = await createLab({ pageFile: 'admin.html', settleMs: 50 });
    const { window, document } = page;

    const hrefs = Array.from(document.querySelectorAll('#envLinks a')).map(a => a.getAttribute('href'));
    assert.equal(hrefs.length, 6);
    assert.ok(hrefs.some(h => h.includes(':7777/')));
    assert.ok(hrefs.some(h => h.includes(':7778/')));
    assert.ok(hrefs.some(h => h.includes(':5180/constructors.html')));
    assert.ok(hrefs.some(h => h.includes(':5181/constructors.html')));

    assert.ok(document.getElementById('adminKey'));
    assert.ok(document.getElementById('adminConnect'));
    assert.ok(document.getElementById('envPanels'));
    assert.equal(document.getElementById('adminVersion').textContent, '1');

    const badge = document.getElementById('appVersionBadge');
    assert.ok(badge);
    assert.match(badge.textContent, /v1/);
    assert.equal(badge.getAttribute('href'), '/admin.html');

    page.dom.window.close();
  });
});
