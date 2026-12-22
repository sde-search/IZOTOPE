'use strict';

// Issue #114: поведенческие тесты страницы `/civilization-lab.html` —
// каталог NPC-цивилизаций (Data/civilizations.json) через /api/dev/civilizations.

const { describe, test } = require('node:test');
const assert = require('node:assert/strict');

const { createLab, TEST_UUID } = require('./harness');

function civ(overrides = {}) {
  return Object.assign({
    id: 'civ_n_alpha001',
    name: 'Альфа',
    kind: 'space',
    description: 'Торговая цивилизация',
    systemPrompt: 'Ты — голос Альфы.',
    devComment: 'Заметка разработчика',
    enabled: true,
    greeting: 'Привет, странник',
    attitude: 'friendly',
    tags: ['торговля', 'наука'],
    updatedAt: '2026-12-22T10:00:00.0000000+00:00'
  }, overrides);
}

function tick(ms = 40) {
  return new Promise((resolve) => setTimeout(resolve, ms));
}

function setInput(window, document, id, value, eventName = 'input') {
  const el = document.getElementById(id);
  el.value = value;
  el.dispatchEvent(new window.Event(eventName, { bubbles: true }));
}

describe('civilization-lab: загрузка, выбор и фильтры', () => {
  test('загружает список, показывает бейджи и заполняет форму выбранной', async () => {
    const { document } = await createLab({
      pageFile: 'civilization-lab.html',
      civilizations: [
        civ(),
        civ({
          id: 'civ_n_beta002', name: 'Бета', kind: 'planet', enabled: false,
          attitude: 'hostile', greeting: '', tags: [], description: 'Планетарная'
        })
      ]
    });

    const items = document.querySelectorAll('#civList .civ-item');
    assert.equal(items.length, 2);
    assert.ok(items[0].classList.contains('active'));
    assert.ok(items[0].textContent.includes('Альфа'));
    assert.ok(items[0].textContent.includes('ЗВЁЗДНАЯ'));
    assert.ok(items[0].textContent.includes('ВКЛ'));
    assert.ok(items[0].textContent.includes('civ_n_alpha001'));
    assert.ok(items[1].textContent.includes('ПЛАНЕТАРНАЯ'));
    assert.ok(items[1].textContent.includes('ВЫКЛ'));

    assert.equal(document.getElementById('civIdReadonly').value, 'civ_n_alpha001');
    assert.equal(document.getElementById('updatedAt').value, '2026-12-22T10:00:00.0000000+00:00');
    assert.equal(document.getElementById('civName').value, 'Альфа');
    assert.equal(document.getElementById('civKind').value, 'space');
    assert.equal(document.getElementById('civEnabled').checked, true);
    assert.equal(document.getElementById('civAttitude').value, 'friendly');
    assert.equal(document.getElementById('civGreeting').value, 'Привет, странник');
    assert.equal(document.getElementById('civDescription').value, 'Торговая цивилизация');
    assert.equal(document.getElementById('civSystemPrompt').value, 'Ты — голос Альфы.');
    assert.equal(document.getElementById('civDevComment').value, 'Заметка разработчика');
    assert.equal(document.getElementById('civTags').value, 'торговля, наука');

    items[1].click();
    await tick(20);

    assert.equal(document.getElementById('civIdReadonly').value, 'civ_n_beta002');
    assert.equal(document.getElementById('civName').value, 'Бета');
    assert.equal(document.getElementById('civKind').value, 'planet');
    assert.equal(document.getElementById('civEnabled').checked, false);
    assert.equal(document.getElementById('civAttitude').value, 'hostile');
    assert.equal(document.getElementById('civGreeting').value, '');
    assert.equal(document.getElementById('civTags').value, '');
    assert.equal(document.getElementById('civDescription').value, 'Планетарная');
    assert.ok(document.querySelectorAll('#civList .civ-item')[1].classList.contains('active'));
  });

  test('фильтры типа/статуса и поиск сужают список', async () => {
    const { window, document } = await createLab({
      pageFile: 'civilization-lab.html',
      civilizations: [
        civ(),
        civ({ id: 'civ_n_beta002', name: 'Бета', kind: 'planet' }),
        civ({ id: 'civ_n_gamma03', name: 'Гамма', kind: 'space', enabled: false, tags: ['война'] })
      ]
    });

    const kind = document.getElementById('civKindFilter');
    kind.value = 'planet';
    kind.dispatchEvent(new window.Event('change', { bubbles: true }));
    assert.equal(document.querySelectorAll('#civList .civ-item').length, 1);
    assert.ok(document.getElementById('civList').textContent.includes('Бета'));

    kind.value = 'all';
    kind.dispatchEvent(new window.Event('change', { bubbles: true }));
    const enabled = document.getElementById('civEnabledFilter');
    enabled.value = 'false';
    enabled.dispatchEvent(new window.Event('change', { bubbles: true }));
    assert.equal(document.querySelectorAll('#civList .civ-item').length, 1);
    assert.ok(document.getElementById('civList').textContent.includes('Гамма'));
    assert.ok(document.getElementById('civCount').textContent.includes('1'));

    enabled.value = 'all';
    enabled.dispatchEvent(new window.Event('change', { bubbles: true }));
    const search = document.getElementById('civSearch');
    search.value = 'война';
    search.dispatchEvent(new window.Event('input', { bubbles: true }));
    assert.equal(document.querySelectorAll('#civList .civ-item').length, 1);
    assert.ok(document.getElementById('civList').textContent.includes('Гамма'));

    search.value = 'ничего-нет';
    search.dispatchEvent(new window.Event('input', { bubbles: true }));
    assert.equal(document.querySelectorAll('#civList .civ-item').length, 0);
    assert.ok(document.querySelector('#civList .civ-empty'));
  });

  test('экранирует HTML в имени и тегах', async () => {
    const { document } = await createLab({
      pageFile: 'civilization-lab.html',
      civilizations: [civ({ name: '<b>Зло</b>', tags: ['<img src=x>'] })]
    });
    assert.equal(document.querySelector('#civList .civ-item-name').textContent, '<b>Зло</b>');
    assert.equal(document.querySelector('#civList b'), null);
    assert.equal(document.querySelector('#civList img'), null);
  });
});

