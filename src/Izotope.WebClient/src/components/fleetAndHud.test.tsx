import { act } from 'react';
import { createRoot } from 'react-dom/client';
import { afterEach, beforeEach, describe, expect, it, vi } from 'vitest';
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

describe('FleetDock target selection', () => {
  it('clicking a fleet object selects it and opens its radar target card', async () => {
    useAppStore.setState({
      objects: [
        object('33720', 'SHP-26XR', false),
        object('34062', 'SHP-Добытчик', false, {
          displayName: 'SHP-Добытчик (борт)', templateName: 'PlayerShip', hasMining: true,
        }),
      ],
      selectedEntityId: '33720',
      activeTarget: null,
      radar: null,
    });
    await act(async () => { root!.render(<FleetDock />); });
    await act(async () => { await Promise.resolve(); });
    const items = Array.from(container!.querySelectorAll<HTMLButtonElement>('.fleet-item'));
    await act(async () => { items[1].click(); });
    await act(async () => { await Promise.resolve(); });
    const state = useAppStore.getState();
    expect(state.selectedEntityId).toBe('34062');
    expect(state.activeTarget).toMatchObject({
      kind: 'contact',
      entityId: '34062',
      glyph: 'glyph-34062',
      label: 'SHP-Добытчик (борт)',
      source: 'own',
      bearingDeg: 0,
      distance: 0,
    });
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

describe('Planet landing status badges', () => {
  it('shows НА ПЛАНЕТЕ / НА ОРБИТЕ in RadarObserverHud', async () => {
    useAppStore.setState({ objects: [] });
    await act(async () => {
      root!.render(
        <RadarObserverHud observer={{ ...idleObserver, planetStatus: 'landed', planetId: '20', planetName: 'Луна-7' }} />,
      );
    });
    expect(container!.textContent).toContain('НА ПЛАНЕТЕ · Луна-7');
    await act(async () => {
      root!.render(
        <RadarObserverHud observer={{ ...idleObserver, planetStatus: 'orbit', planetId: '20', planetName: 'Луна-7' }} />,
      );
    });
    expect(container!.textContent).toContain('НА ОРБИТЕ · Луна-7');
  });

  it('shows planet status badge in FleetDock for owned objects and selected observer', async () => {
    useAppStore.setState({
      objects: [
        object('33720', 'SHP-26XR', false, { planetStatus: 'orbit', planetId: '20', planetName: 'Луна-7' }),
        object('34062', 'Буровой', false, { planetStatus: 'landed', planetId: '20', planetName: 'Луна-7' }),
      ],
      selectedEntityId: '34062',
      radar: {
        observer: {
          ...idleObserver,
          entityId: '34062',
          planetStatus: 'landed', planetId: '20', planetName: 'Луна-7',
        },
      } as never,
    });
    await act(async () => { root!.render(<FleetDock />); });
    await act(async () => { await Promise.resolve(); });
    const items = Array.from(container!.querySelectorAll<HTMLElement>('.fleet-item'));
    expect(items[0].textContent).toContain('НА ОРБИТЕ · Луна-7');
    expect(items[1].textContent).toContain('НА ПЛАНЕТЕ · Луна-7');
  });
});

describe('FleetDock mounted modules', () => {
  it('nests mounted module under ship and unmounts without changing selection', async () => {
    const before = useAppStore.getState();
    const unmount = vi.fn().mockResolvedValue(true);
    const select = vi.fn().mockResolvedValue(undefined);
    useAppStore.setState({
      objects: [
        object('33720', 'SHP-26XR', false, {
          isShip: true,
          mountedModules: [{
            id: '34099', name: 'Межзвездный сканер', blueprintId: 'bp_scan', mass: '100', mechanics: ['scan'],
          }],
        }),
        object('34099', 'Межзвездный сканер', false, {
          isShip: false, templateName: 'ShipModule', parentEntityId: '33720', parentName: 'SHP-26XR',
          hasSpeed: false, mechanics: ['scan'],
        }),
      ],
      selectedEntityId: '33720',
      radar: null,
      unmountModule: unmount,
      selectEntity: select,
      pending: [],
    });
    await act(async () => { root!.render(<FleetDock />); });
    await act(async () => { await Promise.resolve(); });
    const items = Array.from(container!.querySelectorAll<HTMLElement>('.fleet-item'));
    expect(items).toHaveLength(2);
    expect(items[0].textContent).toContain('МОДУЛИ 1/6');
    const nested = items[0].querySelector<HTMLElement>('.fleet-module-nested');
    expect(nested).not.toBeNull();
    expect(nested!.textContent).toContain('НА БОРТУ · SHP-26XR');
    const button = Array.from(nested!.querySelectorAll<HTMLButtonElement>('button'))
      .find((item) => item.textContent === 'СНЯТЬ')!;
    await act(async () => { button.click(); });
    expect(unmount).toHaveBeenCalledWith('34099');
    expect(select).not.toHaveBeenCalled();
    await act(async () => { useAppStore.setState(before); });
  });

  it('mounts a loose module onto flagship from fleet list', async () => {
    const before = useAppStore.getState();
    const mount = vi.fn().mockResolvedValue(true);
    const select = vi.fn().mockResolvedValue(undefined);
    useAppStore.setState({
      objects: [
        object('33720', 'SHP-26XR', false, { isShip: true }),
        object('34099', 'Межзвездный сканер', false, {
          isShip: false, templateName: 'ShipModule', hasSpeed: false, mechanics: ['scan'],
        }),
      ],
      selectedEntityId: '33720',
      radar: null,
      mountModule: mount,
      selectEntity: select,
      pending: [],
      sessionMe: { playerId: '1001', displayName: 'Пилот', shipEntityId: '33720', keyPrefix: 'izo_' },
    });
    await act(async () => { root!.render(<FleetDock />); });
    await act(async () => { await Promise.resolve(); });
    const button = Array.from(container!.querySelectorAll<HTMLButtonElement>('.fleet-item button'))
      .find((item) => item.textContent?.includes('УСТАНОВИТЬ НА SHP-26XR'))!;
    expect(button).toBeTruthy();
    await act(async () => { button.click(); });
    expect(mount).toHaveBeenCalledWith('33720', '34099');
    expect(select).not.toHaveBeenCalled();
    await act(async () => { useAppStore.setState(before); });
  });
});
