'use strict';

// Поведенческие тесты страницы `/property-lab.html`.
// Свойство — канал: название, вещества и свободный ключ потребителя.

const { describe, test } = require('node:test');
const assert = require('node:assert/strict');

const { createLab, disableRandomUUID, TEST_UUID } = require('./harness');

function speedProperty() {
  return {
    id: 'speed',
    title: 'Скорость',
    draft: false,
    reader: 'speed',
    params: { base: '42', min: '1', max: '420' },
    substances: ['101']
  };
}

function keylessDraft() {
  return {
    id: 'prop_n_abc',
    title: 'Свечение',
    draft: true,
    reader: '',
    substances: ['5']
  };
}

function mechanics() {
  return [{
    key: 'speed',
    title: 'движение',
    description: 'Скорость объекта, ед/ч',
    parameters: [
      { name: 'base', title: 'Базовая скорость', kind: 'number', defaultValue: '42', unit: 'ед./ч', description: '' },
      { name: 'min', title: 'Минимум', kind: 'number', defaultValue: '1', description: '' },
      { name: 'max', title: 'Максимум', kind: 'number', defaultValue: '420', description: '' }
    ]
  }];
}


function constructionMechanics() {
  return [{
    key: 'construction',
    title: 'Постройка',
    description: 'Очередь строителя',
    parameters: [
      { name: 'domain', title: 'Домен', kind: 'select', options: ['space', 'ground'], defaultValue: 'space', description: '' },
      { name: 'tick_unit', title: 'Единица тика', kind: 'select', options: ['hour', 'day'], defaultValue: 'hour', description: '' },
      { name: 'rate', title: 'Скорость', kind: 'number', defaultValue: '100', description: '' },
      { name: 'queue', title: 'Очередь', kind: 'number', defaultValue: '3', description: '' },
      { name: 'radius', title: 'Радиус', kind: 'number', defaultValue: '5000', description: '' }
    ]
  }];
}

function materialCatalogue() {
  return [
    { ledgerId: 1, name: 'T0_Anchor', tier: 0, traits: { density: 1000 } },
    { ledgerId: 5, name: 'T0_Impulse', tier: 0, traits: { energyOutput: 1000 } },
    { ledgerId: 101, name: 'T1_compound00', tier: 1, traits: { energyOutput: 500 } },
    { ledgerId: 201, name: 'T2_material00', tier: 2, traits: { density: 400 } },
    { ledgerId: 301, name: 'T3_conglomerate00', tier: 3, traits: { energyOutput: 900 } }
  ];
}

const TIER_OF = { 1: 0, 5: 0, 101: 1, 201: 2, 301: 3 };

function chooseTier(window, document, tier) {
  const el = document.getElementById('substanceTier');
  el.value = String(tier);
  el.dispatchEvent(new window.Event('change', { bubbles: true }));
}

function pickerValues(document) {
  return Array.from(document.getElementById('substancePick').options)
    .map((option) => option.value);
}

function addSubstance(window, document, ledgerId) {
  chooseTier(window, document, TIER_OF[ledgerId]);
  const pick = document.getElementById('substancePick');
  const option = pick.querySelector('option[value="' + ledgerId + '"]');
  assert.ok(option, 'вещество #' + ledgerId + ' должно быть в списке своего тира');
  pick.value = String(ledgerId);
  document.getElementById('substanceAdd').click();
}

function removeByChip(document, ledgerId) {
  const chip = document.querySelector('#selectedSubstances .chip[data-remove="' + ledgerId + '"]');
  assert.ok(chip, 'чип вещества #' + ledgerId + ' должен быть в карточке');
  chip.click();
}

function setKey(window, document, key) {
  const input = document.getElementById('propKey');
  input.value = key;
  input.dispatchEvent(new window.Event('input', { bubbles: true }));
}

