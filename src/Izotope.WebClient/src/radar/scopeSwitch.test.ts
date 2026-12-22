import { describe, expect, it } from 'vitest';
import type { PolarScanner, PolarSnapshot } from '../api/types';
import { useAppStore } from '../store';
import { computeSceneViewRange, sceneSnapshotDistances } from './radarMath';
import { computeTacticalZoom } from './panMath';
import {
  MAX_CONTACT_MARKER_SCALE,
  contactMarkerScale,
} from './rendering/contactMarkers';

const scanner: PolarScanner = {
  nearPassiveRadius: 300,
  baseRange360: 1000,
  maxBeamRange: 36000,
  minSectorDeg: 10,
  scannerPowerPercent: 100,
  pulseFuelCost: 100,
  interstellar: {
    available: true, reason: null, requiresIdle: true,
    baseRange360: 400000, maxBeamRange: 2500000,
    waveSpeedUnitsPerSec: 30000, pulseSubstanceId: 101,
    pulseCost: '200', pulseCostMultiplier: 2,
    availableProtium: '2000', resourceSource: 'cargo',
  },
};

function snapshot(scope: 'system' | 'galaxy'): PolarSnapshot {
  return {
    serverUtc: '2026-01-01T00:00:00Z', currentTurn: 1, tickIntervalSeconds: 1,
    passiveRadius: 300,
    observer: {
      entityId: '33720', currentGlyph: 'g-self', inTransit: false, courseMode: 'idle',
      speed: 0, maxSpeed: 7, speedUnit: 'ед./ч', remainingDistance: '0',
      antenna: { mode: 'receive', online: true, offlineUntilTurn: 0, listening: true, exposed: false },
    },
    scanner,
    contacts: scope === 'system'
      ? [{ entityId: 'p1', glyph: 'g-planet', bearingDeg: 45, distance: 1500, explored: true, kind: 'Planet' }]
      : [{ entityId: 's1', glyph: 'g-star', bearingDeg: 200, distance: 900000, explored: true, kind: 'Star' }],
    waves: [],
    echoes: [],
  };
}

function sceneViewRange(snap: PolarSnapshot, scope: 'system' | 'galaxy', band: 'system' | 'interstellar'): number {
  const distances = sceneSnapshotDistances(snap, Date.parse(snap.serverUtc));
  return computeSceneViewRange({
    scanner,
    scope,
    scannerBand: band,
    widthDeg: 45,
    maxDistance: distances.maxDistance,
    maxWaveRadius: distances.maxWaveRadius,
    hasInterstellarWave: distances.hasInterstellarWave,
  });
}

