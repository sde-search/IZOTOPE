import { afterEach, beforeEach, describe, expect, it, vi } from 'vitest';
import { useAppStore } from './store';
import { api } from './api/endpoints';
import type { PolarEcho, PolarSnapshot, PolarWave } from './api/types';

function wave(id: number, isOwn: boolean): PolarWave {
  return {
    waveId: id,
    kind: 'scan_pulse',
    isOwn,
    originGlyph: `g-${id}`,
    originBearingDeg: 0,
    originDistance: 0,
    angleStart: 0,
    angleEnd: 360,
    currentRadius: 100,
    maxRadius: 15000,
    speedPerTick: 46,
    waveSpeedUnitsPerSec: 46,
    emittedAtUtc: '2026-01-01T00:00:00Z',
    anchorUtc: '2026-01-01T00:00:00Z',
    expiresAtUtc: '2026-01-01T01:00:00Z',
  };
}

function snapshot(): PolarSnapshot {
  return {
    serverUtc: '2026-01-01T00:00:00Z',
    currentTurn: 1,
    nextTickUtc: '2026-01-01T00:00:01Z',
    tickIntervalSeconds: 1,
    passiveRadius: 15000,
    observer: {
      entityId: '33720',
      currentGlyph: 'g-self',
      inTransit: false,
      courseMode: 'idle',
      speed: 42,
      maxSpeed: 42,
      speedUnit: 'ед./ч',
      remainingDistance: '0',
      antenna: { mode: 'receive', online: true, offlineUntilTurn: 0, listening: true, exposed: false },
    },
    contacts: [],
    waves: [wave(1, true), wave(2, false)],
    echoes: [],
  };
}

describe('store radar/comms SignalR handling', () => {
  beforeEach(() => {
    useAppStore.setState({
      selectedEntityId: '33720',
      radar: snapshot(),
      liveLines: [],
      highlightGlyph: null,
      clock: null,
    });
  });

  it('merges radar.waves.synced own waves and keeps foreign waves', () => {
    useAppStore.getState().handleEnvelope({
      schemaVersion: 1,
      stream: 'entity:33720',
      seq: 5,
      turn: 1,
      serverUtc: '2026-01-01T00:00:00Z',
      type: 'radar.waves.synced',
      payload: { entityId: '33720', waves: [wave(3, true)] },
    });
    const waves = useAppStore.getState().radar?.waves ?? [];
    expect(waves.map((item) => [item.waveId, item.isOwn])).toEqual([
      [3, true],
      [2, false],
    ]);
  });

  it('ignores radar events for another entity', () => {
    useAppStore.getState().handleEnvelope({
      schemaVersion: 1,
      stream: 'entity:34062',
      seq: 6,
      turn: 1,
      serverUtc: '2026-01-01T00:00:00Z',
      type: 'radar.waves.synced',
      payload: { entityId: '34062', waves: [wave(9, true)] },
    });
    const waves = useAppStore.getState().radar?.waves ?? [];
    expect(waves.map((item) => item.waveId)).toEqual([1, 2]);
  });

  it('deduplicates comms delivered to both entity and player streams', () => {
    const payload = {
      entityId: '33720',
      bearingDeg: 45,
      senderGlyph: 'g-sender',
      message: 'test',
      receivedAtUtc: '2026-01-01T00:00:00Z',
      turn: 1,
    };
    const envelope = {
      schemaVersion: 1,
      stream: 'entity:33720',
      seq: 1,
      turn: 1,
      serverUtc: '2026-01-01T00:00:00Z',
      type: 'comms.message.received',
      payload,
    };
    useAppStore.getState().handleEnvelope(envelope);
    useAppStore.getState().handleEnvelope({ ...envelope, stream: 'player:1001', seq: 2 });
    const lines = useAppStore.getState().liveLines;
    expect(lines.filter((line) => line.kind === 'comms')).toHaveLength(1);
    expect(useAppStore.getState().highlightGlyph).toBe('g-sender');
  });

  it('adds radar.wave.emitted to radar waves immediately', () => {
    useAppStore.getState().handleEnvelope({
      schemaVersion: 1,
      stream: 'entity:33720',
      seq: 7,
      turn: 1,
      serverUtc: '2026-01-01T00:00:00Z',
      type: 'radar.wave.emitted',
      payload: {
        waveId: 5,
        kind: 'scan_pulse',
        isOwn: true,
        originGlyph: 'g-self',
        originBearingDeg: 0,
        originDistance: 0,
        angleStart: 350,
        angleEnd: 20,
        currentRadius: 0,
        maxRadius: 24000,
        speedPerTick: 46,
        waveSpeedUnitsPerSec: 46,
        emittedAtUtc: '2026-01-01T00:00:00Z',
        anchorUtc: '2026-01-01T00:00:00Z',
        expiresAtUtc: '2026-01-01T01:00:00Z',
      },
    });
    const waves = useAppStore.getState().radar?.waves ?? [];
    expect(waves.some((item) => item.waveId === 5 && item.angleStart === 350)).toBe(true);
  });

  it('keeps charted echo target on radar despite target entityId not equal to observer', () => {
    useAppStore.getState().handleEnvelope({
      schemaVersion: 1,
      stream: 'entity:33720',
      seq: 8,
      turn: 1,
      serverUtc: '2026-01-01T00:00:00Z',
      type: 'radar.echo.received',
      payload: {
        echoId: 11,
        waveId: 5,
        entityId: '40040',
        charted: true,
        glyph: 'g-planet',
        bearingDeg: 42,
        distance: 5000,
        signalStrength: 1,
        signatureClass: 'RockyPlanet',
        detectedAtUtc: '2026-01-01T00:00:00Z',
        expiresAtUtc: '2026-01-01T00:10:00Z',
      },
    });
    const state = useAppStore.getState();
    expect(state.radar?.contacts.find((c) => c.entityId === '40040')).toMatchObject({
      glyph: 'g-planet', source: 'charted', kind: 'RockyPlanet',
    });
    expect(state.radar?.echoes.some((e) => e.echoId === 11)).toBe(true);
  });
});

