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
});
