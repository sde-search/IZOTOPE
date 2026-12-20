'use strict';

// Страница ИИ: список «Мои объекты с ИИ» (#aiObjects), выбор объекта мышью
// и режим встраивания embed=1.

const { describe, test } = require('node:test');
const assert = require('node:assert/strict');

const { createLab } = require('./harness');

function statusFor(entityId) {
  return {
    entityId: String(entityId || ''),
    hasAiProperty: true,
    program: null,
    enabled: true,
    status: 'idle',
    message: '',
    stepIndex: 0,
    stepsTotal: 0,
    currentStep: null,
    lastTickTurn: null,
    automatableProperties: [{ id: 'prop_mining', title: 'Добыча T1', reader: 'mining.t1' }],
    availableActions: ['fly_to', 'mine', 'wait']
  };
}

const OBJECTS = {
  objects: [
    {
      id: '33720', name: 'Корабль', templateName: 'PlayerShip', isShip: true,
      hasAi: true, glyph: '⟨g-ship⟩', mechanics: ['ai']
    },
    {
      id: '501', name: 'Буровой автомат', templateName: 'Base', isShip: false,
      hasAi: true, hasMining: true, glyph: '⟨g-station⟩', mechanics: ['ai', 'mining.t1']
    },
    {
      id: '502', name: 'Завод', templateName: 'Base', isShip: false,
      hasAi: false, glyph: '⟨g-plant⟩', mechanics: ['craft.t1']
    }
  ]
};

function settle(ms = 40) {
  return new Promise((resolve) => setTimeout(resolve, ms));
}

async function aiPage(t, extra) {
  const page = await createLab(Object.assign({
    pageFile: 'ai.html',
    apiKey: 'izo_test',
    authMe: { shipEntityId: '33720' }
  }, extra || {}));
  t.after(() => page.dom.window.close());
  return page;
}

describe('страница ИИ — мои объекты', () => {
  test('список показывает только объекты с hasAi, клик выбирает объект и грузит статус', async (t) => {
    const statusCalls = [];
    const page = await aiPage(t, {
      ownedObjects: OBJECTS,
      aiStatus: (target) => {
        const match = /entityId=([^&]+)/.exec(target);
        const id = match ? decodeURIComponent(match[1]) : '';
        statusCalls.push(id);
        return statusFor(id);
      }
    });
    const { window, document } = page;

    const list = document.getElementById('aiObjects');
    assert.ok(list.textContent.includes('Буровой автомат'), 'объект с ИИ в списке');
    assert.ok(list.textContent.includes('Корабль'), 'корабль в списке');
    assert.ok(list.textContent.includes('⟨g-station⟩'), 'глиф объекта в списке');
    assert.ok(!list.textContent.includes('X '), 'сырых координат X нет');
    assert.ok(!list.textContent.includes('Y '), 'сырых координат Y нет');
    assert.ok(!list.textContent.includes('Завод'), 'объект без ИИ скрыт');

    const btn = document.querySelector('#aiObjects [data-ai-object="501"]');
    assert.ok(btn, 'кнопка объекта 501 есть');
    btn.click();
    await settle();

    assert.equal(document.getElementById('aiEntityId').value, '501');
    assert.ok(statusCalls.includes('501'), 'статус запрошен для 501');
    assert.ok(statusCalls[statusCalls.length - 1] === '501', 'последний запрос — выбранный объект');
    assert.ok(document.getElementById('aiStatus').textContent.includes('501'));
    const active = document.querySelector('#aiObjects .ai-object-item.active');
    assert.ok(active);
    assert.equal(active.getAttribute('data-ai-object'), '501');
  });

  test('пустой список объектов показывает подсказку и не ломает статус', async (t) => {
    const page = await aiPage(t, {
      ownedObjects: { objects: [] },
      aiStatus: () => statusFor('33720')
    });
    const { document } = page;
    assert.ok(document.getElementById('aiObjects').textContent.includes('Нет объектов со свойством ИИ.'));
    assert.ok(document.getElementById('aiStatus').textContent.includes('33720'));
  });

  test('ошибка загрузки объектов не ломает страницу ИИ', async (t) => {
    const page = await aiPage(t, {
      ownedObjects: { status: 401, error: 'Unauthorized' },
      aiStatus: () => statusFor('33720')
    });
    const { document } = page;
    assert.ok(document.getElementById('aiObjects').textContent.includes('Не удалось загрузить объекты.'));
    assert.ok(document.getElementById('aiStatus').textContent.includes('33720'));
  });

  test('embed=1 добавляет класс ai-embed и сохраняет выбор entityId', async (t) => {
    const page = await aiPage(t, {
      query: '?embed=1&entityId=501',
      ownedObjects: OBJECTS,
      aiStatus: (target) => {
        const match = /entityId=([^&]+)/.exec(target);
        return statusFor(match ? decodeURIComponent(match[1]) : '');
      }
    });
    const { window, document } = page;

    assert.equal(window.document.body.classList.contains('ai-embed'), true);
    assert.equal(document.getElementById('aiEntityId').value, '501');
    assert.ok(document.getElementById('aiStatus').textContent.includes('501'));
  });
});
