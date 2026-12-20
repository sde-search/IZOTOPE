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

  test('бак показывает fill/capacity и протий в трюме, перекачка шлёт команду и обновляет оба API', async () => {
    const sent = [];
    let fuelCalls = 0;
    let cargoCalls = 0;
    const page = await createLab(options({
      shipFuel: () => {
        fuelCalls++;
        return {
          protium: fuelCalls === 1 ? '10' : '60',
          tankCapacity: '1000',
          cargoProtium: fuelCalls === 1 ? '500' : '450',
          slag: '0',
          inTransit: false,
          burnPerHour: '0',
          harvestPerHour: '0',
          antennaMode: 'silence'
        };
      },
      shipCargo: () => {
        cargoCalls++;
        return { capacity: '5000', used: '500', lines: [] };
      },
      onFuelPump: (url, opts, body) => {
        sent.push({ url, method: opts.method, headers: opts.headers, body });
        return { applied: 1 };
      }
    }));
    try {
      const { document, window } = page;
      const fuelText = document.getElementById('resourcesBlock').textContent;
      assert.ok(fuelText.includes('Протий в баке (101)'));
      assert.ok(fuelText.includes('10 / 1'));
      assert.ok(fuelText.includes('Протий в трюме (101)'));
      assert.ok(fuelText.includes('500'));
      assert.ok(document.getElementById('fuelToTankBtn'));
      assert.ok(document.getElementById('fuelToCargoBtn'));
      assert.equal(document.getElementById('fuelToTankBtn').disabled, false);

      document.getElementById('fuelPumpAmount').value = '50';
      await window.fuelPump('to_tank');

      assert.equal(sent.length, 1);
      assert.equal(sent[0].url, '/api/mechanics/tank/execute');
      assert.equal(sent[0].method, 'POST');
      assert.equal(sent[0].headers.Authorization, 'Bearer izo_test');
      assert.match(sent[0].headers['Idempotency-Key'] || '', /^[0-9a-f-]{36}$/);
      assert.deepEqual(sent[0].body, { fields: { direction: 'to_tank', amount: '50' } });
      assert.ok(fuelCalls >= 2, 'бак перечитан');
      assert.ok(cargoCalls >= 2, 'трюм перечитан');
      const updated = document.getElementById('resourcesBlock').textContent;
      assert.ok(updated.includes('60 / 1'));
      assert.ok(updated.includes('450'));
      assert.ok(document.getElementById('fuelPumpFeedback').textContent.includes('в бак'));
    } finally {
      page.dom.window.close();
    }
  });

  test('перекачка показывает ошибку API и не шлёт amount=0', async () => {
    let calls = 0;
    const page = await createLab(options({
      shipFuel: {
        protium: '100', tankCapacity: '1000', cargoProtium: '0',
        slag: '0', inTransit: false, burnPerHour: '0', harvestPerHour: '0', antennaMode: 'silence'
      },
      onFuelPump: () => {
        calls++;
        return { status: 400, error: 'Трюм не вместит: занято 100, ёмкость 100.' };
      }
    }));
    try {
      const { document, window } = page;
      document.getElementById('fuelPumpAmount').value = '0';
      await window.fuelPump('to_cargo');
      assert.equal(calls, 0);
      assert.ok(document.getElementById('fuelPumpFeedback').textContent.includes('больше нуля'));

      document.getElementById('fuelPumpAmount').value = '50';
      await window.fuelPump('to_cargo');
      assert.equal(calls, 1);
      assert.ok(document.getElementById('fuelPumpFeedback').textContent.includes('не вместит'));
    } finally {
      page.dom.window.close();
    }
  });

  test('в шапке главной есть кнопка «Карта»', async () => {
    const page = await createLab(options());
    try {
      const link = page.document.querySelector('header a.tab[href="/map.html"]');
      assert.ok(link, 'ссылка на карту в верхней навигации');
      assert.ok(link.textContent.includes('Карта'));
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
