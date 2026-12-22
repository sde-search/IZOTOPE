import { describe, expect, it } from 'vitest';
import {
  GRID_STEP,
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
  moveWindowSnapped,
  openWindow,
  parseWindows,
  resetWindowScale,
  resizeWindow,
  resizeWindowSnapped,
  saveWindows,
  snapToGrid,
  stepWindowScale,
  tileWindows,
  toggleWindow,
  topWindowId,
} from './WindowManager';

const viewport = { width: 1440, height: 900 };

function overlap(a: { x: number; y: number; width: number; height: number }, b: { x: number; y: number; width: number; height: number }) {
  return a.x < b.x + b.width && a.x + a.width > b.x && a.y < b.y + b.height && a.y + a.height > b.y;
}

describe('WindowManager', () => {
  it('opens map, compact navigation and antenna by default without overlap', () => {
    const layout = defaultWindows(viewport);
    expect(MODULE_DEFS).toHaveLength(16);
    expect(layout.map.open).toBe(true);
    expect(layout.atlas.open).toBe(false);
    expect(layout.atlas.width).toBe(960);
    expect(layout.atlas.height).toBe(620);
    expect(layout.atlas.x).toBe(240);
    expect(layout.atlas.y).toBe(140);
    expect(layout.atlas.zIndex).toBe(15);
    expect(minWindowSize('atlas')).toEqual({ width: 700, height: 420 });
    expect(layout.navigation.open).toBe(true);
    expect(layout.antenna.open).toBe(true);
    expect(layout.scanner.open).toBe(false);
    expect(layout.broadcast.open).toBe(false);
    expect(layout.ai.open).toBe(false);
    expect(layout.map.width).toBeGreaterThanOrEqual(minWindowSize('map').width);
    expect(layout.map.width).toBeGreaterThan(layout.navigation.width);
    expect(layout.scanResults.width).toBe(640);
    expect(layout.scanResults.height).toBe(460);
    expect(layout.disintegration.open).toBe(false);
    expect(layout.disintegration.width).toBe(920);
    expect(layout.disintegration.height).toBe(620);
    expect(layout.disintegration.zIndex).toBe(16);
    expect(minWindowSize('disintegration')).toEqual({ width: 460, height: 420 });
    expect(TOPBAR_HEIGHT).toBe(46);
    expect(WINDOW_STORAGE_KEY).toBe('izo_windows_v3');
    const open = MODULE_DEFS.map((def) => def.id).filter((id) => layout[id].open);
    for (let i = 0; i < open.length; i += 1) {
      for (let j = i + 1; j < open.length; j += 1) {
        expect(overlap(layout[open[i]], layout[open[j]]), `${open[i]} overlaps ${open[j]}`).toBe(false);
      }
    }
    for (const def of MODULE_DEFS) {
      const win = layout[def.id];
      expect(win.x).toBeGreaterThanOrEqual(0);
      expect(win.y).toBeGreaterThanOrEqual(TOPBAR_HEIGHT);
      expect(win.x + win.width).toBeLessThanOrEqual(viewport.width);
      expect(win.y + win.height).toBeLessThanOrEqual(viewport.height);
      expect(win.width).toBeGreaterThanOrEqual(Math.min(minWindowSize(def.id).width, viewport.width));
      expect(win.height).toBeGreaterThanOrEqual(Math.min(minWindowSize(def.id).height, viewport.height - TOPBAR_HEIGHT));
    }
    const small = defaultWindows({ width: 1280, height: 720 });
    for (const def of MODULE_DEFS) {
      const win = small[def.id];
      expect(win.x + win.width).toBeLessThanOrEqual(1280);
      expect(win.y + win.height).toBeLessThanOrEqual(720);
    }
    expect(overlap(small.map, small.navigation)).toBe(false);
    expect(overlap(small.map, small.antenna)).toBe(false);
    expect(overlap(small.navigation, small.antenna)).toBe(false);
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

  it('persists layout to izo_windows_v3 and restores it deterministically', () => {
    localStorage.clear();
    let layout = defaultWindows(viewport);
    layout = openWindow(layout, 'cargo', viewport);
    layout = moveWindow(layout, 'cargo', 123, 234, viewport);
    saveWindows(layout);
    expect(WINDOW_STORAGE_KEY).toBe('izo_windows_v3');
    expect(localStorage.getItem(WINDOW_STORAGE_KEY)).toContain('"cargo"');
    const restored = loadWindows(viewport);
    expect(restored.cargo).toMatchObject({ open: true, x: 123, y: 234 });
    expect(restored.navigation.open).toBe(true);

    layout = openWindow(layout, 'atlas', viewport);
    layout = moveWindow(layout, 'atlas', 100, 150, viewport);
    saveWindows(layout);
    const restoredAtlas = loadWindows(viewport);
    expect(restoredAtlas.atlas).toMatchObject({ open: true, x: 100, y: 150, width: 960, height: 620 });
    expect(restoredAtlas.cargo).toMatchObject({ open: true, x: 123, y: 234 });
  });

  it('migrates only open flags from izo_windows_v1 and uses new defaults', () => {
    localStorage.clear();
    localStorage.setItem(LEGACY_WINDOW_STORAGE_KEY, JSON.stringify({
      navigation: { open: false, width: 290, height: 470, x: 12, y: 52, zIndex: 9 },
      cargo: { open: true, width: 332, height: 420, x: 100, y: 100, zIndex: 4 },
    }));
    const restored = loadWindows(viewport);
    expect(restored.navigation.open).toBe(false);
    expect(restored.navigation.width).toBe(560);
    expect(restored.navigation.height).toBe(360);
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
    expect(partial.atlas).toMatchObject({ open: false, width: 960, height: 620 });
    expect(partial.disintegration).toMatchObject({ open: false, width: 920, height: 620 });
    localStorage.setItem(WINDOW_STORAGE_KEY, JSON.stringify({ scanner: { open: false, x: 10, y: 500, width: 400, height: 300, zIndex: 3 } }));
    const restored = loadWindows(viewport);
    expect(restored.scanner).toMatchObject({ open: false, x: 10, y: 500, width: 400, height: 300, zIndex: 3 });
    expect(restored.atlas).toMatchObject({ open: false, width: 960, height: 620 });

    const withAtlas = parseWindows(JSON.stringify({
      ...defaultWindows(viewport),
      navigation: { open: true, x: 30, y: 70, width: 700, height: 500, zIndex: 4, scale: 1 },
      atlas: { open: true, x: 100, y: 80, width: 900, height: 560, zIndex: 20, scale: 1.1 },
    }), viewport);
    expect(withAtlas.atlas).toMatchObject({ open: true, x: 100, y: 80, width: 900, height: 560, zIndex: 20, scale: 1.1 });
    expect(withAtlas.navigation).toMatchObject({ open: true, x: 30, y: 70, width: 700, height: 500, zIndex: 4 });
  });

  it('clamps oversized window to tiny viewport', () => {
    localStorage.clear();
    const tiny = { width: 320, height: 240 };
    const layout = loadWindows(tiny);
    for (const def of MODULE_DEFS) {
      const win = layout[def.id];
      expect(win.width).toBeLessThanOrEqual(tiny.width);
      expect(win.height).toBeLessThanOrEqual(tiny.height - TOPBAR_HEIGHT);
      expect(win.x + win.width).toBeLessThanOrEqual(tiny.width);
    }
  });

  it('snaps move/resize to 20px grid but keeps Alt bypass and exact clamp boundaries', () => {
    expect(GRID_STEP).toBe(20);
    expect(snapToGrid(123)).toBe(120);
    expect(snapToGrid(134)).toBe(140);
    expect(snapToGrid(-12)).toBe(-20);
    let layout = defaultWindows(viewport);
    layout = moveWindowSnapped(layout, 'navigation', 123, 234, viewport);
    expect(layout.navigation).toMatchObject({ x: 120, y: 240 });
    layout = moveWindowSnapped(layout, 'navigation', 123, 234, viewport, false);
    expect(layout.navigation).toMatchObject({ x: 123, y: 234 });
    layout = moveWindowSnapped(layout, 'navigation', 99999, 99999, viewport);
    expect(layout.navigation.x).toBe(viewport.width - layout.navigation.width);
    expect(layout.navigation.y).toBe(viewport.height - layout.navigation.height);
    layout = resizeWindowSnapped(layout, 'blueprints', 1234, 567, viewport);
    expect(layout.blueprints.width).toBe(1240);
    expect(layout.blueprints.height).toBe(560);
    layout = resizeWindowSnapped(layout, 'blueprints', 1234, 567, viewport, false);
    expect(layout.blueprints).toMatchObject({ width: 1234, height: 567 });
    layout = resizeWindowSnapped(layout, 'blueprints', 100, 100, viewport);
    expect(layout.blueprints).toMatchObject({
      width: minWindowSize('blueprints').width,
      height: minWindowSize('blueprints').height,
    });
  });

  it('tiles open windows on the grid without overlap', () => {
    const cases = [
      { vp: viewport, layout: defaultWindows(viewport) },
      { vp: { width: 1280, height: 720 }, layout: defaultWindows({ width: 1280, height: 720 }) },
      { vp: viewport, layout: openWindow(defaultWindows(viewport), 'scanner', viewport) },
    ];
    for (const { vp, layout } of cases) {
      const tiled = tileWindows(layout, vp);
      const open = MODULE_DEFS.map((def) => def.id).filter((id) => tiled[id].open);
      for (const id of open) {
        const win = tiled[id];
        expect(win.x).toBeGreaterThanOrEqual(0);
        expect(win.y).toBeGreaterThanOrEqual(TOPBAR_HEIGHT);
        expect(win.x + win.width).toBeLessThanOrEqual(vp.width);
        expect(win.y + win.height).toBeLessThanOrEqual(vp.height);
        expect(win.x % GRID_STEP).toBe(0);
        expect(win.y % GRID_STEP).toBe(0);
      }
      for (let i = 0; i < open.length; i += 1) {
        for (let j = i + 1; j < open.length; j += 1) {
          expect(overlap(tiled[open[i]], tiled[open[j]]), `${vp.width}x${vp.height}: ${open[i]} overlaps ${open[j]}`).toBe(false);
        }
      }
    }
  });
});