describe('конструктор свойств: канал и свободный ключ', () => {
  test('загрузка: placeholder виден, карточка скрыта, список единый', async () => {
    const { document } = await createLab({
      properties: [speedProperty(), keylessDraft()],
      mechanics: mechanics(),
      materials: materialCatalogue()
    });

    assert.equal(document.getElementById('placeholderBox').style.display, 'block');
    assert.equal(document.getElementById('detailBox').style.display, 'none');
    const list = document.getElementById('listPane').textContent;
    assert.ok(list.includes('Скорость') && list.includes('Свечение'));
    assert.equal(list.includes('Встроенные'), false, 'деления на встроенные больше нет');
    assert.equal(list.includes('Черновики'), false, 'деления на черновики больше нет');
  });

  test('«+ Свойство» открывает форму с двумя выпадающими списками', async () => {
    const { window, document } = await createLab({
      properties: [speedProperty()],
      mechanics: mechanics(),
      materials: materialCatalogue()
    });

    window.selectDraft('');

    assert.equal(document.getElementById('placeholderBox').style.display, 'none');
    assert.equal(document.getElementById('detailBox').style.display, 'block');
    assert.ok(document.getElementById('cardTitle').textContent.includes('Новое свойство'));

    const tier = document.getElementById('substanceTier');
    assert.equal(tier.value, '0');
    assert.equal(tier.options.length, 4);
    assert.deepEqual(pickerValues(document), ['1', '5']);
    assert.equal(document.getElementById('substancePick').options[0].textContent, 'T0_Anchor (1)');
  });

  test('смена тира пересобирает список веществ', async () => {
    const { window, document } = await createLab({
      properties: [speedProperty()],
      mechanics: mechanics(),
      materials: materialCatalogue()
    });

    window.selectDraft('');
    chooseTier(window, document, 1);
    assert.deepEqual(pickerValues(document), ['101']);
    chooseTier(window, document, 2);
    assert.deepEqual(pickerValues(document), ['201']);
    chooseTier(window, document, 3);
    assert.deepEqual(pickerValues(document), ['301']);
  });

  test('«Скорость» показывает ключ и известного потребителя', async () => {
    const { window, document } = await createLab({
      properties: [speedProperty()],
      mechanics: mechanics(),
      materials: materialCatalogue()
    });

    window.selectDraft('speed');

    assert.ok(document.getElementById('cardFormula').textContent.includes('Скорость ← T1_compound00'));
    assert.equal(document.getElementById('propTitle').value, 'Скорость');
    assert.equal(document.getElementById('propKey').value, 'speed');
    assert.ok(document.getElementById('consumerStatus').textContent.includes('Механика: движение'));
    assert.ok(document.getElementById('selectedSubstances').textContent.includes('compound00'));
  });

  test('неизвестный ключ даёт «Потребителя нет»', async () => {
    const { window, document } = await createLab({
      properties: [speedProperty()],
      mechanics: mechanics(),
      materials: materialCatalogue()
    });

    window.selectDraft('');
    setKey(window, document, 'my_key');

    assert.ok(document.getElementById('consumerStatus').textContent.includes('Потребителя нет'));
  });

  test('под параметрами механики видны человеческие пояснения', async () => {
    const fullMechanics = [{
      key: 'speed',
      title: 'движение',
      description: 'Скорость объекта',
      parameters: [
        { name: 'base', title: 'Базовая скорость', kind: 'number', defaultValue: '42', description: 'Скорость при полном покрытии, ед/ч.' },
        { name: 'min', title: 'Минимум', kind: 'number', defaultValue: '1', description: 'Ниже не опускается.' },
        { name: 'max', title: 'Максимум', kind: 'number', defaultValue: '420', description: 'Выше не поднимается.' }
      ]
    }];
    const { window, document } = await createLab({
      properties: [speedProperty()],
      mechanics: fullMechanics,
      materials: materialCatalogue()
    });

    window.selectDraft('');
    setKey(window, document, 'speed');

    const text = document.getElementById('mechanicParams').textContent;
    assert.ok(text.includes('Скорость при полном покрытии'));
    assert.ok(text.includes('Ниже не опускается'));
    assert.ok(text.includes('Выше не поднимается'));
  });

  test('числовой параметр можно сделать случайным и сохранить JSON', async () => {
    let sent = null;
    const { window, document } = await createLab({
      properties: [speedProperty()],
      mechanics: mechanics(),
      materials: materialCatalogue(),
      onRequest: (url, opts, method) => {
        sent = { method, body: JSON.parse(opts.body) };
        return Object.assign(speedProperty(), { params: sent.body.params });
      }
    });

    window.selectDraft('speed');
    const toggle = document.querySelector('[data-random-toggle="base"]');
    assert.ok(toggle, 'у числового параметра есть «случайно»');
    toggle.checked = true;
    toggle.dispatchEvent(new window.Event('change', { bubbles: true }));

    const min = document.querySelector('[data-random-min="base"]');
    const max = document.querySelector('[data-random-max="base"]');
    assert.ok(min && max, 'поля диапазона появились');
    assert.ok(document.querySelector('[data-random-rule="base"]').textContent.includes('Диапазон (ОТ–ДО)'));
    const editorText = document.querySelector('[data-random-editor="base"]').textContent;
    assert.ok(editorText.includes('ОТ') && editorText.includes('ДО') && editorText.includes('ШАГ'));
    min.value = '10';
    min.dispatchEvent(new window.Event('input', { bubbles: true }));
    max.value = '20';
    max.dispatchEvent(new window.Event('input', { bubbles: true }));

    assert.ok(document.querySelector('[data-random-example="base"]').textContent.includes('пример'));
    await window.saveDraft();

    const spec = JSON.parse(sent.body.params.base);
    assert.equal(spec.rule, 'range');
    assert.equal(spec.min, '10');
    assert.equal(spec.max, '20');
  });

  test('срок жизни показывается в тиках и поддерживает random', async () => {
    const aging = [{
      key: 'aging',
      title: 'Старение',
      description: 'Срок жизни объекта',
      parameters: [{
        name: 'lifetime_ticks',
        title: 'Срок жизни, тиков',
        kind: 'number',
        defaultValue: '48',
        description: 'Сколько часов (тиков) живёт объект.'
      }]
    }];
    const { window, document } = await createLab({
      properties: [],
      mechanics: aging,
      materials: materialCatalogue()
    });

    window.selectDraft('');
    setKey(window, document, 'aging');
    const text = document.getElementById('mechanicParams').textContent;
    assert.ok(text.includes('Срок жизни, тиков'));
    assert.ok(text.includes('Сколько часов (тиков) живёт объект'));

    const toggle = document.querySelector('[data-random-toggle="lifetime_ticks"]');
    assert.ok(toggle);
    toggle.checked = true;
    toggle.dispatchEvent(new window.Event('change', { bubbles: true }));
    assert.ok(document.querySelector('[data-random-rule="lifetime_ticks"]').textContent.includes('Диапазон'));
  });

  test('калькулятор скорости отправляет параметры и показывает результат', async () => {
    let sent = null;
    const { window, document } = await createLab({
      properties: [speedProperty()],
      mechanics: mechanics(),
      materials: materialCatalogue(),
      speedCalc: (body) => {
        sent = body;
        return { speed: 21 };
      }
    });

    window.selectDraft('speed');
    document.getElementById('speedCalcUseful').value = '500';
    document.getElementById('speedCalcMass').value = '1000';
    document.getElementById('speedCalcCargo').value = '0';
    await window.runSpeedCalc();

    assert.ok(sent, 'калькулятор вызвал сервер');
    assert.equal(sent.usefulMass, '500');
    assert.equal(sent.mass, '1000');
    assert.equal(sent.params.base, '42');
    assert.ok(document.getElementById('speedCalcResult').textContent.includes('21'));
    assert.ok(document.getElementById('speedCalcResult').textContent.includes('ед./ч'));
    assert.ok(document.getElementById('mechanicParams').textContent.includes('Скорость, ед./ч'));
    assert.ok(document.getElementById('mechanicParams').textContent.includes('360°') ||
      document.getElementById('mechanicParams').textContent.includes('0–359°'));
    assert.ok(document.getElementById('mechanicParams').textContent.includes('1°'));
  });

  test('по ключу speed появляются поля base/min/max с дефолтами', async () => {
    const { window, document } = await createLab({
      properties: [speedProperty()],
      mechanics: mechanics(),
      materials: materialCatalogue()
    });

    window.selectDraft('');
    setKey(window, document, 'speed');

    const names = Array.from(document.querySelectorAll('#mechanicParams input[data-param]'))
      .map((input) => input.dataset.param);
    assert.deepEqual(names, ['base', 'min', 'max']);
    assert.equal(document.querySelector('#mechanicParams input[data-param="base"]').value, '42');
    assert.equal(document.querySelector('#mechanicParams input[data-param="max"]').value, '420');
    assert.ok(document.getElementById('mechanicParams').textContent.includes('ед./ч'));
  });

  test('неизвестный ключ не рисует полей параметров', async () => {
    const { window, document } = await createLab({
      properties: [speedProperty()],
      mechanics: mechanics(),
      materials: materialCatalogue()
    });

    window.selectDraft('');
    setKey(window, document, 'my_key');

    assert.equal(document.querySelectorAll('#mechanicParams input[data-param]').length, 0);
    assert.ok(document.getElementById('consumerStatus').textContent.includes('Потребителя нет'));
  });

  test('мусорные параметры сохранённого свойства не отправляются', async () => {
    let sentRequest = null;
    const property = Object.assign(speedProperty(), {
      params: { base: '42', min: '1', max: '420', junk: 'x' }
    });

    const { window, document } = await createLab({
      properties: [property],
      mechanics: mechanics(),
      materials: materialCatalogue(),
      onRequest: (url, opts, method) => {
        sentRequest = { url, method, body: JSON.parse(opts.body) };
        return property;
      }
    });

    window.selectDraft('speed');

    assert.equal(document.querySelector('#mechanicParams input[data-param="junk"]'), null,
      'поля чужого параметра нет');
    await window.saveDraft();

    assert.deepEqual(Object.keys(sentRequest.body.params).sort(), ['base', 'max', 'min']);
  });

  test('описание механики видно в списке и сохраняется', async () => {
    let sentRequest = null;
    const property = Object.assign(speedProperty(), { description: 'Греет корпус' });

    const { window, document } = await createLab({
      properties: [property],
      mechanics: mechanics(),
      materials: materialCatalogue(),
      onRequest: (url, opts, method) => {
        sentRequest = { url, method, body: JSON.parse(opts.body) };
        return Object.assign(property, { description: 'Новое описание' });
      }
    });

    assert.ok(document.getElementById('listPane').textContent.includes('Греет корпус'));
    window.selectDraft('speed');
    assert.equal(document.getElementById('propDescription').value, 'Греет корпус');

    document.getElementById('propDescription').value = 'Новое описание';
    await window.saveDraft();

    assert.equal(sentRequest.body.description, 'Новое описание');
  });

  test('сохранение отправляет изменённые params', async () => {
    let sentRequest = null;
    const properties = [];

    const { window, document } = await createLab({
      properties,
      mechanics: mechanics(),
      materials: materialCatalogue(),
      onRequest: (url, opts, method) => {
        sentRequest = { url, method, body: JSON.parse(opts.body) };
        return {
          id: 'prop_n_saved',
          title: 'Скорость 100',
          draft: false,
          reader: 'speed',
          params: { base: '100', min: '1', max: '420' },
          substances: ['101']
        };
      }
    });

    window.selectDraft('');
    document.getElementById('propTitle').value = 'Скорость 100';
    addSubstance(window, document, 101);
    setKey(window, document, 'speed');
    const base = document.querySelector('#mechanicParams input[data-param="base"]');
    base.value = '100';
    base.dispatchEvent(new window.Event('input', { bubbles: true }));

    await window.saveDraft();

    assert.deepEqual(sentRequest.body.params, { base: '100', min: '1', max: '420' });
  });

  test('строковый LedgerId из API нормализуется, в тело уходит число', async () => {
    let sentRequest = null;

    const { window, document } = await createLab({
      properties: [speedProperty()],
      mechanics: mechanics(),
      materials: materialCatalogue(),
      onRequest: (url, opts, method) => {
        sentRequest = { url, method, body: JSON.parse(opts.body) };
        return speedProperty();
      }
    });

    window.selectDraft('speed');
    assert.ok(document.getElementById('cardFormula').textContent.includes('T1_compound00'));
    await window.saveDraft();

    assert.deepEqual(sentRequest.body, { title: 'Скорость', reader: 'speed', description: '', automatable: false, params: { base: '42', min: '1', max: '420' }, substances: [101] });
  });

  test('кнопка «Добавить» кладёт вещество в формулу и в чипы', async () => {
    const { window, document } = await createLab({
      properties: [speedProperty()],
      mechanics: mechanics(),
      materials: materialCatalogue()
    });

    window.selectDraft('');
    addSubstance(window, document, 101);
    assert.ok(document.getElementById('cardFormula').textContent.includes('compound00'));
    assert.ok(document.getElementById('selectedSubstances').textContent.includes('compound00'));
  });

  test('повторное добавление не создаёт дубль', async () => {
    const { window, document } = await createLab({
      properties: [speedProperty()],
      mechanics: mechanics(),
      materials: materialCatalogue()
    });

    window.selectDraft('');
    addSubstance(window, document, 101);
    addSubstance(window, document, 101);
    assert.equal(document.querySelectorAll('#selectedSubstances .chip[data-remove="101"]').length, 1);
    assert.ok(document.getElementById('status').textContent.includes('Уже добавлено'));
  });

  test('удаление вещества чипом «×» очищает формулу', async () => {
    const { window, document } = await createLab({
      properties: [speedProperty()],
      mechanics: mechanics(),
      materials: materialCatalogue()
    });

    window.selectDraft('speed');
    removeByChip(document, 101);
    assert.equal(document.querySelectorAll('#selectedSubstances .chip[data-remove="101"]').length, 0);
    assert.ok(document.getElementById('cardFormula').textContent.includes('(вещества не выбраны)'));
  });

  test('неизвестное вещество подписано как #<id>', async () => {
    const { window, document } = await createLab({
      properties: [{
        id: 'prop_x',
        title: 'Чужое',
        draft: true,
        reader: '',
        substances: ['999']
      }],
      mechanics: mechanics(),
      materials: materialCatalogue()
    });

    window.selectDraft('prop_x');
    assert.ok(document.getElementById('selectedSubstances').textContent.includes('#999'));
  });

  test('сохранение без названия: ошибка, запрос не уходит', async () => {
    let sentRequest = null;

    const { window, document } = await createLab({
      properties: [],
      mechanics: mechanics(),
      materials: materialCatalogue(),
      onRequest: (url, opts, method) => {
        sentRequest = { url, method };
        return { id: 'prop_n_saved' };
      }
    });

    window.selectDraft('');
    document.getElementById('propTitle').value = '';
    addSubstance(window, document, 101);
    await window.saveDraft();

    assert.ok(document.getElementById('status').textContent.includes('название'));
    assert.equal(sentRequest, null);
  });

  test('сохранение без веществ: «Выберите хотя бы одно вещество»', async () => {
    let sentRequest = null;

    const { window, document } = await createLab({
      properties: [],
      mechanics: mechanics(),
      materials: materialCatalogue(),
      onRequest: (url, opts, method) => {
        sentRequest = { url, method };
        return { id: 'prop_n_saved' };
      }
    });

    window.selectDraft('');
    document.getElementById('propTitle').value = 'Моё свойство';
    await window.saveDraft();

    assert.ok(document.getElementById('status').textContent.includes('Выберите хотя бы одно вещество'));
    assert.equal(sentRequest, null);
  });

  test('невалидный ключ блокирует сохранение', async () => {
    let sentRequest = null;

    const { window, document } = await createLab({
      properties: [],
      mechanics: mechanics(),
      materials: materialCatalogue(),
      onRequest: (url, opts, method) => {
        sentRequest = { url, method };
        return { id: 'prop_n_saved' };
      }
    });

    window.selectDraft('');
    document.getElementById('propTitle').value = 'Моё свойство';
    addSubstance(window, document, 101);
    setKey(window, document, 'Скорость');
    await window.saveDraft();

    assert.ok(document.getElementById('status').textContent.includes('Ключ'));
    assert.equal(sentRequest, null);
  });

  test('свободный ключ уходит в POST, обновление идёт PUT', async () => {
    let sentRequest = null;
    const properties = [];

    const { window, document } = await createLab({
      properties,
      mechanics: mechanics(),
      materials: materialCatalogue(),
      onRequest: async (url, opts, method) => {
        sentRequest = { url, method, body: JSON.parse(opts.body) };
        const saved = {
          id: 'prop_n_saved',
          title: 'Моё свойство',
          draft: false,
          reader: 'my_key',
          substances: ['101']
        };
        properties.push(saved);
        return saved;
      }
    });

    window.selectDraft('');
    document.getElementById('propTitle').value = 'Моё свойство';
    addSubstance(window, document, 101);
    setKey(window, document, 'my_key');
    await window.saveDraft();

    assert.equal(sentRequest.method, 'POST');
    assert.equal(sentRequest.url, '/api/dev/properties');
    assert.deepEqual(sentRequest.body, { title: 'Моё свойство', reader: 'my_key', description: '', automatable: false, params: {}, substances: [101] });
  });

  test('правка существующего свойства: PUT с ключом', async () => {
    let sentRequest = null;

    const { window, document } = await createLab({
      properties: [speedProperty()],
      mechanics: mechanics(),
      materials: materialCatalogue(),
      onRequest: (url, opts, method) => {
        sentRequest = { url, method, body: JSON.parse(opts.body) };
        return Object.assign(speedProperty(), { substances: ['101', '5'] });
      }
    });

    window.selectDraft('speed');
    addSubstance(window, document, 5);
    await window.saveDraft();

    assert.equal(sentRequest.method, 'PUT');
    assert.equal(sentRequest.url, '/api/dev/properties/speed');
    assert.deepEqual(sentRequest.body, { title: 'Скорость', reader: 'speed', description: '', automatable: false, params: { base: '42', min: '1', max: '420' }, substances: [101, 5] });
  });

  test('«Загрузить примеры» шлёт POST и перечитывает список', async () => {
    const sent = [];
    const properties = [];

    const { window, document } = await createLab({
      properties,
      mechanics: mechanics(),
      materials: materialCatalogue(),
      onRequest: (url, opts, method) => {
        sent.push({ url, method });
        if (url.includes('seed-examples')) {
          properties.push(speedProperty());
          return { seeded: 1 };
        }
        return null;
      }
    });

    await window.seedExamples();

    assert.equal(sent.length, 1);
    assert.equal(sent[0].method, 'POST');
    assert.equal(sent[0].url, '/api/dev/properties/seed-examples');
    assert.ok(document.getElementById('status').textContent.includes('1'));
    assert.ok(document.getElementById('listPane').textContent.includes('Скорость'));
  });

  test('«Очистить всё»: отмена confirm не шлёт, согласие шлёт POST', async () => {
    const cancel = await createLab({
      properties: [speedProperty()],
      mechanics: mechanics(),
      materials: materialCatalogue(),
      confirmResult: false,
      onRequest: (url) => { throw new Error('не должно быть запроса: ' + url); }
    });

    await cancel.window.clearAll();

    const sent = [];
    const properties = [speedProperty()];
    const agree = await createLab({
      properties,
      mechanics: mechanics(),
      materials: materialCatalogue(),
      confirmResult: true,
      onRequest: (url, opts, method) => {
        sent.push({ url, method });
        properties.length = 0;
        return { cleared: 1 };
      }
    });

    await agree.window.clearAll();

    assert.equal(sent.length, 1);
    assert.equal(sent[0].method, 'POST');
    assert.equal(sent[0].url, '/api/dev/properties/clear-all');
    assert.ok(agree.document.getElementById('status').textContent.includes('1'));
  });

  test('удаление свойства: отмена confirm не отправляет DELETE, согласие отправляет', async () => {
    let sentRequest = null;

    const cancelLab = await createLab({
      properties: [keylessDraft()],
      mechanics: mechanics(),
      materials: materialCatalogue(),
      confirmResult: false,
      onRequest: (url, opts, method) => {
        sentRequest = { url, method };
        return { id: 'x', deleted: true };
      }
    });

    cancelLab.window.selectDraft('prop_n_abc');
    assert.notEqual(cancelLab.document.getElementById('deleteBtn').style.display, 'none');
    await cancelLab.window.deleteDraft();
    assert.equal(sentRequest, null);

    const sent = [];
    const agreeLab = await createLab({
      properties: [keylessDraft()],
      mechanics: mechanics(),
      materials: materialCatalogue(),
      confirmResult: true,
      onRequest: (url, opts, method) => {
        sent.push({ url, method });
        return { id: 'x', deleted: true };
      }
    });

    agreeLab.window.selectDraft('prop_n_abc');
    await agreeLab.window.deleteDraft();

    assert.equal(sent.length, 1);
    assert.equal(sent[0].method, 'DELETE');
    assert.equal(sent[0].url, '/api/dev/properties/prop_n_abc');
  });


  test('по ключу construction рисуются select domain/tick_unit и сохраняются', async () => {
    let sentRequest = null;

    const { window, document } = await createLab({
      properties: [],
      mechanics: constructionMechanics(),
      materials: materialCatalogue(),
      onRequest: (url, opts, method) => {
        sentRequest = { url, method, body: JSON.parse(opts.body) };
        return {
          id: 'prop_construction',
          title: 'Стройка',
          draft: false,
          reader: 'construction',
          params: sentRequest.body.params,
          substances: ['101']
        };
      }
    });

    window.selectDraft('');
    document.getElementById('propTitle').value = 'Стройка';
    addSubstance(window, document, 101);
    setKey(window, document, 'construction');

    const domain = document.querySelector('#mechanicParams select[data-param="domain"]');
    const tick = document.querySelector('#mechanicParams select[data-param="tick_unit"]');
    assert.ok(domain, 'домен — выпадающий список');
    assert.ok(tick, 'единица тика — выпадающий список');
    assert.deepEqual(Array.from(domain.options).map((option) => option.value), ['space', 'ground']);
    assert.deepEqual(Array.from(tick.options).map((option) => option.value), ['hour', 'day']);
    assert.equal(document.querySelectorAll('#mechanicParams input[data-param]').length, 3,
      'rate/queue/radius остаются числовыми полями');

    domain.value = 'ground';
    domain.dispatchEvent(new window.Event('change', { bubbles: true }));

    await window.saveDraft();

    assert.equal(sentRequest.body.params.domain, 'ground');
    assert.equal(sentRequest.body.params.tick_unit, 'hour');
  });

  test('старых элементов и деления на встроенные больше нет', async () => {
    const { window, document } = await createLab({
      properties: [speedProperty(), keylessDraft()],
      mechanics: mechanics(),
      materials: materialCatalogue()
    });

    window.selectDraft('speed');

    assert.equal(document.getElementById('substanceList'), null);
    assert.equal(document.getElementById('propMode'), null);
    assert.equal(document.querySelectorAll('input[data-axis]').length, 0);
    assert.equal(window.SUBSTANCE_RU, undefined);
    assert.equal(document.body.innerHTML.includes('Протий'), false);

    assert.ok(document.getElementById('cardSubstances').textContent.includes('кормят канал'));
    assert.ok(document.querySelector('header .note').textContent.includes('Свойство — канал'));
    assert.ok(document.getElementById('consumerStatus').textContent.includes('движение'));
  });
});

