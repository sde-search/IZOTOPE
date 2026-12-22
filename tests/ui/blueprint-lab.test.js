'use strict';

// Поведенческие тесты страницы `/blueprint-lab.html`.
// Чертёж — плоский список ячеек: вещество и количество в квантах.
// Проверяем путь игрока: добавить ячейку, выбрать вещество, ввести массу, сохранить.

const { describe, test } = require('node:test');
const assert = require('node:assert/strict');

const { createLab } = require('./harness');

function catalogue() {
  return [
    { ledgerId: 1, name: 'T0_Anchor', tier: 0, shares: { '1': 1000 } },
    { ledgerId: 5, name: 'T0_Impulse', tier: 0, shares: { '5': 1000 } },
    { ledgerId: 101, name: 'T1_compound00', tier: 1, shares: { '101': 1000 } },
    { ledgerId: 201, name: 'T2_material00', tier: 2, shares: { '1': 470 } },
    { ledgerId: 206, name: 'T2_material05', tier: 2, shares: { '101': 300, '1': 80 } },
    { ledgerId: 301, name: 'T3_conglomerate00', tier: 3, shares: { '206': 700, '101': 210 } }
  ];
}

function holdProperty() {
  return {
    id: 'hold',
    title: 'ТРЮМ',
    draft: false,
    reader: 'cargo',
    description: '',
    params: {},
    substances: ['1', '5']
  };
}

function speedProperty() {
  return {
    id: 'speed',
    title: 'Скорость',
    draft: false,
    reader: 'speed',
    description: 'Свойство для теста',
    params: { base: '42', min: '1', max: '420' },
    substances: ['101']
  };
}

function mechanics() {
  return [{
    key: 'speed',
    title: 'движение',
    description: 'Скорость объекта, ед/ч',
    parameters: [
      { name: 'base', title: 'Базовая скорость', kind: 'number', defaultValue: '42', description: '' },
      { name: 'min', title: 'Минимум', kind: 'number', defaultValue: '1', description: '' },
      { name: 'max', title: 'Максимум', kind: 'number', defaultValue: '420', description: '' }
    ]
  }];
}

function labOptions(extra) {
  return Object.assign({
    pageFile: 'blueprint-lab.html',
    properties: [speedProperty()],
    mechanics: mechanics(),
    materials: catalogue()
  }, extra || {});
}

// Добавляет ячейку настоящей кнопкой страницы и возвращает её номер.
function addCell(window, document) {
  const before = document.querySelectorAll('#cellList .cell-row').length;
  window.addCell();
  const rows = document.querySelectorAll('#cellList .cell-row');
  assert.equal(rows.length, before + 1, 'ячейка должна появиться в списке');
  return Number(rows[rows.length - 1].dataset.cell);
}

function setSubstance(window, document, cellId, ledgerId) {
  const select = document.querySelector('.cell-substance[data-cell-id="' + cellId + '"]');
  assert.ok(select, 'у ячейки должен быть выбор вещества');
  select.value = String(ledgerId);
  select.dispatchEvent(new window.Event('change', { bubbles: true }));
}

function setMass(window, document, cellId, mass) {
  const input = document.querySelector('.cell-mass[data-cell-id="' + cellId + '"]');
  assert.ok(input, 'у ячейки должно быть поле количества');
  input.value = String(mass);
  input.dispatchEvent(new window.Event('input', { bubbles: true }));
}

// Подключает свойство к чертежу через настоящий выпадающий список.
function attachProperty(window, document, propertyId) {
  const picker = document.getElementById('addProperty');
  assert.ok(picker, 'должен быть выбор свойства');
  picker.value = propertyId;
  picker.dispatchEvent(new window.Event('change', { bubbles: true }));
}

function badgesOf(document, cellId) {
  const box = document.querySelector('.cell-badges[data-badges="' + cellId + '"]');
  assert.ok(box, 'у ячейки должен быть блок бейджей');
  return box.textContent;
}

