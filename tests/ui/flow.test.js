'use strict';

// Поведенческие тесты страницы `/flow.html`.
// Схема из семи уровней статическая, три примера — из API. Пустые ответы
// и ошибка превью не должны ронять страницу.

const { describe, test } = require('node:test');
const assert = require('node:assert/strict');
const fs = require('node:fs');
const path = require('node:path');

const { createLab, WWWROOT } = require('./harness');

function tankProperty() {
  return {
    id: 'prop_tank',
    title: 'Топливный бак',
    draft: false,
    reader: 'tank',
    description: 'Топливный бак корабля',
    params: { capacity: '50000' },
    substances: ['301']
  };
}

function fuelProperty() {
  return {
    id: 'prop_fuel',
    title: 'Топливо',
    draft: false,
    reader: 'fuel',
    description: 'Расход и сбор',
    params: { burn_per_hour: '500', pulse_cost: '120' },
    substances: ['101']
  };
}

function speedProperty() {
  return {
    id: 'prop_speed',
    title: 'Скорость',
    draft: false,
    reader: 'speed',
    description: 'Скорость по массе',
    params: {
      base: '42',
      min: '1',
      max: '420',
      reference_mass: '1000',
      mass_mode: 'total',
      curve: 'ratio',
      useful_factor: '1000',
      cargo_penalty: '200'
    },
    substances: ['101']
  };
}

function mechanics() {
  return [
    {
      key: 'speed',
      title: 'движение',
      description: 'Скорость объекта',
      parameters: [
        { name: 'base', title: 'Базовая скорость, ед./ч', kind: 'number', defaultValue: '42', description: 'При полном покрытии', unit: 'ед./ч' },
        { name: 'min', title: 'Минимум, ед./ч', kind: 'number', defaultValue: '1', description: '', unit: 'ед./ч' },
        { name: 'max', title: 'Максимум, ед./ч', kind: 'number', defaultValue: '420', description: '', unit: 'ед./ч' },
        { name: 'reference_mass', title: 'Эталонная масса', kind: 'number', defaultValue: '1000', description: '', unit: 'квант' },
        { name: 'mass_mode', title: 'Что считать массой', kind: 'select', defaultValue: 'total', description: '', options: ['total', 'dry'] },
        { name: 'curve', title: 'Кривая', kind: 'select', defaultValue: 'ratio', description: '', options: ['ratio', 'amount', 'sqrt'] },
        { name: 'useful_factor', title: 'Доля полезной массы', kind: 'number', defaultValue: '1000', description: '', unit: '%' },
        { name: 'cargo_penalty', title: 'Штраф груза', kind: 'number', defaultValue: '0', description: '', unit: '%' }
      ]
    },
    {
      key: 'tank',
      title: 'Топливный бак',
      description: 'Сколько топлива помещается',
      parameters: [
        { name: 'capacity', title: 'Ёмкость', kind: 'number', defaultValue: '10000', description: '', unit: 'квант' }
      ]
    },
    {
      key: 'fuel',
      title: 'Топливо',
      description: 'Расход и сбор',
      parameters: [
        { name: 'burn_per_hour', title: 'Расход в полёте', kind: 'number', defaultValue: '410', description: '', unit: 'квант/ч' },
        { name: 'receive_penalty_permille', title: 'Надбавка за приём', kind: 'number', defaultValue: '30', description: '', unit: '‰' },
        { name: 'harvest_silence', title: 'Сбор в молчании', kind: 'number', defaultValue: '840', description: '', unit: 'квант/ч' },
        { name: 'harvest_active', title: 'Сбор при антенне', kind: 'number', defaultValue: '100', description: '', unit: 'квант/ч' },
        { name: 'pulse_cost', title: 'Цена импульса', kind: 'number', defaultValue: '100', description: '', unit: 'квант' }
      ]
    }
  ];
}

function catalogue() {
  return [
    { ledgerId: 101, name: 'T1_Protium', tier: 1, traits: {} },
    { ledgerId: 301, name: 'T3_Stillum', tier: 3, traits: {} }
  ];
}

function blueprints() {
  return [{
    blueprintId: 'bp_ship_player',
    name: 'Корабль игрока',
    category: 'Ship',
    resultTemplate: 'PlayerShip',
    roles: ['player_start']
  }];
}

