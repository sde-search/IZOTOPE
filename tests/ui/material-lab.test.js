'use strict';

// Поведенческие тесты страницы `/material-lab.html`: ручное имя вещества.
// Префикс `T{n}_` фиксирован, редактируется только хвост. Проверяем то, что
// делает игрок: ввод, кнопки, отправленный запрос и экранирование ответа.

const { describe, test } = require('node:test');
const assert = require('node:assert/strict');

const { createLab, disableRandomUUID, TEST_UUID } = require('./harness');

function zeroTraits() {
  return {
    density: 0, conductivity: 0, thermalResistance: 0, shielding: 0,
    energyOutput: 0, quantumFactor: 0, bioCompatibility: 0, decayPower: 0
  };
}

// Одно вещество яруса 2 с дефолтным именем T2_material00.
function material(overrides = {}) {
  return Object.assign({
    ledgerId: 201,
    name: 'T2_material00',
    defaultName: 'T2_material00',
    prefix: 'T2_',
    editable: 'material00',
    nameOverridden: false,
    tier: 2,
    overridden: false,
    recipeOverridden: false,
    traits: zeroTraits(),
    baseline: zeroTraits(),
    outputAmount: 10,
    inputs: [],
    precursors: [],
    batch: null
  }, overrides);
}

function button(document, label) {
  return Array.from(document.querySelectorAll('#editForm button'))
    .find((el) => el.textContent.includes(label));
}

function tick(ms = 120) {
  return new Promise((resolve) => setTimeout(resolve, ms));
}

describe('material-lab: ползунки без связей', () => {
  function precursor(overrides = {}) {
    return material(Object.assign({
      ledgerId: 1,
      name: 'T0_precursor00',
      defaultName: 'T0_precursor00',
      prefix: 'T0_',
      editable: 'precursor00',
      tier: 0,
      traits: Object.assign(zeroTraits(), { density: 100, conductivity: 200 }),
      baseline: Object.assign(zeroTraits(), { density: 100, conductivity: 200 })
    }, overrides));
  }

  test('движение одного ползунка не меняет остальные', async () => {
    const { window, document } = await createLab({
      pageFile: 'material-lab.html',
      materials: [precursor()]
    });
    window.selectMaterial(1);

    const density = document.getElementById('f_density');
    density.value = '500';
    density.dispatchEvent(new window.Event('input', { bubbles: true }));

    assert.equal(document.getElementById('n_density').value, '500');
    assert.equal(document.getElementById('f_conductivity').value, '200');
    assert.equal(document.getElementById('n_conductivity').value, '200');
  });

  test('числовое окно двигает ползунок', async () => {
    const { window, document } = await createLab({
      pageFile: 'material-lab.html',
      materials: [precursor()]
    });
    window.selectMaterial(1);

    const number = document.getElementById('n_conductivity');
    number.value = '300';
    number.dispatchEvent(new window.Event('input', { bubbles: true }));

    assert.equal(document.getElementById('f_conductivity').value, '300');
  });

  test('сумма осей больше 1000 не блокирует сохранение', async () => {
    let requests = 0;
    const { window, document } = await createLab({
      pageFile: 'material-lab.html',
      materials: [precursor()],
      onRequest: () => { requests++; return {}; }
    });
    window.selectMaterial(1);

    const density = document.getElementById('f_density');
    density.value = '1000';
    density.dispatchEvent(new window.Event('input', { bubbles: true }));
    const conductivity = document.getElementById('n_conductivity');
    conductivity.value = '300';
    conductivity.dispatchEvent(new window.Event('input', { bubbles: true }));

    Array.from(document.querySelectorAll('button'))
      .find((el) => el.textContent.includes('Сохранить в файл')).click();
    await tick(30);

    assert.equal(requests, 1, 'значения отправлены, хотя сумма 1300');
    assert.ok(!document.querySelector('.status').textContent.includes('заблокировано'));
  });

  test('на странице нет подписи «расчёт»', async () => {
    const { window, document } = await createLab({
      pageFile: 'material-lab.html',
      materials: [precursor()]
    });
    window.selectMaterial(1);

    assert.ok(!document.getElementById('editForm').textContent.includes('расчёт'));
    assert.ok(!document.body.textContent.includes('расчёт'));
  });

  test('значения зажимаются до 1000', async () => {
    const { window, document } = await createLab({
      pageFile: 'material-lab.html',
      materials: [precursor()]
    });
    window.selectMaterial(1);

    const number = document.getElementById('n_density');
    number.value = '5000';
    number.dispatchEvent(new window.Event('input', { bubbles: true }));

    assert.equal(number.value, '1000');
    assert.equal(document.getElementById('f_density').value, '1000');
  });

  test('превышение бюджета рецепта блокирует PUT', async () => {
    let requests = 0;
    const { window, document } = await createLab({
      pageFile: 'material-lab.html',
      materials: [material({ ledgerId: 101, name: 'T1_compound00', tier: 1 })],
      onRequest: () => { requests++; return {}; }
    });
    window.selectMaterial(101);

    const first = document.getElementById('rn_1');
    first.value = '10';
    first.dispatchEvent(new window.Event('input', { bubbles: true }));
    const second = document.getElementById('rn_2');
    second.value = '5';
    second.dispatchEvent(new window.Event('input', { bubbles: true }));

    assert.ok(document.getElementById('recipeHint').textContent.includes('Превышение'));
    button(document, 'Применить рецепт').click();
    await tick(30);

    assert.equal(requests, 0);
    assert.ok(document.querySelector('.status').textContent.includes('заблокировано'));
  });

  test('сумма рецепта меньше бюджета блокирует PUT', async () => {
    let requests = 0;
    const { window, document } = await createLab({
      pageFile: 'material-lab.html',
      materials: [material({ ledgerId: 101, name: 'T1_compound00', tier: 1 })],
      onRequest: () => { requests++; return {}; }
    });
    window.selectMaterial(101);

    const first = document.getElementById('rn_1');
    first.value = '5';
    first.dispatchEvent(new window.Event('input', { bubbles: true }));

    button(document, 'Применить рецепт').click();
    await tick(30);

    assert.equal(requests, 0, 'неполный рецепт не отправляется');
    assert.ok(document.querySelector('.status').textContent.includes('ровно 10'));
  });
});

