import { beforeEach, describe, expect, it } from 'vitest';
import { useAppStore } from './store';
import type { PolarSnapshot, PolarWave } from './api/types';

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
