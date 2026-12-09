'use strict';

// Поведенческие тесты страницы `/property-lab.html`.
// Каждый тест поднимает свежий jsdom: состояние одного сценария не течёт в другой.
// Проверяем то, что видит и делает игрок: клики, формы, отправку запроса.

const { describe, test } = require('node:test');
const assert = require('node:assert/strict');

const { createLab } = require('./harness');

// Встроенное свойство «Скорость»: читатель, две оси, инверсия плотности.
function builtInSpeed() {
  return {
    id: 'speed',
    title: 'Скорость',
    builtIn: true,
    edited: false,
    draft: false,
    reader: 'speed',
    mode: 'ratio',
    threshold: 0,
    readRoles: ['hull', 'engine'],
    axes: [
      { axis: 'energyOutput', invert: false },
      { axis: 'density', invert: true }
    ],
    starterWeights: [
      { axis: 'energyOutput', weight: 700 },
      { axis: 'density', weight: 300 }
    ]
  };
}

// Черновик без читателя: метод хода ещё не написан.
function blankDraft() {
  return {
    id: 'prop_n_abc',
    title: 'Свечение',
    builtIn: false,
    edited: false,
    draft: true,
    reader: '',
    mode: 'ratio',
    threshold: 0,
    readRoles: [],
    axes: [{ axis: 'energyOutput', invert: false }],
    starterWeights: [{ axis: 'energyOutput', weight: 1000 }]
  };
}

// Одноосное свойство с сохранённым весом: редактор не должен перебивать его на 1000.
function singleAxisDraft() {
  return {
    id: 'prop_n_single',
    title: 'Тяга',
    builtIn: false,
    edited: false,
    draft: true,
    reader: '',
    mode: 'ratio',
    threshold: 0,
    readRoles: [],
    axes: [{ axis: 'energyOutput', invert: false }],
    starterWeights: [{ axis: 'energyOutput', weight: 500 }]
  };
}

// Вещества для подсказки по осям: Импульс даёт энергоотдачу.
function materialCatalogue() {
  return [
    { ledgerId: 5, name: 'Импульс', traits: { energyOutput: 1000, density: 150 } },
    { ledgerId: 1, name: 'Опора', traits: { energyOutput: 50, density: 1000 } },
    { ledgerId: 7, name: 'Сигнал', traits: { energyOutput: 300, density: 250 } },
    { ledgerId: 8, name: 'Аномалия', traits: { energyOutput: 400, density: 100 } }
  ];
}