describe('material-lab: HTTP-контекст без crypto.randomUUID', () => {
  test('сохранение имени шлёт PUT с fallback Idempotency-Key', async () => {
    let request = null;
    const { window, document } = await createLab({
      pageFile: 'material-lab.html',
      materials: [material()],
      beforeScripts: disableRandomUUID,
      onRequest: (url, opts, method) => {
        request = { url, method, headers: opts.headers, body: JSON.parse(opts.body) };
        return material({ name: 'T2_Custom', editable: 'Custom', nameOverridden: true });
      }
    });

    assert.equal(typeof window.crypto.randomUUID, 'undefined', 'randomUUID недоступен');
    window.selectMaterial(201);
    document.getElementById('namePart').value = 'Custom';
    button(document, 'Сохранить имя').click();
    await tick();

    assert.ok(request, 'запрос должен уйти');
    assert.equal(request.method, 'PUT');
    const key = request.headers['Idempotency-Key'];
    assert.ok(typeof key === 'string' && key.trim().length > 0, 'Idempotency-Key не пуст');
    assert.match(key, /^[0-9a-f-]{36}$/, 'fallback-ключ похож на UUID');
    assert.notEqual(key, TEST_UUID, 'использован fallback, а не заглушка harness');
    assert.ok(document.getElementById('status').textContent.includes('Имя сохранено'));
  });
});

