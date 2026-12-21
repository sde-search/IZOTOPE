import { describe, expect, it } from 'vitest';
import {
  LEGACY_WINDOW_STORAGE_KEY,
  MODULE_DEFS,
  TOPBAR_HEIGHT,
  WINDOW_STORAGE_KEY,
  closeWindow,
  defaultWindows,
  focusWindow,
  loadWindows,
  minWindowSize,
  moveWindow,
  openWindow,
  parseWindows,
  resizeWindow,
  saveWindows,
  scaleWindow,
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

  it('resizes and scales windows with per-module min sizes and viewport clamp', () => {
    let layout = defaultWindows(viewport);
    layout = resizeWindow(layout, 'navigation', 100, 100, viewport);
    expect(layout.navigation.width).toBe(minWindowSize('navigation').width);
    expect(layout.navigation.height).toBe(minWindowSize('navigation').height);

    layout = defaultWindows(viewport);
    const up = scaleWindow(layout, 'navigation', 1.15, viewport);
    expect(up.navigation.width).toBe(Math.round(880 * 1.15));
    expect(up.navigation.height).toBe(Math.round(640 * 1.15));

    const down = scaleWindow(layout, 'navigation', 1 / 1.15, viewport);
    expect(down.navigation.width).toBe(Math.round(880 / 1.15));
    expect(down.navigation.height).toBe(Math.round(640 / 1.15));

    const farDown = scaleWindow(layout, 'navigation', 0.1, viewport);
    expect(farDown.navigation.width).toBe(minWindowSize('navigation').width);
    expect(farDown.navigation.height).toBe(minWindowSize('navigation').height);

    const huge = resizeWindow(layout, 'blueprints', 99999, 99999, viewport);
    expect(huge.blueprints.width).toBe(viewport.width);
    expect(huge.blueprints.height).toBe(viewport.height - TOPBAR_HEIGHT);
    expect(huge.blueprints.x).toBe(0);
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
