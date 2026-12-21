import { describe, expect, it } from 'vitest';
import {
  MODULE_DEFS,
  TOPBAR_HEIGHT,
  WINDOW_STORAGE_KEY,
  closeWindow,
  defaultWindows,
  focusWindow,
  loadWindows,
  moveWindow,
  openWindow,
  parseWindows,
  saveWindows,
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
    for (const def of MODULE_DEFS) {
      const win = layout[def.id];
      expect(win.x).toBeGreaterThanOrEqual(0);
      expect(win.y).toBeGreaterThanOrEqual(TOPBAR_HEIGHT);
      expect(win.x + win.width).toBeLessThanOrEqual(viewport.width);
      expect(win.y + win.height).toBeLessThanOrEqual(viewport.height);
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

  it('persists layout to localStorage and restores it deterministically', () => {
    localStorage.clear();
    let layout = defaultWindows(viewport);
    layout = openWindow(layout, 'cargo', viewport);
    layout = moveWindow(layout, 'cargo', 123, 234, viewport);
    saveWindows(layout);
    expect(localStorage.getItem(WINDOW_STORAGE_KEY)).toContain('"cargo"');
    const restored = loadWindows(viewport);
    expect(restored.cargo).toMatchObject({ open: true, x: 123, y: 234 });
    expect(restored.navigation.open).toBe(true);
  });

  it('ignores corrupt or partial storage and falls back to defaults safely', () => {
    expect(parseWindows('{bad json', viewport).navigation.open).toBe(true);
    const partial = parseWindows(JSON.stringify({ navigation: { open: true, x: -100, y: 4 }, cargo: { open: true } }), viewport);
    expect(partial.navigation.x).toBe(0);
    expect(partial.navigation.y).toBe(TOPBAR_HEIGHT);
    expect(partial.cargo.x).toBeGreaterThanOrEqual(0);
    expect(partial.fleet.open).toBe(false);
    localStorage.setItem(WINDOW_STORAGE_KEY, JSON.stringify({ scanner: { open: false, x: 10, y: 500, width: 300, height: 250, zIndex: 3 } }));
    const restored = loadWindows(viewport);
    expect(restored.scanner).toMatchObject({ open: false, x: 10, y: 500, width: 300, height: 250, zIndex: 3 });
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