describe('scanner module state', () => {
  beforeEach(() => {
    useAppStore.setState({ scannerMode: 'course', scannerSectorWidthDeg: 45, scannerAimDeg: 0 });
  });

  it('stores scanner interaction mode, width bounds and normalized aim', () => {
    const state = useAppStore.getState();
    state.setScannerMode('sector');
    state.setScannerSectorWidth(1000);
    state.setScannerAimDeg(-30);
    expect(useAppStore.getState().scannerMode).toBe('sector');
    expect(useAppStore.getState().scannerSectorWidthDeg).toBe(360);
    expect(useAppStore.getState().scannerAimDeg).toBe(330);
    useAppStore.getState().setScannerSectorWidth(-5);
    expect(useAppStore.getState().scannerSectorWidthDeg).toBe(1);
  });
});

describe('echo fixation alerts and unread ether', () => {
  beforeEach(() => {
    useAppStore.setState({
      selectedEntityId: '33720',
      radar: snapshot(),
      liveLines: [],
      echoAlerts: [],
      unreadEther: 0,
      activeTarget: null,
      windows: { ...useAppStore.getState().windows, ether: { ...useAppStore.getState().windows.ether, open: false } },
    });
  });

  const echoEnvelope = {
    schemaVersion: 1 as const,
    stream: 'entity:33720',
    seq: 1,
    turn: 1,
    serverUtc: '2026-01-01T00:00:00Z',
    type: 'radar.echo.received',
    payload: {
      echoId: 77,
      waveId: 5,
      entityId: '40040',
      charted: true,
      glyph: 'g-planet-40',
      bearingDeg: 42,
      distance: 1000,
      signalStrength: 1,
      signatureClass: 'RockyPlanet',
      detectedAtUtc: '2026-01-01T00:00:00Z',
      expiresAtUtc: '2026-01-01T00:10:00Z',
    },
  };

  it('adds charted contact, echo, toast alert and unread ether marker', () => {
    useAppStore.getState().handleEnvelope(echoEnvelope);
    const state = useAppStore.getState();
    expect(state.radar?.contacts.some((c) => c.entityId === '40040' && c.source === 'charted')).toBe(true);
    expect(state.radar?.echoes.some((e) => e.echoId === 77)).toBe(true);
    expect(state.echoAlerts).toHaveLength(1);
    expect(state.echoAlerts[0]).toMatchObject({
      echoId: 77, entityId: '40040', kindLabel: 'ПЛАНЕТА', charted: true, bearingDeg: 42,
    });
    expect(state.unreadEther).toBe(1);
  });

  it('clears unread ether when opening ether module and opens target card', () => {
    useAppStore.getState().handleEnvelope(echoEnvelope);
    expect(useAppStore.getState().unreadEther).toBe(1);

    useAppStore.getState().openModule('ether');
    expect(useAppStore.getState().unreadEther).toBe(0);

    useAppStore.getState().openRadarTarget({
      kind: 'contact', entityId: '40040', glyph: 'g-planet-40',
      bearingDeg: 42, distance: 1000, label: 'RockyPlanet', source: 'charted',
    });
    expect(useAppStore.getState().activeTarget?.glyph).toBe('g-planet-40');
    expect(useAppStore.getState().highlightGlyph).toBe('g-planet-40');

    expect(useAppStore.getState().highlightGlyph).toBe('g-planet-40');
    useAppStore.getState().closeActiveTarget();
    expect(useAppStore.getState().activeTarget).toBeNull();
    expect(useAppStore.getState().highlightGlyph).toBeNull();

    useAppStore.getState().dismissEchoAlert(useAppStore.getState().echoAlerts[0].id);
    expect(useAppStore.getState().echoAlerts).toHaveLength(0);
  });
});

