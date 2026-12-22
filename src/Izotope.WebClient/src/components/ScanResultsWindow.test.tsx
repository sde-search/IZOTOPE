import { act } from 'react';
import { createRoot } from 'react-dom/client';
import { afterEach, beforeEach, describe, expect, it } from 'vitest';
import { ScanResultsWindow } from './ScanResultsWindow';
import { useAppStore, type ScanSession } from '../store';
import type { PolarSnapshot } from '../api/types';

let root: ReturnType<typeof createRoot> | null = null;
let container: HTMLDivElement | null = null;

function baseSnapshot(overrides: Partial<PolarSnapshot> = {}): PolarSnapshot {
  return {
    serverUtc: '2026-01-01T00:00:00Z',
    currentTurn: 1,
    tickIntervalSeconds: 1,
    passiveRadius: 300,
    observer: {
      entityId: '33720',
      currentGlyph: 'g-self',
      inTransit: false,
      courseMode: 'idle',
      speed: 0,
      maxSpeed: 7,
      speedUnit: 'ед./ч',
      remainingDistance: '0',
      antenna: { mode: 'transmit', online: true, offlineUntilTurn: 0, listening: false, exposed: true },
    },
    scanner: {
      nearPassiveRadius: 300, baseRange360: 1000, maxBeamRange: 36000,
      minSectorDeg: 10, scannerPowerPercent: 100, pulseFuelCost: 100,
      cargoProtium: '100', hasCargo: true, hasTank: true, effectivePulseFuelCost: '100',
    },
    activeScan: { active: false, pendingEchoes: 0 },
    contacts: [],
    waves: [],
    echoes: [],
    ...overrides,
  };
}

function session(results: ScanSession['results'], overrides: Partial<ScanSession> = {}): ScanSession {
  return {
    entityId: '33720',
    waveId: 9,
    angleStart: 0,
    angleEnd: 360,
    maxRadius: 1000,
    cargoProtium: '50',
    fuelSpent: '100',
    results,
    localPending: false,
    ...overrides,
  };
}

const threeResults: ScanSession['results'] = [
  {
    echoId: 1, waveId: 9, entityId: '40041', glyph: 'g-new', signatureClass: 'RockyPlanet',
    discoveryStatus: 'new', charted: true, bearingDeg: 42, distance: 1000,
    detectedAtUtc: '2026-01-01T00:00:01Z', expiresAtUtc: '2026-01-01T00:10:00Z',
  },
  {
    echoId: 2, waveId: 9, entityId: '40042', glyph: 'g-repeat', signatureClass: 'Star',
    discoveryStatus: 'repeat', charted: true, bearingDeg: 142, distance: 2000,
    detectedAtUtc: '2026-01-01T00:00:02Z', expiresAtUtc: '2026-01-01T00:10:00Z',
  },
  {
    echoId: 3, waveId: 9, entityId: '40043', glyph: 'g-transient', signatureClass: 'PlayerShip',
    discoveryStatus: 'transient', charted: false, bearingDeg: 270, distance: 500,
    detectedAtUtc: '2026-01-01T00:00:03Z', expiresAtUtc: '2026-01-01T00:10:00Z',
  },
];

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
  useAppStore.setState({ selectedEntityId: null, radar: null, scanSession: null, activeTarget: null, highlightGlyph: null });
});

