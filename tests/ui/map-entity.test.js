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
  glyph: '⟨g-planet⟩',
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
    apiKey: 'izo_test',
    authMe: { shipEntityId: '33720' },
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

  test('карта шлёт X-Admin-Key, а курс прокладывается по глифу через /api/glyphs/course', async (t) => {
    const mapCalls = [];
    const courseCalls = [];
    const page = await mapPage(t, {
      apiKey: 'izo_test',
      authMe: { shipEntityId: '33720' },
      worldMap: (target, opts) => {
        mapCalls.push({ target, opts });
        return {
          defaultSpeed: 42,
          bounds: { minX: -1000, maxX: 1000, minY: -1000, maxY: 1000 },
          points: [[33761, 1, 'Stuzet 7', 100400, 128590, 'bp_lab_planet_7', '⟨g-target⟩']]
        };
      },
      onRequest: (target, opts, method) => {
        courseCalls.push({ target, opts, method, body: opts && opts.body ? JSON.parse(opts.body) : null });
        return { message: 'Курс проложен', glyph: '⟨g-target⟩', speed: 42 };
      }
    });
    assert.ok(mapCalls.length >= 1);
    assert.equal(mapCalls[0].opts.headers.Authorization, 'Bearer izo_test');
    assert.ok(!mapCalls[0].opts.headers['X-Admin-Key']);

    page.window.state.selected = page.window.state.points[0];
    await page.window.plotSelectedCourse();

    assert.equal(courseCalls.length, 1);
    const call = courseCalls[0];
    assert.ok(call.target.endsWith('/api/glyphs/course'));
    assert.equal(call.method, 'POST');
    assert.equal(call.opts.headers.Authorization, 'Bearer izo_test');
    assert.match(call.opts.headers['Idempotency-Key'] || '', /^[0-9a-f-]{36}$/);
    assert.deepEqual(call.body, { glyph: '⟨g-target⟩' });
  });

  test('курс для выбранного своего корабля с speed шлёт entityId', async (t) => {
    const courseCalls = [];
    const page = await mapPage(t, {
      worldMap: {
        defaultSpeed: 42,
        bounds: { minX: -1000, maxX: 1000, minY: -1000, maxY: 1000 },
        points: [[501, 4, 'Буровой корабль', 10, 20, 'bp_lab_drill', '⟨g-built⟩']]
      },
      ownedObjects: {
        objects: [{
          id: '501', name: 'Буровой корабль', templateName: 'PlayerShip', isShip: false,
          hasAi: true, hasSpeed: true, glyph: '⟨g-built⟩', mechanics: ['ai', 'speed']
        }]
      },
      onRequest: (target, opts, method) => {
        courseCalls.push({ target, opts, method, body: opts && opts.body ? JSON.parse(opts.body) : null });
        return { message: 'Курс проложен', glyph: '⟨g-built⟩', speed: 21 };
      }
    });
    await settle(60);

    page.window.state.selected = page.window.state.points[0];
    await page.window.plotSelectedCourse();

    assert.equal(courseCalls.length, 1);
    assert.deepEqual(courseCalls[0].body, { glyph: '⟨g-built⟩', entityId: '501' });
  });

  test('без админ-ключа корабль берётся из точки карты и «К кораблю» не показывает пустоту', async (t) => {
    const page = await mapPage(t, {
      navigationStatus: {
        shipEntityId: '33720',
        currentGlyph: '⟨ship⟩',
        isInTransit: false,
        speed: 42,
        maxSpeed: 42,
        speedUnit: 'ед./ч',
        speedIcon: 'speed',
        remainingDistance: '0',
        estimatedTicks: 0,
        currentTurn: 1
      },
      worldMap: {
        defaultSpeed: 42,
        bounds: { minX: -1000, maxX: 1000, minY: -1000, maxY: 1000 },
        points: [
          [34061, 3, 'Чужой корабль', 999999, 999999, 'bp_other', '⟨other⟩'],
          [33720, 3, 'Корабль', 321, -123, 'bp_lab_ship', '⟨ship⟩']
        ]
      }
    });
    await settle(80);
    assert.equal(page.window.state.ship.x, 321);
    assert.equal(page.window.state.ship.y, -123);
    page.window.focusShip();
    assert.equal(page.window.state.camX, 321);
    assert.equal(page.window.state.camY, -123);
    assert.ok(Number.isFinite(page.window.state.scale));
    const hud = page.document.getElementById('shipHud').textContent;
    assert.ok(!hud.includes('undefined'));
    assert.ok(hud.includes('321'));
  });

  test('без входа игрока карта показывает понятную ошибку', async (t) => {
    const page = await mapPage(t, { apiKey: '', adminKeyError: true });
    const stats = page.document.getElementById('mapStats').textContent;
    assert.ok(stats.includes('Нужен вход игрока') || stats.includes('ключ админки'));
  });

  test('карта не зовёт auto-key и грузится с Bearer', async (t) => {
    const autoKeyCalls = [];
    const mapCalls = [];
    await mapPage(t, {
      apiKey: 'izo_test',
      authMe: { shipEntityId: '33720' },
      worldMap: (target, opts) => {
        mapCalls.push({ target, opts });
        return {
          defaultSpeed: 42,
          bounds: { minX: -1000, maxX: 1000, minY: -1000, maxY: 1000 },
          points: []
        };
      },
      onRequest: (target) => {
        if (String(target).includes('/api/admin/auto-key')) autoKeyCalls.push(target);
      }
    });
    assert.equal(autoKeyCalls.length, 0);
    assert.ok(mapCalls.length >= 1);
    assert.equal(mapCalls[0].opts.headers.Authorization, 'Bearer izo_test');
    assert.ok(!mapCalls[0].opts.headers['X-Admin-Key']);
  });

  test('карта берёт ключ админки из localStorage, не из auto-key', async (t) => {
    const autoKeyCalls = [];
    const mapCalls = [];
    await mapPage(t, {
      apiKey: '',
      beforeScripts: (window) => {
        installCanvas(window);
        window.localStorage.setItem('izo_admin_key', 'stored-admin');
      },
      worldMap: (target, opts) => {
        mapCalls.push({ target, opts });
        return {
          defaultSpeed: 42,
          bounds: { minX: -1000, maxX: 1000, minY: -1000, maxY: 1000 },
          points: []
        };
      },
      onRequest: (target) => {
        if (String(target).includes('/api/admin/auto-key')) autoKeyCalls.push(target);
      }
    });
    assert.equal(autoKeyCalls.length, 0);
    assert.ok(mapCalls.length >= 1);
    assert.equal(mapCalls[0].opts.headers['X-Admin-Key'], 'stored-admin');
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