describe('СИСТЕМА ↔ ГАЛАКТИКА marker scale cycle', () => {
  it('returns camera and marker radii to identical bounded system sizes after system → galaxy → system', () => {
    const width = 682;
    const height = 386;
    const minDim = Math.min(width, height);
    useAppStore.setState({
      selectedEntityId: null,
      mapScope: 'system',
      scannerBand: 'system',
      mapZoom: 1,
      mapPan: { x: 0, y: 0 },
    });

    const systemSnap = snapshot('system');
    const galaxySnap = snapshot('galaxy');
    const systemRangeBefore = sceneViewRange(systemSnap, 'system', 'system');
    const scaleBefore = minDim * 0.44 / systemRangeBefore;
    const markerScaleBefore = contactMarkerScale(useAppStore.getState().mapZoom);

    // СИСТЕМА → ГАЛАКТИКА (пользователь может приблизить/сдвинуть галактику).
    useAppStore.getState().setMapScope('galaxy');
    expect(useAppStore.getState().mapScope).toBe('galaxy');
    expect(useAppStore.getState().mapZoom).toBe(1);
    expect(useAppStore.getState().mapPan).toEqual({ x: 0, y: 0 });
    useAppStore.getState().setMapZoom(64);
    useAppStore.getState().setMapPan({ x: 340, y: -120 });
    const galaxyRange = sceneViewRange(galaxySnap, 'galaxy', 'system');
    expect(galaxyRange).toBeGreaterThan(systemRangeBefore);

    // ГАЛАКТИКА → СИСТЕМА.
    useAppStore.getState().setMapScope('system');
    const stateAfter = useAppStore.getState();
    expect(stateAfter.mapScope).toBe('system');
    expect(stateAfter.mapZoom).toBe(1);
    expect(stateAfter.mapPan).toEqual({ x: 0, y: 0 });

    const systemRangeAfter = sceneViewRange(systemSnap, 'system', 'system');
    const scaleAfter = minDim * 0.44 / systemRangeAfter;
    const markerScaleAfter = contactMarkerScale(stateAfter.mapZoom);
    expect(systemRangeAfter).toBe(systemRangeBefore);
    expect(scaleAfter).toBeCloseTo(scaleBefore, 10);
    expect(markerScaleAfter).toBe(markerScaleBefore);
    expect(markerScaleAfter).toBeLessThanOrEqual(MAX_CONTACT_MARKER_SCALE);

    // Радиусы маркеров (ореолы звезды/планеты) идентичны до/после и строго ограничены сверху.
    for (const baseRadius of [22, 16, 18]) {
      const before = baseRadius * markerScaleBefore;
      const after = baseRadius * markerScaleAfter;
      expect(after).toBeCloseTo(before, 10);
      expect(after).toBeLessThanOrEqual(baseRadius * MAX_CONTACT_MARKER_SCALE + 1e-9);
    }
    // Даже при максимальном зуме (если он когда-то остался) масштаб маркеров ограничен.
    expect(contactMarkerScale(64)).toBe(MAX_CONTACT_MARKER_SCALE);
    expect(22 * contactMarkerScale(64)).toBeLessThanOrEqual(22 * MAX_CONTACT_MARKER_SCALE);
  });

  it('БЛИЖНИЙ → ГАЛАКТИКА → СИСТЕМА resets camera and keeps container 1 unit separable at ~50 px/unit', () => {
    useAppStore.setState({
      selectedEntityId: null, mapScope: 'system', scannerBand: 'system',
      mapZoom: 1, mapPan: { x: 0, y: 0 },
    });
    const width = 682;
    const height = 386;
    const viewRange = 4000;
    const tactical = computeTacticalZoom(width, height, viewRange, 50);
    useAppStore.getState().setMapZoom(tactical);
    const scale = (Math.min(width, height) * 0.44 / viewRange) * useAppStore.getState().mapZoom;
    expect(scale).toBeCloseTo(50, 6);
    expect(1 * scale).toBeGreaterThanOrEqual(45);

    useAppStore.getState().setMapScope('galaxy');
    expect(useAppStore.getState().mapScope).toBe('galaxy');
    expect(useAppStore.getState().mapZoom).toBe(1);
    expect(useAppStore.getState().mapPan).toEqual({ x: 0, y: 0 });

    useAppStore.getState().setMapScope('system');
    expect(useAppStore.getState().mapScope).toBe('system');
    expect(useAppStore.getState().mapZoom).toBe(1);
    expect(useAppStore.getState().mapPan).toEqual({ x: 0, y: 0 });
    expect(contactMarkerScale(useAppStore.getState().mapZoom)).toBe(1);
    expect(contactMarkerScale(2048)).toBeLessThanOrEqual(MAX_CONTACT_MARKER_SCALE);
  });

  it('resets zoom/pan on СИСТЕМНЫЙ ↔ МЕЖЗВЁЗДНЫЙ even for repeated switch', () => {
    useAppStore.setState({
      selectedEntityId: null, scannerBand: 'system', mapScope: 'system',
      mapZoom: 12, mapPan: { x: 10, y: 20 },
    });
    useAppStore.getState().setScannerBand('interstellar');
    expect(useAppStore.getState().mapZoom).toBe(1);
    expect(useAppStore.getState().mapPan).toEqual({ x: 0, y: 0 });
    useAppStore.getState().setMapZoom(40);
    useAppStore.getState().setMapPan({ x: 100, y: 200 });
    useAppStore.getState().setScannerBand('system');
    expect(useAppStore.getState().scannerBand).toBe('system');
    expect(useAppStore.getState().mapZoom).toBe(1);
    expect(useAppStore.getState().mapPan).toEqual({ x: 0, y: 0 });
  });
});