describe('material-lab: ручное имя вещества', () => {
  test('у ползунков характеристик виден масштаб 0–1000', async () => {
    const { window, document } = await createLab({
      pageFile: 'material-lab.html',
      materials: [material({
        ledgerId: 1, name: 'T0_precursor00', defaultName: 'T0_precursor00',
        prefix: 'T0_', editable: 'precursor00', tier: 0
      })]
    });

    window.selectMaterial(1);
    assert.ok(document.getElementById('editForm').textContent.includes('0–1000'));
  });

  test('префикс показан отдельно и не редактируется', async () => {
    const { window, document } = await createLab({
      pageFile: 'material-lab.html',
      materials: [material()]
    });

    window.selectMaterial(201);

    const prefix = document.getElementById('namePrefix');
    const part = document.getElementById('namePart');

    assert.ok(prefix, 'префикс должен быть на странице');
    assert.equal(prefix.textContent, 'T2_', 'префикс равен T2_');
    assert.notEqual(prefix.tagName, 'INPUT', 'префикс не поле ввода');
    assert.equal(part.value, 'material00', 'редактируемая часть без префикса');
    assert.equal(part.tagName, 'INPUT', 'хвост имени — поле ввода');
  });

  test('сохранение шлёт PUT с Idempotency-Key и телом без префикса', async () => {
    let request = null;
    const { window, document } = await createLab({
      pageFile: 'material-lab.html',
      materials: [material()],
      onRequest: (url, opts, method) => {
        request = { url, method, headers: opts.headers, body: JSON.parse(opts.body) };
        return material({ name: 'T2_Custom', editable: 'Custom', nameOverridden: true });
      }
    });

    window.selectMaterial(201);
    document.getElementById('namePart').value = 'Custom';
    button(document, 'Сохранить имя').click();
    await tick();

    assert.ok(request, 'запрос должен уйти');
    assert.equal(request.method, 'PUT', 'имя сохраняется методом PUT');
    assert.ok(request.url.includes('/api/dev/materials/201/name'), 'адрес с LedgerId и /name');
    assert.equal(request.headers['Idempotency-Key'], TEST_UUID, 'ключ идемпотентности передан');
    assert.deepEqual(request.body, { name: 'Custom' }, 'тело содержит только редактируемую часть');
    assert.ok(!request.body.name.startsWith('T2_'), 'префикс в тело не попадает');
  });

  test('сброс виден при переопределении и шлёт DELETE', async () => {
    let request = null;
    const { window, document } = await createLab({
      pageFile: 'material-lab.html',
      materials: [material({
        name: 'T2_Custom',
        editable: 'Custom',
        nameOverridden: true
      })],
      onRequest: (url, opts, method) => {
        request = { url, method, headers: opts.headers };
        return material();
      }
    });

    window.selectMaterial(201);

    const reset = button(document, 'Сбросить имя');
    assert.ok(reset, 'кнопка сброса видна для переименованного вещества');

    reset.click();
    await tick();

    assert.ok(request, 'запрос сброса должен уйти');
    assert.equal(request.method, 'DELETE', 'сброс выполняется методом DELETE');
    assert.ok(request.url.includes('/api/dev/materials/201/name'), 'адрес сброса');
    assert.equal(request.headers['Idempotency-Key'], TEST_UUID, 'ключ идемпотентности передан');
  });

  test('недопустимое имя показывает ошибку и не шлёт запрос', async () => {
    let requested = false;
    const { window, document } = await createLab({
      pageFile: 'material-lab.html',
      materials: [material()],
      onRequest: () => {
        requested = true;
        return material();
      }
    });

    window.selectMaterial(201);
    document.getElementById('namePart').value = 'bad name';
    button(document, 'Сохранить имя').click();
    await tick();

    assert.equal(requested, false, 'при ошибке запрос не отправляется');
    assert.ok(document.getElementById('status').textContent.length > 0,
      'причина видна в #status');
  });

  test('опасное имя из API экранируется в списке', async () => {
    const hostile = 'T2_"><img src=x onerror=alert(1)>';
    const { document } = await createLab({
      pageFile: 'material-lab.html',
      materials: [material({ name: hostile, editable: '"><img src=x onerror=alert(1)>' })]
    });

    const list = document.getElementById('listPane');
    assert.equal(list.querySelectorAll('img[src="x"]').length, 0, 'картинка из имени не создаётся');
    assert.ok(list.innerHTML.includes('&lt;img'), 'опасный текст остался текстом');
    assert.ok(list.textContent.includes(hostile), 'имя видно как текст');
  });
});

