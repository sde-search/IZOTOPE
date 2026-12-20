'use strict';

// Построенные объекты игрока (kind 4) на /map.html: выбор, подпись, состав
// и счётчик в сводке. Canvas в jsdom нет — подменяем контекст.
//
// Окно закрывается через t.after: у страницы есть setInterval (часы тика), и без
// закрытия упавшая проверка оставила бы worker висеть.

const { describe, test } = require('node:test');
const assert = require('node:assert/strict');

const { createLab } = require('./harness');

const BUILT_ID = 501;
const WORLD_MAP = {
  defaultSpeed: 42,
  bounds: { minX: -1000, maxX: 1000, minY: -1000, maxY: 1000 },
  points: [
    [BUILT_ID, 4, 'Буровая станция', 0, 0, 'bp_lab_n_9da9fd0a', '⟨g-built⟩'],
    [1, 0, 'Звезда', 500, 500, '', '⟨g-star⟩']
  ]
};

const DETAILS = {
  id: String(BUILT_ID),
  name: 'Буровая станция',
  templateName: 'Base',
  blueprintId: 'bp_lab_n_9da9fd0a',
  parentEntityId: null,
  glyph: '⟨g-built⟩',
  totalMass: '100',
  composition: [
    { ledgerId: '107', name: 'T1_compound06', amount: '10' },
    { ledgerId: '315', name: 'T3_conglomerate14', amount: '20' }
  ],
  properties: ['prop_cargo']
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

async function mapPage(t, options = {}) {
  const page = await createLab({
    pageFile: 'map.html',
    beforeScripts: installCanvas,
    settleMs: 120,
    worldMap: WORLD_MAP,
    worldEntity: () => DETAILS,
    apiKey: 'izo_test',
    authMe: { shipEntityId: '33720' },
    ...options
  });
  t.after(() => page.dom.window.close());
  return page;
}

async function settle(ms = 30) {
  await new Promise((resolve) => setTimeout(resolve, ms));
}

describe('Построенные объекты на карте', () => {
  test('kind 4 подписан как постройка и учтён в сводке', async (t) => {
    const page = await mapPage(t);

    assert.equal(page.window.KIND_LABELS[4], 'Постройка игрока');
    assert.equal(page.window.KIND_BUILT, 4);
    const stats = page.document.getElementById('mapStats').textContent;
    assert.ok(stats.includes('Построек: 1'));
  });

  test('точка kind 4 выбирается, показывает подпись, состав и кнопку курса', async (t) => {
    const page = await mapPage(t);
    const w = page.window;
    const screen = w.worldToScreen(0, 0);

    const found = w.findNearest(screen.x, screen.y);
    assert.ok(found);
    assert.equal(found[0], BUILT_ID);
    assert.equal(found[1], 4);

    w.state.selected = found;
    w.renderSelection();
    await settle();

    const info = page.document.getElementById('selectionInfo').textContent;
    assert.ok(info.includes('Буровая станция'));
    assert.ok(info.includes('Постройка игрока'));
    assert.ok(info.includes('Чертёж: bp_lab_n_9da9fd0a'));
    assert.ok(info.includes('T1_compound06 — 10 квант'));

    const actions = page.document.getElementById('selectionActions');
    assert.equal(actions.style.display, 'block');
    assert.equal(page.document.getElementById('plotCourseBtn').textContent, 'Проложить курс');
  });
});
