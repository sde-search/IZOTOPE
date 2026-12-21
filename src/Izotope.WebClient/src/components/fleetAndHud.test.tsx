import { act } from 'react';
import { createRoot } from 'react-dom/client';
import { afterEach, beforeEach, describe, expect, it } from 'vitest';
import { FleetDock } from './FleetDock';
import { RadarObserverHud } from './RadarObserverHud';
import { useAppStore } from '../store';
import type { OwnedObject, PolarObserver } from '../api/types';

let root: ReturnType<typeof createRoot> | null = null;
let container: HTMLDivElement | null = null;
const prev = useAppStore.getState();

beforeEach(() => {
  (globalThis as unknown as { IS_REACT_ACT_ENVIRONMENT: boolean }).IS_REACT_ACT_ENVIRONMENT = true;
  container = document.createElement('div');
  document.body.appendChild(container);
  root = createRoot(container);
});

afterEach(async () => {
  if (root) await act(async () => root!.unmount());
  root = null;
  container?.remove();
  container = null;
  useAppStore.setState(prev);
});

function object(id: string, name: string, inTransit: boolean, patch: Partial<OwnedObject> = {}): OwnedObject {
  return {
    id, name, displayName: name, templateName: 'Ship', blueprintId: null, glyph: `glyph-${id}`,
    isShip: id === '33720', hasAi: false, hasMining: false, hasCargo: true, hasSpeed: true,
    inTransit, courseMode: inTransit ? 'target' : 'idle', mechanics: ['speed'], ...patch,
  };
}

const idleObserver: PolarObserver = {
  entityId: '34062', currentGlyph: 'glyph-34062', inTransit: false, isDrifting: false,
  courseMode: 'idle', speed: 0, maxSpeed: 9, speedUnit: 'ед./ч', remainingDistance: '0',
  antenna: { mode: 'radar-passive', online: true, offlineUntilTurn: 0, listening: true, exposed: false },
};

describe('FleetDock flight badges', () => {
  it('keeps В ПУТИ for non-selected object with inTransit from /api/mechanics/objects', async () => {
    useAppStore.setState({
      objects: [
        object('33720', 'SHP-26XR', true),
        object('34062', 'T3 Буровой корабль', false, { templateName: 'PlayerShip', isShip: false, hasAi: true, hasMining: true }),
      ],
      selectedEntityId: '34062',
      radar: null,
    });
    await act(async () => { root!.render(<FleetDock />); });
    await act(async () => { await Promise.resolve(); });
    const items = Array.from(container!.querySelectorAll('.fleet-item'));
    expect(items).toHaveLength(2);
    expect(items[0].textContent).toContain('В ПУТИ');
    expect(items[1].textContent).not.toContain('В ПУТИ');
  });
});

describe('RadarObserverHud calm statuses', () => {
  it('shows СТОЯНКА instead of ДРЕЙФ for idle object with empty tank', async () => {
    useAppStore.setState({ objects: [] });
    await act(async () => { root!.render(<RadarObserverHud observer={idleObserver} />); });
    expect(container!.textContent).toContain('СТОЯНКА');
    expect(container!.textContent).not.toContain('ДРЕЙФ');
  });

  it('shows ДОБЫЧА for idle mining object and ДРЕЙФ only when isDrifting', async () => {
    useAppStore.setState({ objects: [object('34062', 'Буровой', false, { hasMining: true })] });
    await act(async () => { root!.render(<RadarObserverHud observer={idleObserver} />); });
    expect(container!.textContent).toContain('ДОБЫЧА');
    expect(container!.textContent).not.toContain('ДРЕЙФ');

    await act(async () => { root!.render(<RadarObserverHud observer={{ ...idleObserver, isDrifting: true }} />); });
    expect(container!.textContent).toContain('ДРЕЙФ');
  });
});
