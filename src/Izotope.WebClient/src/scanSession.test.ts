import { afterEach, describe, expect, it, vi } from 'vitest';
import { api } from './api/endpoints';
import type { PolarEcho, PolarSnapshot, PulseResponse } from './api/types';
import { useAppStore, type ScanSession } from './store';

const baseState = useAppStore.getState();

afterEach(() => {
  vi.restoreAllMocks();
  useAppStore.setState(baseState);
});

function makeSnapshot(overrides: Partial<PolarSnapshot> = {}): PolarSnapshot {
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
      cargoProtium: '1000', hasCargo: true, hasTank: true, effectivePulseFuelCost: '100',
    },
    activeScan: { active: false, pendingEchoes: 0 },
    contacts: [],
    waves: [],
    echoes: [],
    ...overrides,
  };
}

function makeEcho(overrides: Partial<PolarEcho> & { echoId: number; waveId: number }): PolarEcho {
  return {
    entityId: `e-${overrides.echoId}`,
    charted: false,
    glyph: `g-${overrides.echoId}`,
    bearingDeg: 42,
    distance: 1000,
    signalStrength: 1,
    signatureClass: 'RockyPlanet',
    discoveryStatus: 'new',
    detectedAtUtc: '2026-01-01T00:00:00Z',
    expiresAtUtc: '2026-01-01T00:10:00Z',
    ...overrides,
  };
}

function echoEnvelope(echo: PolarEcho) {
  return {
    schemaVersion: 1 as const,
    stream: 'entity:33720',
    seq: echo.echoId,
    turn: 1,
    serverUtc: '2026-01-01T00:00:00Z',
    type: 'radar.echo.received',
    payload: echo as unknown as Record<string, unknown>,
  };
}

function deferred<T>() {
  let resolve!: (value: T) => void;
  let reject!: (reason?: unknown) => void;
  const promise = new Promise<T>((res, rej) => {
    resolve = res;
    reject = rej;
  });
  return { promise, resolve, reject };
}

async function flush() {
  await Promise.resolve();
  await Promise.resolve();
  await Promise.resolve();
}

function makeSession(overrides: Partial<ScanSession> = {}): ScanSession {
  return {
    entityId: '33720',
    waveId: 5,
    angleStart: 0,
    angleEnd: 360,
    maxRadius: 15000,
    cargoProtium: '50',
    fuelSpent: '100',
    results: [],
    localPending: false,
    ...overrides,
  };
}

describe('scan session activeScan without waveId', () => {
  it('refreshRadar adopts activeScan without waveId and matches legacy echoes with waveId 0', async () => {
    vi.spyOn(api, 'radar').mockResolvedValue(makeSnapshot({
      activeScan: { active: true, waveId: undefined, pendingEchoes: 1, expiresAtUtc: '2026-01-01T00:10:00Z' },
      echoes: [
        makeEcho({ echoId: 21, waveId: 0, entityId: '40021', discoveryStatus: 'new' }),
        makeEcho({ echoId: 22, waveId: 5, entityId: '40022', discoveryStatus: 'new' }),
      ],
    }));
    useAppStore.setState({ selectedEntityId: '33720', radar: null, scanSession: null });

    await useAppStore.getState().refreshRadar();
    const session = useAppStore.getState().scanSession;
    expect(session).toMatchObject({ entityId: '33720', waveId: null, localPending: false, pendingEchoes: 1 });
    expect(session?.results.map((item) => item.echoId)).toEqual([21]);
    expect(session?.results[0]).toMatchObject({ waveId: 0, entityId: '40021', discoveryStatus: 'new' });
  });

  it('radar.echo.received creates session from activeScan without waveId for echo waveId 0', () => {
    vi.spyOn(api, 'radar').mockRejectedValue(new Error('skip'));
    useAppStore.setState({
      selectedEntityId: '33720',
      radar: makeSnapshot({ activeScan: { active: true, waveId: undefined, pendingEchoes: 1 } }),
      scanSession: null,
    });

    useAppStore.getState().handleEnvelope(echoEnvelope(makeEcho({ echoId: 23, waveId: 0, entityId: '40023' })));
    let state = useAppStore.getState();
    expect(state.scanSession).toMatchObject({ entityId: '33720', waveId: null });
    expect(state.scanSession?.results.map((item) => item.echoId)).toEqual([23]);

    useAppStore.getState().handleEnvelope(echoEnvelope(makeEcho({ echoId: 24, waveId: 4, entityId: '40024' })));
    state = useAppStore.getState();
    expect(state.scanSession?.results.map((item) => item.echoId)).toEqual([23]);
  });
});

