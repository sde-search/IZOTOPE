'use strict';

// Поведенческие тесты блока «Трюм» на мостике (`/index.html` + `cockpit.js`).

const { describe, test } = require('node:test');
const assert = require('node:assert/strict');

const { createLab } = require('./harness');

function options(extra) {
  return Object.assign({
    pageFile: 'index.html',
    apiKey: 'izo_test',
    authMe: { shipEntityId: '33720' }
  }, extra || {});
}

describe('блок трюма на мостике', () => {
  test('показывает занято/ёмкость, имена и количества веществ', async () => {
    const page = await createLab(options({
      shipCargo: {
        capacity: '900',
        used: '250',
        overCapacity: false,
        lines: [
          { ledgerId: 107, name: 'T1_compound06', amount: '100' },
          { ledgerId: 315, name: 'T3_conglomerate14', amount: '7' }
        ]
      }
    }));
    try {
      const { document } = page;
      const block = document.getElementById('cargoBlock');
      assert.ok(block, 'отдельная панель трюма есть');
      assert.ok(document.body.textContent.includes('05 // Трюм'));
      assert.ok(document.body.textContent.includes('04 // Топливо'));
      assert.ok(!document.body.textContent.includes('Топливо и трюм'));
      assert.ok(block.querySelector('.cargo-summary'), 'шапка занято');
      const summary = block.querySelector('.cargo-summary').textContent;
      assert.ok(summary.includes('Занято'));
      assert.ok(summary.includes('250 / 900'));
      const lines = block.querySelectorAll('.cargo-line');
      assert.equal(lines.length, 2);
      assert.ok(lines[0].textContent.includes('T1_compound06'));
      assert.ok(lines[0].textContent.includes('100'));
      assert.ok(lines[0].querySelector('.cargo-name'));
      assert.ok(lines[0].querySelector('.cargo-amount'));
      assert.ok(lines[0].querySelector('img[src="/api/icons/substance/107"]'));
      assert.ok(lines[1].textContent.includes('T3_conglomerate14'));
      assert.ok(lines[1].textContent.includes('7'));
      assert.ok(block.querySelector('.cargo-hint').textContent.includes('Топливо (протий)'));
    } finally {
      page.dom.window.close();
    }
  });

  test('пустой трюм показывает «Трюм пуст.»', async () => {
    const page = await createLab(options({
      shipCargo: { capacity: '500', used: '0', lines: [] }
    }));
    try {
      const block = page.document.getElementById('cargoBlock');
      assert.ok(block.textContent.includes('0 / 500'));
      assert.ok(block.textContent.includes('Трюм пуст.'));
      assert.equal(block.querySelectorAll('.cargo-line').length, 0);
    } finally {
      page.dom.window.close();
    }
  });

  test('без авторизации показывает «Нет данных о трюме.»', async () => {
    const page = await createLab(options({ apiKey: '' }));
    try {
      const block = page.document.getElementById('cargoBlock');
      assert.ok(block);
      assert.ok(block.textContent.includes('Нет данных о трюме.'));
    } finally {
      page.dom.window.close();
    }
  });

  test('журнал и производство перенумерованы в 06 и 07', async () => {
    const page = await createLab(options());
    try {
      const text = page.document.body.textContent;
      assert.ok(text.includes('06 // Постоянный журнал событий'));
      assert.ok(text.includes('07 // Производство'));
    } finally {
      page.dom.window.close();
    }
  });
});
