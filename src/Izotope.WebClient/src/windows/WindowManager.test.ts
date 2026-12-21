import { describe, expect, it } from 'vitest';
import {
  LEGACY_WINDOW_STORAGE_KEY,
  MAX_WINDOW_SCALE,
  MIN_WINDOW_SCALE,
  MODULE_DEFS,
  TOPBAR_HEIGHT,
  WINDOW_SCALE_STEP,
  WINDOW_STORAGE_KEY,
  closeWindow,
  defaultWindows,
  focusWindow,
  loadWindows,
  minWindowSize,
  moveWindow,
  openWindow,
  parseWindows,
  resetWindowScale,
  resizeWindow,
  saveWindows,
  stepWindowScale,
  toggleWindow,
  topWindowId,
} from './WindowManager';

const viewport = { width: 1440, height: 900 };

describe('WindowManager', () => {
  it('opens navigation and scanner by default inside viewport below topbar', () => {
    const layout = defaultWindows(viewport);
    expect(layout.navigation.open).toBe(true);
    expect(layout.scanner.open).toBe(true);
    expect(layout.ai.open).toBe(false);
    expect(layout.navigation.width).toBeGreaterThanOrEqual(880);
    expect(layout.navigation.height).toBeGreaterThanOrEqual(640);
    expect(layout.scanResults.open).toBe(false);
    expect(layout.scanResults.width).toBe(640);
    expect(layout.scanResults.height).toBe(460);
    expect(layout.scanResults.scale).toBe(1);
    expect(minWindowSize('scanResults').width).toBeGreaterThan(0);
    expect(minWindowSize('scanResults').height).toBeGreaterThan(0);
    expect(TOPBAR_HEIGHT).toBe(46);
    for (const def of MODULE_DEFS) {
      const win = layout[def.id];
      expect(win.x).toBeGreaterThanOrEqual(0);
      expect(win.y).toBeGreaterThanOrEqual(TOPBAR_HEIGHT);
      expect(win.x + win.width).toBeLessThanOrEqual(viewport.width);
      expect(win.y + win.height).toBeLessThanOrEqual(viewport.height);
      expect(win.width).toBeGreaterThanOrEqual(Math.min(minWindowSize(def.id).width, viewport.width));
      expect(win.height).toBeGreaterThanOrEqual(Math.min(minWindowSize(def.id).height, viewport.height - TOPBAR_HEIGHT));
    }
  });

  it('toggles open/focus/close and raises z-index on focus', () => {
    let layout = defaultWindows(viewport);
    layout = openWindow(layout, 'fleet', viewport);
    expect(layout.fleet.open).toBe(true);
    expect(topWindowId(layout)).toBe('fleet');

    layout = focusWindow(layout, 'navigation', viewport);
    expect(topWindowId(layout)).toBe('navigation');
    expect(layout.navigation.zIndex).toBeGreaterThan(layout.fleet.zIndex);

    layout = toggleWindow(layout, 'navigation', viewport);
    expect(layout.navigation.open).toBe(false);
    expect(topWindowId(layout)).toBe('fleet');

    layout = toggleWindow(layout, 'fleet', viewport);
    expect(layout.fleet.open).toBe(false);
    layout = closeWindow(openWindow(layout, 'ether', viewport), 'ether');
    expect(layout.ether.open).toBe(false);
  });

  it('clamps moved window inside viewport and below topbar', () => {
    let layout = defaultWindows(viewport);
    layout = moveWindow(layout, 'navigation', -500, -100, viewport);
    expect(layout.navigation.x).toBe(0);
    expect(layout.navigation.y).toBe(TOPBAR_HEIGHT);

    layout = moveWindow(layout, 'navigation', 99999, 99999, viewport);
    expect(layout.navigation.x).toBe(viewport.width - layout.navigation.width);
    expect(layout.navigation.y).toBe(viewport.height - layout.navigation.height);
  });

  it('resizes windows with per-module min sizes and viewport clamp', () => {
    let layout = defaultWindows(viewport);
    layout = resizeWindow(layout, 'navigation', 100, 100, viewport);
    expect(layout.navigation.width).toBe(minWindowSize('navigation').width);
    expect(layout.navigation.height).toBe(minWindowSize('navigation').height);

    layout = defaultWindows(viewport);
    const huge = resizeWindow(layout, 'blueprints', 99999, 99999, viewport);
    expect(huge.blueprints.width).toBe(viewport.width);
    expect(huge.blueprints.height).toBe(viewport.height - TOPBAR_HEIGHT);
    expect(huge.blueprints.x).toBe(0);
  });

  it('steps and resets content scale without touching frame size', () => {
    let layout = defaultWindows(viewport);
    expect(layout.navigation.scale).toBe(1);
    expect(MAX_WINDOW_SCALE).toBe(1.3);
    expect(MIN_WINDOW_SCALE).toBe(0.7);
    expect(WINDOW_SCALE_STEP).toBe(0.1);
    expect(layout.scanResults.open).toBe(false);
    expect(layout.scanResults.width).toBe(640);
    expect(layout.scanResults.height).toBe(460);
    expect(layout.scanResults.scale).toBe(1);

    const baseWidth = layout.navigation.width;
    const baseHeight = layout.navigation.height;
    layout = stepWindowScale(layout, 'navigation', 0.1);
    expect(layout.navigation.scale).toBeCloseTo(1.1, 5);
    expect(layout.navigation.width).toBe(baseWidth);
    expect(layout.navigation.height).toBe(baseHeight);
    layout = stepWindowScale(layout, 'navigation', 0.1);
    layout = stepWindowScale(layout, 'navigation', 0.1);
    expect(layout.navigation.scale).toBeCloseTo(1.3, 5);
    layout = stepWindowScale(layout, 'navigation', 0.1);
    expect(layout.navigation.scale).toBe(MAX_WINDOW_SCALE);
    expect(layout.navigation.width).toBe(baseWidth);

    layout = defaultWindows(viewport);
    layout = stepWindowScale(layout, 'navigation', -0.1);
    layout = stepWindowScale(layout, 'navigation', -0.1);
    layout = stepWindowScale(layout, 'navigation', -0.1);
    expect(layout.navigation.scale).toBeCloseTo(0.7, 5);
    layout = stepWindowScale(layout, 'navigation', -0.1);
    expect(layout.navigation.scale).toBe(MIN_WINDOW_SCALE);

    layout = stepWindowScale(layout, 'navigation', 0.9);
    expect(layout.navigation.scale).toBe(MAX_WINDOW_SCALE);
    layout = resetWindowScale(layout, 'navigation');
    expect(layout.navigation.scale).toBe(1);
    expect(layout.navigation.width).toBe(baseWidth);
    expect(layout.navigation.height).toBe(baseHeight);
  });

  it('restores scale from storage with clamp and defaults missing scale to 1', () => {
    const withoutScale = JSON.parse(JSON.stringify(defaultWindows(viewport)));
    for (const def of MODULE_DEFS) delete withoutScale[def.id].scale;
    const restored = parseWindows(JSON.stringify(withoutScale), viewport);
    for (const def of MODULE_DEFS) expect(restored[def.id].scale).toBe(1);

    const custom = parseWindows(JSON.stringify({
      navigation: { open: true, x: 10, y: 60, width: 700, height: 500, zIndex: 2, scale: 1.2 },
      scanner: { open: true, x: 10, y: 60, width: 400, height: 300, zIndex: 1, scale: 9 },
      fleet: { open: false, x: 10, y: 60, width: 400, height: 300, zIndex: 3, scale: 0.1 },
      cargo: { open: false, x: 10, y: 60, width: 400, height: 300, zIndex: 4, scale: 'bad' },
      ether: { open: false, x: 10, y: 60, width: 400, height: 300, zIndex: 5, scale: 1.25 },
    }), viewport);
    expect(custom.navigation.scale).toBe(1.2);
    expect(custom.scanner.scale).toBe(MAX_WINDOW_SCALE);
    expect(custom.fleet.scale).toBe(MIN_WINDOW_SCALE);
    expect(custom.cargo.scale).toBe(1);
    expect(custom.ether.scale).toBe(1.3);
    const moved = moveWindow(custom, 'navigation', 20, 70, viewport);
    expect(moved.navigation.scale).toBe(1.2);
    const focused = focusWindow(openWindow(custom, 'fleet', viewport), 'navigation', viewport);
    expect(focused.fleet.scale).toBe(MIN_WINDOW_SCALE);
    expect(focused.navigation.scale).toBe(1.2);
  });

  it('persists layout to localStorage and restores it deterministically', () => {
    localStorage.clear();
    let layout = defaultWindows(viewport);
    layout = openWindow(layout, 'cargo', viewport);
    layout = moveWindow(layout, 'cargo', 123, 234, viewport);
    saveWindows(layout);
    expect(WINDOW_STORAGE_KEY).toBe('izo_windows_v2');
    expect(localStorage.getItem(WINDOW_STORAGE_KEY)).toContain('"cargo"');
    const restored = loadWindows(viewport);
    expect(restored.cargo).toMatchObject({ open: true, x: 123, y: 234 });
    expect(restored.navigation.open).toBe(true);
  });

  it('migrates only open flags from izo_windows_v1 and uses new large defaults', () => {
    localStorage.clear();
    localStorage.setItem(LEGACY_WINDOW_STORAGE_KEY, JSON.stringify({
      navigation: { open: false, width: 290, height: 470, x: 12, y: 52, zIndex: 9 },
      cargo: { open: true, width: 332, height: 420, x: 100, y: 100, zIndex: 4 },
    }));
    const restored = loadWindows(viewport);
    expect(restored.navigation.open).toBe(false);
    expect(restored.navigation.width).toBe(880);
    expect(restored.navigation.height).toBe(640);
    expect(restored.cargo.open).toBe(true);
    expect(restored.cargo.width).toBe(620);
    expect(restored.cargo.height).toBe(620);
  });

  it('ignores corrupt or partial storage and falls back to defaults safely', () => {
    expect(parseWindows('{bad json', viewport).navigation.open).toBe(true);
    const partial = parseWindows(JSON.stringify({ navigation: { open: true, x: -100, y: 4 }, cargo: { open: true } }), viewport);
    expect(partial.navigation.x).toBe(0);
    expect(partial.navigation.y).toBe(TOPBAR_HEIGHT);
    expect(partial.cargo.x).toBeGreaterThanOrEqual(0);
    expect(partial.fleet.open).toBe(false);
    localStorage.setItem(WINDOW_STORAGE_KEY, JSON.stringify({ scanner: { open: false, x: 10, y: 500, width: 400, height: 300, zIndex: 3 } }));
    const restored = loadWindows(viewport);
    expect(restored.scanner).toMatchObject({ open: false, x: 10, y: 500, width: 400, height: 300, zIndex: 3 });
  });

  it('clamps oversized window to tiny viewport', () => {
    const tiny = { width: 320, height: 240 };
    const layout = loadWindows(tiny);
    for (const def of MODULE_DEFS) {
      const win = layout[def.id];
      expect(win.width).toBeLessThanOrEqual(tiny.width);
      expect(win.height).toBeLessThanOrEqual(tiny.height - TOPBAR_HEIGHT);
      expect(win.x + win.width).toBeLessThanOrEqual(tiny.width);
    }
  });
});