describe('civilization-lab: создание, правка, дублирование, удаление', () => {
  test('создаёт новую через POST с Idempotency-Key и всеми полями', async () => {
    const calls = [];
    const { window, document } = await createLab({
      pageFile: 'civilization-lab.html',
      civilizations: [],
      onCivilizationRequest: (url, opts, method, body) => {
        calls.push({ url, opts, method, body });
        if (method === 'POST') {
          return Object.assign({}, body, {
            id: 'civ_n_created1',
            updatedAt: '2026-12-22T11:00:00.0000000+00:00'
          });
        }
        return null;
      }
    });

    assert.equal(document.getElementById('civIdReadonly').value, '');
    assert.ok(document.querySelector('#civList .civ-empty'));
    window.newCivilization();

    setInput(window, document, 'civName', 'Новая');
    document.getElementById('civKind').value = 'planet';
    document.getElementById('civAttitude').value = 'wary';
    document.getElementById('civEnabled').checked = false;
    setInput(window, document, 'civGreeting', 'Добро пожаловать');
    setInput(window, document, 'civDescription', 'Описание новой');
    setInput(window, document, 'civSystemPrompt', 'Системный промт новой');
    setInput(window, document, 'civDevComment', 'Заметка');
    setInput(window, document, 'civTags', 'торговля, Наука, торговля');

    document.getElementById('saveCivBtn').click();
    await tick(60);

    assert.equal(calls.length, 1);
    const call = calls[0];
    assert.equal(call.method, 'POST');
    assert.equal(call.url, '/api/dev/civilizations');
    assert.equal(call.opts.headers['Idempotency-Key'], TEST_UUID);
    assert.equal(call.opts.headers['Content-Type'], 'application/json');
    assert.equal(call.body.name, 'Новая');
    assert.equal(call.body.kind, 'planet');
    assert.equal(call.body.description, 'Описание новой');
    assert.equal(call.body.systemPrompt, 'Системный промт новой');
    assert.equal(call.body.devComment, 'Заметка');
    assert.equal(call.body.enabled, false);
    assert.equal(call.body.greeting, 'Добро пожаловать');
    assert.equal(call.body.attitude, 'wary');
    assert.deepEqual(call.body.tags, ['торговля', 'Наука']);

    assert.equal(document.getElementById('civIdReadonly').value, 'civ_n_created1');
    const items = document.querySelectorAll('#civList .civ-item');
    assert.equal(items.length, 1);
    assert.ok(items[0].textContent.includes('Новая'));
    assert.ok(items[0].textContent.includes('ПЛАНЕТАРНАЯ'));
    assert.ok(document.getElementById('status').textContent.includes('Сохранено'));
  });

  test('редактирует через PUT и не затирает не показанные явно поля', async () => {
    const calls = [];
    const { window, document } = await createLab({
      pageFile: 'civilization-lab.html',
      civilizations: [civ()],
      onCivilizationRequest: (url, opts, method, body) => {
        calls.push({ url, opts, method, body });
        if (method === 'PUT') {
          return Object.assign({}, body, {
            id: 'civ_n_alpha001',
            updatedAt: '2026-12-22T12:00:00.0000000+00:00'
          });
        }
        return null;
      }
    });

    setInput(window, document, 'civName', 'Альфа 2');
    setInput(window, document, 'civSystemPrompt', 'Новый промт');
    document.getElementById('saveCivBtn').click();
    await tick(60);

    assert.equal(calls.length, 1);
    const call = calls[0];
    assert.equal(call.method, 'PUT');
    assert.equal(call.url, '/api/dev/civilizations/civ_n_alpha001');
    assert.equal(call.opts.headers['Idempotency-Key'], TEST_UUID);
    assert.equal(call.body.name, 'Альфа 2');
    assert.equal(call.body.systemPrompt, 'Новый промт');
    assert.equal(call.body.kind, 'space');
    assert.equal(call.body.enabled, true);
    assert.equal(call.body.greeting, 'Привет, странник');
    assert.equal(call.body.attitude, 'friendly');
    assert.equal(call.body.devComment, 'Заметка разработчика');
    assert.deepEqual(call.body.tags, ['торговля', 'наука']);
    assert.ok(document.getElementById('civList').textContent.includes('Альфа 2'));
    assert.equal(document.getElementById('updatedAt').value, '2026-12-22T12:00:00.0000000+00:00');
  });

  test('показывает ошибку сервера в #status и не меняет список', async () => {
    const { window, document } = await createLab({
      pageFile: 'civilization-lab.html',
      civilizations: [civ()],
      onCivilizationRequest: () => ({
        status: 400,
        body: { error: 'Цивилизация с таким названием уже есть', errors: ['Цивилизация с таким названием уже есть'] }
      })
    });

    setInput(window, document, 'civName', 'Занято');
    document.getElementById('saveCivBtn').click();
    await tick(60);

    assert.ok(document.getElementById('status').textContent.includes('Цивилизация с таким названием уже есть'));
    assert.ok(document.getElementById('civList').textContent.includes('Альфа'));
    assert.ok(!document.getElementById('civList').textContent.includes('Занято'));
  });

  test('дублирует выбранную цивилизацию через POST с именем "(копия)"', async () => {
    const calls = [];
    const { window, document } = await createLab({
      pageFile: 'civilization-lab.html',
      civilizations: [civ()],
      onCivilizationRequest: (url, opts, method, body) => {
        calls.push({ url, opts, method, body });
        if (method === 'POST') {
          return Object.assign({}, body, {
            id: 'civ_n_copy0001',
            updatedAt: '2026-12-22T13:00:00.0000000+00:00'
          });
        }
        return null;
      }
    });

    document.getElementById('duplicateCivBtn').click();
    await tick(60);

    assert.equal(calls.length, 1);
    assert.equal(calls[0].method, 'POST');
    assert.equal(calls[0].url, '/api/dev/civilizations');
    assert.ok(calls[0].opts.headers['Idempotency-Key']);
    assert.equal(calls[0].body.name, 'Альфа (копия)');
    assert.equal(calls[0].body.kind, 'space');
    assert.equal(calls[0].body.systemPrompt, 'Ты — голос Альфы.');
    assert.equal(calls[0].body.devComment, 'Заметка разработчика');
    assert.deepEqual(calls[0].body.tags, ['торговля', 'наука']);
    assert.equal(document.getElementById('civIdReadonly').value, 'civ_n_copy0001');
    assert.equal(document.querySelectorAll('#civList .civ-item').length, 2);
    assert.ok(document.getElementById('civList').textContent.includes('Альфа (копия)'));
    assert.ok(document.getElementById('status').textContent.includes('копия'));
  });

  test('дублирование обрезает имя до 80 символов', async () => {
    const calls = [];
    const longName = 'Ц'.repeat(74);
    const { window, document } = await createLab({
      pageFile: 'civilization-lab.html',
      civilizations: [civ({ name: longName })],
      onCivilizationRequest: (url, opts, method, body) => {
        calls.push({ url, opts, method, body });
        return Object.assign({}, body, { id: 'civ_n_copy0002', updatedAt: '2026-12-22T13:00:00Z' });
      }
    });

    await window.duplicateCivilization();
    assert.equal(calls.length, 1);
    assert.equal(calls[0].body.name.length, 80);
    assert.equal(calls[0].body.name, 'Ц'.repeat(72) + ' (копия)');
  });

  test('удаляет цивилизацию через DELETE с подтверждением', async () => {
    const calls = [];
    const { window, document } = await createLab({
      pageFile: 'civilization-lab.html',
      civilizations: [civ(), civ({ id: 'civ_n_beta002', name: 'Бета', kind: 'planet' })],
      onCivilizationRequest: (url, opts, method, body) => {
        calls.push({ url, opts, method, body });
        if (method === 'DELETE') return { id: 'civ_n_alpha001', deleted: true };
        return null;
      }
    });

    document.getElementById('deleteCivBtn').click();
    await tick(60);

    assert.equal(calls.length, 1);
    assert.equal(calls[0].method, 'DELETE');
    assert.equal(calls[0].url, '/api/dev/civilizations/civ_n_alpha001');
    assert.ok(calls[0].opts.headers['Idempotency-Key']);
    assert.equal(document.querySelectorAll('#civList .civ-item').length, 1);
    assert.ok(document.getElementById('civList').textContent.includes('Бета'));
    assert.equal(document.getElementById('civIdReadonly').value, 'civ_n_beta002');
    assert.ok(document.getElementById('status').textContent.includes('Удалено'));
  });

  test('отмена подтверждения не отправляет DELETE', async () => {
    let requests = 0;
    const { document } = await createLab({
      pageFile: 'civilization-lab.html',
      civilizations: [civ()],
      confirmResult: false,
      onCivilizationRequest: () => { requests++; return { deleted: true }; }
    });

    document.getElementById('deleteCivBtn').click();
    await tick(40);
    assert.equal(requests, 0);
    assert.equal(document.querySelectorAll('#civList .civ-item').length, 1);
  });
});