describe('refreshRadar generations and localPending', () => {
  it('ignores stale refreshRadar response and keeps localPending until activeScan confirms', async () => {
    const staleDeferred = deferred<PolarSnapshot>();
    const freshDeferred = deferred<PolarSnapshot>();
    vi.spyOn(api, 'radar')
      .mockImplementationOnce(() => staleDeferred.promise)
      .mockImplementationOnce(() => freshDeferred.promise);
    vi.spyOn(api, 'pulse').mockResolvedValue({
      waveId: 9, kind: 'scan_pulse', maxRadius: 1000, speed: 300,
      cargoProtium: '50', fuelSpent: '100', fuelSource: 'cargo',
    });
    vi.spyOn(api, 'fuel').mockRejectedValue(new Error('skip'));
    vi.spyOn(api, 'cargo').mockRejectedValue(new Error('skip'));
    useAppStore.setState({
      selectedEntityId: '33720',
      radar: makeSnapshot(),
      scanSession: null,
      pending: [],
    });

    const stale = useAppStore.getState().refreshRadar();
    const result = await useAppStore.getState().sendPulse(30, 60);
    expect(result?.waveId).toBe(9);
    expect(useAppStore.getState().scanSession).toMatchObject({ entityId: '33720', waveId: 9, localPending: true });

    staleDeferred.resolve(makeSnapshot({ activeScan: { active: false, pendingEchoes: 0 }, echoes: [] }));
    await flush();
    await stale;
    expect(useAppStore.getState().scanSession).toMatchObject({ waveId: 9, localPending: true });

    freshDeferred.resolve(makeSnapshot({
      activeScan: {
        active: true, waveId: 9, currentRadius: 10, maxRadius: 1000,
        pendingEchoes: 0, expiresAtUtc: '2026-01-01T00:10:00Z',
      },
      echoes: [],
    }));
    await flush();
    expect(useAppStore.getState().scanSession).toMatchObject({
      waveId: 9, localPending: false, currentRadius: 10, maxRadius: 1000,
    });
  });

  it('clears localPending only after grace timeout when wave is not confirmed', async () => {
    vi.spyOn(api, 'radar').mockResolvedValue(makeSnapshot({
      activeScan: { active: false, pendingEchoes: 0 }, echoes: [],
    }));
    useAppStore.setState({
      selectedEntityId: '33720',
      scanSession: makeSession({ waveId: 9, localPending: true, localPendingAt: Date.now() }),
    });
    await useAppStore.getState().refreshRadar();
    expect(useAppStore.getState().scanSession?.localPending).toBe(true);

    useAppStore.setState({
      scanSession: makeSession({ waveId: 9, localPending: true, localPendingAt: Date.now() - 4000 }),
    });
    await useAppStore.getState().refreshRadar();
    expect(useAppStore.getState().scanSession?.localPending).toBe(false);
  });
});

