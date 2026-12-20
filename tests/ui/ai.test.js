'use strict';

// Поведенческие тесты страницы «Искусственный интеллект» (`/ai.html` + `ai.js`).

const { describe, test } = require('node:test');
const assert = require('node:assert/strict');

const { createLab } = require('./harness');

function aiStatus(overrides) {
  return Object.assign({
    entityId: '33720',
    hasAiProperty: true,
    program: null,
    enabled: false,
    status: 'idle',
    message: '',
    stepIndex: 0,
    stepsTotal: 0,
    currentStep: null,
    lastTickTurn: null,
    automatableProperties: [
      { id: 'prop_t1', title: 'Добыча T1', reader: 'mining.t1' },
      { id: 'prop_speed', title: 'Скорость', reader: 'speed' }
    ],
    availableActions: ['fly_to', 'wait', 'mine']
  }, overrides || {});
}

function testOptions(extra) {
  return Object.assign({
    pageFile: 'ai.html',
    apiKey: 'izo_test',
    authMe: { shipEntityId: '33720' }
  }, extra || {});
}

async function aiPage(t, options) {
  const page = await createLab(testOptions(options));
  t.after(() => page.dom.window.close());
  return page;
}

function settle(ms = 40) {
  return new Promise((resolve) => setTimeout(resolve, ms));
}

