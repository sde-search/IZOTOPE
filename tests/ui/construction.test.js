'use strict';

// Поведенческие тесты страницы `/construction.html`: план, количество и кнопка.

const { describe, test } = require('node:test');
const assert = require('node:assert/strict');

const { createLab } = require('./harness');

function plan(overrides) {
  return Object.assign({
    entityId: '33720',
    blueprintId: 'bp_base',
    blueprintName: 'Тестовая база',
    category: 'Base',
    domain: 'space',
    required: [{
      ledgerId: 316,
      name: 'T3_conglomerate15',
      minMass: '1',
      available: '469000',
      enough: true
    }],
    totalMinMass: '1',
    queue: { used: 0, max: 3 },
    rate: 100,
    radius: 5000,
    tickUnit: 'hour',
    estimatedTicks: 1,
    canBuild: true,
    reasons: []
  }, overrides || {});
}

const CATALOG = [{ blueprintId: 'bp_base', displayName: 'Тестовая база', category: 'Base' }];

function options(extra) {
  return Object.assign({
    pageFile: 'construction.html',
    apiKey: 'izo_test',
    authMe: { shipEntityId: '33720' },
    catalog: CATALOG,
    constructionPlan: plan(),
    constructionStatus: { entityId: '33720', orders: [], queue: { used: 0, max: 3 } }
  }, extra || {});
}

describe('страница постройки', () => {
  test('без ключа показывает сообщение и не грузит план', async () => {
    const { document } = await createLab(options({ apiKey: '' }));

    assert.equal(document.getElementById('keyMissing').hidden, false);
    assert.equal(document.getElementById('app').hidden, true);
  });

  test('план показывает минимум и наличие', async () => {
    const { document } = await createLab(options());

    const rows = document.getElementById('planRows').textContent;
    assert.ok(rows.includes('T3_conglomerate15'));
    assert.ok(rows.includes('1'));
    assert.ok(rows.includes('469000'));
    assert.equal(document.querySelector('#planRows input.amount').value, '1');
    assert.ok(document.getElementById('planSummary').textContent.includes('масса: 1'));
    assert.equal(document.getElementById('buildButton').disabled, false);
    assert.ok(document.body.textContent.includes('больше минимума'), 'подсказка про излишек массы');
    assert.ok(document.body.textContent.includes('Нужно минимум, квант'));
    assert.ok(document.body.textContent.includes('Есть, квант'));
    assert.ok(document.getElementById('planSummary').textContent.includes('квант/тик'));
    assert.ok(document.getElementById('planSummary').textContent.includes('ед.'));
  });

  test('кнопка отправляет минимум компонентов', async () => {
    let sent = null;
    const { window, document } = await createLab(options({
      onConstructionExecute: (url, opts) => {
        sent = { url, method: opts.method, body: JSON.parse(opts.body), headers: opts.headers };
        return { applied: 1 };
      }
    }));

    await window.buildOrder();

    assert.ok(sent);
    assert.equal(sent.url, '/api/mechanics/construction/execute');
    assert.equal(sent.body.entityId, '33720');
    assert.deepEqual(sent.body.fields.components, { '316': '1' });
    assert.match(sent.headers['Idempotency-Key'] || '', /^[0-9a-f-]{36}$/);
  });

  test('увеличение массы меняет итог и уходит в команду', async () => {
    let sent = null;
    const { window, document } = await createLab(options({
      onConstructionExecute: (url, opts) => {
        sent = JSON.parse(opts.body);
        return { applied: 1 };
      }
    }));

    const input = document.querySelector('#planRows input.amount');
    input.value = '5';
    input.dispatchEvent(new window.Event('input', { bubbles: true }));

    assert.ok(document.getElementById('planSummary').textContent.includes('масса: 5'));

    await window.buildOrder();

    assert.deepEqual(sent.fields.components, { '316': '5' });
  });

  test('статус заказа показывает прогресс, осталось, площадку и отсчёт до окончания', async () => {
    const page = await createLab(options({
      constructionStatus: {
        entityId: '33720',
        tickUnit: 'hour',
        orders: [{
          id: 'c1',
          blueprintId: 'bp_base',
          name: 'Тестовая база',
          progress: '250',
          totalMass: '1000',
          remainingMass: '750',
          remainingTicks: '8',
          targetEntityId: '30'
        }],
        queue: { used: 1, max: 3 }
      }
    }));
    try {
      const { document } = page;
      const box = document.getElementById('statusBox');
      assert.ok(box.textContent.includes('прогресс 250 / 1000'));
      assert.ok(box.textContent.includes('осталось 750'));
      assert.ok(box.textContent.includes('площадка 30'));
      assert.ok(box.textContent.includes('до окончания'));
      assert.ok(box.textContent.includes('0 д 8 ч 0 мин 0 с'));
      const countdown = box.querySelector('.order-countdown');
      assert.ok(countdown);
      assert.equal(countdown.getAttribute('data-order-id'), 'c1');
    } finally {
      page.dom.window.close();
    }
  });

  test('при нулевом шаге (пустой remainingTicks) показывает «—» без отсчёта', async () => {
    const page = await createLab(options({
      constructionStatus: {
        entityId: '33720',
        tickUnit: 'hour',
        orders: [{
          id: 'c1',
          blueprintId: 'bp_base',
          name: 'Тестовая база',
          progress: '250',
          totalMass: '1000',
          remainingMass: '750',
          remainingTicks: '',
          targetEntityId: '30'
        }],
        queue: { used: 1, max: 3 }
      }
    }));
    try {
      const box = page.document.getElementById('statusBox');
      assert.ok(box.textContent.includes('до окончания: —'));
      assert.ok(!box.textContent.includes('0 д 0 ч 0 мин 0 с'));
    } finally {
      page.dom.window.close();
    }
  });

  test('нехватка блокирует кнопку и объясняет причину', async () => {
    const { window, document } = await createLab(options({
      constructionPlan: plan({
        canBuild: false,
        reasons: ['Не хватает вещества T3_conglomerate15: нужно минимум 1, есть 0.'],
        required: [{
          ledgerId: 316,
          name: 'T3_conglomerate15',
          minMass: '1',
          available: '0',
          enough: false
        }]
      })
    }));

    assert.equal(document.getElementById('buildButton').disabled, true);
    assert.ok(document.getElementById('planReasons').textContent.includes('Не хватает вещества'));

    const input = document.querySelector('#planRows input.amount');
    input.value = '0';
    input.dispatchEvent(new window.Event('input', { bubbles: true }));
    await window.buildOrder();

    assert.ok(document.getElementById('message').textContent.includes('Количество'));
  });
});
