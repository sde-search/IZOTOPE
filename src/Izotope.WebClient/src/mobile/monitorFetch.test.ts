import { beforeEach, describe, expect, it, vi } from 'vitest';
import { ApiError, type MiningStatus, type OwnedObject, type PolarSnapshot } from '../api/types';

const mocks = vi.hoisted(() => ({
  radar: vi.fn(),
  miningStatus: vi.fn(),
}));

vi.mock('../api/endpoints', () => ({
  api: {
    radar: mocks.radar,
    miningStatus: mocks.miningStatus,
  },
}));

import { fetchLiveEntries, mergeLiveEntries } from './monitorFetch';
import { flightSummary, type LiveAssetData } from './monitorModel';

const GLYPH = '⟨✸◈3Σ 1Ψ7Ω Ξ7Π✶ 519※ ΦΠ✦8 ✦7◇Ψ ◇4Ψ4 А✸6⌬ ◇ЖΩ✧ ◆2ЖΨ ✸ΩΦ9 9Ω0◇ ББ◈0 ◈Ω✶Π ◇7ФБ ✸◈✶✧ 95◈✦ ◆◆4⟩';

function makeObject(overrides: Partial<OwnedObject> = {}): OwnedObject {
  return {
    id: '34062',
    name: 'SHP-26XR',
    displayName: 'Разведчик',
    templateName: 'Ship',
    blueprintId: 'bp_lab_n_193784f4',
    glyph: GLYPH,
    isShip: true,
    hasAi: false,
    hasMining: false,
    hasCargo: true,
    hasSpeed: true,
    inTransit: false,
    courseMode: 'idle',
    mechanics: ['cargo', 'speed'],
    ...overrides,
  };
}

function makeRadar(inTransit: boolean, remainingDistance = '4200'): PolarSnapshot {
  return {
    serverUtc: '2026-12-21T10:00:00Z',
    currentTurn: 100,
    tickIntervalSeconds: 1,
    observer: {
      entityId: '34062',
      currentGlyph: GLYPH,
      inTransit,
      isDrifting: false,
      courseMode: inTransit ? 'target' : 'idle',
      targetGlyph: null,
      headingDeg: inTransit ? 90 : null,
      speed: inTransit ? 7 : 0,
      maxSpeed: 7,
      speedUnit: 'ед./ч',
      remainingDistance,
      estimatedArrivalUtc: inTransit ? '2026-12-21T11:00:00Z' : null,
      antenna: { mode: 'receive', online: true, offlineUntilTurn: 0, listening: true, exposed: false },
    },
    passiveRadius: 15000,
    contacts: [],
    waves: [],
    echoes: [],
  };
}

function makeMining(): MiningStatus {
  return { entityId: '34062', channels: [] };
}

beforeEach(() => {
  mocks.radar.mockReset();
  mocks.miningStatus.mockReset();
});

describe('fetchLiveEntries', () => {
  it('requests radar only for inTransit and mining only for hasMining', async () => {
    const idle = makeObject({ inTransit: false, hasMining: false });
    const idleEntries = await fetchLiveEntries([idle]);
    expect(mocks.radar).not.toHaveBeenCalled();
    expect(mocks.miningStatus).not.toHaveBeenCalled();
    expect(idleEntries[0].radarRequested).toBe(false);
    expect(idleEntries[0].miningRequested).toBe(false);
    expect(idleEntries[0].entry).toEqual({});

    const radar = makeRadar(true);
    const mining = makeMining();
    mocks.radar.mockResolvedValue(radar);
    mocks.miningStatus.mockResolvedValue(mining);
    const active = makeObject({ inTransit: true, hasMining: true });
    const activeEntries = await fetchLiveEntries([active]);
    expect(mocks.radar).toHaveBeenCalledWith('34062');
    expect(mocks.miningStatus).toHaveBeenCalledWith('34062');
    expect(activeEntries[0].radarRequested).toBe(true);
    expect(activeEntries[0].miningRequested).toBe(true);
    expect(activeEntries[0].entry.radar).toBe(radar);
    expect(activeEntries[0].entry.mining).toBe(mining);
  });

  it('marks 401 from auxiliary requests as unauthorized and keeps the error text', async () => {
    mocks.radar.mockRejectedValue(new ApiError(401, { error: 'no' }));
    mocks.miningStatus.mockRejectedValue(new ApiError(500, { error: 'boom' }));
    const entries = await fetchLiveEntries([makeObject({ inTransit: true, hasMining: true })]);
    expect(entries[0].unauthorized).toBe(true);
    expect(entries[0].entry.radarError).toContain('401');
    expect(entries[0].entry.miningError).toBe('boom');
    expect(entries[0].entry.radarFetchedAt).toBeUndefined();
  });

  it('stamps radarFetchedAt when radar is fetched', async () => {
    const nowSpy = vi.spyOn(Date, 'now').mockReturnValue(1_700_000_000_000);
    const radar = makeRadar(true);
    mocks.radar.mockResolvedValue(radar);
    const entries = await fetchLiveEntries([makeObject({ inTransit: true })]);
    expect(entries[0].entry.radar).toBe(radar);
    expect(entries[0].entry.radarFetchedAt).toBe(1_700_000_000_000);
    nowSpy.mockRestore();
  });
});