describe('ScanResultsWindow', () => {
  it('shows empty state when there is no session or active scan', async () => {
    useAppStore.setState({ selectedEntityId: '33720', radar: baseSnapshot(), scanSession: null });
    await act(async () => root!.render(<ScanResultsWindow />));
    expect(container!.textContent).toContain('Сейчас нет активного сканирования');
  });

  it('shows interstellar mode badge and unscanned star note in results', async () => {
    useAppStore.setState({
      selectedEntityId: '33720',
      radar: baseSnapshot(),
      scanSession: session(
        [{
          echoId: 7, waveId: 12, entityId: '40050', glyph: 'g-star', signatureClass: 'Star',
          discoveryStatus: 'new', charted: true, bearingDeg: 10, distance: 400000,
          detectedAtUtc: '2026-01-01T00:00:05Z', expiresAtUtc: '2026-01-01T00:10:00Z',
        }],
        { kind: 'interstellar_scan', waveId: 12 },
      ),
    });
    await act(async () => root!.render(<ScanResultsWindow />));
    const text = container!.textContent ?? '';
    expect(container!.querySelector('.scan-result-mode.interstellar')?.textContent).toBe('МЕЖЗВЁЗДНЫЙ');
    expect(text).toContain('Звезда · состав не разведан (unscanned)');
    expect(text).toContain('нужен системный скан');
  });

  it('shows completion summary and classified result rows with target opening', async () => {
    useAppStore.setState({
      selectedEntityId: '33720',
      radar: baseSnapshot(),
      scanSession: session(threeResults),
      activeTarget: null,
      highlightGlyph: null,
    });
    await act(async () => root!.render(<ScanResultsWindow />));
    const text = container!.textContent ?? '';
    expect(text).toContain('Сканирование завершено · найдено 3 объектов');
    const badges = Array.from(container!.querySelectorAll('.scan-result-badge')).map((node) => node.textContent);
    expect(badges).toEqual(['НОВЫЙ', 'ПОВТОР', 'ЭХО']);
    expect(container!.querySelectorAll('.scan-result-badge.new')).toHaveLength(1);
    expect(container!.querySelectorAll('.scan-result-badge.repeat')).toHaveLength(1);
    expect(container!.querySelectorAll('.scan-result-badge.transient')).toHaveLength(1);
    expect(text).toContain('пеленг 42°');
    expect(text).toContain('дистанция 1000 ед.');
    expect(text).toContain('00:00:01 UTC');

    const rows = Array.from(container!.querySelectorAll<HTMLElement>('.scan-result-row'));
    expect(rows).toHaveLength(3);
    await act(async () => { rows[0].click(); });
    const state = useAppStore.getState();
    expect(state.activeTarget).toMatchObject({
      kind: 'contact', echoId: 1, entityId: '40041', glyph: 'g-new',
      bearingDeg: 42, distance: 1000, label: 'RockyPlanet', source: 'charted',
    });
    expect(state.highlightGlyph).toBe('g-new');

    await act(async () => { rows[2].click(); });
    expect(useAppStore.getState().activeTarget).toMatchObject({
      kind: 'echo', echoId: 3, entityId: '40043', glyph: 'g-transient', source: 'echo',
    });
  });

  it('shows active scan progress, countdown and pending echoes', async () => {
    const expiresAtUtc = new Date(Date.now() + 9000).toISOString();
    useAppStore.setState({
      selectedEntityId: '33720',
      radar: baseSnapshot({
        activeScan: {
          active: true, waveId: 9, kind: 'scan_pulse', angleStart: 10, angleEnd: 120,
          currentRadius: 250, maxRadius: 1000, expiresAtUtc, pendingEchoes: 2,
        },
      }),
      scanSession: session([], { localPending: true, angleStart: 10, angleEnd: 120 }),
    });
    await act(async () => root!.render(<ScanResultsWindow />));
    const text = container!.textContent ?? '';
    expect(text).toContain('Идёт сканирование');
    expect(text).toContain('радиус 250 / 1000');
    expect(text).toContain('25%');
    expect(text).toContain('ожидает эхо: 2');
    expect(text).toContain('осталось:');
    expect(container!.querySelector('.scan-results-bar-fill')).not.toBeNull();
  });

  it('handles activeScan without waveId and maxRadius without progress bar', async () => {
    useAppStore.setState({
      selectedEntityId: '33720',
      radar: baseSnapshot({
        activeScan: {
          active: true, waveId: undefined, pendingEchoes: 1,
          expiresAtUtc: new Date(Date.now() + 4000).toISOString(),
        },
      }),
      scanSession: session([], {
        waveId: null, maxRadius: null, angleStart: null, angleEnd: null, localPending: false,
        currentRadius: undefined, pendingEchoes: 1,
      }),
    });
    await act(async () => root!.render(<ScanResultsWindow />));
    const text = container!.textContent ?? '';
    expect(text).toContain('Идёт сканирование');
    expect(text).toContain('ожидание эха');
    expect(text).toContain('ожидает эхо: 1');
    expect(text).toContain('осталось:');
    expect(container!.querySelector('.scan-results-bar')).toBeNull();
    expect(text).not.toContain('0 / 0');
    expect(text).not.toContain('радиус');
  });

  it('shows completed status for legacy waveId 0 results after activeScan without waveId ends', async () => {
    useAppStore.setState({
      selectedEntityId: '33720',
      radar: baseSnapshot({ activeScan: { active: false, pendingEchoes: 0 } }),
      scanSession: session([
        {
          echoId: 51, waveId: 0, entityId: '40051', glyph: 'g-legacy', signatureClass: 'Star',
          discoveryStatus: 'repeat', charted: true, bearingDeg: 10, distance: 900,
          detectedAtUtc: '2026-01-01T00:00:05Z', expiresAtUtc: '2026-01-01T00:10:00Z',
        },
      ], { waveId: null, maxRadius: null, localPending: false }),
    });
    await act(async () => root!.render(<ScanResultsWindow />));
    const text = container!.textContent ?? '';
    expect(text).toContain('Сканирование завершено · найдено 1 объектов');
    expect(container!.querySelectorAll('.scan-result-row')).toHaveLength(1);
    expect(container!.querySelector('.scan-result-badge.repeat')?.textContent).toBe('ПОВТОР');
  });
});