function echoPayload(overrides: Partial<PolarEcho> & { echoId: number; waveId: number }): Record<string, unknown> {
  return {
    entityId: overrides.entityId ?? `e-${overrides.echoId}`,
    charted: false,
    glyph: `g-${overrides.echoId}`,
    bearingDeg: 42,
    distance: 1000,
    signalStrength: 1,
    signatureClass: 'RockyPlanet',
    discoveryStatus: 'transient',
    detectedAtUtc: '2026-01-01T00:00:00Z',
    expiresAtUtc: '2026-01-01T00:10:00Z',
    ...overrides,
  };
}

describe('scan sessions and results in store', () => {
  afterEach(() => {
    vi.restoreAllMocks();
  });

  it('sendPulse returns waveId, opens scanResults window and creates scan session', async () => {
    const pulseSpy = vi.spyOn(api, 'pulse').mockResolvedValue({
      waveId: 9, kind: 'scan_pulse', maxRadius: 1000, speed: 300,
      cargoProtium: '50', fuelSpent: '100', fuelSource: 'cargo',
    });
    const activeSnapshot: PolarSnapshot = {
      ...snapshot(),
      activeScan: {
        active: true, waveId: 9, kind: 'scan_pulse', angleStart: 30, angleEnd: 60,
        currentRadius: 0, maxRadius: 1000, pendingEchoes: 0, expiresAtUtc: '2026-01-01T00:10:00Z',
      },
      echoes: [],
    };
    const radarSpy = vi.spyOn(api, 'radar').mockResolvedValue(activeSnapshot);
    const fuelSpy = vi.spyOn(api, 'fuel').mockRejectedValue(new Error('skip'));
    const cargoSpy = vi.spyOn(api, 'cargo').mockRejectedValue(new Error('skip'));
    const windowsBefore = useAppStore.getState().windows;
    useAppStore.setState({
      selectedEntityId: '33720',
      radar: snapshot(),
      scanSession: null,
      pending: [],
      windows: { ...windowsBefore, scanResults: { ...windowsBefore.scanResults, open: false } },
    });

    const result = await useAppStore.getState().sendPulse(30, 60);
    expect(result?.waveId).toBe(9);
    expect(result?.cargoProtium).toBe('50');
    expect(pulseSpy).toHaveBeenCalledWith('33720', 30, 60, expect.any(String), 'system');
    expect(useAppStore.getState().windows.scanResults.open).toBe(true);
    expect(useAppStore.getState().scanSession).toMatchObject({
      entityId: '33720', waveId: 9, angleStart: 30, angleEnd: 60,
      maxRadius: 1000, cargoProtium: '50', fuelSpent: '100', results: [],
    });
    await Promise.resolve();
    await Promise.resolve();
    expect(radarSpy).toHaveBeenCalledWith('33720', 'system');
    expect(fuelSpy).toHaveBeenCalledWith('33720');
    expect(cargoSpy).toHaveBeenCalledWith('33720');
    useAppStore.setState({ windows: windowsBefore, pending: [], scanSession: null });
  });

  it('adds echo results of all statuses for matching waveId and deduplicates by echoId and entityId', () => {
    const radarSpy = vi.spyOn(api, 'radar').mockRejectedValue(new Error('skip'));
    useAppStore.setState({
      selectedEntityId: '33720',
      radar: snapshot(),
      scanSession: {
        entityId: '33720', waveId: 5, angleStart: 0, angleEnd: 360, maxRadius: 15000,
        cargoProtium: '50', fuelSpent: '100', results: [], localPending: false,
      },
    });
    const envelope = (echoId: number, waveId: number, overrides: Partial<PolarEcho>) => ({
      schemaVersion: 1 as const,
      stream: 'entity:33720',
      seq: echoId,
      turn: 1,
      serverUtc: '2026-01-01T00:00:00Z',
      type: 'radar.echo.received',
      payload: echoPayload({ echoId, waveId, ...overrides }),
    });

    useAppStore.getState().handleEnvelope(envelope(1, 5, {
      entityId: '40041', glyph: 'g-new', discoveryStatus: 'new', charted: true, signatureClass: 'RockyPlanet',
    }));
    useAppStore.getState().handleEnvelope(envelope(2, 5, {
      entityId: '40042', glyph: 'g-rep', discoveryStatus: 'repeat', charted: false, signatureClass: 'Star',
    }));
    useAppStore.getState().handleEnvelope(envelope(3, 5, {
      entityId: '40043', glyph: 'g-tr', discoveryStatus: 'transient', charted: false, signatureClass: 'PlayerShip',
    }));
    useAppStore.getState().handleEnvelope(envelope(4, 99, { entityId: '40044', discoveryStatus: 'new' }));

    let results = useAppStore.getState().scanSession!.results;
    expect(results).toHaveLength(3);
    expect(results.map((item) => item.discoveryStatus)).toEqual(['new', 'repeat', 'transient']);
    expect(results.map((item) => item.entityId)).toEqual(['40041', '40042', '40043']);

    // duplicate echoId updates the row instead of appending
    useAppStore.getState().handleEnvelope(envelope(2, 5, {
      entityId: '40042', glyph: 'g-rep-2', discoveryStatus: 'repeat', charted: false, bearingDeg: 77,
    }));
    results = useAppStore.getState().scanSession!.results;
    expect(results).toHaveLength(3);
    expect(results.find((item) => item.echoId === 2)).toMatchObject({ glyph: 'g-rep-2', bearingDeg: 77 });

    // same entityId with a new echo replaces the row for that object
    useAppStore.getState().handleEnvelope(envelope(5, 5, {
      entityId: '40041', glyph: 'g-new-2', discoveryStatus: 'repeat', charted: true,
    }));
    results = useAppStore.getState().scanSession!.results;
    expect(results).toHaveLength(3);
    expect(results.some((item) => item.echoId === 1)).toBe(false);
    expect(results.some((item) => item.echoId === 5 && item.entityId === '40041')).toBe(true);
    expect(radarSpy).toHaveBeenCalled();
  });

  it('refreshRadar adopts activeScan wave and snapshot echoes with dedup', async () => {
    const activeSnapshot: PolarSnapshot = {
      ...snapshot(),
      activeScan: {
        active: true, waveId: 9, kind: 'scan_pulse', angleStart: 10, angleEnd: 120,
        currentRadius: 500, maxRadius: 2000, pendingEchoes: 1, expiresAtUtc: '2026-01-01T00:20:00Z',
      },
      echoes: [
        echoPayload({ echoId: 11, waveId: 9, entityId: '40040', glyph: 'g-11', discoveryStatus: 'new', charted: true }) as unknown as PolarEcho,
        echoPayload({ echoId: 12, waveId: 9, entityId: '40041', glyph: 'g-12', discoveryStatus: 'repeat' }) as unknown as PolarEcho,
        echoPayload({ echoId: 13, waveId: 7, entityId: '40042', glyph: 'g-13', discoveryStatus: 'new' }) as unknown as PolarEcho,
      ],
    };
    const radarSpy = vi.spyOn(api, 'radar').mockResolvedValue(activeSnapshot);
    useAppStore.setState({ selectedEntityId: '33720', radar: snapshot(), scanSession: null });

    await useAppStore.getState().refreshRadar();
    let state = useAppStore.getState();
    expect(state.radar?.activeScan?.waveId).toBe(9);
    expect(state.scanSession).toMatchObject({
      entityId: '33720', waveId: 9, angleStart: 10, angleEnd: 120, maxRadius: 2000, localPending: false,
    });
    expect(state.scanSession?.results.map((item) => item.echoId)).toEqual([11, 12]);

    await useAppStore.getState().refreshRadar();
    state = useAppStore.getState();
    expect(state.scanSession?.results.map((item) => item.echoId)).toEqual([11, 12]);
    expect(radarSpy).toHaveBeenCalledTimes(2);
  });

  it('selectEntity clears previous scan session and results', async () => {
    vi.spyOn(api, 'radar').mockResolvedValue({ ...snapshot(), activeScan: { active: false, pendingEchoes: 0 } });
    vi.spyOn(api, 'fuel').mockRejectedValue(new Error('skip'));
    vi.spyOn(api, 'cargo').mockRejectedValue(new Error('skip'));
    vi.spyOn(api, 'antenna').mockRejectedValue(new Error('skip'));
    vi.spyOn(api, 'entity').mockRejectedValue(new Error('skip'));
    useAppStore.setState({
      selectedEntityId: '33720',
      radar: snapshot(),
      scanSession: {
        entityId: '33720', waveId: 5, angleStart: 0, angleEnd: 360, maxRadius: 15000,
        cargoProtium: '50', fuelSpent: '100',
        results: [{
          echoId: 1, waveId: 5, entityId: '40041', glyph: 'g-1', signatureClass: 'RockyPlanet',
          discoveryStatus: 'new', charted: true, bearingDeg: 42, distance: 1000,
          detectedAtUtc: '2026-01-01T00:00:00Z', expiresAtUtc: '2026-01-01T00:10:00Z',
        }],
        localPending: false,
      },
    });

    await useAppStore.getState().selectEntity('34000');
    expect(useAppStore.getState().selectedEntityId).toBe('34000');
    expect(useAppStore.getState().scanSession).toBeNull();
  });
});


