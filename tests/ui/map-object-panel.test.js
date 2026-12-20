'use strict';

// Панель выбранного объекта на /map.html: список «Мои объекты», кнопка в карточке
// выбора и вкладки «Обзор / ИИ / Добыча / Трюм-Топливо».

const { describe, test } = require('node:test');
const assert = require('node:assert/strict');

const { createLab } = require('./harness');

const SHIP_ID = 33720;
const BUILT_ID = 501;
const ALIEN_ID = 777;

const WORLD_MAP = {
  defaultSpeed: 42,
  bounds: { minX: -1000, maxX: 1000, minY: -1000, maxY: 1000 },
  points: [
    [SHIP_ID, 3, 'Корабль', 0, 0, '', '⟨g-ship⟩'],
    [BUILT_ID, 4, 'Буровой автомат', 10, 20, 'bp_lab_x', '⟨g-built⟩']
  ]
};

const DETAILS = {
  id: String(BUILT_ID),
  name: 'Буровой автомат',
  templateName: 'Base',
  blueprintId: 'bp_lab_x',
  parentEntityId: null,
  glyph: '⟨g-built⟩',
  totalMass: '100',
  composition: [
    { ledgerId: '107', name: 'T1_compound06', amount: '10' },
    { ledgerId: '315', name: 'T3_conglomerate14', amount: '20' }
  ],
  properties: ['prop_ai', 'prop_mining']
};

const ALIEN_DETAILS = {
  id: String(ALIEN_ID),
  name: 'Чужой объект',
  templateName: 'Base',
  blueprintId: 'bp_lab_other',
  glyph: '⟨g-alien⟩',
  totalMass: '50',
  composition: [],
  properties: []
};

const OBJECTS = {
  objects: [
    {
      id: String(SHIP_ID), name: 'Корабль', templateName: 'PlayerShip', isShip: true,
      hasAi: true, glyph: '⟨g-ship⟩', mechanics: ['ai']
    },
    {
      id: String(BUILT_ID), name: 'Буровой автомат', templateName: 'Base', isShip: false,
      hasAi: true, hasMining: true, hasCargo: true, glyph: '⟨g-built⟩',
      mechanics: ['ai', 'mining.t1', 'cargo']
    }
  ]
};

function installCanvas(window) {
  const gradient = { addColorStop() {} };
  const noop = () => {};
  const ctx = {
    createRadialGradient: () => gradient,
    drawImage: noop,
    measureText: () => ({ width: 0 })
  };
  for (const name of [
    'fillRect', 'clearRect', 'beginPath', 'closePath', 'arc', 'fill', 'stroke',
    'moveTo', 'lineTo', 'setLineDash', 'fillText', 'save', 'restore', 'rect', 'strokeRect'
  ]) {
    ctx[name] = noop;
  }
  window.HTMLCanvasElement.prototype.getContext = () => ctx;
}

async function settle(ms = 40) {
  await new Promise((resolve) => setTimeout(resolve, ms));
}

async function mapPage(t, options = {}) {
  const page = await createLab(Object.assign({
    pageFile: 'map.html',
    beforeScripts: installCanvas,
    settleMs: 250,
    apiKey: 'izo_test',
    authMe: { shipEntityId: String(SHIP_ID) },
    worldMap: WORLD_MAP,
    worldEntity: (id) => (Number(id) === ALIEN_ID ? ALIEN_DETAILS : DETAILS),
    ownedObjects: OBJECTS
  }, options || {}));
  t.after(() => page.dom.window.close());
  return page;
}