function shipDetail() {
  return {
    blueprintId: 'bp_ship_player',
    name: 'Корабль игрока',
    category: 'Ship',
    resultTemplate: 'PlayerShip',
    roles: ['player_start'],
    totalMass: '112',
    cells: [
      {
        id: 2,
        label: 'T1_Protium',
        ledgerId: 101,
        mass: '10',
        sampleMass: '10',
        shares: [{ propertyId: 'prop_speed', title: 'Скорость', sharePermille: 1000, usefulMass: '10' }]
      },
      {
        id: 5,
        label: 'T3_Stillum',
        ledgerId: 301,
        mass: '20',
        sampleMass: '20',
        shares: [
          { propertyId: 'prop_tank', title: 'Топливный бак', sharePermille: 1000, usefulMass: '20' },
          { propertyId: 'prop_speed', title: 'Скорость', sharePermille: 792, usefulMass: '15' }
        ]
      }
    ],
    properties: [{ propertyId: 'prop_speed' }, { propertyId: 'prop_tank' }],
    propertyScores: [
      { id: 'prop_speed', title: 'Скорость', reader: 'speed', status: 'active', usefulMass: '27', cellsMass: '64', efficiencyPermille: 421, hasMechanic: true },
      { id: 'prop_tank', title: 'Топливный бак', reader: 'tank', status: 'active', usefulMass: '20', cellsMass: '20', efficiencyPermille: 1000, hasMechanic: true }
    ],
    channels: [
      { key: 'speed', title: 'движение', hasMechanic: true, covered: true, usefulMass: '27', cellsMass: '64', efficiencyPermille: 421, kind: 'number', value: 10, unit: 'ед./ч' },
      { key: 'tank', title: 'Топливный бак', hasMechanic: true, covered: true, usefulMass: '20', cellsMass: '20', efficiencyPermille: 1000, kind: 'number', value: 50000, unit: 'квант' },
      { key: 'cargo', title: 'Трюм', hasMechanic: true, covered: true, usefulMass: '12', cellsMass: '12', efficiencyPermille: 1000, kind: 'number', value: 50000, unit: 'квант' }
    ]
  };
}

function fullWorld(extra) {
  return Object.assign({
    properties: [tankProperty(), speedProperty()],
    mechanics: mechanics(),
    materials: catalogue(),
    blueprints: blueprints(),
    blueprintDetails: { bp_ship_player: shipDetail() }
  }, extra || {});
}

function totalText(document, card, key) {
  const node = document.querySelector('#' + card + ' [data-total="' + key + '"]');
  assert.ok(node, 'итог ' + key + ' должен быть в карточке ' + card);
  return node.textContent;
}

