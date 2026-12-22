import { act } from 'react';
import { createRoot } from 'react-dom/client';
import { afterEach, beforeEach, describe, expect, it, vi } from 'vitest';
import { useAppStore } from '../store';
import { defaultWindows } from '../windows/WindowManager';

vi.mock('../api/endpoints', () => ({
  api: new Proxy({}, { get: () => vi.fn().mockRejectedValue(new Error('skip')) }),
}));

import { WindowLayer } from './WindowLayer';

let root: ReturnType<typeof createRoot> | null = null;
let container: HTMLDivElement | null = null;
const previous = useAppStore.getState();

function windowsWith(ids: Array<'scanner' | 'cargo' | 'craft' | 'antenna'>) {
  const base = defaultWindows({ width: 1440, height: 900 });
  const allClosed = Object.fromEntries(
    Object.entries(base).map(([key, win]) => [key, { ...win, open: false }]),
  );
  const result = { ...allClosed } as unknown as typeof base;
  for (const id of ids) result[id] = { ...result[id], open: true };
  return result;
}

const ship = {
  id: '33720', name: 'SHP-26XR', displayName: 'SHP-26XR', templateName: 'Ship',
  blueprintId: 'bp_lab_n_193784f4', glyph: 'g1', isShip: true, hasAi: false,
  hasMining: false, hasCargo: true, hasSpeed: true, mechanics: ['cargo', 'craft.t3'],
};
const scanner = {
  id: '34099', name: 'Межзвездный сканер', displayName: 'Межзвездный сканер', templateName: 'ShipModule',
  blueprintId: 'bp_lab_n_16e638bb', glyph: 'g2', isShip: false, hasAi: false,
  hasMining: false, hasCargo: false, hasSpeed: false, mechanics: ['scan'],
};

beforeEach(() => {
  (globalThis as unknown as { IS_REACT_ACT_ENVIRONMENT: boolean }).IS_REACT_ACT_ENVIRONMENT = true;
  container = document.createElement('div');
  document.body.appendChild(container);
  root = createRoot(container);
  useAppStore.setState({
    windows: windowsWith(['scanner', 'cargo', 'craft', 'antenna']),
    windowsViewport: { width: 1440, height: 900 },
    selectedEntityId: '33720',
    objects: [ship, scanner] as never,
    sessionMe: { playerId: '1001', displayName: 'Пилот', shipEntityId: '33720', keyPrefix: 'izo_' },
    radar: null,
    cargo: null,
    antenna: null,
    fuel: null,
    pending: [],
    timeOffsetMs: 0,
  });
});

afterEach(async () => {
  if (root) await act(async () => root!.unmount());
  root = null;
  container?.remove();
  container = null;
  useAppStore.setState(previous);
});

describe('WindowLayer entity badge', () => {
  it('shows active entity icon/name/tag in bound window headers and switches to scanner module', async () => {
    await act(async () => { root!.render(<WindowLayer />); });
    await act(async () => { await Promise.resolve(); await Promise.resolve(); });

    const expectedTitles: Record<string, string> = {
      scanner: 'СКАНЕР', cargo: 'ТРЮМ', craft: 'КРАФТ', antenna: 'АНТЕННА',
    };
    for (const [id, title] of Object.entries(expectedTitles)) {
      const win = container!.querySelector(`.floating-window[data-window-id="${id}"]`)!;
      expect(win).not.toBeNull();
      expect(win.querySelector('.floating-window-title')?.textContent).toBe(title);
      expect(win.querySelector('.floating-window-entity-name')?.textContent).toBe('SHP-26XR');
      expect(win.querySelector('.floating-window-entity-tag')?.textContent).toBe('ФЛАГМАН');
      expect(win.querySelector('.floating-window-entity-icon')?.getAttribute('src')).toBe('/api/icon/33720');
      const actions = Array.from(win.querySelectorAll('.floating-window-actions button')).map((b) => b.textContent);
      expect(actions).toContain('×');
    }

    await act(async () => {
      useAppStore.setState({ selectedEntityId: '34099' });
      await Promise.resolve();
    });
    await act(async () => { await Promise.resolve(); });

    for (const id of ['scanner', 'cargo', 'craft', 'antenna']) {
      const win = container!.querySelector(`.floating-window[data-window-id="${id}"]`)!;
      expect(win.querySelector('.floating-window-entity-name')?.textContent).toBe('Межзвездный сканер');
      expect(win.querySelector('.floating-window-entity-tag')?.textContent).toBe('МОДУЛЬ · СТАТИЧЕН');
      expect(win.querySelector('.floating-window-entity-icon')?.getAttribute('src')).toBe('/api/icon/34099');
      expect(win.querySelector('.floating-window-title')?.textContent).toBe(expectedTitles[id]);
      expect(win.querySelector('.floating-window-actions')).not.toBeNull();
    }
  });

  it('shows НА БОРТУ · parent badge for mounted module', async () => {
    useAppStore.setState({
      objects: [ship, { ...scanner, parentEntityId: '33720', parentName: 'SHP-26XR' }] as never,
      selectedEntityId: '34099',
      windows: windowsWith(['scanner']),
    });
    await act(async () => { root!.render(<WindowLayer />); });
    await act(async () => { await Promise.resolve(); await Promise.resolve(); });
    const win = container!.querySelector('.floating-window[data-window-id="scanner"]')!;
    expect(win.querySelector('.floating-window-entity-name')?.textContent).toBe('Межзвездный сканер');
    expect(win.querySelector('.floating-window-entity-tag')?.textContent).toBe('НА БОРТУ · SHP-26XR');
  });
});
