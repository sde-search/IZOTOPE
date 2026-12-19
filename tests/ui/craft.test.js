'use strict';

// Поведенческие тесты блока «Производство» на мостике (`/index.html` + `craft.js`).

const { describe, test } = require('node:test');
const assert = require('node:assert/strict');

const { createLab } = require('./harness');

function plan(overrides) {
  return Object.assign({
    mechanicKey: 'craft.t3',
    blueprintId: 'bp_station_t3',
    blueprintName: 'Станок T3',
    category: 'Base',
    required: [
      { ledgerId: 303, name: 'T3_Fabricator', need: '10', available: '0', enough: false },
      { ledgerId: 209, name: 'T2_Overclock', need: '10', available: '100', enough: true }
    ],
    totalMass: '20',
    busy: false,
    activeOrder: false,
    rate: 240,
    effectiveRate: 300,
    estimatedTicks: 1,
    canCraft: false,
    reasons: ['Не хватает вещества T3_Fabricator: нужно 10, есть 0.'],
    fuel: { substance: 101, name: 'Protium', available: '500', perHour: 4, enough: true }
  }, overrides || {});
}

const BLUEPRINTS = {
  blueprints: [
    { blueprintId: 'bp_station_t3', name: 'Станок T3', category: 'Base' },
    { blueprintId: 'bp_drill', name: 'Буровой корабль', category: 'Ship' }
  ]
};

function baseOptions(extra) {
  return Object.assign({
    pageFile: 'index.html',
    apiKey: 'izo_test',
    authMe: { shipEntityId: '33720' },
    craftBlueprints: BLUEPRINTS,
    craftPlan: plan(),
    craftStatus: { mechanicKey: 'craft.t3', order: null }
  }, extra || {});
}

function wait(ms) {
  return new Promise((resolve) => setTimeout(resolve, ms));
}

async function withIndex(options, fn) {
  const page = await createLab(options);
  try {
    return await fn(page);
  } finally {
    page.dom.window.close();
  }
}

