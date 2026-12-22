import { act } from 'react';
import { createRoot } from 'react-dom/client';
import { afterEach, beforeEach, describe, expect, it, vi } from 'vitest';
import type { PolarSnapshot } from '../api/types';
import { useAppStore } from '../store';

vi.mock('../api/endpoints', () => ({
  api: {
    miningStatus: vi.fn().mockRejectedValue(new Error('skip')),
    constructionStatus: vi.fn().mockRejectedValue(new Error('skip')),
    craftStatus: vi.fn().mockRejectedValue(new Error('skip')),
    aiStatus: vi.fn().mockRejectedValue(new Error('skip')),
  },
}));

import { ShipStatusPanel } from './ShipStatusPanel';

let root: ReturnType<typeof createRoot> | null = null;
let container: HTMLDivElement | null = null;
const previous = useAppStore.getState();

const radar: PolarSnapshot = {
  serverUtc: '2026-01-01T00:00:00Z',
  currentTurn: 1,
  tickIntervalSeconds: 1,
  passiveRadius: 300,
  observer: {
    entityId: '33720',
    displayName: 'SHP-26XR',
    templateName: 'Ship',
    currentGlyph: 'g-self',
    inTransit: false,
    courseMode: 'idle',
    speed: 0,
    maxSpeed: 7,
    speedUnit: 'ед./ч',
    remainingDistance: '0',
    antenna: { mode: 'transmit', online: true, offlineUntilTurn: 0, listening: false, exposed: true },
  },
  contacts: [],
  waves: [],
  echoes: [],
};

beforeEach(() => {
  (globalThis as unknown as { IS_REACT_ACT_ENVIRONMENT: boolean }).IS_REACT_ACT_ENVIRONMENT = true;
  container = document.createElement('div');
  document.body.appendChild(container);
  root = createRoot(container);
  useAppStore.setState({
    selectedEntityId: '33720',
    objects: [{
      id: '33720',
      name: 'SHP-26XR',
      displayName: 'SHP-26XR',
      templateName: 'Ship',
      blueprintId: null,
      glyph: 'g-self',
      isShip: true,
      hasAi: false,
      hasMining: false,
      hasCargo: true,
      hasSpeed: true,
      inTransit: false,
      courseMode: 'idle',
      mechanics: ['speed'],
    }],
    radar,
    fuel: null,
    clock: null,
    timeOffsetMs: 0,
    pending: [],
  });
});

afterEach(async () => {
  if (root) await act(async () => root!.unmount());
  root = null;
  container?.remove();
  container = null;
  useAppStore.setState(previous);
});

describe('ShipStatusPanel active ship identity', () => {
  it('shows 32x32 ship icon, name, type and short glyph in navigation window', async () => {
    await act(async () => { root!.render(<ShipStatusPanel />); });
    const icon = container!.querySelector<HTMLImageElement>('.ship-identity-icon');
    expect(icon?.getAttribute('src')).toBe('/api/icon/33720');
    expect(icon?.getAttribute('width')).toBe('32');
    expect(container!.querySelector('.ship-identity-name')?.textContent).toBe('SHP-26XR');
    const meta = container!.querySelector('.ship-identity-meta');
    expect(meta?.textContent).toContain('Ship');
    expect(meta?.querySelector('.glyph-tag')).not.toBeNull();
  });

  it('shows МОДУЛИ НА БОРТУ section and mounts/unmounts modules from ship panel', async () => {
    const before = useAppStore.getState();
    const mount = vi.fn().mockResolvedValue(true);
    const unmount = vi.fn().mockResolvedValue(true);
    useAppStore.setState({
      objects: [
        {
          id: '33720', name: 'SHP-26XR', displayName: 'SHP-26XR', templateName: 'Ship',
          blueprintId: 'bp_lab_n_193784f4', glyph: 'g-self', isShip: true, hasAi: false,
          hasMining: false, hasCargo: true, hasSpeed: true, mechanics: ['cargo'],
          mountedModules: [{
            id: '34099', name: 'Межзвездный сканер', blueprintId: 'bp', mass: '100', mechanics: ['scan'],
          }],
        },
        {
          id: '34100', name: 'Второй сканер', displayName: 'Второй сканер', templateName: 'ShipModule',
          blueprintId: 'bp', glyph: 'g-mod', isShip: false, hasAi: false, hasMining: false,
          hasCargo: false, hasSpeed: false, mechanics: ['scan'],
        },
      ] as never,
      mountModule: mount,
      unmountModule: unmount,
    });
    await act(async () => { root!.render(<ShipStatusPanel />); });
    const section = container!.querySelector('.ship-modules-section')!;
    expect(section.textContent).toContain('МОДУЛИ НА БОРТУ (1 / 6)');
    expect(section.textContent).toContain('Межзвездный сканер');
    const unmountBtn = Array.from(section.querySelectorAll<HTMLButtonElement>('button'))
      .find((item) => item.textContent === 'СНЯТЬ')!;
    await act(async () => { unmountBtn.click(); });
    expect(unmount).toHaveBeenCalledWith('34099');
    const mountBtn = Array.from(section.querySelectorAll<HTMLButtonElement>('button'))
      .find((item) => item.textContent === 'УСТАНОВИТЬ')!;
    expect(mountBtn).toBeTruthy();
    await act(async () => { mountBtn.click(); });
    expect(mount).toHaveBeenCalledWith('33720', '34100');
    await act(async () => { useAppStore.setState(before); });
  });
});
describe('ShipStatusPanel planet badge', () => {
  it('shows НА ОРБИТЕ in status badges when observer is in orbit', async () => {
    useAppStore.setState({
      radar: {
        ...radar,
        observer: {
          ...radar.observer,
          planetStatus: 'orbit', planetId: '20', planetName: 'Луна-7',
        },
      },
    });
    await act(async () => { root!.render(<ShipStatusPanel />); });
    const badges = container!.querySelector('.ship-status-badges');
    expect(badges?.textContent).toContain('НА ОРБИТЕ · Луна-7');
    expect(container!.querySelector('.ship-planet-status')?.textContent).toContain('НА ОРБИТЕ · Луна-7');
    expect(Array.from(container!.querySelectorAll<HTMLButtonElement>('button'))
      .some((button) => button.textContent === 'ПОСАДКА НА Луна-7')).toBe(true);
  });
});
