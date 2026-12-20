'use strict';

// Issue #8: fallback-разметка глифа в панели объекта на карте имеет стили в map.css.

const { describe, test } = require('node:test');
const assert = require('node:assert/strict');
const fs = require('node:fs');
const path = require('node:path');

const WWWROOT = path.resolve(__dirname, '../../src/Izotope.Server/wwwroot');

describe('стили глифа на карте', () => {
  test('map.html подключает map.css, а map.css содержит glyph-unit/glyph-badge', () => {
    const html = fs.readFileSync(path.join(WWWROOT, 'map.html'), 'utf8');
    const css = fs.readFileSync(path.join(WWWROOT, 'map.css'), 'utf8');
    assert.ok(html.includes('/map.css?v='));
    assert.ok(css.includes('.glyph-unit'));
    assert.ok(css.includes('.glyph-badge'));
    assert.ok(css.includes('.glyph-badge.glyph-explored'));
  });

  test('публичные страницы не ведут на админ-карту, карта ведёт в админку', () => {
    const html = fs.readFileSync(path.join(WWWROOT, 'map.html'), 'utf8');
    const cockpit = fs.readFileSync(path.join(WWWROOT, 'cockpit.js'), 'utf8');
    const overview = fs.readFileSync(path.join(WWWROOT, 'overview.js'), 'utf8');
    assert.ok(html.includes('href="/admin.html"'));
    assert.ok(html.includes('mapKeyHint'));
    assert.ok(!cockpit.includes('href="/map.html"'));
    assert.ok(!overview.includes('href="/map.html"'));
  });
});