describe('ЭФИР: служебные тики механик не попадают в liveLines', () => {
  const mechanicEnvelope = (seq: number, key: string, status: string) => ({
    schemaVersion: 1 as const,
    stream: 'entity:33720',
    seq,
    turn: 1,
    serverUtc: '2026-01-01T00:00:00Z',
    type: 'entity.mechanic.updated',
    payload: {
      entityId: '33720',
      mechanicKey: key,
      turn: 1,
      appliedEffects: 1,
      status,
    },
  });

  beforeEach(() => {
    useAppStore.setState({
      selectedEntityId: '33720',
      radar: snapshot(),
      liveLines: [],
      mechanicVersion: 0,
      events: [],
    });
  });

  it('updates mechanicVersion for tick series of craft/mining/construction/disintegration/ai but adds 0 live lines', () => {
    const keys = ['craft.t3', 'mining.t1', 'construction', 'disintegration', 'ai'];
    const before = useAppStore.getState().mechanicVersion;
    let seq = 1;
    for (const key of keys) {
      useAppStore.getState().handleEnvelope(mechanicEnvelope(seq++, key, 'tick'));
      useAppStore.getState().handleEnvelope(mechanicEnvelope(seq++, key, 'tick'));
    }
    const state = useAppStore.getState();
    expect(state.mechanicVersion).toBe(before + keys.length * 2);
    expect(state.liveLines).toHaveLength(0);
  });

  it('keeps useful non-tick mechanic, chat and scanner events in liveLines', () => {
    useAppStore.getState().handleEnvelope(mechanicEnvelope(1, 'craft.t3', 'complete'));
    useAppStore.getState().handleEnvelope(mechanicEnvelope(2, 'construction', 'error'));
    useAppStore.getState().handleEnvelope({
      schemaVersion: 1, stream: 'entity:33720', seq: 3, turn: 1,
      serverUtc: '2026-01-01T00:00:00Z', type: 'comms.message.received',
      payload: { entityId: '33720', bearingDeg: 90, senderGlyph: 'g-s', message: 'Привет', receivedAtUtc: '2026-01-01T00:00:00Z', turn: 1 },
    });
    useAppStore.getState().handleEnvelope({
      schemaVersion: 1, stream: 'entity:33720', seq: 4, turn: 1,
      serverUtc: '2026-01-01T00:00:00Z', type: 'radar.alert.received',
      payload: { originGlyph: 'g-scan', bearingDeg: 45 },
    });
    const lines = useAppStore.getState().liveLines;
    expect(lines.some((line) => line.message.includes('Механика craft.t3: complete'))).toBe(true);
    expect(lines.some((line) => line.message.includes('Механика construction: error'))).toBe(true);
    expect(lines.some((line) => line.kind === 'comms' && line.message.includes('Привет'))).toBe(true);
    expect(lines.some((line) => line.kind === 'alert' && line.message.includes('45'))).toBe(true);
    expect(lines.some((line) => /tick/i.test(line.message))).toBe(false);
  });

  it('does not spam liveLines on 1 Hz nav.updated ticks while in transit', () => {
    useAppStore.setState({
      selectedEntityId: '33720',
      radar: {
        ...snapshot(),
        observer: { ...snapshot().observer, inTransit: true, courseMode: 'target', speed: 7 },
      },
      liveLines: [],
    });
    const spy = vi.spyOn(api, 'radar').mockRejectedValue(new Error('skip'));
    for (let i = 0; i < 5; i++) {
      useAppStore.getState().handleEnvelope({
        schemaVersion: 1, stream: 'entity:33720', seq: i + 1, turn: i + 1,
        serverUtc: '2026-01-01T00:00:00Z', type: 'entity.nav.updated',
        payload: { entityId: '33720', inTransit: true, courseMode: 'target' },
      });
    }
    expect(useAppStore.getState().liveLines).toHaveLength(0);
    // Прибытие (inTransit true → false) даёт одну полезную строку.
    useAppStore.getState().handleEnvelope({
      schemaVersion: 1, stream: 'entity:33720', seq: 9, turn: 9,
      serverUtc: '2026-01-01T00:00:00Z', type: 'entity.nav.updated',
      payload: { entityId: '33720', inTransit: false, courseMode: 'idle' },
    });
    expect(useAppStore.getState().liveLines).toHaveLength(1);
    spy.mockRestore();
  });
});

