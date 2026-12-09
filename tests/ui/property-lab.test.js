'use strict';

// Поведенческие тесты страницы `/property-lab.html`.
// Каждый тест поднимает свежий jsdom: состояние одного сценария не течёт в другой.
// Проверяем то, что видит и делает игрок: выбор вещества в двух списках, клики,
// формы, отправку запроса.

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

// Черновик без читателя: метод хода ещё не написан.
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

// 58 веществ приходят с сервера с английским именем и ярусом.
function materialCatalogue() {
  return [
    { ledgerId: 1, name: 'T0_Anchor', tier: 0, traits: { density: 1000 } },
    { ledgerId: 5, name: 'T0_Impulse', tier: 0, traits: { energyOutput: 1000 } },
    { ledgerId: 101, name: 'T1_Protium', tier: 1, traits: { energyOutput: 500 } },
    { ledgerId: 201, name: 'T2_Bullder', tier: 2, traits: { density: 400 } },
    { ledgerId: 301, name: 'T3_SolarCore', tier: 3, traits: { energyOutput: 900 } }
  ];
}

// Тиры веществ каталога: нужны тестам, чтобы выбрать правильный <select>.
const TIER_OF = { 1: 0, 5: 0, 101: 1, 201: 2, 301: 3 };

// Смена тира — обычное событие change на первом выпадающем списке.
function chooseTier(window, document, tier) {
  const el = document.getElementById('substanceTier');
  el.value = String(tier);
  el.dispatchEvent(new window.Event('change', { bubbles: true }));
}

// Значения второго списка в порядке отображения.
function pickerValues(document) {
  return Array.from(document.getElementById('substancePick').options)
    .map((option) => option.value);
}

// Полный путь игрока: выбрать тир, выбрать вещество, нажать «Добавить».
function addSubstance(window, document, ledgerId) {
  chooseTier(window, document, TIER_OF[ledgerId]);

  const pick = document.getElementById('substancePick');
  const option = pick.querySelector('option[value="' + ledgerId + '"]');
  assert.ok(option, 'вещество #' + ledgerId + ' должно быть в списке своего тира');
  pick.value = String(ledgerId);

  document.getElementById('substanceAdd').click();
}

// Чип «×» — настоящая кнопка в разметке, кликаем по ней.
function removeByChip(document, ledgerId) {
  const chip = document.querySelector('#selectedSubstances .chip[data-remove="' + ledgerId + '"]');
  assert.ok(chip, 'чип вещества #' + ledgerId + ' должен быть в карточке');
  chip.click();
}

