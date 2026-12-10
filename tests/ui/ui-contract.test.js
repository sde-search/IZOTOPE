'use strict';

// Контракт UI: иконки/статы/кнопки и скорость на мостике.

const { describe, test } = require('node:test');
const assert = require('node:assert/strict');

const { createLab } = require('./harness');

describe('UI-компоненты', () => {
  test('иконка, стат и кнопка используют общий контракт', async () => {
    const { window } = await createLab({ pageFile: 'construction.html' });

    assert.ok(window.UI_ICONS.speed && window.UI_ICONS.speed.includes('<svg'));
    const icon = window.uiIcon('speed', 20);
    assert.ok(icon.includes('class="ui-icon"'));
    assert.ok(icon.includes('data-icon="speed"'));

    const stat = window.uiStat({
      icon: 'speed',
      label: 'Максимальная скорость',
      value: '42',
      unit: 'ед./ч',
      hint: 'Любое направление'
    });
    assert.ok(stat.includes('ui-stat'));
    assert.ok(stat.includes('ui-unit'));
    assert.ok(stat.includes('ед./ч'));
    assert.ok(stat.includes('ui-hint'));

    const button = window.uiButton({
      action: 'buildOrder',
      icon: 'build',
      label: 'Построить',
      primary: true
    });
    assert.ok(button.includes('class="ui-btn ui-btn-primary"'));
    assert.ok(button.includes('data-action="buildOrder"'));
    assert.ok(button.includes('data-icon="build"'));
  });

  test('мостик показывает скорость с единицей, иконкой и подсказкой', async () => {
    const page = await createLab({
      pageFile: 'index.html',
      apiKey: 'izo_test',
      authMe: { shipEntityId: '33720' }
    });

    const { window, document } = page;
    window.COCKPIT.glyph = {
      glyph: '⟨AAAA BBBB CCCC⟩',
      explored: true,
      inTransit: false,
      courseMode: 'idle',
      currentTurn: 1,
      maxSpeed: 77,
      speedUnit: 'ед./ч',
      speedIcon: 'speed'
    };
    document.getElementById('cockpitContent').innerHTML = window.buildCockpitHtml();
    window.renderBanner();
    window.renderShipInfo();

    const banner = document.getElementById('shipBanner').textContent;
    assert.ok(banner.includes('Скорость:'));
    assert.ok(banner.includes('77'));
    assert.ok(banner.includes('ед./ч'));

    const info = document.getElementById('shipInfo').textContent;
    assert.ok(info.includes('Максимальная скорость'));
    assert.ok(info.includes('77'));
    assert.ok(info.includes('ед./ч'));
    assert.ok(info.includes('0–359°'));
    assert.ok(info.includes('1°'));
    assert.ok(document.querySelector('#shipInfo [data-icon="speed"]'));

    assert.ok(document.querySelector('[data-action="navFly"]'));
    assert.ok(document.querySelector('[data-action="navHeading"]'));
    assert.ok(document.querySelector('[data-action="scanSpace"]'));
    page.dom.window.close();
  });
});
