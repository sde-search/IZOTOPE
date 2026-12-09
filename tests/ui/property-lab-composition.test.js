'use strict';

// Поведенческие тесты состава вещества и блока «Где используется»
// на странице `/property-lab.html`. Проверяем то, что видит игрок:
// дерево рецепта с выходом ступеней, точный итог прекурсоров, список свойств.

const { describe, test } = require('node:test');
const assert = require('node:assert/strict');

const { createLab } = require('./harness');

// Встроенное свойство «Скорость»: читатель есть, вещество — Protium (101).
function builtInSpeed() {
  return {
    id: 'speed',
    title: 'Скорость',
    builtIn: true,
    edited: false,
    draft: false,
    reader: 'speed',
    substances: ['101']
  };
}

// Черновик без читателя: одно вещество.
function blankDraft() {
  return {
    id: 'prop_n_abc',
    title: 'Свечение',
    builtIn: false,
    edited: false,
    draft: true,
    reader: '',
    substances: ['5']
  };
}

// Свойство с произвольными названием и набором веществ.
function propertyWith(id, title, substances, draft) {
  return {
    id,
    title,
    builtIn: false,
    edited: false,
    draft: !!draft,
    reader: draft ? '' : id,
    substances
  };
}

// Фикстура собрана как ответ `GetExactBatch`: `outputAmount` — выход одной
// ступени, `batch` — точная неделимая партия, `precursors` в сумме ровно `batch`.
// Числа нарочно разные, чтобы тест ловил подмену одного поля другим.
function recipeMaterials() {
  return [
    { ledgerId: 1, name: 'T0_Anchor', tier: 0, inputs: [], precursors: [] },
    { ledgerId: 2, name: 'T0_Flow', tier: 0, inputs: [], precursors: [] },
    { ledgerId: 4, name: 'T0_Boundary', tier: 0, inputs: [], precursors: [] },
    { ledgerId: 5, name: 'T0_Impulse', tier: 0, inputs: [], precursors: [] },
    { ledgerId: 6, name: 'T0_Decay', tier: 0, inputs: [], precursors: [] },
    { ledgerId: 7, name: 'T0_Signal', tier: 0, inputs: [], precursors: [] },
    {
      ledgerId: 101, name: 'T1_Protium', tier: 1, outputAmount: 10,
      inputs: [{ ledgerId: 5, amount: 7 }, { ledgerId: 2, amount: 3 }],
      batch: '10', precursors: [{ ledgerId: 5, amount: '7' }, { ledgerId: 2, amount: '3' }]
    },
    {
      ledgerId: 102, name: 'T1_Plasmite', tier: 1, outputAmount: 10,
      inputs: [{ ledgerId: 5, amount: 6 }, { ledgerId: 7, amount: 3 }, { ledgerId: 6, amount: 1 }],
      batch: '10', precursors: [{ ledgerId: 5, amount: '6' }, { ledgerId: 7, amount: '3' }, { ledgerId: 6, amount: '1' }]
    },
    {
      ledgerId: 103, name: 'T1_Isotope', tier: 1, outputAmount: 10,
      inputs: [{ ledgerId: 6, amount: 6 }, { ledgerId: 1, amount: 4 }],
      batch: '10', precursors: [{ ledgerId: 6, amount: '6' }, { ledgerId: 1, amount: '4' }]
    },
    {
      // Выход 10, точная партия 100: 10 ступеней по 10.
      ledgerId: 206, name: 'T2_Helios', tier: 2, outputAmount: 10,
      inputs: [{ ledgerId: 102, amount: 5 }, { ledgerId: 101, amount: 3 }, { ledgerId: 103, amount: 2 }],
      batch: '100', precursors: [{ ledgerId: 5, amount: '60' }, { ledgerId: 2, amount: '40' }]
    },
    {
      // Выход 10, точная партия 50: 5 ступеней по 10.
      ledgerId: 208, name: 'T2_Supercond', tier: 2, outputAmount: 10,
      inputs: [{ ledgerId: 101, amount: 4 }, { ledgerId: 103, amount: 1 }],
      batch: '50', precursors: [{ ledgerId: 7, amount: '30' }, { ledgerId: 6, amount: '20' }]
    },
    {
      // Выход 100, точная партия 1000: 10 выходов. Сумма precursors ровно 1000.
      ledgerId: 301, name: 'T3_SolarCore', tier: 3, outputAmount: 100,
      inputs: [{ ledgerId: 206, amount: 70 }, { ledgerId: 208, amount: 20 }, { ledgerId: 4, amount: 10 }],
      batch: '1000',
      precursors: [
        { ledgerId: 1, amount: '128' },
        { ledgerId: 2, amount: '256' },
        { ledgerId: 5, amount: '400' },
        { ledgerId: 7, amount: '216' }
      ]
    }
  ];
}