describe('лаборатория чертежей: ячейки с массой', () => {
  test('категория Base доступна в списке', async () => {
    const { document } = await createLab(labOptions());

    const option = document.querySelector('#bpCategory option[value="Base"]');
    assert.ok(option, 'Base должна быть в списке категорий');
  });

  test('ячейка уходит в PUT с веществом и количеством строкой', async () => {
    let sent = null;

    const { window, document } = await createLab(labOptions({
      onRequest: (url, opts, method) => {
        sent = { url, method, body: JSON.parse(opts.body), headers: opts.headers };
        return { blueprintId: 'bp_lab_saved_00000001', name: 'Скорость+', category: 'Custom' };
      }
    }));

    const id = addCell(window, document);
    setSubstance(window, document, id, 101);
    setMass(window, document, id, '500');

    await window.saveBlueprint();

    assert.ok(sent, 'запрос сохранения должен уйти');
    assert.equal(sent.method, 'PUT');
    assert.equal(sent.url, '/api/dev/blueprints');
    assert.deepEqual(sent.body.nodes, [
      { id: id, label: 'Ячейка ' + id, ledgerId: 101, mass: '500' }
    ], 'вещество — числом, количество — строкой');
    assert.equal(typeof sent.body.nodes[0].mass, 'string', 'масса обязана быть строкой');
    assert.ok(document.getElementById('cellList').textContent.includes('Масса, квант'));
    assert.match(sent.headers['Idempotency-Key'] || '', /^[0-9a-f-]{36}$/, 'Idempotency-Key — UUID');
    assert.ok(document.getElementById('statusPill').textContent.includes('bp_lab_saved_00000001'),
      'статус показывает сохранённый id');
  });

  test('случайная масса: переключатель, поля, сохранение и пример', async () => {
    let sent = null;
    const { window, document } = await createLab(labOptions({
      onRequest: (url, opts, method) => {
        sent = { method, body: JSON.parse(opts.body) };
        return { blueprintId: 'bp_lab_random_00000001', name: 'Случайный', category: 'Planet', cells: [] };
      },
      blueprintSamples: { samples: [{ cells: [{ id: 1, ledgerId: 201, name: 'T2_material00', tier: 2, mass: '140' }] }] }
    }));

    const id = addCell(window, document);
    setSubstance(window, document, id, 316);
    const toggle = document.querySelector('.cell-random-toggle input[data-cell-id="' + id + '"]');
    toggle.checked = true;
    toggle.dispatchEvent(new window.Event('change', { bubbles: true }));

    const min = document.querySelector('.random-min[data-cell-id="' + id + '"]');
    const max = document.querySelector('.random-max[data-cell-id="' + id + '"]');
    const step = document.querySelector('.random-step[data-cell-id="' + id + '"]');
    assert.ok(min && max && step, 'поля диапазона появились');
    min.value = '100'; min.dispatchEvent(new window.Event('input', { bubbles: true }));
    max.value = '200'; max.dispatchEvent(new window.Event('input', { bubbles: true }));
    step.value = '10'; step.dispatchEvent(new window.Event('input', { bubbles: true }));

    assert.ok(badgesOf(document, id).includes('разброс'), 'бейдж разброса');

    await window.saveBlueprint();

    const node = sent.body.nodes[0];
    assert.equal(node.mass, '0');
    assert.equal(node.randomMass.rule, 'range');
    assert.equal(node.randomMass.min, '100');
    assert.equal(node.randomMass.max, '200');
    assert.equal(node.randomMass.step, '10');

    document.querySelector('.random-roll[data-cell-id="' + id + '"]').click();
    await new Promise((resolve) => setTimeout(resolve, 50));
    assert.ok(document.getElementById('cellSample-' + id).textContent.includes('140'));
    assert.ok(document.getElementById('cellSample-' + id).textContent.includes('T2_material00'),
      'пример показывает выбранное вещество');

    window.applyServerCells({
      cells: [{ id: id, shares: [], sampleMass: '250', sampleLedgerId: 301 }]
    });
    assert.ok(document.getElementById('cellSample-' + id).textContent.includes('T3_conglomerate00'),
      'applyServerCells обновляет вещество примера');
    assert.ok(document.getElementById('cellSample-' + id).textContent.includes('250'),
      'applyServerCells обновляет массу примера');
  });

  test('случайная масса: русские правила, добавление и удаление значений', async () => {
    let sent = null;
    const { window, document } = await createLab(labOptions({
      onRequest: (url, opts, method) => {
        sent = { body: JSON.parse(opts.body) };
        return { blueprintId: 'bp_lab_random_00000002', cells: [] };
      }
    }));

    const id = addCell(window, document);
    setSubstance(window, document, id, 316);
    const toggle = document.querySelector('.cell-random-toggle input[data-cell-id="' + id + '"]');
    toggle.checked = true;
    toggle.dispatchEvent(new window.Event('change', { bubbles: true }));

    const rule = document.querySelector('.random-rule[data-cell-id="' + id + '"]');
    assert.ok(rule.textContent.includes('Диапазон (ОТ–ДО)'));
    assert.ok(document.querySelector('.random-editor').textContent.includes('ОТ, квант'));
    assert.ok(rule.textContent.includes('Значения с весами'));
    assert.ok(rule.textContent.includes('Выбор из вариантов'));

    rule.value = 'weighted';
    rule.dispatchEvent(new window.Event('change', { bubbles: true }));

    document.querySelector('.random-add[data-cell-id="' + id + '"]').click();
    let rows = document.querySelectorAll('.random-value-row');
    assert.equal(rows.length, 1, 'добавлена строка значения');
    const value = document.querySelector('.random-value[data-cell-id="' + id + '"]');
    const weight = document.querySelector('.random-weight[data-cell-id="' + id + '"]');
    value.value = '50'; value.dispatchEvent(new window.Event('input', { bubbles: true }));
    weight.value = '3'; weight.dispatchEvent(new window.Event('input', { bubbles: true }));

    document.querySelector('.random-remove[data-cell-id="' + id + '"]').click();
    assert.equal(document.querySelectorAll('.random-value-row').length, 0, 'строка удалена');

    document.querySelector('.random-add[data-cell-id="' + id + '"]').click();
    const value2 = document.querySelector('.random-value[data-cell-id="' + id + '"]');
    value2.value = '70'; value2.dispatchEvent(new window.Event('input', { bubbles: true }));
    await window.saveBlueprint();

    assert.equal(sent.body.nodes[0].randomMass.rule, 'weighted');
    assert.deepEqual(sent.body.nodes[0].randomMass.values, [{ value: '70', weight: '1' }]);
  });

  test('нулевая масса блокирует сохранение сообщением', async () => {
    let sent = null;

    const { window, document } = await createLab(labOptions({
      onRequest: (url, opts, method) => {
        sent = { url, method };
        return { blueprintId: 'bp_lab_saved_00000001' };
      }
    }));

    const id = addCell(window, document);
    setMass(window, document, id, '0');

    await window.saveBlueprint();

    assert.equal(sent, null, 'с нулевой массой запрос не отправляется');
    assert.ok(document.getElementById('statusPill').textContent.includes('больше нуля'),
      'статус говорит, что количество должно быть больше нуля');
  });

  test('свойство без своей заполненной ячейки: «не заполнено» и сохранение отклонено', async () => {
    let sent = null;

    const { window, document } = await createLab(labOptions({
      onRequest: (url, opts, method) => {
        sent = { url, method };
        return { blueprintId: 'bp_lab_saved_00000001' };
      }
    }));

    const id = addCell(window, document);
    setSubstance(window, document, id, 201);
    setMass(window, document, id, '100');

    const picker = document.getElementById('addProperty');
    assert.ok(picker, 'должен быть выбор свойства');
    picker.value = 'speed';
    picker.dispatchEvent(new window.Event('change', { bubbles: true }));
    // Автодобавление покрыло свойство; для этого сценария снова делаем его непокрытым.
    document.querySelectorAll('.cell-substance').forEach(function (select) {
      if (select.value !== '101') return;
      select.value = '201';
      select.dispatchEvent(new window.Event('change', { bubbles: true }));
    });

    assert.ok(document.getElementById('propertyEditor').textContent.includes('не заполнено'),
      'у свойства нет ячейки с его веществом — статус «не заполнено»');
    assert.ok(document.getElementById('propertyEditor').textContent.includes('обязательно'),
      'свойство помечено обязательным');
    assert.ok(document.getElementById('propertyEditor').textContent.includes('ячеек: 0'),
      'ячейка другого вещества не считается ячейкой свойства');

    await window.saveBlueprint();

    assert.equal(sent, null, 'без ячейки свойства запрос не отправляется');
    assert.ok(document.getElementById('statusPill').textContent.includes('нет ячейки'),
      'статус объясняет, что нет ячейки с веществом свойства');
  });

  test('превью показывает массу и скорость из ответа сервера', async () => {
    const preview = {
      totalMass: '500',
      byLedger: [{ ledgerId: 101, name: 'T1_compound00', mass: '500' }],
      roleStatsAvailable: true,
      stats: {
        totalMass: '500',
        maxSpeed: 77,
        tankCapacity: '10000',
        shieldRating: 12,
        bioSupportRating: 3,
        fuelDeltaPermille: -1
      }
    };

    const { window, document } = await createLab(labOptions({ preview }));

    const id = addCell(window, document);
    setSubstance(window, document, id, 101);
    setMass(window, document, id, '500');

    await window.refreshPreview();

    const box = document.getElementById('previewStats');
    assert.ok(box.textContent.includes('500'), 'превью показывает общую массу');
    assert.ok(box.textContent.includes('T1_compound00'), 'превью показывает вещество');
    assert.ok(box.textContent.includes('77'), 'превью показывает скорость');
    assert.equal(document.getElementById('previewState').textContent, 'готово');
  });

  test('без ролей скорость, бак и сканер показаны как «—» с подсказкой', async () => {
    const preview = {
      totalMass: '500',
      byLedger: [{ ledgerId: 101, name: 'T1_compound00', mass: '500' }],
      roleStatsAvailable: false,
      stats: { totalMass: '500', maxSpeed: 42, tankCapacity: '10000', shieldRating: 12, bioSupportRating: 3 }
    };

    const { window, document } = await createLab(labOptions({ preview }));

    const id = addCell(window, document);
    setSubstance(window, document, id, 101);
    setMass(window, document, id, '500');

    await window.refreshPreview();

    const box = document.getElementById('previewStats');
    assert.ok(box.textContent.includes('500'), 'масса всё равно показывается');
    assert.ok(box.textContent.includes('нужны роли (двигатель/бак/сканер)'),
      'подсказка объясняет, что нужны роли');
    assert.ok(!box.textContent.includes('42 ед/ч'),
      'скорость не выдаётся за посчитанную');
  });

  test('нецифровое количество даёт сообщение «только цифры»', async () => {
    let sent = null;

    const { window, document } = await createLab(labOptions({
      onRequest: (url, opts, method) => {
        sent = { url, method };
        return { blueprintId: 'bp_lab_saved_00000001' };
      }
    }));

    const id = addCell(window, document);
    setMass(window, document, id, '12abc');

    assert.ok(document.getElementById('statusPill').textContent.includes('только цифры'),
      'на ввод букв статус отвечает «только цифры»');

    await window.saveBlueprint();

    assert.equal(sent, null, 'с нецифровой массой запрос не отправляется');
    assert.ok(document.getElementById('statusPill').textContent.includes('только цифры'),
      'сохранение отклонено с тем же сообщением');
  });

  test('материал 206 кормит «Скорость» на 30% и показывает полезную массу', async () => {
    let sent = null;

    const { window, document } = await createLab(labOptions({
      onRequest: (url, opts, method) => {
        sent = { url, method, body: JSON.parse(opts.body) };
        return { blueprintId: 'bp_lab_saved_00000001' };
      }
    }));

    const id = addCell(window, document);
    setSubstance(window, document, id, 206);
    setMass(window, document, id, '1000');
    attachProperty(window, document, 'speed');

    const badges = badgesOf(document, id);
    assert.ok(badges.includes('Скорость: 30%'), 'бейдж показывает долю 30%');
    assert.ok(badges.includes('300 полезных'), 'бейдж показывает полезную массу');

    const panel = document.getElementById('propertyEditor').textContent;
    assert.ok(panel.includes('покрытие: 30%'), 'панель свойства показывает покрытие');
    assert.ok(panel.includes('полезная масса: 300 из 1000'), 'панель показывает полезную массу и балласт');
    assert.ok(panel.includes('обязательно:'), 'обязательность подписана');
    assert.ok(panel.includes('выполнено'), 'свойство покрыто материалом');

    await window.saveBlueprint();

    assert.ok(sent, 'покрытое свойство не блокирует сохранение');
    assert.equal(sent.body.nodes[0].ledgerId, 206);
  });

  test('постороннее вещество даёт «балласт» и блокирует сохранение', async () => {
    let sent = null;

    const { window, document } = await createLab(labOptions({
      onRequest: (url, opts, method) => {
        sent = { url, method };
        return { blueprintId: 'bp_lab_saved_00000001' };
      }
    }));

    const id = addCell(window, document);
    setSubstance(window, document, id, 201);
    setMass(window, document, id, '1000');
    attachProperty(window, document, 'speed');
    // Убираем автодобавленную ячейку протия, чтобы проверить непокрытое свойство.
    document.querySelectorAll('.cell-substance').forEach(function (select) {
      if (select.value !== '101') return;
      select.value = '201';
      select.dispatchEvent(new window.Event('change', { bubbles: true }));
    });

    assert.ok(badgesOf(document, id).includes('балласт'),
      'ячейка без вещества свойства помечена балластом');
    assert.ok(document.getElementById('propertyEditor').textContent.includes('не заполнено (нужно ≥ 1%)'),
      'свойство не покрыто');

    await window.saveBlueprint();

    assert.equal(sent, null, 'непокрытое свойство блокирует сохранение');
    assert.ok(document.getElementById('statusPill').textContent.includes('содержащей'),
      'статус объясняет, что нет ячейки, содержащей вещество');
  });

  test('свойство показывает канал, превью — оценку speed', async () => {
    const preview = {
      totalMass: '1000',
      byLedger: [{ ledgerId: 206, name: 'T2_material05', mass: '1000' }],
      roleStatsAvailable: false,
      channels: [{
        key: 'speed',
        title: 'движение',
        hasMechanic: true,
        usefulMass: '300',
        cellsMass: '1000',
        efficiencyPermille: 300,
        kind: 'number',
        value: 12,
        unit: 'ед/ч'
      }],
      stats: { totalMass: '1000', shieldRating: 0, bioSupportRating: 0, fuelDeltaPermille: 0 }
    };

    const { window, document } = await createLab(labOptions({ preview }));

    const id = addCell(window, document);
    setSubstance(window, document, id, 206);
    setMass(window, document, id, '1000');
    attachProperty(window, document, 'speed');

    const panel = document.getElementById('propertyEditor').textContent;
    assert.ok(panel.includes('канал: speed → движение'), 'панель показывает канал и механика');
    assert.ok(panel.includes('base=42'), 'панель показывает параметры свойства');
    assert.ok(panel.includes('Свойство для теста'), 'панель показывает описание свойства');
    assert.ok(panel.includes('Скорость объекта'), 'панель показывает описание механики');

    await window.refreshPreview();

    const box = document.getElementById('previewStats').textContent;
    assert.ok(box.includes('Каналы объекта'), 'превью показывает блок каналов');
    assert.ok(box.includes('speed → движение'), 'канал speed в превью');
    assert.ok(box.includes('30%'), 'покрытие канала');
    assert.ok(box.includes('12 ед/ч'), 'оценка скорости из потребителя');
  });

  test('флаг в канале показывается как да/нет', async () => {
    const preview = {
      totalMass: '1000',
      byLedger: [{ ledgerId: 101, name: 'T1_compound00', mass: '1000' }],
      roleStatsAvailable: false,
      channels: [{
        key: 'trade', title: 'торговля', hasMechanic: true,
        usefulMass: '1000', cellsMass: '1000', efficiencyPermille: 1000,
        kind: 'flag', value: 1, unit: ''
      }],
      stats: {}
    };

    const { window, document } = await createLab(labOptions({
      properties: [{ id: 'prop_trade', title: 'Торговля', draft: false, reader: 'trade', params: {}, substances: ['101'] }],
      preview
    }));

    const id = addCell(window, document);
    setSubstance(window, document, id, 101);
    setMass(window, document, id, '1000');
    attachProperty(window, document, 'prop_trade');
    await window.refreshPreview();

    const box = document.getElementById('previewStats').textContent;
    assert.ok(box.includes('trade'), 'канал торговли в превью');
    assert.ok(box.includes('да'), 'флаг показан как «да»');
  });

  test('свойство без потребителя показывает «без потребителя»', async () => {
    const { window, document } = await createLab(labOptions({
      properties: [{ id: 'prop_x', title: 'Свечение', draft: false, reader: 'my_key', substances: ['101'] }]
    }));

    const id = addCell(window, document);
    setSubstance(window, document, id, 101);
    setMass(window, document, id, '1000');
    attachProperty(window, document, 'prop_x');

    assert.ok(document.getElementById('propertyEditor').textContent.includes('без потребителя'));
  });

  test('XSS в метке и имени чертежа экранируется', async () => {
    const payload = '<img src=x onerror="window.__pwned=1">';

    const { window, document } = await createLab(labOptions({
      blueprints: [{ blueprintId: 'bp_lab_x_00000001', name: payload, category: 'Custom' }]
    }));

    const id = addCell(window, document);
    const label = document.querySelector('.cell-label[data-cell-id="' + id + '"]');
    label.value = payload;
    label.dispatchEvent(new window.Event('input', { bubbles: true }));
    window.renderCells();

    assert.equal(document.querySelector('#savedList img'), null, 'имя чертежа не превращается в тег');
    assert.equal(document.querySelector('#cellList img'), null, 'метка ячейки не превращается в тег');
    assert.ok(document.getElementById('savedList').textContent.includes(payload),
      'текст имени виден как текст');
    assert.equal(window.__pwned, undefined, 'обработчик из имени не выполнился');
  });

  test('роли необязательны: пустое поле сохраняется как []', async () => {
    let sent = null;

    const { window, document } = await createLab(labOptions({
      onRequest: (url, opts, method) => {
        sent = { method, body: JSON.parse(opts.body) };
        return { blueprintId: 'bp_lab_saved_00000001', roles: [] };
      }
    }));

    const id = addCell(window, document);
    setSubstance(window, document, id, 101);
    setMass(window, document, id, '500');

    await window.saveBlueprint();

    assert.equal(sent.method, 'PUT');
    assert.deepEqual(sent.body.roles, [], 'пустые роли — пустой массив');
    assert.equal(document.getElementById('bpRoles').value, '', 'поле ролей не заполняется');
  });

  test('роли сохраняются через запятую и открываются обратно', async () => {
    let sent = null;
    const detail = {
      blueprintId: 'bp_lab_saved_00000001',
      name: 'Корабль',
      category: 'Ship',
      roles: ['player_start', 'builder'],
      nodes: [{ id: 1, label: 'Корпус', ledgerId: 214, mass: '100' }],
      properties: [],
      totalMass: '100',
      stats: { maxSpeed: 42, tankCapacity: '10000' }
    };

    const { window, document } = await createLab(labOptions({
      blueprintDetails: { 'bp_lab_saved_00000001': detail },
      onRequest: (url, opts, method) => {
        sent = { method, body: JSON.parse(opts.body) };
        return detail;
      }
    }));

    const id = addCell(window, document);
    setSubstance(window, document, id, 214);
    setMass(window, document, id, '100');
    document.getElementById('bpRoles').value = 'player_start, builder';

    await window.saveBlueprint();

    assert.deepEqual(sent.body.roles, ['player_start', 'builder']);

    await window.openSaved('bp_lab_saved_00000001');
    assert.equal(document.getElementById('bpRoles').value, 'player_start, builder',
      'открытый чертёж показывает роли');
  });

  test('подключение свойства добавляет ячейки под его вещества', async () => {
    const { window, document } = await createLab(labOptions({
      properties: [holdProperty()]
    }));

    attachProperty(window, document, 'hold');

    const rows = document.querySelectorAll('#cellList .cell-row');
    assert.equal(rows.length, 2, 'на два вещества — две ячейки');
    const first = document.querySelector('.cell-substance[data-cell-id="1"]');
    const second = document.querySelector('.cell-substance[data-cell-id="2"]');
    assert.equal(first.value, '1');
    assert.equal(second.value, '5');
    assert.equal(document.querySelector('.cell-mass[data-cell-id="1"]').value, '1');
    assert.equal(document.querySelector('.cell-mass[data-cell-id="2"]').value, '1');
    assert.ok(document.getElementById('statusPill').textContent.includes('Добавлено ячеек для свойства: 2'));
  });

  test('повторное покрытие не добавляет ячейки', async () => {
    const { window, document } = await createLab(labOptions({
      properties: [holdProperty()]
    }));

    attachProperty(window, document, 'hold');
    const before = document.querySelectorAll('#cellList .cell-row').length;
    const added = window.ensureCellsForProperty(holdProperty());

    assert.equal(added, 0);
    assert.equal(document.querySelectorAll('#cellList .cell-row').length, before);
  });

  test('лимит MAX_CELLS соблюдается при автодобавлении', async () => {
    const { window, document } = await createLab(labOptions({
      properties: [holdProperty()]
    }));

    for (let i = 0; i < 48; i++) window.addCell();
    attachProperty(window, document, 'hold');

    assert.equal(document.querySelectorAll('#cellList .cell-row').length, 48);
  });

  test('сохранение отправляет автодобавленные ячейки с массой 1', async () => {
    const requests = [];
    const { window, document } = await createLab(labOptions({
      properties: [holdProperty()],
      onRequest: (url, opts, method) => {
        requests.push({ url, method, body: JSON.parse(opts.body) });
        return {
          blueprintId: 'bp_lab_saved_00000001',
          name: 'ТРЮМ',
          category: 'Ship',
          roles: [],
          nodes: [],
          properties: [],
          totalMass: '2'
        };
      }
    }));

    attachProperty(window, document, 'hold');
    await window.saveBlueprint();

    const put = requests.find((request) => request.method === 'PUT');
    assert.ok(put, 'сохранение ушло');
    assert.deepEqual(put.body.nodes.map((node) => [node.ledgerId, node.mass]), [[1, '1'], [5, '1']]);
  });

  test('сохранённый чертёж открывается ячейками с массой', async () => {
    const detail = {
      blueprintId: 'bp_lab_saved_00000001',
      name: 'Скорость+',
      category: 'Custom',
      nodes: [{ id: 1, label: 'Протий', ledgerId: 101, mass: '2500' }],
      properties: [],
      totalMass: '2500',
      stats: { maxSpeed: 42, tankCapacity: '10000' }
    };

    const { window, document } = await createLab(labOptions({
      blueprintDetails: { 'bp_lab_saved_00000001': detail }
    }));

    await window.openSaved('bp_lab_saved_00000001');

    assert.equal(document.getElementById('bpName').value, 'Скорость+');
    const mass = document.querySelector('.cell-mass[data-cell-id="1"]');
    assert.ok(mass, 'ячейка загрузилась');
    assert.equal(mass.value, '2500', 'количество пришло строкой и показано как есть');
    assert.ok(document.getElementById('statusPill').textContent.includes('2500'),
      'статус показывает общую массу');
  });

  test('случайное вещество: взвешенный выбор, бейдж качества и сохранение', async () => {
    let sent = null;
    const { window, document } = await createLab(labOptions({
      onRequest: (url, opts, method) => {
        if (method === 'PUT') sent = { method, body: JSON.parse(opts.body) };
        return { blueprintId: 'bp_lab_quality_00000001', cells: [] };
      }
    }));

    const id = addCell(window, document);
    setSubstance(window, document, id, 101);
    setMass(window, document, id, '100');

    const toggle = document.querySelector('.cell-quality-toggle input[data-cell-id="' + id + '"]');
    assert.ok(toggle, 'у ячейки есть тумблер случайного вещества');
    toggle.checked = true;
    toggle.dispatchEvent(new window.Event('change', { bubbles: true }));

    const editor = document.querySelector('.quality-editor[data-quality="' + id + '"]');
    assert.ok(editor, 'редактор качества появился');
    const rule = document.querySelector('.quality-rule[data-cell-id="' + id + '"]');
    assert.ok(rule.textContent.includes('Выбор вещества'));
    assert.ok(rule.textContent.includes('Вещества с весами'));
    assert.ok(editor.querySelector('.quality-note').textContent.includes('случайный выбор вещества'));
    assert.equal(document.querySelector('.quality-ledger[data-cell-id="' + id + '"][data-index="0"]').value, '101',
      'первый вариант — текущее вещество ячейки');

    rule.value = 'weighted';
    rule.dispatchEvent(new window.Event('change', { bubbles: true }));

    document.querySelector('.quality-add[data-cell-id="' + id + '"]').click();
    assert.equal(document.querySelectorAll('.quality-option-row').length, 2,
      'добавлен второй вариант вещества');

    const first = document.querySelector('.quality-ledger[data-cell-id="' + id + '"][data-index="0"]');
    const second = document.querySelector('.quality-ledger[data-cell-id="' + id + '"][data-index="1"]');
    first.value = '201';
    first.dispatchEvent(new window.Event('change', { bubbles: true }));
    second.value = '301';
    second.dispatchEvent(new window.Event('change', { bubbles: true }));

    const firstWeight = document.querySelector('.quality-weight[data-cell-id="' + id + '"][data-index="0"]');
    const secondWeight = document.querySelector('.quality-weight[data-cell-id="' + id + '"][data-index="1"]');
    assert.ok(firstWeight && secondWeight, 'поля весов показаны для weighted');
    assert.equal(firstWeight.placeholder, 'вес');
    firstWeight.value = '3';
    firstWeight.dispatchEvent(new window.Event('input', { bubbles: true }));
    secondWeight.value = '7';
    secondWeight.dispatchEvent(new window.Event('input', { bubbles: true }));

    const badges = badgesOf(document, id);
    assert.ok(badges.includes('качество'), 'бейдж качества');
    assert.ok(badges.includes('T2_material00') && badges.includes('T3_conglomerate00'),
      'бейдж качества показывает имена веществ');
    assert.ok(badges.includes('×3') && badges.includes('×7'), 'бейдж показывает веса');

    await window.saveBlueprint();

    assert.ok(sent, 'сохранение ушло');
    assert.deepEqual(sent.body.nodes[0].randomSubstance, {
      rule: 'weighted',
      options: [
        { ledgerId: 201, weight: '3' },
        { ledgerId: 301, weight: '7' }
      ]
    });
  });

  test('случайное вещество: выбор по тирам, выключение и отсутствие поля в payload', async () => {
    let sent = null;
    const { window, document } = await createLab(labOptions({
      onRequest: (url, opts, method) => {
        if (method === 'PUT') sent = { method, body: JSON.parse(opts.body) };
        return { blueprintId: 'bp_lab_choice_00000001', cells: [] };
      }
    }));

    const id = addCell(window, document);
    setSubstance(window, document, id, 101);
    setMass(window, document, id, '100');

    assert.equal(document.querySelector('.quality-editor'), null,
      'по умолчанию редактор качества скрыт');

    const toggle = document.querySelector('.cell-quality-toggle input[data-cell-id="' + id + '"]');
    toggle.checked = true;
    toggle.dispatchEvent(new window.Event('change', { bubbles: true }));

    const first = document.querySelector('.quality-ledger[data-cell-id="' + id + '"][data-index="0"]');
    first.value = '201';
    first.dispatchEvent(new window.Event('change', { bubbles: true }));
    document.querySelector('.quality-add[data-cell-id="' + id + '"]').click();
    const second = document.querySelector('.quality-ledger[data-cell-id="' + id + '"][data-index="1"]');
    second.value = '301';
    second.dispatchEvent(new window.Event('change', { bubbles: true }));

    assert.ok(badgesOf(document, id).includes('ИЛИ T2_material00 / T3_conglomerate00'),
      'бейдж выбора перечисляет вещества через слэш');

    await window.saveBlueprint();
    assert.deepEqual(sent.body.nodes[0].randomSubstance, {
      rule: 'choice',
      options: [
        { ledgerId: 201, weight: '1' },
        { ledgerId: 301, weight: '1' }
      ]
    });

    const toggleOff = document.querySelector('.cell-quality-toggle input[data-cell-id="' + id + '"]');
    toggleOff.checked = false;
    toggleOff.dispatchEvent(new window.Event('change', { bubbles: true }));
    assert.equal(document.querySelector('.quality-editor'), null, 'редактор скрыт при выключении');

    await window.saveBlueprint();
    assert.equal(sent.body.nodes[0].randomSubstance, undefined,
      'при выключенном тумблере randomSubstance отсутствует');
    assert.ok(!('randomSubstance' in sent.body.nodes[0]));
  });

  test('случайное вещество: сохранённый чертёж открывается с редактором качества', async () => {
    let sent = null;
    const detail = {
      blueprintId: 'bp_lab_quality_open_00000001',
      name: 'Качество',
      category: 'Custom',
      nodes: [{
        id: 1,
        label: 'Материал',
        ledgerId: 101,
        mass: '100',
        randomSubstance: {
          rule: 'weighted',
          options: [{ ledgerId: 201, weight: '3' }, { ledgerId: 301, weight: '7' }]
        }
      }],
      properties: [],
      totalMass: '100',
      stats: { maxSpeed: 42, tankCapacity: '10000' }
    };

    const { window, document } = await createLab(labOptions({
      blueprintDetails: { 'bp_lab_quality_open_00000001': detail },
      onRequest: (url, opts, method) => {
        if (method === 'PUT') sent = { method, body: JSON.parse(opts.body) };
        return { ...detail, cells: [] };
      }
    }));

    await window.openSaved('bp_lab_quality_open_00000001');

    const toggle = document.querySelector('.cell-quality-toggle input[data-cell-id="1"]');
    assert.ok(toggle && toggle.checked, 'тумблер качества включён');
    const rule = document.querySelector('.quality-rule[data-cell-id="1"]');
    assert.equal(rule.value, 'weighted');
    assert.equal(document.querySelector('.quality-ledger[data-cell-id="1"][data-index="0"]').value, '201');
    assert.equal(document.querySelector('.quality-ledger[data-cell-id="1"][data-index="1"]').value, '301');
    assert.equal(document.querySelector('.quality-weight[data-cell-id="1"][data-index="0"]').value, '3');
    assert.equal(document.querySelector('.quality-weight[data-cell-id="1"][data-index="1"]').value, '7');

    await window.saveBlueprint();
    assert.deepEqual(sent.body.nodes[0].randomSubstance, {
      rule: 'weighted',
      options: [
        { ledgerId: 201, weight: '3' },
        { ledgerId: 301, weight: '7' }
      ]
    });
  });

  test('случайное вещество: пустой список, неверный вес и дубль блокируют сохранение', async () => {
    let sent = null;
    const { window, document } = await createLab(labOptions({
      onRequest: (url, opts, method) => {
        if (method === 'PUT') sent = JSON.parse(opts.body);
        return { blueprintId: 'bp_lab_quality_bad_00000001', cells: [] };
      }
    }));

    const id = addCell(window, document);
    setSubstance(window, document, id, 101);
    setMass(window, document, id, '100');

    const toggle = document.querySelector('.cell-quality-toggle input[data-cell-id="' + id + '"]');
    toggle.checked = true;
    toggle.dispatchEvent(new window.Event('change', { bubbles: true }));

    document.querySelector('.quality-remove[data-cell-id="' + id + '"][data-index="0"]').click();
    assert.equal(document.querySelectorAll('.quality-option-row').length, 0);

    await window.saveBlueprint();
    assert.equal(sent, null, 'с пустым списком запрос не отправляется');
    assert.ok(document.getElementById('statusPill').textContent.includes('добавьте хотя бы одно вещество'),
      'статус просит добавить вещество');

    document.querySelector('.quality-add[data-cell-id="' + id + '"]').click();
    const rule = document.querySelector('.quality-rule[data-cell-id="' + id + '"]');
    rule.value = 'weighted';
    rule.dispatchEvent(new window.Event('change', { bubbles: true }));
    const weight = document.querySelector('.quality-weight[data-cell-id="' + id + '"][data-index="0"]');
    weight.value = '0';
    weight.dispatchEvent(new window.Event('input', { bubbles: true }));

    await window.saveBlueprint();
    assert.equal(sent, null, 'с нулевым весом запрос не отправляется');
    assert.ok(document.getElementById('statusPill').textContent.includes('веса веществ'),
      'статус говорит про веса');

    weight.value = '1';
    weight.dispatchEvent(new window.Event('input', { bubbles: true }));
    document.querySelector('.quality-add[data-cell-id="' + id + '"]').click();
    const duplicate = document.querySelector('.quality-ledger[data-cell-id="' + id + '"][data-index="1"]');
    duplicate.value = '1';
    duplicate.dispatchEvent(new window.Event('change', { bubbles: true }));

    await window.saveBlueprint();
    assert.equal(sent, null, 'с дублем вещества запрос не отправляется');
    assert.ok(document.getElementById('statusPill').textContent.includes('повторяется'),
      'статус говорит, что вещество повторяется');
  });
});