// Имена восьми осей приходят с `/api/dev/trait-axes`. Ключ в коде фиксирован,
// меняется только подпись: страница читает title, шлёт PUT и сбрасывает DELETE.
describe('material-lab: имена осей', () => {
  const AXIS_KEYS = [
    'density', 'conductivity', 'thermalResistance', 'shielding',
    'energyOutput', 'quantumFactor', 'bioCompatibility', 'decayPower'
  ];

  function precursor(overrides = {}) {
    return material(Object.assign({
      ledgerId: 1,
      name: 'T0_precursor00',
      defaultName: 'T0_precursor00',
      prefix: 'T0_',
      editable: 'precursor00',
      tier: 0,
      traits: Object.assign(zeroTraits(), { density: 100, conductivity: 200 }),
      baseline: Object.assign(zeroTraits(), { density: 100, conductivity: 200 })
    }, overrides));
  }

  // Ответ `/api/dev/trait-axes`: дефолтные axisNN, поверх — переданные имена.
  function axisList(titles = {}) {
    return AXIS_KEYS.map((key, index) => {
      const fallback = 'axis' + String(index).padStart(2, '0');
      const title = titles[key] || fallback;
      return { key, title, defaultTitle: fallback, overridden: title !== fallback };
    });
  }

  function axisName(document, key) {
    return document.getElementById('ax_' + key);
  }

  test('подписи приходят с API', async () => {
    const { window, document } = await createLab({
      pageFile: 'material-lab.html',
      materials: [precursor()],
      traitAxes: axisList({ density: 'Плотность-тест' })
    });
    window.selectMaterial(1);

    assert.equal(axisName(document, 'density').value, 'Плотность-тест',
      'подпись оси взята из API');
    assert.equal(axisName(document, 'conductivity').value, 'axis01',
      'у оси без переименования остался дефолт axisNN');
  });

  test('переименование шлёт PUT с ключом и Idempotency-Key', async () => {
    const requests = [];
    let state = axisList();
    const { window, document } = await createLab({
      pageFile: 'material-lab.html',
      materials: [precursor()],
      traitAxes: () => state,
      onRequest: (url, opts, method) => {
        const body = JSON.parse(opts.body);
        requests.push({ url, method, headers: opts.headers, body });
        state = state.map((axis) => axis.key === 'density'
          ? Object.assign({}, axis, { title: body.title, overridden: true })
          : axis);
        return { key: 'density', title: body.title };
      }
    });

    window.selectMaterial(1);
    document.getElementById('ax_density').value = 'Ускорение';
    button(document, 'Сохранить имена').click();
    await tick();

    const put = requests.find((r) => r.method === 'PUT');
    assert.ok(put, 'запрос на переименование ушёл');
    assert.ok(put.url.includes('/api/dev/trait-axes/density'), 'адрес с ключом оси');
    assert.equal(put.headers['Idempotency-Key'], TEST_UUID, 'ключ идемпотентности передан');
    assert.deepEqual(put.body, { title: 'Ускорение' }, 'тело содержит только новое имя');
    assert.equal(axisName(document, 'density').value, 'Ускорение',
      'после перерисовки видно новое имя');
  });

  test('сброс шлёт DELETE и возвращает axisNN', async () => {
    const requests = [];
    let state = axisList({ density: 'Ускорение' });
    const { window, document } = await createLab({
      pageFile: 'material-lab.html',
      materials: [precursor()],
      traitAxes: () => state,
      onRequest: (url, opts, method) => {
        requests.push({ url, method });
        if (method === 'DELETE') state = axisList();
        return { key: 'density' };
      }
    });

    window.selectMaterial(1);
    assert.equal(axisName(document, 'density').value, 'Ускорение',
      'своё имя видно до сброса');

    button(document, 'Сбросить имена').click();
    await tick();

    const del = requests.find((r) => r.method === 'DELETE');
    assert.ok(del, 'запрос на сброс ушёл');
    assert.ok(del.url.includes('/api/dev/trait-axes/density'), 'адрес с ключом оси');
    assert.equal(axisName(document, 'density').value, 'axis00',
      'после сброса вернулся дефолт axisNN');
  });

  test('переименование не сбрасывает несохранённые значения ползунков', async () => {
    let state = axisList();
    const { window, document } = await createLab({
      pageFile: 'material-lab.html',
      materials: [precursor()],
      traitAxes: () => state,
      onRequest: (url, opts, method) => {
        if (method === 'PUT') {
          const body = JSON.parse(opts.body);
          state = state.map((axis) => axis.key === 'density'
            ? Object.assign({}, axis, { title: body.title, overridden: true })
            : axis);
        }
        return { key: 'density' };
      }
    });

    window.selectMaterial(1);
    const slider = document.getElementById('f_density');
    slider.value = '640';
    slider.dispatchEvent(new window.Event('input', { bubbles: true }));

    document.getElementById('ax_density').value = 'Energy';
    button(document, 'Сохранить имена').click();
    await tick();

    assert.equal(document.getElementById('f_density').value, '640',
      'выставленное значение осталось в форме');
    assert.equal(document.getElementById('n_density').value, '640',
      'числовое окно тоже сохранило значение');
    assert.equal(axisName(document, 'density').value, 'Energy',
      'подпись обновилась без перерисовки формы');
  });

  test('имя характеристики стоит в одной строке с ползунком', async () => {
    const { window, document } = await createLab({
      pageFile: 'material-lab.html',
      materials: [precursor()]
    });
    window.selectMaterial(1);

    const row = document.getElementById('f_density').closest('.axis-row');
    assert.ok(row, 'ползунок внутри строки оси');
    assert.ok(row.querySelector('#ax_density'), 'поле имени в той же строке');
    assert.ok(row.querySelector('#n_density'), 'числовое окно в той же строке');
  });
});