// Тиры веществ фикстуры: нужны тестам, чтобы выбрать правильный <select>.
const TIER_OF = { 1: 0, 2: 0, 4: 0, 5: 0, 6: 0, 7: 0, 101: 1, 102: 1, 103: 1, 206: 2, 208: 2, 301: 3 };

function chooseTier(window, document, tier) {
  const el = document.getElementById('substanceTier');
  el.value = String(tier);
  el.dispatchEvent(new window.Event('change', { bubbles: true }));
}

// Выбрать вещество во втором списке и сообщить странице о смене.
function chooseSubstance(window, document, ledgerId) {
  const pick = document.getElementById('substancePick');
  const option = pick.querySelector('option[value="' + ledgerId + '"]');
  assert.ok(option, 'вещество #' + ledgerId + ' должно быть в списке своего тира');
  pick.value = String(ledgerId);
  pick.dispatchEvent(new window.Event('change', { bubbles: true }));
}

// Полный путь игрока: тир, вещество, «Добавить».
function addSubstance(window, document, ledgerId) {
  chooseTier(window, document, TIER_OF[ledgerId]);
  chooseSubstance(window, document, ledgerId);
  document.getElementById('substanceAdd').click();
}

// Чип «×» — настоящая кнопка в разметке.
function removeByChip(document, ledgerId) {
  const chip = document.querySelector('#selectedSubstances .chip[data-remove="' + ledgerId + '"]');
  assert.ok(chip, 'чип вещества #' + ledgerId + ' должен быть в карточке');
  chip.click();
}

// Строка дерева, в которой встречается имя вещества.
function rowOf(document, name) {
  return Array.from(document.querySelectorAll('#substancePreview .comp-row'))
    .find((row) => row.textContent.includes(name)) || null;
}

function previewText(document) {
  return document.getElementById('substancePreview').textContent;
}