describe('RT-18: орбиты и сопровождение цели', () => {
  it('world.orbits.updated тихо обновляет радар и атлас без строк в liveLines', async () => {
    const radarSpy = vi.spyOn(api, 'radar').mockResolvedValue(snapshot());
    const discoveriesSpy = vi.spyOn(api, 'discoveries').mockResolvedValue({ discoveries: [] });
    const windows = useAppStore.getState().windows;
    useAppStore.setState({
      selectedEntityId: '33720',
      radar: snapshot(),
      liveLines: [],
      windows: { ...windows, atlas: { ...windows.atlas, open: true } },
    });

    useAppStore.getState().handleEnvelope({
      schemaVersion: 1,
      stream: 'world:clock',
      seq: 1,
      turn: 1,
      serverUtc: '2026-01-01T00:00:00Z',
      type: 'world.orbits.updated',
      payload: { simSeconds: 120, movedCount: 3 },
    });

    await vi.waitFor(() => {
      expect(radarSpy).toHaveBeenCalled();
      expect(discoveriesSpy).toHaveBeenCalled();
    });
    expect(useAppStore.getState().liveLines).toHaveLength(0);
    radarSpy.mockRestore();
    discoveriesSpy.mockRestore();
  });

  it('setCourse пробрасывает targetEntityId в api.course', async () => {
    const courseSpy = vi.spyOn(api, 'course').mockResolvedValue({
      message: 'Курс проложен', glyph: 'g-target', speed: 7, targetEntityId: '40001',
    });
    const radarSpy = vi.spyOn(api, 'radar').mockResolvedValue(snapshot());
    const fuelSpy = vi.spyOn(api, 'fuel').mockRejectedValue(new Error('skip'));
    useAppStore.setState({ selectedEntityId: '33720', pending: [], radar: snapshot() });

    await useAppStore.getState().setCourse('g-target', undefined, '40001');

    expect(courseSpy).toHaveBeenCalledWith('33720', 'g-target', expect.any(String), '40001');
    courseSpy.mockRestore();
    radarSpy.mockRestore();
    fuelSpy.mockRestore();
  });
});