describe('конструктор свойств: свойство = список веществ', () => {
  test('загрузка: placeholder виден, карточка скрыта', async () => {
    const { document } = await createLab({
      properties: [builtInSpeed(), blankDraft()],
      materials: materialCatalogue()
    });

    assert.equal(document.getElementById('placeholderBox').style.display, 'block',
      'подсказка пустого состояния должна быть видна');
    assert.equal(document.getElementById('detailBox').style.display, 'none',
      'карточка свойства не должна показываться без выбора');
  });

  test('«+ Черновик» открывает форму с двумя выпадающими списками', async () => {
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

    const tier = document.getElementById('substanceTier');
    assert.ok(tier, 'выпадающий список тиров должен быть на странице');
    assert.equal(tier.value, '0', 'по умолчанию выбран тир 0 — Прекурсоры');
    assert.equal(tier.options.length, 4, 'в списке тиров четыре варианта');
    assert.ok(tier.options[0].textContent.includes('Прекурсоры'), 'подпись тира 0');
    assert.ok(tier.options[1].textContent.includes('Соединения'), 'подпись тира 1');
    assert.ok(tier.options[2].textContent.includes('Материалы'), 'подпись тира 2');
    assert.ok(tier.options[3].textContent.includes('Конгломераты'), 'подпись тира 3');

    // Тир 0 по умолчанию: два прекурсора каталога, отсортированы по названию.
    assert.deepEqual(pickerValues(document), ['1', '5'],
      'в списке веществ тира 0 — Anchor и Impulse по алфавиту');
    assert.equal(document.getElementById('substancePick').options[0].textContent,
      'T0_Anchor (1)', 'подпись вещества — латиница с LedgerId в скобках');
  });

  test('смена тира пересобирает список веществ', async () => {
    const { window, document } = await createLab({
      properties: [builtInSpeed(), blankDraft()],
      materials: materialCatalogue()
    });

    window.selectDraft('');

    chooseTier(window, document, 1);
    assert.deepEqual(pickerValues(document), ['101'], 'тир 1 — только T1_Protium');
    assert.equal(document.getElementById('substancePick').options[0].textContent,
      'T1_Protium (101)', 'подпись T1_Protium');

    chooseTier(window, document, 2);
    assert.deepEqual(pickerValues(document), ['201'], 'тир 2 — Builder');

    chooseTier(window, document, 3);
    assert.deepEqual(pickerValues(document), ['301'], 'тир 3 — Stellar Core');

    chooseTier(window, document, 0);
    assert.deepEqual(pickerValues(document), ['1', '5'], 'возврат к тиру 0');
  });

  test('выбор «Скорость»: в карточке «Скорость ← T1_Protium»', async () => {
    const { window, document } = await createLab({
      properties: [builtInSpeed(), blankDraft()],
      materials: materialCatalogue()
    });

    window.selectDraft('speed');

    assert.ok(document.getElementById('cardFormula').textContent.includes('Скорость ← T1_Protium'),
      'формула показывает вещество свойства латиницей');
    assert.equal(document.getElementById('propTitle').value, 'Скорость',
      'поле названия заполняется из свойства');
    assert.ok(document.getElementById('selectedSubstances').textContent.includes('Protium'),
      'Protium показан чипом выбранных веществ');
    assert.ok(document.getElementById('cardTitle').textContent.startsWith('✓'),
      'встроенное свойство помечено ✓');
  });

  test('строковый LedgerId из API нормализуется в формулу и число в теле', async () => {
    let sentRequest = null;

    const { window, document } = await createLab({
      properties: [builtInSpeed()],
      materials: materialCatalogue(),
      onRequest: (url, opts, method) => {
        sentRequest = { url, method, body: JSON.parse(opts.body) };
        return Object.assign(builtInSpeed(), { edited: true });
      }
    });

    window.selectDraft('speed');

    assert.ok(document.getElementById('cardFormula').textContent.includes('Скорость ← T1_Protium'),
      'строка "101" из API находит вещество в каталоге');
    assert.equal(document.querySelector('#selectedSubstances .chip[data-remove="101"]') !== null, true,
      'чип строится по числовому LedgerId, а не по строке');

    await window.saveDraft();

    assert.deepEqual(sentRequest.body, { title: 'Скорость', substances: [101] },
      'в тело сохранения вещество уходит числом, как ждёт сервер');
  });

  test('кнопка «Добавить» кладёт вещество в формулу и в чипы', async () => {
    const { window, document } = await createLab({
      properties: [builtInSpeed(), blankDraft()],
      materials: materialCatalogue()
    });

    window.selectDraft('');
    assert.ok(!document.getElementById('cardFormula').textContent.includes('Protium'),
      'до добавления формулы с Protium нет');

    addSubstance(window, document, 101);

    assert.ok(document.getElementById('cardFormula').textContent.includes('Protium'),
      'после добавления Protium попал в формулу');
    assert.ok(document.getElementById('selectedSubstances').textContent.includes('Protium'),
      'выбранное вещество показано чипом');
    assert.equal(document.getElementById('status').textContent, '',
      'успешное добавление не оставляет статуса');
  });

  test('повторное добавление не создаёт дубль: статус «Уже добавлено»', async () => {
    const { window, document } = await createLab({
      properties: [builtInSpeed(), blankDraft()],
      materials: materialCatalogue()
    });

    window.selectDraft('');
    addSubstance(window, document, 101);
    addSubstance(window, document, 101);

    assert.equal(document.querySelectorAll('#selectedSubstances .chip[data-remove="101"]').length, 1,
      'протий в карточке ровно один');
    const formula = document.getElementById('cardFormula').textContent;
    assert.equal(formula.split('Protium').length - 1, 1, 'в формуле Protium один раз');
    assert.ok(document.getElementById('status').textContent.includes('Уже добавлено'),
      'статус сообщает, что вещество уже добавлено');
  });

  test('удаление вещества чипом «×» очищает формулу', async () => {
    const { window, document } = await createLab({
      properties: [builtInSpeed(), blankDraft()],
      materials: materialCatalogue()
    });

    window.selectDraft('speed');
    assert.ok(document.getElementById('selectedSubstances').textContent.includes('Protium'),
      'у «Скорости» есть Protium');

    removeByChip(document, 101);

    assert.equal(document.querySelectorAll('#selectedSubstances .chip[data-remove="101"]').length, 0,
      'чип удалён');
    assert.ok(!document.getElementById('cardFormula').textContent.includes('Protium'),
      'вещество ушло из формулы');
    assert.ok(document.getElementById('cardFormula').textContent.includes('(вещества не выбраны)'),
      'формула показывает пустой список');
  });

  test('неизвестное вещество подписано как #<id>', async () => {
    const { window, document } = await createLab({
      properties: [{
        id: 'prop_x',
        title: 'Чужое',
        builtIn: false,
        edited: false,
        draft: true,
        reader: '',
        substances: ['999']
      }],
      materials: materialCatalogue()
    });

    window.selectDraft('prop_x');

    assert.ok(document.getElementById('selectedSubstances').textContent.includes('#999'),
      'вещество без имени в каталоге показывается как #999');
  });

  test('сохранение без названия: ошибка, запрос не уходит', async () => {
    let sentRequest = null;

    const { window, document } = await createLab({
      properties: [],
      materials: materialCatalogue(),
      onRequest: (url, opts, method) => {
        sentRequest = { url, method };
        return { id: 'prop_n_saved', draft: true, builtIn: false, substances: ['101'] };
      }
    });

    window.selectDraft('');
    document.getElementById('propTitle').value = '';
    addSubstance(window, document, 101);
    await window.saveDraft();

    assert.ok(document.getElementById('status').textContent.includes('название'),
      'статус должен требовать название');
    assert.equal(sentRequest, null, 'без названия запрос не отправляется');
  });

  test('сохранение без веществ: «Выберите хотя бы одно вещество»', async () => {
    let sentRequest = null;

    const { window, document } = await createLab({
      properties: [],
      materials: materialCatalogue(),
      onRequest: (url, opts, method) => {
        sentRequest = { url, method };
        return { id: 'prop_n_saved', draft: true, builtIn: false, substances: [] };
      }
    });

    window.selectDraft('');
    document.getElementById('propTitle').value = 'Моё свойство';
    await window.saveDraft();

    assert.ok(document.getElementById('status').textContent.includes('Выберите хотя бы одно вещество'),
      'статус должен требовать хотя бы одно вещество');
    assert.equal(sentRequest, null, 'без веществ запрос не отправляется');
  });

  test('полное сохранение: POST с телом { title, substances: [101] } и ключом идемпотентности', async () => {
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
          reader: '',
          substances: ['101']
        };
        // Кладём сохранённое в мок-каталог: страница после saveDraft() перечитывает список.
        properties.push(saved);
        return saved;
      }
    });

    window.selectDraft('');
    document.getElementById('propTitle').value = 'Моё свойство';
    addSubstance(window, document, 101);

    await window.saveDraft();

    assert.ok(sentRequest, 'запрос должен уйти');
    assert.equal(sentRequest.method, 'POST', 'новое свойство создаётся через POST');
    assert.equal(sentRequest.url, '/api/dev/properties', 'URL сохранения свойств');
    assert.deepEqual(sentRequest.body, { title: 'Моё свойство', substances: [101] },
      'тело содержит название и список веществ');
    assert.match(sentRequest.headers['Idempotency-Key'] || '', /^[0-9a-f-]{36}$/,
      'Idempotency-Key должен быть UUID');
  });

  test('правка встроенного свойства: PUT по id', async () => {
    let sentRequest = null;

    const { window, document } = await createLab({
      properties: [builtInSpeed()],
      materials: materialCatalogue(),
      onRequest: (url, opts, method) => {
        sentRequest = { url, method, body: JSON.parse(opts.body) };
        return Object.assign(builtInSpeed(), { edited: true, substances: ['101', '5'] });
      }
    });

    window.selectDraft('speed');
    addSubstance(window, document, 5);

    await window.saveDraft();

    assert.ok(sentRequest, 'запрос должен уйти');
    assert.equal(sentRequest.method, 'PUT', 'существующее свойство сохраняется через PUT');
    assert.equal(sentRequest.url, '/api/dev/properties/speed', 'URL содержит id свойства');
    assert.deepEqual(sentRequest.body.substances, [101, 5],
      'тело несёт оба выбранных вещества');
  });

  test('удаление свойства: отмена confirm не отправляет DELETE, согласие отправляет', async () => {
    let sentRequest = null;

    const cancelLab = await createLab({
      properties: [blankDraft()],
      materials: materialCatalogue(),
      confirmResult: false,
      onRequest: (url, opts, method) => {
        sentRequest = { url, method };
        return { id: 'x', deleted: true };
      }
    });

    cancelLab.window.selectDraft('prop_n_abc');
    assert.notEqual(cancelLab.document.getElementById('deleteBtn').style.display, 'none',
      'кнопка удаления видна у черновика');
    await cancelLab.window.deleteDraft();

    assert.equal(sentRequest, null, 'после отказа в confirm запрос на удаление не отправляется');

    const sent = [];
    const agreeLab = await createLab({
      properties: [blankDraft()],
      materials: materialCatalogue(),
      confirmResult: true,
      onRequest: (url, opts, method) => {
        sent.push({ url, method });
        return { id: 'x', deleted: true };
      }
    });

    agreeLab.window.selectDraft('prop_n_abc');
    await agreeLab.window.deleteDraft();

    assert.equal(sent.length, 1, 'после согласия DELETE уходит');
    assert.equal(sent[0].method, 'DELETE', 'черновик удаляется через DELETE');
    assert.equal(sent[0].url, '/api/dev/properties/prop_n_abc', 'URL содержит id черновика');
  });

  test('старых элементов и русских имён веществ на странице больше нет', async () => {
    const { window, document } = await createLab({
      properties: [builtInSpeed(), blankDraft()],
      materials: materialCatalogue()
    });

    window.selectDraft('speed');

    assert.equal(document.getElementById('substanceList'), null,
      'списка 58 чекбоксов больше нет');
    assert.equal(document.getElementById('substanceSearch'), null,
      'поиска по веществам больше нет');
    assert.equal(document.getElementById('propMode'), null, 'селекта режима нет');
    assert.equal(document.getElementById('weightSumDisplay'), null, 'счётчика суммы весов нет');
    assert.equal(document.getElementById('propThreshold'), null, 'поля порога нет');
    assert.equal(document.querySelectorAll('input[data-substance]').length, 0,
      'чекбоксов веществ нет');
    assert.equal(document.querySelectorAll('input[data-axis]').length, 0, 'осей нет');
    assert.equal(document.querySelectorAll('input[data-weight]').length, 0, 'полей веса нет');

    // Латиница: словаря SUBSTANCE_RU нет, «Протий» на странице не встречается.
    assert.equal(window.SUBSTANCE_RU, undefined,
      '/substance-names.js больше не подключается');
    assert.equal(document.body.innerHTML.includes('Протий'), false,
      'русского имени вещества на странице нет');
    assert.ok(document.getElementById('selectedSubstances').textContent.includes('Protium'),
      'вещество подписано латиницей');

    // Описание механики — без осей, энергоотдачи, плотности и весов.
    const hint = document.getElementById('cardSubstances').textContent;
    assert.equal(hint, 'Ячейки с этими веществами кормят свойство. Зависимость задаётся отдельно.',
      'подсказка карточки описывает текущую механику');
    const header = document.querySelector('header .note').textContent;
    assert.equal(header,
      'Свойство — это список веществ. Ячейки чертежа с этими веществами кормят свойство. Формула зависимости задаётся отдельно.',
      'шапка описывает текущую механику');
  });
});

