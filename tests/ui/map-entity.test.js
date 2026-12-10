'use strict';

// Карточка выбранной цели на /map.html: чертёж, состав из /api/world/entity/{id},
// строки «имя — количество» и итоговая масса. Canvas в jsdom нет — подменяем контекст.
//
// Окно закрывается через t.after: у страницы есть setInterval (часы тика), и без
// закрытия упавшая проверка оставила бы worker висеть.

const { describe, test } = require('node:test');
const assert = require('node:assert/strict');

const { createLab } = require('./harness');

const DETAILS = {
  id: '33761',
  name: 'Stuzet 7',
  templateName: 'Planet',
  blueprintId: 'bp_lab_planet_7',
  parentEntityId: '33721',
  x: 100400,
  y: 128590,
  totalMass: '170000000000000000',
  composition: [
    { ledgerId: '2', name: 'T0_precursor01', amount: '42500000000000000' },
    { ledgerId: '301', name: 'T3_conglomerate00', amount: '127500000000000000' }
  ],
  properties: ['prop_speed']
};

// jsdom не реализует canvas: странице нужен любой объект с методами 2D-контекста.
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
    ...options
  });
  t.after(() => page.dom.window.close());
  return page;
}

function selectPoint(window, id, kind = 1, name = 'Stuzet 7') {
  window.state.selected = [id, kind, name, 10, 20];
  window.renderSelection();
}

async function settle(ms = 30) {
  await new Promise((resolve) => setTimeout(resolve, ms));
}

describe('Карточка состава на карте', () => {
  test('форматтер рисует чертёж, строки «имя — количество» и итог', async (t) => {
    const page = await mapPage(t);

    const html = page.window.compositionHtml(DETAILS);

    assert.ok(html.includes('Чертёж: bp_lab_planet_7'));
    assert.equal((html.match(/class="composition-row"/g) || []).length, 2);
    assert.ok(html.includes('квант'));
    assert.ok(html.includes('T0_precursor01'));
    assert.ok(html.includes('T3_conglomerate00'));
    assert.ok(html.includes(' — '));
    assert.ok(html.includes('42 500 000 000 000 000'));
    assert.ok(html.includes('Итого масса, квант: 170 000 000 000 000 000'));
    assert.ok(html.includes('data-ledger="301"'));

    assert.ok(page.window.compositionHtml(null).includes('состав недоступен'));
    assert.ok(page.window.compositionHtml({ error: 'нет' }).includes('состав недоступен'));
    assert.ok(
      page.window.compositionHtml({ ...DETAILS, composition: [], totalMass: '0' })
        .includes('состав не заполнен'));
  });

  test('выбор точки догружает состав, курс по-прежнему прокладывается', async (t) => {
    const page = await mapPage(t, { worldEntity: () => DETAILS });

    selectPoint(page.window, 33761);
    await settle();

    const info = page.document.getElementById('selectionInfo').textContent;
    assert.ok(info.includes('Stuzet 7'));
    assert.ok(info.includes('Каменная планета'));
    assert.ok(info.includes('Чертёж: bp_lab_planet_7'));
    assert.ok(info.includes('T0_precursor01 — 42 500 000 000 000 000'));
    assert.ok(info.includes('Итого масса, квант: 170 000 000 000 000 000'));

    const actions = page.document.getElementById('selectionActions');
    assert.equal(actions.style.display, 'block');
    assert.equal(page.document.getElementById('plotCourseBtn').textContent, 'Проложить курс');
  });

  test('состав запрашивается один раз на id', async (t) => {
    const calls = [];
    const page = await mapPage(t, {
      worldEntity: (id) => {
        calls.push(id);
        return DETAILS;
      }
    });

    selectPoint(page.window, 33761);
    await settle();
    selectPoint(page.window, 33761);
    await settle();

    assert.deepEqual(calls, [33761]);
  });

  test('неизвестный объект показывает понятный текст и не кэширует ошибку', async (t) => {
    const page = await mapPage(t, {
      worldEntity: () => ({ status: 404, error: 'Сущность 999 не найдена' })
    });

    selectPoint(page.window, 999, 0, 'Призрак');
    await settle();

    const info = page.document.getElementById('selectionInfo').textContent;
    assert.ok(info.includes('Призрак'));
    assert.ok(info.includes('состав недоступен'));
    assert.equal(Object.keys(page.window.state.entityCache).length, 0);
  });

  test('пустой состав объясняется, а не выглядит ошибкой', async (t) => {
    const page = await mapPage(t, {
      worldEntity: () => ({ ...DETAILS, composition: [], totalMass: '0' })
    });

    selectPoint(page.window, 33761);
    await settle();

    const info = page.document.getElementById('selectionInfo').textContent;
    assert.ok(info.includes('состав не заполнен'));
    assert.ok(info.includes('Итого масса, квант: 0'));
  });
});