describe('блок производства на мостике', () => {
  test('без ключа показывает сообщение и блокирует кнопку', async () => {
    await withIndex({
      pageFile: 'index.html',
      apiKey: ''
    }, async ({ document }) => {
      const button = document.getElementById('craftButton');
      const select = document.getElementById('craftBlueprintSelect');
      assert.ok(button, 'кнопка «Крафт» есть в разметке');
      assert.equal(button.disabled, true);
      assert.equal(select.disabled, true);
      assert.ok(document.getElementById('craftMessage').textContent.includes('Войдите на мостике'));
    });
  });

  test('план с нехваткой показывает таблицу, причины и блокирует кнопку', async () => {
    let planUrl = '';
    await withIndex(baseOptions({
      craftPlan: (target) => {
        planUrl = target;
        return plan();
      }
    }), async ({ document }) => {
      const select = document.getElementById('craftBlueprintSelect');
      assert.equal(select.value, 'bp_station_t3');
      assert.equal(select.disabled, false);
      assert.ok(select.textContent.includes('Станок T3'));

      const tableText = document.querySelector('.craft-table').textContent;
      assert.ok(tableText.includes('Вещество'));
      assert.ok(tableText.includes('Нужно'));
      assert.ok(tableText.includes('В трюме'));
      assert.ok(tableText.includes('Хватает'));

      const rows = document.getElementById('craftRows').textContent;
      assert.ok(rows.includes('T3_Fabricator'));
      assert.ok(rows.includes('10'));
      assert.ok(rows.includes('0'));
      assert.ok(rows.includes('T2_Overclock'));
      assert.ok(rows.includes('100'));
      assert.ok(rows.includes('нет'));
      assert.ok(rows.includes('да'));

      assert.ok(document.getElementById('craftReasons').textContent.includes('Не хватает вещества T3_Fabricator'));
      assert.equal(document.getElementById('craftButton').disabled, true);
      assert.ok(planUrl.includes('entityId=33720'));
      assert.ok(planUrl.includes('blueprintId=bp_station_t3'));

      const fuel = document.getElementById('craftFuel').textContent;
      assert.ok(fuel.includes('Топливо'));
      assert.ok(fuel.includes('есть 500'));
      assert.ok(fuel.includes('нужно 4'));
    });
  });

  test('план canCraft запускает крафт с Bearer, Idempotency-Key и телом команды', async () => {
    let sent = null;
    let statusCalls = 0;
    await withIndex(baseOptions({
      craftPlan: plan({
        canCraft: true,
        reasons: [],
        fuel: { substance: 101, name: 'Protium', available: '0', perHour: 4, enough: false }
      }),
      craftStatus: () => {
        statusCalls++;
        return { mechanicKey: 'craft.t3', order: null };
      },
      onCraftExecute: (url, opts) => {
        sent = {
          url,
          method: opts.method,
          headers: opts.headers,
          body: JSON.parse(opts.body)
        };
        return { mechanic: 'craft.t3', entityId: '33720', applied: 1 };
      }
    }), async ({ window, document }) => {
      const button = document.getElementById('craftButton');
      assert.equal(button.disabled, false, 'кнопка активна по canCraft, даже если топлива нет');
      const fuel = document.getElementById('craftFuel').textContent;
      assert.ok(fuel.includes('остановлен: нет топлива'));

      await window.startCraft();

      assert.ok(sent, 'команда отправлена');
      assert.equal(sent.url, '/api/mechanics/craft.t3/execute');
      assert.equal(sent.method, 'POST');
      assert.equal(sent.headers.Authorization, 'Bearer izo_test');
      assert.match(sent.headers['Idempotency-Key'] || '', /^[0-9a-f-]{36}$/);
      assert.deepEqual(sent.body, {
        entityId: '33720',
        fields: { blueprintId: 'bp_station_t3' }
      });
      assert.ok(document.getElementById('craftMessage').textContent.includes('запущено'));
      assert.ok(statusCalls >= 2, 'после команды статус перечитан');
    });
  });

  test('смена чертежа перезагружает план для выбранного чертежа', async () => {
    const urls = [];
    const plans = {
      bp_station_t3: plan(),
      bp_drill: plan({
        blueprintId: 'bp_drill',
        blueprintName: 'Буровой корабль',
        category: 'Ship',
        mechanicKey: 'craft.t1',
        canCraft: true,
        reasons: [],
        required: [{ ledgerId: 107, name: 'T1_compound06', need: '5', available: '50', enough: true }]
      })
    };
    await withIndex(baseOptions({
      craftPlan: (target) => {
        urls.push(target);
        if (target.includes('bp_drill')) return plans.bp_drill;
        return plans.bp_station_t3;
      }
    }), async ({ window, document }) => {
      const select = document.getElementById('craftBlueprintSelect');
      select.value = 'bp_drill';
      select.dispatchEvent(new window.Event('change', { bubbles: true }));
      await wait(100);

      assert.ok(urls.some((url) => url.includes('blueprintId=bp_drill')));
      const rows = document.getElementById('craftRows').textContent;
      assert.ok(rows.includes('T1_compound06'));
      assert.equal(document.getElementById('craftButton').disabled, false);
    });
  });

  test('активный заказ показывает прогресс, осталось часов и блокировку без топлива', async () => {
    await withIndex(baseOptions({
      craftPlan: plan({
        busy: true,
        activeOrder: true,
        canCraft: false,
        reasons: ['Станок уже занят производством.']
      }),
      craftStatus: {
        mechanicKey: 'craft.t3',
        order: {
          blueprintId: 'bp_drill',
          name: 'Буровой корабль',
          category: 'Ship',
          progress: '70',
          totalMass: '100',
          remainingMass: '30',
          remainingHours: 2,
          blocked: true,
          blockReason: 'Нет топлива: нужно 4, есть 0.',
          fuelPerHour: 4,
          fuelAvailable: '0',
          rate: 240,
          effectiveRate: 260
        }
      }
    }), async ({ document }) => {
      const status = document.getElementById('craftStatus').textContent;
      assert.ok(status.includes('Буровой корабль'));
      assert.ok(status.includes('70 / 100'));
      assert.ok(status.includes('2 ч'));
      const remaining = document.getElementById('craftRemaining');
      assert.ok(remaining, 'строка «Осталось» имеет id craftRemaining');
      assert.ok(remaining.textContent.includes('0 д 2 ч 0 мин 0 с'));
      assert.ok(status.includes('Остановлен: нет топлива'));
      assert.ok(status.includes('Нет топлива: нужно 4, есть 0.'));
      assert.equal(document.getElementById('craftBlueprintSelect').disabled, true);
      assert.equal(document.getElementById('craftButton').disabled, true);
    });
  });

  test('повторный запуск во время отправки не шлёт вторую команду и блокирует кнопку', async () => {
    let calls = 0;
    let release = null;
    const gate = new Promise((resolve) => { release = resolve; });
    await withIndex(baseOptions({
      craftPlan: plan({ canCraft: true, reasons: [] }),
      onCraftExecute: async () => {
        calls++;
        await gate;
        return { applied: 1 };
      }
    }), async ({ window, document }) => {
      const first = window.startCraft();
      const second = window.startCraft();
      assert.equal(calls, 1, 'вторая команда не отправлена');
      assert.equal(document.getElementById('craftButton').disabled, true, 'кнопка заблокирована на время запроса');
      release();
      await Promise.all([first, second]);
      assert.equal(calls, 1);
      await wait(20);
      assert.equal(document.getElementById('craftButton').disabled, false, 'после ответа кнопка снова доступна');
    });
  });

  test('ошибка сервера 400 показывается в блоке', async () => {
    await withIndex(baseOptions({
      craftPlan: plan({ canCraft: true, reasons: [] }),
      onCraftExecute: () => ({ status: 400, error: 'Станок уже занят производством.' })
    }), async ({ window, document }) => {
      assert.equal(document.getElementById('craftButton').disabled, false);
      await window.startCraft();
      const message = document.getElementById('craftMessage');
      assert.ok(message.textContent.includes('Станок уже занят производством.'));
      assert.equal(message.className, 'action-feedback err');
    });
  });
});