describe('sendPulse entity switch and snapshot recovery', () => {
  it('does not create session or open results if selected entity changed while pulse was in flight', async () => {
    const pulseDeferred = deferred<PulseResponse>();
    const pulseSpy = vi.spyOn(api, 'pulse').mockReturnValue(pulseDeferred.promise);
    const radarSpy = vi.spyOn(api, 'radar').mockRejectedValue(new Error('skip'));
    const fuelSpy = vi.spyOn(api, 'fuel').mockRejectedValue(new Error('skip'));
    const cargoSpy = vi.spyOn(api, 'cargo').mockRejectedValue(new Error('skip'));
    useAppStore.setState({
      selectedEntityId: '33720',
      radar: makeSnapshot(),
      scanSession: null,
      pending: [],
    });

    const promise = useAppStore.getState().sendPulse(0, 360);
    expect(pulseSpy).toHaveBeenCalledWith('33720', 0, 360, expect.any(String), 'system');
    useAppStore.setState({ selectedEntityId: '34000' });
    pulseDeferred.resolve({
      waveId: 10, kind: 'scan_pulse', maxRadius: 500, speed: 300,
      cargoProtium: '0', fuelSpent: '100', fuelSource: 'cargo',
    });
    const result = await promise;
    expect(result?.waveId).toBe(10);
    expect(useAppStore.getState().scanSession).toBeNull();
    expect(useAppStore.getState().windows.scanResults.open).toBe(false);
    expect(radarSpy).not.toHaveBeenCalled();
    expect(fuelSpy).not.toHaveBeenCalled();
    expect(cargoSpy).not.toHaveBeenCalled();
  });

  it('selectEntity clears old session and adopts activeScan of the new ship', async () => {
    vi.spyOn(api, 'radar').mockResolvedValue(makeSnapshot({
      activeScan: {
        active: true, waveId: 12, angleStart: 5, angleEnd: 90,
        currentRadius: 20, maxRadius: 800, pendingEchoes: 0,
      },
      echoes: [makeEcho({ echoId: 41, waveId: 12, entityId: '40061', glyph: 'g-61' })],
    }));
    vi.spyOn(api, 'fuel').mockRejectedValue(new Error('skip'));
    vi.spyOn(api, 'cargo').mockRejectedValue(new Error('skip'));
    vi.spyOn(api, 'antenna').mockRejectedValue(new Error('skip'));
    vi.spyOn(api, 'entity').mockRejectedValue(new Error('skip'));
    useAppStore.setState({
      selectedEntityId: '33720',
      radar: makeSnapshot(),
      scanSession: makeSession({ results: [{
        echoId: 1, waveId: 5, glyph: 'g-old', signatureClass: 'Star', discoveryStatus: 'new',
        charted: false, bearingDeg: 0, distance: 10, detectedAtUtc: '2026-01-01T00:00:00Z',
      }] }),
    });

    await useAppStore.getState().selectEntity('34000');
    const state = useAppStore.getState();
    expect(state.selectedEntityId).toBe('34000');
    expect(state.scanSession).toMatchObject({
      entityId: '34000', waveId: 12, angleStart: 5, angleEnd: 90, maxRadius: 800,
    });
    expect(state.scanSession?.results.map((item) => item.echoId)).toEqual([41]);
  });

  it('refreshRadar recovers session from snapshot echoes without activeScan', async () => {
    vi.spyOn(api, 'radar').mockResolvedValue(makeSnapshot({
      activeScan: { active: false, pendingEchoes: 0 },
      echoes: [
        makeEcho({ echoId: 31, waveId: 7, entityId: '40071' }),
        makeEcho({ echoId: 32, waveId: 5, entityId: '40072' }),
        makeEcho({ echoId: 33, waveId: 7, entityId: '40073' }),
      ],
    }));
    useAppStore.setState({
      selectedEntityId: '33720',
      scanSession: makeSession({ entityId: '999', waveId: 1 }),
    });

    await useAppStore.getState().refreshRadar();
    const session = useAppStore.getState().scanSession;
    expect(session).toMatchObject({ entityId: '33720', waveId: 7, localPending: false });
    expect(session?.results.map((item) => item.echoId)).toEqual([31, 33]);
  });
});