describe('civilization-lab: счётчики и предупреждение промта', () => {
  test('счётчики символов обновляются вводом, пустой промт даёт предупреждение', async () => {
    const { window, document } = await createLab({
      pageFile: 'civilization-lab.html',
      civilizations: []
    });

    assert.equal(document.getElementById('civPromptWarning').style.display, 'block');
    assert.ok(document.getElementById('civPromptWarning').textContent.length > 0);
    assert.equal(document.getElementById('civNameCount').textContent, '0 / 80');

    setInput(window, document, 'civName', 'Тест');
    assert.equal(document.getElementById('civNameCount').textContent, '4 / 80');
    setInput(window, document, 'civGreeting', '12345');
    assert.equal(document.getElementById('civGreetingCount').textContent, '5 / 280');
    setInput(window, document, 'civDescription', 'abc');
    assert.equal(document.getElementById('civDescriptionCount').textContent, '3 / 2000');
    setInput(window, document, 'civDevComment', 'xy');
    assert.equal(document.getElementById('civDevCommentCount').textContent, '2 / 2000');
    setInput(window, document, 'civTags', 'a, b, a, c');
    assert.equal(document.getElementById('civTagsCount').textContent, '3 / 10');

    setInput(window, document, 'civSystemPrompt', 'abc');
    assert.equal(document.getElementById('civSystemPromptCount').textContent, '3 / 4000');
    assert.equal(document.getElementById('civPromptWarning').style.display, 'none');
    assert.equal(document.getElementById('civPromptWarning').textContent, '');
  });
});