describe('конструктор свойств', () => {
  test('загрузка: видна подсказка, форма скрыта', async () => {
    const { document } = await createLab({
      properties: [builtInSpeed(), blankDraft()],
      materials: materialCatalogue()
    });

    assert.equal(document.getElementById('placeholderBox').style.display, 'block',
      'подсказка пустого состояния должна быть видна');
    assert.equal(document.getElementById('detailBox').style.display, 'none',
      'карточка свойства не должна показываться без выбора');
  });

  test('«+ Черновик»: открывает пустую форму с восемью осями', async () => {
    const { window, document } = await createLab({
      properties: [builtInSpeed(), blankDraft()],
      materials: materialCatalogue()
    });

    window.selectDraft('');

    assert.equal(document.getElementById('placeholderBox').style.display, 'none',
      'подсказка должна скрыться');
    assert.equal(document.getElementById('detailBox').style.display, 'block',
      'форма должна показаться');
    assert.ok(document.getElementById('cardTitle').textContent.includes('Новое свойство'),
      'заголовок должен быть «Новое свойство»');
    assert.equal(document.querySelectorAll('input[data-axis]').length, 8,
      'должны отрисоваться все восемь осей');

    const weights = Array.from(document.querySelectorAll('input[data-weight]'));
    assert.ok(weights.length === 8, 'у каждой оси должно быть поле веса');
    assert.ok(weights.every((input) => input.disabled === true),
      'пока ось не выбрана, её вес заблокирован');
  });

  test('встроенное «Скорость»: формула, подсказки и веса', async () => {
    const { window, document } = await createLab({
      properties: [builtInSpeed(), blankDraft()],
      materials: materialCatalogue()
    });

    window.selectDraft('speed');

    const title = document.getElementById('cardTitle').textContent;
    const formula = document.getElementById('cardFormula').textContent;
    const substances = document.getElementById('cardSubstances').textContent;

    assert.ok(title.includes('Скорость'), 'в заголовке имя свойства');
    assert.ok(formula.includes('Энергоотдача'), 'формула говорит про энергоотдачу');
    assert.ok(formula.includes('1000 − Плотность'),
      'инвертированная ось должна читаться как «1000 − Плотность»');
    assert.ok(substances.includes('Импульс'),
      'подсказка веществ должна называть Импульс');
    assert.equal(document.getElementById('propTitle').value, 'Скорость',
      'поле названия заполняется из свойства');
    assert.equal(document.querySelector('input[data-weight="energyOutput"]').value, '700',
      'вес энергоотдачи берётся из заготовки');
    assert.equal(document.querySelector('input[data-invert="density"]').checked, true,
      'инверсия плотности должна быть включена');
  });

  test('одноосное свойство сохраняет свой вес 500, а не 1000', async () => {
    const { window, document } = await createLab({
      properties: [builtInSpeed(), singleAxisDraft()],
      materials: materialCatalogue()
    });

    window.selectDraft('prop_n_single');

    const weight = document.querySelector('input[data-weight="energyOutput"]');
    assert.equal(weight.value, '500',
      'вес из starterWeights не должен перебиваться на 1000 при открытии');
    assert.equal(weight.disabled, false, 'у выбранной оси вес доступен для правки');
    assert.equal(document.getElementById('cardFormula').textContent.includes('× 500'), true,
      'формула тоже показывает сохранённый вес 500');
  });

  test('черновик без читателя помечен как черновик', async () => {
    const { window, document } = await createLab({
      properties: [builtInSpeed(), blankDraft()],
      materials: materialCatalogue()
    });

    window.selectDraft('prop_n_abc');

    assert.ok(document.getElementById('cardTitle').textContent.startsWith('✎'),
      'у черновика заголовок начинается со знака ✎');
    assert.ok(document.getElementById('cardMode').textContent.includes('метод хода'),
      'в режиме должно быть сказано, что метод хода ещё не написан');
  });

  test('переключение режима показывает и прячет поле порога', async () => {
    const { window, document } = await createLab({
      properties: [builtInSpeed(), blankDraft()],
      materials: materialCatalogue()
    });

    window.selectDraft('');

    document.getElementById('propMode').value = 'threshold';
    window.toggleThreshold();
    assert.equal(document.getElementById('thresholdField').style.display, 'block',
      'для режима threshold поле порога видно');

    document.getElementById('propMode').value = 'ratio';
    window.toggleThreshold();
    assert.equal(document.getElementById('thresholdField').style.display, 'none',
      'для режима ratio поле порога скрыто');
  });

  test('включение единственной оси ставит вес 1000', async () => {
    const { window, document } = await createLab({
      properties: [builtInSpeed(), blankDraft()],
      materials: materialCatalogue()
    });

    window.selectDraft('');

    document.querySelector('input[data-axis="decayPower"]').checked = true;
    window.onAxisToggle('decayPower');

    assert.equal(document.querySelector('input[data-weight="decayPower"]').value, '1000',
      'одна ось забирает все 1000 долей');
    assert.equal(document.querySelector('input[data-weight="decayPower"]').disabled, false,
      'включённая ось разблокирует свой вес');
  });

  test('collectAxes возвращает только выбранное', async () => {
    const { window, document } = await createLab({
      properties: [builtInSpeed(), blankDraft()],
      materials: materialCatalogue()
    });

    window.selectDraft('');

    document.querySelector('input[data-axis="decayPower"]').checked = true;
    window.onAxisToggle('decayPower');

    const axes = window.collectAxes();

    assert.equal(axes.length, 1, 'выбрана ровно одна ось');
    assert.equal(axes[0].axis, 'decayPower', 'имя оси совпадает');
    assert.equal(axes[0].invert, false, 'инверсия по умолчанию выключена');
  });

  test('сохранение без названия: ошибка и запрос не уходит', async () => {
    let sentRequest = null;

    const { window, document } = await createLab({
      properties: [],
      materials: materialCatalogue(),
      onRequest: (url, opts) => {
        sentRequest = { url, opts };
        return { id: 'prop_n_saved', draft: true, builtIn: false };
      }
    });

    window.selectDraft('');
    document.getElementById('propTitle').value = '';
    await window.saveDraft();

    assert.ok(document.getElementById('status').textContent.includes('название'),
      'статус должен требовать название');
    assert.equal(sentRequest, null, 'без названия запрос не отправляется');
  });

  test('сохранение без осей: ошибка', async () => {
    let sentRequest = null;

    const { window, document } = await createLab({
      properties: [],
      materials: materialCatalogue(),
      onRequest: (url, opts) => {
        sentRequest = { url, opts };
        return { id: 'prop_n_saved', draft: true, builtIn: false };
      }
    });

    window.selectDraft('');
    document.getElementById('propTitle').value = 'Моё свойство';
    await window.saveDraft();

    assert.ok(document.getElementById('status').textContent.includes('ось'),
      'статус должен требовать хотя бы одну ось');
    assert.equal(sentRequest, null, 'без осей запрос не отправляется');
  });

  test('сохранение с суммой весов не 1000: ошибка и запрос не уходит', async () => {
    let sentRequest = null;

    const { window, document } = await createLab({
      properties: [],
      materials: materialCatalogue(),
      onRequest: (url, opts, method) => {
        sentRequest = { url, opts, method };
        return { id: 'prop_n_saved', draft: true, builtIn: false };
      }
    });

    window.selectDraft('');
    document.getElementById('propTitle').value = 'Лишний вес';
    document.querySelector('input[data-axis="energyOutput"]').checked = true;
    window.onAxisToggle('energyOutput');
    document.querySelector('input[data-axis="density"]').checked = true;
    window.onAxisToggle('density');
    document.querySelector('input[data-weight="energyOutput"]').value = '700';
    document.querySelector('input[data-weight="density"]').value = '700';

    await window.saveDraft();

    const status = document.getElementById('status').textContent;
    assert.ok(status.includes('Сумма весов'), 'статус называет сумму весов');
    assert.ok(status.includes('1000'), 'статус напоминает про 1000');
    assert.equal(sentRequest, null, 'при сумме 1400 запрос не отправляется');
  });

  test('удаление черновика: DELETE с ключом идемпотентности', async () => {
    let sentRequest = null;

    const { window } = await createLab({
      properties: [blankDraft()],
      materials: materialCatalogue(),
      onRequest: (url, opts, method) => {
        sentRequest = {
          url,
          method,
          headers: opts && opts.headers
        };
        return { id: 'x', deleted: true };
      }
    });

    window.selectDraft('prop_n_abc');
    await window.deleteDraft();

    assert.ok(sentRequest, 'запрос на удаление должен уйти');
    assert.equal(sentRequest.method, 'DELETE', 'черновик удаляется через DELETE');
    assert.equal(sentRequest.url, '/api/dev/properties/prop_n_abc',
      'URL удаления содержит id свойства');
    assert.ok(sentRequest.headers && sentRequest.headers['Idempotency-Key'],
      'DELETE несёт Idempotency-Key');
    assert.match(sentRequest.headers['Idempotency-Key'], /^[0-9a-f-]{36}$/,
      'Idempotency-Key должен быть UUID');
  });

  test('полное сохранение: POST с ключом идемпотентности и телом свойства', async () => {
    let sentRequest = null;
    const properties = [];

    const { window, document } = await createLab({
      properties,
      materials: materialCatalogue(),
      onRequest: async (url, opts, method) => {
        sentRequest = {
          url,
          method,
          body: JSON.parse(opts.body),
          headers: opts.headers
        };
        const saved = {
          id: 'prop_n_saved',
          title: 'Моё свойство',
          draft: true,
          builtIn: false,
          mode: 'threshold',
          threshold: 450,
          axes: [{ axis: 'energyOutput', invert: false }],
          starterWeights: [{ axis: 'energyOutput', weight: 1000 }]
        };
        // Кладём сохранённое в мок-каталог: страница после saveDraft() перечитывает список.
        properties.push(saved);
        return saved;
      }
    });

    window.selectDraft('');
    document.getElementById('propTitle').value = 'Моё свойство';
    document.querySelector('input[data-axis="energyOutput"]').checked = true;
    window.onAxisToggle('energyOutput');
    document.querySelector('input[data-weight="energyOutput"]').value = '1000';
    document.getElementById('propMode').value = 'threshold';
    window.toggleThreshold();
    document.getElementById('propThreshold').value = '450';

    await window.saveDraft();

    assert.ok(sentRequest, 'запрос должен уйти');
    assert.equal(sentRequest.method, 'POST', 'новое свойство создаётся через POST');
    assert.equal(sentRequest.url, '/api/dev/properties', 'URL сохранения свойств');
    assert.match(sentRequest.headers['Idempotency-Key'] || '', /^[0-9a-f-]{36}$/,
      'Idempotency-Key должен быть UUID');
    assert.equal(sentRequest.body.title, 'Моё свойство', 'название в теле');
    assert.equal(sentRequest.body.mode, 'threshold', 'режим в теле');
    assert.equal(sentRequest.body.threshold, 450, 'порог в теле');
    assert.ok(sentRequest.body.axes.some((a) => a.axis === 'energyOutput'),
      'выбранная ось в теле');
    assert.ok(
      sentRequest.body.weights.some((w) => w.axis === 'energyOutput' && w.weight === 1000),
      'вес оси в теле'
    );
  });

  test('отмена confirm при удалении черновика: DELETE не уходит', async () => {
    let sentRequest = null;

    const { window } = await createLab({
      properties: [blankDraft()],
      materials: materialCatalogue(),
      confirmResult: false,
      onRequest: (url, opts, method) => {
        sentRequest = { url, method };
        return { id: 'x', deleted: true };
      }
    });

    window.selectDraft('prop_n_abc');
    await window.deleteDraft();

    assert.equal(sentRequest, null, 'после отказа в confirm запрос на удаление не отправляется');
  });

  test('согласие confirm при удалении черновика: DELETE уходит', async () => {
    let sentRequest = null;

    const { window } = await createLab({
      properties: [blankDraft()],
      materials: materialCatalogue(),
      confirmResult: true,
      onRequest: (url, opts, method) => {
        sentRequest = { url, method };
        return { id: 'x', deleted: true };
      }
    });

    window.selectDraft('prop_n_abc');
    await window.deleteDraft();

    assert.ok(sentRequest, 'после согласия запрос должен уйти');
    assert.equal(sentRequest.method, 'DELETE', 'согласие удаляет черновик через DELETE');
    assert.equal(sentRequest.url, '/api/dev/properties/prop_n_abc', 'URL содержит id черновика');
  });

  test('возврат исходных настроек встроенного: confirm спрашивает и отмена не шлёт DELETE', async () => {
    let sentRequest = null;
    const editedSpeed = Object.assign(builtInSpeed(), { edited: true });

    const { window } = await createLab({
      properties: [editedSpeed],
      materials: materialCatalogue(),
      confirmResult: false,
      onRequest: (url, opts, method) => {
        sentRequest = { url, method };
        return { id: 'x', deleted: true };
      }
    });

    window.selectDraft('speed');
    await window.deleteDraft();

    assert.equal(sentRequest, null, 'отказ от возврата исходных не отправляет DELETE');
  });

  test('счётчик суммы весов: 1000 / 1000 при корректной сумме и 700 при нехватке', async () => {
    const { window, document } = await createLab({
      properties: [builtInSpeed(), blankDraft()],
      materials: materialCatalogue()
    });

    window.selectDraft('speed');

    const display = document.getElementById('weightSumDisplay');
    assert.equal(display.textContent, 'Сумма весов: 1000 / 1000',
      'заготовка 700 + 300 должна давать ровно 1000');
    assert.equal(display.className, 'sum-ok', 'при 1000 индикатор зелёный');

    document.querySelector('input[data-weight="density"]').value = '0';
    window.updateWeightSum();

    assert.equal(display.textContent, 'Сумма весов: 700 / 1000',
      'при 700 счётчик показывает остаток');
    assert.equal(display.className, 'sum-bad', 'при сумме не 1000 индикатор красный');
  });

  test('«Разложить поровну» на двух осях даёт ровно 1000', async () => {
    const { window, document } = await createLab({
      properties: [],
      materials: materialCatalogue()
    });

    window.selectDraft('');
    document.querySelector('input[data-axis="energyOutput"]').checked = true;
    window.onAxisToggle('energyOutput');
    document.querySelector('input[data-axis="density"]').checked = true;
    window.onAxisToggle('density');

    window.distributeEvenly();

    const energy = Number(document.querySelector('input[data-weight="energyOutput"]').value);
    const density = Number(document.querySelector('input[data-weight="density"]').value);
    assert.equal(energy + density, 1000, 'сумма весов двух осей ровно 1000');
    assert.equal(energy, 500, 'первая ось получает половину');
    assert.equal(density, 500, 'вторая ось получает половину');
    assert.equal(document.getElementById('weightSumDisplay').textContent, 'Сумма весов: 1000 / 1000',
      'счётчик обновился после раскладки');
  });

  test('сохранение после «Разложить поровну» отправляет запрос', async () => {
    let sentRequest = null;
    const properties = [];

    const { window, document } = await createLab({
      properties,
      materials: materialCatalogue(),
      onRequest: async (url, opts, method) => {
        sentRequest = { url, method, body: JSON.parse(opts.body) };
        const saved = {
          id: 'prop_n_even',
          title: 'Ровное свойство',
          draft: true,
          builtIn: false,
          mode: 'ratio',
          threshold: 0,
          axes: [{ axis: 'energyOutput', invert: false }, { axis: 'density', invert: false }],
          starterWeights: [
            { axis: 'energyOutput', weight: 500 },
            { axis: 'density', weight: 500 }
          ]
        };
        properties.push(saved);
        return saved;
      }
    });

    window.selectDraft('');
    document.getElementById('propTitle').value = 'Ровное свойство';
    document.querySelector('input[data-axis="energyOutput"]').checked = true;
    window.onAxisToggle('energyOutput');
    document.querySelector('input[data-axis="density"]').checked = true;
    window.onAxisToggle('density');
    window.distributeEvenly();

    await window.saveDraft();

    assert.ok(sentRequest, 'после раскладки сохранение проходит');
    assert.equal(sentRequest.method, 'POST', 'новое свойство сохраняется через POST');
    const total = sentRequest.body.weights.reduce((sum, w) => sum + w.weight, 0);
    assert.equal(total, 1000, 'в теле запроса сумма весов ровно 1000');
    assert.ok(sentRequest.body.weights.some((w) => w.axis === 'energyOutput' && w.weight === 500),
      'энергоотдача получила 500');
    assert.ok(sentRequest.body.weights.some((w) => w.axis === 'density' && w.weight === 500),
      'плотность получила 500');
  });
});