describe('конструктор свойств: параметры не теряются', () => {
  test('без известной механики сохранение сохраняет params', async () => {
    let sent = null;
    const tank = {
      id: 'prop_n_tank', title: 'Топливный бак', draft: false,
      reader: 'tank', params: { capacity: '50000' }, substances: ['101']
    };
    const { window } = await createLab({
      properties: [tank],
      mechanics: [],
      materials: materialCatalogue(),
      onRequest: (url, opts) => {
        sent = JSON.parse(opts.body);
        return tank;
      }
    });

    window.selectDraft('prop_n_tank');
    await window.saveDraft();

    assert.ok(sent, 'запрос ушёл');
    assert.equal(sent.params.capacity, '50000', 'параметр ёмкости не потерян');
  });
});

describe('конструктор свойств: HTTP-контекст без crypto.randomUUID', () => {
  test('saveDraft шлёт POST с fallback Idempotency-Key и сохраняет', async () => {
    let sent = null;
    const properties = [];
    const { window, document } = await createLab({
      properties,
      mechanics: mechanics(),
      materials: materialCatalogue(),
      beforeScripts: disableRandomUUID,
      onRequest: (url, opts, method) => {
        sent = { url, method, headers: opts.headers, body: JSON.parse(opts.body) };
        const saved = {
          id: 'prop_n_saved',
          title: 'Свойство без UUID',
          draft: true,
          reader: '',
          params: {},
          substances: ['101']
        };
        properties.push(saved);
        return saved;
      }
    });

    assert.equal(typeof window.crypto.randomUUID, 'undefined', 'randomUUID недоступен');
    window.selectDraft('');
    document.getElementById('propTitle').value = 'Свойство без UUID';
    addSubstance(window, document, 101);

    await window.saveDraft();

    assert.ok(sent, 'запрос должен уйти');
    assert.equal(sent.method, 'POST');
    const key = sent.headers['Idempotency-Key'];
    assert.ok(typeof key === 'string' && key.trim().length > 0, 'Idempotency-Key не пуст');
    assert.match(key, /^[0-9a-f-]{36}$/, 'fallback-ключ похож на UUID');
    assert.notEqual(key, TEST_UUID, 'использован fallback, а не заглушка harness');
    assert.ok(document.getElementById('listPane').textContent.includes('Свойство без UUID'),
      'свойство появилось в списке после сохранения');
    assert.ok(!document.getElementById('status').textContent.includes('Ошибка сети'));
  });
});