describe('mergeLiveEntries', () => {
  it('drops stale radar and mining after inTransit/hasMining become false', async () => {
    const radar = makeRadar(true);
    const mining = makeMining();
    const prev: Record<string, LiveAssetData> = {
      '34062': { radar, mining, radarError: 'old', miningError: 'old' },
    };
    const arrived = makeObject({ inTransit: false, hasMining: false });
    const entries = await fetchLiveEntries([arrived]);
    const merged = mergeLiveEntries(prev, entries);
    expect(merged['34062'].radar).toBeUndefined();
    expect(merged['34062'].mining).toBeUndefined();
    expect(merged['34062'].radarError).toBeUndefined();
    expect(merged['34062'].miningError).toBeUndefined();

    const flight = flightSummary(arrived, merged['34062'].radar);
    expect(flight.kind).toBe('idle');
    expect(flight.label).toBe('СТОЯНКА');
    expect(flight.etaText).toBeNull();
    expect(flight.speedKnown).toBe(false);
  });

  it('preserves previous data and sets an error when a requested call fails', async () => {
    const radar = makeRadar(true);
    const mining = makeMining();
    const prev: Record<string, LiveAssetData> = {
      '34062': { radar, mining },
    };
    const merged = mergeLiveEntries(prev, [{
      id: '34062',
      radarRequested: true,
      miningRequested: true,
      entry: { radarError: 'Radar недоступен', miningError: 'Добыча недоступна' },
    }]);
    expect(merged['34062'].radar).toBe(radar);
    expect(merged['34062'].mining).toBe(mining);
    expect(merged['34062'].radarError).toBe('Radar недоступен');
    expect(merged['34062'].miningError).toBe('Добыча недоступна');
  });

  it('replaces previous data with fresh responses and clears old errors', async () => {
    const oldRadar = makeRadar(true, '4200');
    const oldMining = makeMining();
    const newRadar = makeRadar(true, '100');
    const newMining: MiningStatus = { entityId: '34062', channels: [] };
    const prev: Record<string, LiveAssetData> = {
      '34062': { radar: oldRadar, mining: oldMining, radarError: 'old', miningError: 'old' },
    };
    const merged = mergeLiveEntries(prev, [{
      id: '34062',
      radarRequested: true,
      miningRequested: true,
      entry: { radar: newRadar, mining: newMining },
    }]);
    expect(merged['34062'].radar).toBe(newRadar);
    expect(merged['34062'].mining).toBe(newMining);
    expect(merged['34062'].radarError).toBeUndefined();
    expect(merged['34062'].miningError).toBeUndefined();
  });

  it('tracks radarFetchedAt for fresh, preserved on error and dropped radar', () => {
    const radar = makeRadar(true);
    const prev: Record<string, LiveAssetData> = {
      '34062': { radar, radarFetchedAt: 1000 },
    };

    const failed = mergeLiveEntries(prev, [{
      id: '34062',
      radarRequested: true,
      miningRequested: false,
      entry: { radarError: 'Radar недоступен' },
    }]);
    expect(failed['34062'].radar).toBe(radar);
    expect(failed['34062'].radarFetchedAt).toBe(1000);

    const freshRadar = makeRadar(true, '100');
    const fresh = mergeLiveEntries(prev, [{
      id: '34062',
      radarRequested: true,
      miningRequested: false,
      entry: { radar: freshRadar, radarFetchedAt: 2000 },
    }]);
    expect(fresh['34062'].radar).toBe(freshRadar);
    expect(fresh['34062'].radarFetchedAt).toBe(2000);

    const dropped = mergeLiveEntries(prev, [{
      id: '34062',
      radarRequested: false,
      miningRequested: false,
      entry: {},
    }]);
    expect(dropped['34062'].radar).toBeUndefined();
    expect(dropped['34062'].radarFetchedAt).toBeUndefined();
  });
});