describe('страница ИИ', () => {
  test('загрузка статуса с hasAiProperty:true рисует автоматизируемые свойства и статус', async (t) => {
    const page = await aiPage(t, {
      aiStatus: aiStatus({
        enabled: true,
        status: 'flying',
        message: 'К цели',
        stepIndex: 0,
        stepsTotal: 2,
        currentStep: { type: 'fly_to', glyph: '⟨g-step⟩' }
      })
    });
    const { document } = page;

    assert.equal(document.getElementById('aiEntityId').value, '33720');
    const statusText = document.getElementById('aiStatus').textContent;
    assert.ok(statusText.includes('flying'));
    assert.ok(statusText.includes('К цели'));
    assert.ok(statusText.includes('1 / 2'));
    const props = document.getElementById('aiAutomatable').textContent;
    assert.ok(props.includes('Добыча T1'));
    assert.ok(props.includes('mining.t1'));
    assert.ok(props.includes('Скорость'));
    assert.ok(document.getElementById('aiName').value === 'Программа');
  });

  test('добавление шагов fly_to и mine и сохранение шлёт PUT с Bearer и Idempotency-Key', async (t) => {
    let sent = null;
    let statusCalls = 0;
    const initial = aiStatus({ enabled: true });
    const saved = aiStatus({
      enabled: true,
      stepsTotal: 2,
      stepIndex: 0,
      program: {
        name: 'Буровая программа',
        repeat: true,
        steps: [
          { type: 'fly_to', glyph: '⟨g-target⟩' },
          { type: 'mine', property: 'mining.t1' }
        ]
      }
    });
    const page = await aiPage(t, {
      aiStatus: () => {
        statusCalls++;
        return statusCalls === 1 ? initial : saved;
      },
      aiProgram: (url, opts, body) => {
        sent = { url, method: opts.method, headers: opts.headers, body };
        return saved;
      }
    });
    const { window, document } = page;
    assert.equal(statusCalls, 1);

    document.getElementById('aiAddFly').click();
    const flyRow = document.querySelector('#aiSteps .ai-step[data-step-type="fly_to"]');
    assert.ok(flyRow, 'шаг полёта добавлен');
    const glyphInput = flyRow.querySelector('[data-step-field="glyph"]');
    assert.ok(glyphInput, 'поле глифа есть');
    assert.equal(flyRow.querySelector('[data-step-field="x"]'), null);
    glyphInput.value = '⟨g-target⟩';
    glyphInput.dispatchEvent(new window.Event('input', { bubbles: true }));

    document.getElementById('aiAddMine').click();
    const mineRow = document.querySelector('#aiSteps .ai-step[data-step-type="mine"]');
    assert.ok(mineRow, 'шаг добычи добавлен');
    const select = mineRow.querySelector('select[data-step-field="property"]');
    assert.ok(Array.from(select.options).some((option) => option.value === 'mining.t1'));
    select.value = 'mining.t1';
    select.dispatchEvent(new window.Event('change', { bubbles: true }));

    document.getElementById('aiName').value = 'Буровая программа';
    document.getElementById('aiRepeat').checked = true;

    await window.saveAiProgram();

    assert.ok(sent, 'запрос сохранения отправлен');
    assert.equal(sent.url, '/api/mechanics/ai/program');
    assert.equal(sent.method, 'PUT');
    assert.equal(sent.headers.Authorization, 'Bearer izo_test');
    assert.match(sent.headers['Idempotency-Key'] || '', /^[0-9a-f-]{36}$/);
    assert.deepEqual(sent.body, {
      entityId: '33720',
      program: {
        name: 'Буровая программа',
        repeat: true,
        steps: [
          { type: 'fly_to', glyph: '⟨g-target⟩' },
          { type: 'mine', property: 'mining.t1' }
        ]
      },
      enabled: true
    });
    assert.ok(statusCalls >= 2, 'после сохранения статус перечитан');
    assert.ok(document.getElementById('aiMsg').textContent.includes('сохранена'));
  });

  test('шаг fly_to без глифа не отправляется и показывает ошибку', async (t) => {
    let sent = false;
    const page = await aiPage(t, {
      aiStatus: aiStatus({ enabled: true }),
      aiProgram: () => { sent = true; return aiStatus({ enabled: true }); }
    });
    const { window, document } = page;
    document.getElementById('aiAddFly').click();
    await window.saveAiProgram();
    assert.equal(sent, false);
    assert.ok(document.getElementById('aiMsg').textContent.includes('глиф'));
  });

  test('снятая галочка «Включена» отправляет enabled:false', async (t) => {
    let sent = null;
    const page = await aiPage(t, {
      aiStatus: aiStatus({ enabled: true, stepsTotal: 1 }),
      aiProgram: (url, opts, body) => {
        sent = { url, method: opts.method, headers: opts.headers, body };
        return aiStatus({ enabled: false });
      }
    });
    const { window, document } = page;
    const enabledEl = document.getElementById('aiEnabled');
    assert.equal(enabledEl.checked, true);
    enabledEl.checked = false;

    document.getElementById('aiAddWait').click();
    await window.saveAiProgram();

    assert.ok(sent, 'запрос сохранения отправлен');
    assert.equal(sent.url, '/api/mechanics/ai/program');
    assert.equal(sent.method, 'PUT');
    assert.equal(sent.body.enabled, false);
    assert.ok(document.getElementById('aiMsg').textContent.includes('сохранена'));
  });

  test('hasAiProperty:false показывает подсказку, а шаг добычи без свойств disabled', async (t) => {
    const page = await aiPage(t, {
      aiStatus: aiStatus({ hasAiProperty: false, automatableProperties: [] })
    });
    const { document } = page;

    const statusText = document.getElementById('aiStatus').textContent;
    assert.ok(statusText.includes('У объекта нет свойства с ключом ai'));
    assert.ok(statusText.includes('Искусственный интеллект'));

    document.getElementById('aiAddMine').click();
    const mineRow = document.querySelector('#aiSteps .ai-step[data-step-type="mine"]');
    assert.ok(mineRow);
    const select = mineRow.querySelector('select[data-step-field="property"]');
    assert.equal(select.disabled, true);
    assert.ok(mineRow.textContent.includes('Отметьте свойство добычи галочкой'));
  });

  test('кнопка «Пауза» шлёт control pause и перезагружает статус', async (t) => {
    let sent = null;
    let statusCalls = 0;
    const page = await aiPage(t, {
      aiStatus: () => {
        statusCalls++;
        return aiStatus({
          status: statusCalls === 1 ? 'flying' : 'paused',
          enabled: statusCalls === 1
        });
      },
      aiControl: (url, opts, body) => {
        sent = { url, method: opts.method, headers: opts.headers, body };
        return aiStatus({ status: 'paused', enabled: false });
      }
    });
    const { document } = page;
    assert.equal(statusCalls, 1);

    document.getElementById('aiPauseBtn').click();
    await settle(60);

    assert.ok(sent, 'команда управления отправлена');
    assert.equal(sent.url, '/api/mechanics/ai/control');
    assert.equal(sent.method, 'POST');
    assert.equal(sent.headers.Authorization, 'Bearer izo_test');
    assert.match(sent.headers['Idempotency-Key'] || '', /^[0-9a-f-]{36}$/);
    assert.deepEqual(sent.body, { entityId: '33720', action: 'pause' });
    assert.ok(statusCalls >= 2, 'статус перечитан после паузы');
    assert.ok(document.getElementById('aiMsg').textContent.includes('Пауза'));
  });

  test('ошибка API при сохранении показывается в сообщении', async (t) => {
    const page = await aiPage(t, {
      aiStatus: aiStatus(),
      aiProgram: () => ({ status: 400, error: 'Свойство mining.t1 не помечено как доступное для ИИ.' })
    });
    const { window, document } = page;

    document.getElementById('aiAddWait').click();
    await window.saveAiProgram();

    const msg = document.getElementById('aiMsg');
    assert.ok(msg.textContent.includes('Свойство mining.t1 не помечено как доступное для ИИ.'));
    assert.ok(msg.className.includes('err'));
  });

  test('ошибка 401 и отсутствие ключа дают понятное сообщение', async (t) => {
    const unauthorized = await aiPage(t, {
      aiStatus: { status: 401, error: 'Unauthorized' }
    });
    const text401 = unauthorized.document.getElementById('aiMsg').textContent;
    assert.ok(text401.includes('401'));
    assert.ok(text401.includes('Войдите на мостике'));

    const noKey = await createLab({
      pageFile: 'ai.html',
      apiKey: ''
    });
    t.after(() => noKey.dom.window.close());
    const noKeyText = noKey.document.getElementById('aiMsg').textContent;
    assert.ok(noKeyText.includes('Нужен API-ключ'));
  });

  test('очистка программы шлёт DELETE и перечитывает статус', async (t) => {
    let cleared = null;
    let statusCalls = 0;
    const page = await aiPage(t, {
      aiStatus: () => {
        statusCalls++;
        return statusCalls === 1
          ? aiStatus({ program: { name: 'Старая', repeat: false, steps: [{ type: 'wait', hours: 1 }] }, stepsTotal: 1 })
          : aiStatus();
      },
      aiClear: (url, opts) => {
        cleared = { url, method: opts.method, headers: opts.headers };
        return { entityId: '33720', cleared: true };
      }
    });
    const { window, document } = page;

    await window.clearAiProgram();

    assert.ok(cleared, 'DELETE отправлен');
    assert.equal(cleared.method, 'DELETE');
    assert.ok(cleared.url.startsWith('/api/mechanics/ai/program?entityId=33720'));
    assert.equal(cleared.headers.Authorization, 'Bearer izo_test');
    assert.match(cleared.headers['Idempotency-Key'] || '', /^[0-9a-f-]{36}$/);
    assert.ok(document.getElementById('aiMsg').textContent.includes('очищена'));
    assert.equal(statusCalls >= 2, true);
  });
});