describe('конструктор свойств: «Доступно для ИИ»', () => {
  test('свойство с automatable: true открывается с отмеченным чекбоксом и меткой в списке', async () => {
    const property = Object.assign(speedProperty(), { automatable: true });
    const { window, document } = await createLab({
      properties: [property],
      mechanics: mechanics(),
      materials: materialCatalogue()
    });

    assert.ok(document.getElementById('listPane').textContent.includes('· ИИ'));
    window.selectDraft('speed');
    assert.equal(document.getElementById('propAutomatable').checked, true);
  });

  test('новое свойство сохраняет automatable: true', async () => {
    let sent = null;
    const { window, document } = await createLab({
      properties: [],
      mechanics: mechanics(),
      materials: materialCatalogue(),
      onRequest: (url, opts, method) => {
        sent = { method, body: JSON.parse(opts.body) };
        return { id: 'prop_n_ai', title: 'Добыча T1', reader: 'mining.t1', automatable: true, substances: ['101'] };
      }
    });

    window.selectDraft('');
    document.getElementById('propTitle').value = 'Добыча T1';
    addSubstance(window, document, 101);
    document.getElementById('propAutomatable').checked = true;
    await window.saveDraft();

    assert.equal(sent.method, 'POST');
    assert.equal(sent.body.automatable, true);
  });

  test('существующее свойство сохраняет automatable: true через PUT', async () => {
    let sent = null;
    const property = Object.assign(speedProperty(), { automatable: true });
    const { window, document } = await createLab({
      properties: [property],
      mechanics: mechanics(),
      materials: materialCatalogue(),
      onRequest: (url, opts, method) => {
        sent = { method, body: JSON.parse(opts.body) };
        return property;
      }
    });

    window.selectDraft('speed');
    assert.equal(document.getElementById('propAutomatable').checked, true);
    await window.saveDraft();

    assert.equal(sent.method, 'PUT');
    assert.equal(sent.body.automatable, true);
  });
});