describe('страница «Схема сборки»', () => {
  test('все семь уровней схемы на месте и подписаны', async () => {
    const { document } = await createLab({ pageFile: 'flow.html' });

    const levels = Array.from(document.querySelectorAll('#flowChain .flow-level'));
    assert.equal(levels.length, 7);
    assert.deepEqual(levels.map((node) => node.dataset.level), ['1', '2', '3', '4', '5', '6', '7']);

    const titles = levels.map((node) => node.querySelector('.level-title').textContent.trim());
    assert.deepEqual(titles, [
      'Предтечи',
      'Вещество (T0–T3)',
      'Ячейка чертежа',
      'Свойство',
      'Чертёж',
      'Экземпляр',
      'Тик'
    ]);

    const arrows = Array.from(document.querySelectorAll('#flowChain .flow-arrow'));
    assert.equal(arrows.length, 6);
    const labels = arrows.map((node) => node.dataset.arrow);
    assert.deepEqual(labels, ['recipe', 'mass', 'coverage', 'assembly', 'genesis', 'tick']);

    const text = document.getElementById('flowChain').textContent;
    ['рецепт', 'масса', 'покрытие ≥1%', 'сборка', 'генезис', 'тик'].forEach((label) => {
      assert.ok(text.includes(label), 'стрелка «' + label + '» подписана');
    });
  });

  test('уровни ссылаются на конструкторы, а не в пустоту', async () => {
    const { document } = await createLab({ pageFile: 'flow.html' });

    const links = Array.from(document.querySelectorAll('#flowChain .level-where'))
      .map((node) => node.getAttribute('href'));
    assert.equal(links.length, 7);
    assert.ok(links.includes('/material-lab.html'));
    assert.ok(links.includes('/property-lab.html'));
    assert.ok(links.includes('/blueprint-lab.html'));
    assert.equal(links.filter((href) => href === '/blueprint-lab.html').length, 2);
  });

  test('таблица «где что хранится» перечисляет файлы, БД и TigerBeetle', async () => {
    const { document } = await createLab({ pageFile: 'flow.html' });

    const text = document.getElementById('storageTable').textContent;
    ['Data/game_properties.json', 'Data/lab_blueprints.json', 'world_entities.slots',
      'world_entities.properties', 'world_entities.state', 'TigerBeetle'].forEach((row) => {
      assert.ok(text.includes(row), 'в таблице есть ' + row);
    });
  });

  test('топливо: параметры, ячейки 101/301, ёмкость, расход, сбор и цена импульса', async () => {
    const { document } = await createLab(Object.assign({ pageFile: 'flow.html' }, fullWorld()));

    const body = document.getElementById('fuelBody');
    assert.ok(body.textContent.includes('prop_tank'));
    assert.ok(body.textContent.includes('T3_Stillum'));
    assert.ok(body.textContent.includes('T1_Protium'));
    assert.equal(document.getElementById('fuelTag').textContent, 'reader: tank');

    assert.ok(totalText(document, 'exampleFuel', 'capacity').includes('50 000'));
    assert.ok(totalText(document, 'exampleFuel', 'burn').includes('410'));
    assert.ok(totalText(document, 'exampleFuel', 'harvest').includes('840'));
    assert.ok(totalText(document, 'exampleFuel', 'pulse').includes('100'));
    assert.ok(body.textContent.includes('надбавка за приём 30'));
  });

  test('топливо: свойство fuel важнее tank и подменяет расход', async () => {
    const world = fullWorld({
      properties: [fuelProperty(), tankProperty(), speedProperty()]
    });
    const { document } = await createLab(Object.assign({ pageFile: 'flow.html' }, world));

    assert.equal(document.getElementById('fuelTag').textContent, 'reader: fuel');
    assert.ok(totalText(document, 'exampleFuel', 'burn').includes('500'));
    assert.ok(totalText(document, 'exampleFuel', 'pulse').includes('120'));
    assert.ok(document.getElementById('fuelBody').textContent.includes('prop_fuel'));
  });

  test('скорость: параметры, ячейка 101, полезная масса, доля и значение канала', async () => {
    const { document } = await createLab(Object.assign({ pageFile: 'flow.html' }, fullWorld()));

    const body = document.getElementById('speedBody');
    assert.ok(body.querySelector('[data-param="reference_mass"]'), 'параметр эталонной массы');
    assert.ok(body.textContent.includes('T1_Protium'));
    assert.ok(body.textContent.includes('100%'), 'доля ячейки 101');
    assert.ok(totalText(document, 'exampleSpeed', 'usefulMass').includes('27'));
    assert.ok(totalText(document, 'exampleSpeed', 'cellsMass').includes('64'));
    assert.ok(totalText(document, 'exampleSpeed', 'share').includes('42.1%'));
    assert.ok(totalText(document, 'exampleSpeed', 'value').includes('10'));
    assert.ok(totalText(document, 'exampleSpeed', 'value').includes('ед./ч'));
  });

  test('корабль: роль player_start, ячейки, свойства и итоги каналов', async () => {
    const { document } = await createLab(Object.assign({ pageFile: 'flow.html' }, fullWorld()));

    const body = document.getElementById('shipBody');
    assert.ok(body.textContent.includes('Корабль игрока'));
    assert.ok(body.textContent.includes('bp_ship_player'));
    assert.ok(body.textContent.includes('player_start'));
    assert.ok(body.textContent.includes('112'));
    assert.equal(document.querySelectorAll('#shipBody .cell-table tbody tr').length, 2);
    assert.equal(document.querySelectorAll('#shipBody .prop-table tbody tr').length, 2);
    assert.ok(document.getElementById('shipTag').textContent.includes('Ship'));

    assert.ok(totalText(document, 'exampleShip', 'speed').includes('10'));
    assert.ok(totalText(document, 'exampleShip', 'tank').includes('50 000'));
    assert.ok(totalText(document, 'exampleShip', 'cargo').includes('50 000'));
  });

  test('пустые ответы пишут «нет свойства» / «нет чертежа» и не роняют страницу', async () => {
    const { document } = await createLab({ pageFile: 'flow.html' });

    assert.ok(document.getElementById('fuelBody').textContent.includes('нет свойства fuel или tank'));
    assert.ok(document.getElementById('speedBody').textContent.includes('нет свойства speed'));
    assert.ok(document.getElementById('shipBody').textContent.includes('нет чертежа'));
    assert.equal(document.getElementById('fuelTag').textContent, 'нет свойства');
    assert.equal(document.getElementById('shipTag').textContent, 'нет чертежа');
    assert.equal(document.getElementById('flowChain').querySelectorAll('.flow-level').length, 7);
    assert.ok(document.getElementById('flowStatus').textContent.includes('Свойств: 0'));
  });

  test('ошибка превью 400 показывается текстом в карточке корабля', async () => {
    const { document } = await createLab({
      pageFile: 'flow.html',
      properties: [tankProperty(), speedProperty()],
      mechanics: mechanics(),
      materials: catalogue(),
      blueprints: blueprints(),
      blueprintDetails: {}
    });

    const body = document.getElementById('shipBody').textContent;
    assert.ok(body.includes('Лабораторный чертёж не найден'));
    assert.equal(document.getElementById('shipTag').textContent, 'ошибка');
    assert.equal(document.querySelectorAll('#flowChain .flow-level').length, 7);
  });

  test('ссылка «Схема» есть в шапке мостика', () => {
    const html = fs.readFileSync(path.join(WWWROOT, 'index.html'), 'utf8');
    assert.match(html, /href="\/flow\.html"[^>]*>Схема</);
  });
});