describe('панель объекта на карте', () => {
  test('список объектов, вкладки обзора/добычи/трюма/ИИ и переключатель добычи', async (t) => {
    let miningEnabled = true;
    const calls = {
      miningStatus: [],
      miningSettings: [],
      shipCargo: [],
      shipFuel: []
    };
    const page = await mapPage(t, {
      miningStatus: (target, opts) => {
        calls.miningStatus.push({ target, opts });
        return {
          entityId: String(BUILT_ID),
          channels: [{
            key: 'mining.t1',
            tier: 1,
            covered: true,
            efficiencyPermille: 800,
            radiusDays: 1,
            radiusUnits: 1000,
            selectedSubstance: 107,
            selectedSubstanceName: 'T1_compound06',
            allowedSubstances: [
              { ledgerId: 107, name: 'T1_compound06' },
              { ledgerId: 110, name: 'T1_Catalyst' }
            ],
            nominalRatePerHour: '10',
            effectiveNumeratorPerHour: '7940000',
            effectiveRateMilliPerHour: '7940',
            progress: { value: '0', scale: 1000000, permille: 0 },
            target: {
              id: '101', name: 'Планета', templateName: 'Planet',
              glyph: '⟨g-target⟩', distanceUnits: 5, inRange: true, distanceFactorPermille: 995
            },
            destination: {
              kind: 'own_cargo', entityId: String(BUILT_ID),
              limited: true, capacity: '100', used: '0', free: '100'
            },
            blockedReasons: [],
            enabled: miningEnabled
          }]
        };
      },
      miningSettings: (target, opts, body) => {
        calls.miningSettings.push({ target, opts, body });
        miningEnabled = !!(body && body.enabled);
        return { entityId: String(BUILT_ID), enabled: miningEnabled, keys: ['mining.t1'] };
      },
      shipCargo: (target, opts) => {
        calls.shipCargo.push({ target, opts });
        return {
          capacity: '100',
          capacitySource: 'property',
          used: '30',
          overCapacity: false,
          lines: [
            { ledgerId: 107, name: 'T1_compound06', amount: '10' },
            { ledgerId: 315, name: 'T3_conglomerate14', amount: '20' }
          ]
        };
      },
      shipFuel: (target, opts) => {
        calls.shipFuel.push({ target, opts });
        return {
          protium: '40750',
          tankCapacity: '50000',
          slag: '12',
          inTransit: false,
          burnPerHour: '410',
          harvestPerHour: '0'
        };
      }
    });
    const { window, document } = page;

    const select = document.getElementById('myObjectsSelect');
    assert.ok(Array.from(select.options).some((o) => o.value === String(BUILT_ID)));
    assert.ok(Array.from(select.options).some((o) => o.value === String(SHIP_ID)));

    window.state.selected = [BUILT_ID, 4, 'Буровой автомат', 10, 20];
    window.renderSelection();

    const openBtn = document.getElementById('objectPanelBtn');
    assert.equal(openBtn.textContent, 'Настройки объекта');
    assert.notEqual(openBtn.style.display, 'none');

    openBtn.click();
    await settle();
    const panel = document.getElementById('objectPanel');
    assert.notEqual(panel.style.display, 'none');
    assert.equal(panel.getAttribute('aria-hidden'), 'false');

    const body = document.getElementById('objectPanelBody');
    assert.ok(body.textContent.includes('T1_compound06'));
    assert.ok(body.textContent.includes('10'));
    assert.ok(body.textContent.includes('bp_lab_x'));
    assert.ok(body.textContent.includes('Сектор:'));
    assert.ok(body.textContent.includes('⟨g-built⟩'));
    assert.ok(body.querySelector('.glyph-unit .glyph-badge'), 'глиф имеет разметку glyph-unit/glyph-badge');
    assert.ok(!body.textContent.includes('Координаты'));

    document.querySelector('[data-obj-tab="mining"]').click();
    await settle();
    assert.ok(body.textContent.includes('mining.t1'));
    assert.ok(body.textContent.includes('Планета'));
    assert.ok(body.textContent.includes('⟨g-target⟩'));
    assert.ok(calls.miningStatus.length >= 1);
    assert.ok(calls.miningStatus[0].target.includes('entityId=' + BUILT_ID));
    assert.equal(calls.miningStatus[0].opts.headers.Authorization, 'Bearer izo_test');
    const toggle = document.getElementById('miningEnabledToggle');
    assert.equal(toggle.checked, true);
    assert.ok(body.textContent.includes('Ставка (сейчас): 7.940 квант/ч'));
    const substanceSelect = document.querySelector('.mining-substance-select');
    assert.ok(substanceSelect, 'выбор вещества в панели добычи');
    assert.equal(substanceSelect.value, '107');
    assert.equal(substanceSelect.options.length, 3);

    toggle.checked = false;
    toggle.dispatchEvent(new window.Event('change', { bubbles: true }));
    await settle(60);

    assert.equal(calls.miningSettings.length, 1);
    const put = calls.miningSettings[0];
    assert.ok(put.target.includes('/api/mechanics/mining/settings'));
    assert.equal(put.opts.method, 'PUT');
    assert.equal(put.opts.headers.Authorization, 'Bearer izo_test');
    assert.match(put.opts.headers['Idempotency-Key'] || '', /^[0-9a-f-]{36}$/);
    assert.deepEqual(put.body, { entityId: String(BUILT_ID), enabled: false });
    const reloadedToggle = document.getElementById('miningEnabledToggle');
    assert.equal(reloadedToggle.checked, false, 'после сохранения чекбокс выключен');

    const selectAfterReload = document.querySelector('.mining-substance-select');
    selectAfterReload.value = '110';
    selectAfterReload.dispatchEvent(new window.Event('change', { bubbles: true }));
    await settle(60);
    assert.equal(calls.miningSettings.length, 2);
    const substancePut = calls.miningSettings[1];
    assert.equal(substancePut.opts.method, 'PUT');
    assert.match(substancePut.opts.headers['Idempotency-Key'] || '', /^[0-9a-f-]{36}$/);
    assert.deepEqual(substancePut.body, {
      entityId: String(BUILT_ID),
      substance: 110,
      key: 'mining.t1'
    });

    document.querySelector('[data-obj-tab="cargo"]').click();
    await settle(60);
    assert.ok(body.textContent.includes('Трюм'));
    assert.ok(body.textContent.includes('Протий'));
    assert.ok(body.textContent.includes('40750'));
    assert.ok(body.textContent.includes('T1_compound06'));
    assert.ok(calls.shipCargo.length >= 1);
    assert.ok(calls.shipCargo[0].target.includes('entityId=' + BUILT_ID));
    assert.equal(calls.shipCargo[0].opts.headers.Authorization, 'Bearer izo_test');
    assert.ok(calls.shipFuel.length >= 1);
    assert.ok(calls.shipFuel[0].target.includes('entityId=' + BUILT_ID));
    assert.equal(calls.shipFuel[0].opts.headers.Authorization, 'Bearer izo_test');

    document.querySelector('[data-obj-tab="ai"]').click();
    await settle();
    const frame = document.querySelector('#objectPanelBody iframe');
    assert.ok(frame, 'iframe ИИ вставлен');
    assert.ok(frame.getAttribute('src').includes('/ai.html?entityId=' + BUILT_ID + '&embed=1'));

    document.getElementById('objectPanelClose').click();
    assert.equal(panel.style.display, 'none');
    assert.equal(panel.getAttribute('aria-hidden'), 'true');
  });

  test('сброс вещества шлёт key только своего канала', async (t) => {
    const calls = [];
    const page = await mapPage(t, {
      miningStatus: () => ({
        entityId: String(BUILT_ID),
        channels: [
          {
            key: 'mining.t1',
            tier: 1,
            covered: true,
            selectedSubstance: 107,
            selectedSubstanceName: 'T1_compound06',
            allowedSubstances: [{ ledgerId: 107, name: 'T1_compound06' }],
            blockedReasons: [],
            enabled: true
          },
          {
            key: 'mining.t2',
            tier: 2,
            covered: true,
            selectedSubstance: 206,
            selectedSubstanceName: 'T2_compound05',
            allowedSubstances: [{ ledgerId: 206, name: 'T2_compound05' }],
            blockedReasons: [],
            enabled: true
          }
        ]
      }),
      miningSettings: (target, opts, body) => {
        calls.push({ target, opts, body });
        return { entityId: String(BUILT_ID), keys: ['mining.t1', 'mining.t2'] };
      }
    });
    const { window, document } = page;
    window.state.selected = [BUILT_ID, 4, 'Буровой автомат', 10, 20];
    window.renderSelection();
    document.getElementById('objectPanelBtn').click();
    await settle();
    document.querySelector('[data-obj-tab="mining"]').click();
    await settle();

    const selects = document.querySelectorAll('.mining-substance-select');
    assert.equal(selects.length, 2);
    assert.equal(selects[0].getAttribute('data-mining-key'), 'mining.t1');
    assert.equal(selects[1].getAttribute('data-mining-key'), 'mining.t2');

    selects[0].value = '';
    selects[0].dispatchEvent(new window.Event('change', { bubbles: true }));
    await settle(60);

    assert.equal(calls.length, 1);
    assert.deepEqual(calls[0].body, {
      entityId: String(BUILT_ID),
      substance: null,
      key: 'mining.t1'
    });
  });

  test('чужой объект: кнопка «Обзор объекта», вкладки настроек недоступны', async (t) => {
    const page = await mapPage(t);
    const { window, document } = page;

    window.state.selected = [ALIEN_ID, 4, 'Чужой объект', 0, 0];
    window.renderSelection();
    const openBtn = document.getElementById('objectPanelBtn');
    assert.equal(openBtn.textContent, 'Обзор объекта');

    openBtn.click();
    await settle();
    const body = document.getElementById('objectPanelBody');
    assert.ok(body.textContent.includes('Чужой объект'));

    document.querySelector('[data-obj-tab="ai"]').click();
    await settle(20);
    assert.equal(document.querySelector('#objectPanelBody iframe'), null);
    assert.ok(body.textContent.includes('не ваш'));

    document.querySelector('[data-obj-tab="mining"]').click();
    await settle(20);
    assert.ok(body.textContent.includes('не ваш'));

    document.querySelector('[data-obj-tab="cargo"]').click();
    await settle(20);
    assert.ok(body.textContent.includes('не ваш'));
  });
});
