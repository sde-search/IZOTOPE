import { describe, expect, it } from 'vitest';
import type { PolarWave } from '../api/types';
import { mergeSyncedWaves } from './radarSync';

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

describe('mergeSyncedWaves', () => {
  it('replaces own waves with synced list and preserves foreign waves', () => {
    const current = [wave(1, true), wave(2, false), wave(3, true), wave(4, false)];
    const synced = [wave(3, true), wave(5, true)];
    const merged = mergeSyncedWaves(current, synced);
    expect(merged.map((item) => [item.waveId, item.isOwn])).toEqual([
      [3, true],
      [5, true],
      [2, false],
      [4, false],
    ]);
  });

  it('removes expired own waves when synced list is empty', () => {
    const current = [wave(1, true), wave(2, false)];
    expect(mergeSyncedWaves(current, []).map((item) => item.waveId)).toEqual([2]);
  });
});