describe('конструктор свойств: состав вещества', () => {
  test('дерево рецепта, выход ступеней и точная партия прекурсоров', async () => {
    const { window, document } = await createLab({
      properties: [builtInSpeed()],
      materials: recipeMaterials()
    });

    window.selectDraft('');
    chooseTier(window, document, 3);
    chooseSubstance(window, document, 301);

    const head = document.querySelector('#substancePreview .preview-head');
    assert.equal(head.textContent,
      'Состав · T3_SolarCore (301 · конгломерат) · выход 100',
      'заголовок называет корень и выход одной ступени');

    const helios = rowOf(document, 'T2_Helios');
    assert.ok(helios.textContent.includes('выход 10'),
      'у материала подписан собственный выход');
    assert.ok(helios.textContent.includes('70'),
      'количество частей Helios сохранено');
    assert.ok(helios.classList.contains('l1'), 'первый уровень отступа');

    const supercond = rowOf(document, 'T2_Supercond');
    assert.ok(supercond.textContent.includes('выход 10'), 'выход Supercond тоже 10');
    assert.ok(supercond.textContent.includes('20'), 'количество частей Supercond');

    const protium = rowOf(document, 'T1_Protium');
    assert.ok(protium.textContent.includes('выход 10'), 'у соединения свой выход');
    assert.ok(protium.classList.contains('l2'), 'второй уровень отступа');

    const flow = rowOf(document, 'T0_Flow');
    assert.ok(flow.textContent.includes('3'), 'у прекурсора есть количество');
    assert.equal(flow.textContent.includes('выход'), false,
      'у прекурсора выхода нет');

    const total = document.querySelector('#substancePreview .preview-total');
    assert.equal(total.textContent,
      'Итого на точную партию 1000 (10 × выход 100): T0_Anchor 128, T0_Flow 256, T0_Impulse 400, T0_Signal 216',
      'итог печатает точную партию и множитель ступеней');

    // Заголовок и итог берут разные поля одного ответа.
    assert.ok(head.textContent.includes('выход 100'), 'заголовок — outputAmount');
    assert.ok(total.textContent.includes('партию 1000'), 'итог — batch');
    assert.notEqual('100', '1000', 'числа нарочно различаются');

    // Сумма прекурсоров совпадает с точной партией, как в GetExactBatch.
    const solar = recipeMaterials().find((m) => m.ledgerId === 301);
    const precursorsSum = solar.precursors.reduce((acc, pair) => acc + Number(pair.amount), 0);
    assert.equal(precursorsSum, Number(solar.batch), 'сумма precursors равна batch');

    assert.equal(document.getElementById('substancePreview').getAttribute('aria-live'), 'polite',
      'состав объявляется скринридеру');
    assert.ok(helios.getAttribute('title').includes('T2_Helios'),
      'у обрезанной строки есть title с полным текстом');
  });

  test('прекурсор: состав подписан «чистый прекурсор»', async () => {
    const { window, document } = await createLab({
      properties: [builtInSpeed()],
      materials: recipeMaterials()
    });

    window.selectDraft('');
    chooseTier(window, document, 0);
    chooseSubstance(window, document, 5);

    assert.ok(previewText(document).includes('T0_Impulse'), 'заголовок называет прекурсор');
    assert.ok(previewText(document).includes('чистый прекурсор, не собирается'),
      'у прекурсора нет рецепта');
    assert.equal(document.querySelectorAll('#substancePreview .comp-amount').length, 0,
      'у прекурсора нет количеств ингредиентов');
  });

  test('вещество без рецепта: «рецепт не найден», а не «чистый прекурсор»', async () => {
    const { window, document } = await createLab({
      properties: [],
      materials: [
        { ledgerId: 298, name: 'T2_Plain', tier: 2, outputAmount: 10, inputs: [], precursors: [] }
      ]
    });

    window.selectDraft('');
    chooseTier(window, document, 2);
    chooseSubstance(window, document, 298);

    assert.ok(previewText(document).includes('рецепт не найден'),
      'составной материал без рецепта подписан честно');
    assert.equal(previewText(document).includes('чистый прекурсор'), false,
      'прекурсором его не называют');
  });

  test('без precursors строки итога нет', async () => {
    const { window, document } = await createLab({
      properties: [],
      materials: [
        { ledgerId: 297, name: 'T2_Plain', tier: 2, outputAmount: 10, inputs: [] }
      ]
    });

    window.selectDraft('');
    chooseTier(window, document, 2);
    chooseSubstance(window, document, 297);

    assert.equal(document.querySelector('#substancePreview .preview-total'), null,
      'нет данных — нет строки «Итого»');
  });

  test('цепочка глубже MAX_COMPOSITION_DEPTH обрезается без падения', async () => {
    const chain = [];
    for (let i = 1; i <= 8; i += 1) {
      chain.push({
        ledgerId: 500 + i,
        name: 'D' + i,
        tier: 3,
        outputAmount: 100,
        inputs: i < 8 ? [{ ledgerId: 501 + i, amount: 1 }] : [],
        batch: '100',
        precursors: []
      });
    }

    const { window, document } = await createLab({
      properties: [],
      materials: chain
    });

    window.selectDraft('');
    chooseTier(window, document, 3);
    chooseSubstance(window, document, 501);

    const rows = document.querySelectorAll('#substancePreview .comp-row');
    assert.equal(rows.length, 5, 'показаны ровно MAX_COMPOSITION_DEPTH уровней');
    assert.ok(previewText(document).includes('D6'), 'пятый уровень виден');
    assert.equal(previewText(document).includes('D7'), false, 'шестой уровень обрезан');
    assert.equal(previewText(document).includes('D8'), false, 'седьмой уровень обрезан');
  });

  test('amount: undefined печатается как «?», без undefined', async () => {
    const { window, document } = await createLab({
      properties: [],
      materials: [
        { ledgerId: 5, name: 'T0_Impulse', tier: 0, inputs: [] },
        {
          ledgerId: 301, name: 'T3_SolarCore', tier: 3, outputAmount: 100,
          inputs: [{ ledgerId: 5 }, { amount: 4 }],
          batch: '1000', precursors: []
        }
      ]
    });

    window.selectDraft('');
    chooseTier(window, document, 3);
    chooseSubstance(window, document, 301);

    const rows = document.querySelectorAll('#substancePreview .comp-row');
    assert.equal(rows.length, 2, 'обе строки без количества отрисованы');
    assert.ok(rows[0].textContent.includes('?'), 'нет amount — знак вопроса');
    assert.ok(rows[1].textContent.includes('?'), 'нет ledgerId — знак вопроса');
    assert.equal(previewText(document).includes('undefined'), false,
      'undefined в разметку не попадает');
    assert.equal(previewText(document).includes('#null'), false,
      'null в разметку не попадает');
  });

  test('цикл рецепта обрывается и не повторяет строки', async () => {
    const { window, document } = await createLab({
      properties: [],
      materials: [
        {
          ledgerId: 901, name: 'T3_LoopA', tier: 3, outputAmount: 100,
          inputs: [{ ledgerId: 902, amount: 5 }], batch: '100', precursors: []
        },
        {
          ledgerId: 902, name: 'T2_LoopB', tier: 2, outputAmount: 10,
          inputs: [{ ledgerId: 901, amount: 5 }], batch: '10', precursors: []
        }
      ]
    });

    window.selectDraft('');
    chooseTier(window, document, 3);
    chooseSubstance(window, document, 901);

    const rows = previewText(document);
    assert.ok(rows.includes('T2_LoopB'), 'первый шаг цикла показан');
    assert.ok(rows.includes('цикл рецепта'), 'цикл помечен явно');
    assert.equal(rows.split('T2_LoopB').length - 1, 1, 'строка цикла не повторяется');
    assert.ok(document.querySelectorAll('#substancePreview .comp-row').length <= 3,
      'дерево не разворачивается бесконечно');
  });

  test('неизвестный ledgerId в дереве: #999, без падения', async () => {
    const { window, document } = await createLab({
      properties: [],
      materials: [
        {
          ledgerId: 301, name: 'T3_SolarCore', tier: 3, outputAmount: 100,
          inputs: [{ ledgerId: 999, amount: 4 }], batch: '1000', precursors: []
        }
      ]
    });

    window.selectDraft('');
    chooseTier(window, document, 3);
    chooseSubstance(window, document, 301);

    assert.ok(previewText(document).includes('#999'), 'вещество без имени подписано #999');
    assert.equal(previewText(document).includes('undefined'), false,
      'undefined в разметку не попадает');
  });

  test('карточка без валидных веществ не показывает чужой состав', async () => {
    const { window, document } = await createLab({
      properties: [
        builtInSpeed(),
        propertyWith('weird', 'Чужое', ['999'], true),
        blankDraft()
      ],
      materials: recipeMaterials()
    });

    window.selectDraft('speed');
    assert.ok(previewText(document).includes('T1_Protium'),
      'у карточки с веществом состав есть');

    window.selectDraft('');
    assert.equal(document.getElementById('substancePreview').innerHTML, '',
      'пустой черновик очищает превью');
    assert.equal(window.previewLedgerId, null, 'превью не помнит прошлую карточку');

    window.selectDraft('weird');
    assert.equal(document.getElementById('substancePreview').innerHTML, '',
      'неизвестное первое вещество тоже очищает превью');
    assert.equal(window.previewLedgerId, null);
  });

  test('имена свойств и веществ экранируются в составе и «Где используется»', async () => {
    const { window, document } = await createLab({
      properties: [
        propertyWith('evil', '<b>Злой</b>', ['101'], true),
        builtInSpeed()
      ],
      materials: [
        { ledgerId: 101, name: '<img src=x onerror=alert(1)>', tier: 1, outputAmount: 100, inputs: [] },
        { ledgerId: 1, name: 'T0_Anchor', tier: 0, inputs: [] }
      ]
    });

    window.selectDraft('speed');
    chooseTier(window, document, 1);

    const usage = document.getElementById('usageBlock');
    assert.equal(usage.querySelector('b'), null, 'HTML из названия свойства не создаёт элемент');
    assert.ok(usage.textContent.includes('<b>Злой</b>'), 'название свойства видно текстом');

    const preview = document.getElementById('substancePreview');
    assert.equal(preview.querySelector('img'), null, 'HTML из имени вещества не создаёт элемент');
    assert.ok(preview.textContent.includes('<img src=x onerror=alert(1)>'),
      'имя вещества видно текстом');
  });
});

describe('конструктор свойств: «Где используется»', () => {
  test('показывает другое свойство с этим веществом', async () => {
    const { window, document } = await createLab({
      properties: [
        builtInSpeed(),
        propertyWith('thrust', 'Тяга', ['101', '5'], true)
      ],
      materials: recipeMaterials()
    });

    window.selectDraft('speed');

    const usage = document.getElementById('usageBlock');
    assert.ok(usage.textContent.includes('T1_Protium'), 'строка вещества подписана его именем');
    assert.ok(usage.textContent.includes('Тяга'), 'видно другое свойство с Protium');
    assert.ok(usage.textContent.includes('(черновик)'), 'черновик помечен');
    assert.equal(usage.textContent.includes('Скорость'), false,
      'текущее свойство себя не повторяет');
    assert.equal(usage.getAttribute('aria-live'), 'polite',
      'блок объявляется скринридеру');
  });

  test('вещество без других свойств: «больше нигде не используется»', async () => {
    const { window, document } = await createLab({
      properties: [blankDraft()],
      materials: recipeMaterials()
    });

    window.selectDraft('prop_n_abc');

    const usage = document.getElementById('usageBlock');
    assert.ok(usage.textContent.includes('T0_Impulse'), 'строка вещества на месте');
    assert.ok(usage.textContent.includes('больше нигде не используется'),
      'пустой список подписан явно');
  });

  test('пустой выбор веществ: «Добавьте вещество…»', async () => {
    const { window, document } = await createLab({
      properties: [builtInSpeed()],
      materials: recipeMaterials()
    });

    window.selectDraft('');

    assert.ok(document.getElementById('usageBlock').textContent
      .includes('Добавьте вещество, чтобы увидеть'));
  });

  test('свойство со substances: undefined не роняет блок', async () => {
    const { window, document } = await createLab({
      properties: [propertyWith('broken', 'Сломанное', undefined, true)],
      materials: recipeMaterials()
    });

    window.selectDraft('broken');

    assert.ok(document.getElementById('usageBlock').textContent
      .includes('Добавьте вещество'), 'пустой список вместо падения');
    assert.ok(document.getElementById('cardTitle').textContent.includes('Сломанное'),
      'карточка открылась');
  });

  test('удаление чипа убирает вещество из блока «Где используется»', async () => {
    const { window, document } = await createLab({
      properties: [
        builtInSpeed(),
        propertyWith('mixed', 'Смесь', ['101', '5'], true)
      ],
      materials: recipeMaterials()
    });

    window.selectDraft('mixed');
    assert.ok(document.getElementById('usageBlock').textContent.includes('Скорость'),
      'до удаления Protium используется в «Скорости»');

    removeByChip(document, 101);

    const usage = document.getElementById('usageBlock');
    assert.equal(usage.textContent.includes('T1_Protium'), false,
      'удалённого вещества больше нет в блоке');
    assert.equal(usage.textContent.includes('Скорость'), false,
      'свойство, где оно было, тоже исчезло');
    assert.ok(usage.textContent.includes('T0_Impulse'),
      'оставшееся вещество по-прежнему показано');
  });

  test('удаление чипа не уводит состав от списка выбора', async () => {
    const { window, document } = await createLab({
      properties: [],
      materials: recipeMaterials()
    });

    window.selectDraft('');
    addSubstance(window, document, 101);
    addSubstance(window, document, 5);
    assert.ok(previewText(document).includes('T0_Impulse'),
      'состав показывает добавленное вещество');

    removeByChip(document, 5);

    const pick = document.getElementById('substancePick');
    assert.equal(window.previewLedgerId, Number(pick.value),
      'состав и список выбора показывают одно вещество');
    assert.ok(previewText(document).includes('T0_Impulse'),
      'состав не перескочил на другой чип');
  });
});
