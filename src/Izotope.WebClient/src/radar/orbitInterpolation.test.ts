import type { Graphics } from 'pixi.js';
import { describe, expect, it } from 'vitest';
import type { OrbitInfo, PolarContact, PolarSnapshot } from '../api/types';
import {
  clampOrbitElapsedSec,
  computeContactOrbitShift,
  computeInterpolatedPlanetOffset,
  computeOrbitAngleRad,
  formatAtlasOrbit,
  formatOrbitPeriodDays,
  formatOrbitSummary,
  orbitElapsedSecFromNow,
} from './orbitInterpolation';
import { drawOrbitArrows, drawOrbitRings } from './rendering/orbitRenderer';

const orbit: OrbitInfo = {
  starEntityId: '100',
  radius: 100,
  periodHours: 4,
  phasePermille: 0,
  epochTurn: 0,
};

function contact(extra: Partial<PolarContact> = {}): PolarContact {
  return {
    entityId: '101',
    glyph: 'g-planet',
    bearingDeg: 0,
    distance: 1100,
    explored: true,
    kind: 'RockyPlanet',
    source: 'charted',
    ...extra,
  };
}

function mockGraphics() {
  const circles: Array<{ x: number; y: number; r: number }> = [];
  const strokes: Array<{ width?: number; color?: number; alpha?: number }> = [];
  const lines: Array<{ x: number; y: number }> = [];
  const g = {
    circle(x: number, y: number, r: number) {
      circles.push({ x, y, r });
      return g;
    },
    moveTo(x: number, y: number) {
      lines.push({ x, y });
      return g;
    },
    lineTo(x: number, y: number) {
      lines.push({ x, y });
      return g;
    },
    fill() { return g; },
    stroke(options?: { width?: number; color?: number; alpha?: number }) {
      if (options) strokes.push(options);
      return g;
    },
  };
  return { g: g as unknown as Graphics, circles, strokes, lines };
}

describe('orbitInterpolation', () => {
  it('computes orbit angle by OrbitMath convention (0°=+X, quarter period = 90°)', () => {
    expect(computeOrbitAngleRad(orbit, 0)).toBeCloseTo(0, 9);
    expect(computeOrbitAngleRad(orbit, 3600)).toBeCloseTo(Math.PI / 2, 9);
    expect(computeOrbitAngleRad(orbit, 7200)).toBeCloseTo(Math.PI, 9);
    expect(computeOrbitAngleRad(orbit, 14400)).toBeCloseTo(0, 9);
    // phasePermille 250 = 90° at t=0
    expect(computeOrbitAngleRad({ ...orbit, phasePermille: 250 }, 0)).toBeCloseTo(Math.PI / 2, 9);
    // epochTurn shifts time origin; negative elapsed wraps cleanly.
    expect(computeOrbitAngleRad({ ...orbit, epochTurn: 1 }, 3600)).toBeCloseTo(0, 9);
    expect(computeOrbitAngleRad(orbit, -1)).toBeGreaterThan(0);
    expect(computeOrbitAngleRad(null, 60)).toBe(0);
  });

  it('returns zero shift at 0 elapsed and moves planet toward +Y (positive angle)', () => {
    const star = contact({ entityId: '100', glyph: 'g-star' });
    expect(computeInterpolatedPlanetOffset(contact({ orbit }), star, 0, 0)).toEqual({ dx: 0, dy: 0 });
    expect(computeInterpolatedPlanetOffset(contact({ orbit }), star, 0, -10)).toEqual({ dx: 0, dy: 0 });

    const shift60 = computeInterpolatedPlanetOffset(contact({ orbit }), star, 0, 60);
    const expected = (2 * Math.PI * 60) / 14400;
    expect(shift60.dx).toBeCloseTo(100 * (Math.cos(expected) - 1), 8);
    expect(shift60.dy).toBeCloseTo(100 * Math.sin(expected), 8);
    expect(shift60.dy).toBeGreaterThan(0);
    expect(shift60.dx).toBeLessThan(0);

    // Quarter period later the planet moves from (R,0) to (0,R): negative dx, positive dy.
    // Берём короткую орбиту (360 с), чтобы quarter period 90 с укладывался в clamp 120 с.
    const fastOrbit: OrbitInfo = { ...orbit, periodHours: 0.1 };
    const quarter = computeInterpolatedPlanetOffset(contact({ orbit: fastOrbit }), star, 0, 90);
    expect(quarter.dx).toBeCloseTo(-100, 8);
    expect(quarter.dy).toBeCloseTo(100, 8);
  });

  it('clamps elapsed to 120 s and falls back to zero without orbit or mismatched star', () => {
    const star = contact({ entityId: '100', glyph: 'g-star' });
    expect(clampOrbitElapsedSec(-5)).toBe(0);
    expect(clampOrbitElapsedSec(9999)).toBe(120);
    expect(clampOrbitElapsedSec(Number.NaN)).toBe(0);
    expect(orbitElapsedSecFromNow(1000, 61_000)).toBe(60);
    expect(orbitElapsedSecFromNow(0, 999_999)).toBe(120);
    const at120 = computeInterpolatedPlanetOffset(contact({ orbit }), star, 0, 120);
    expect(computeInterpolatedPlanetOffset(contact({ orbit }), star, 0, 999)).toEqual(at120);
    expect(computeInterpolatedPlanetOffset(contact({ orbit: null }), star, 0, 60))
      .toEqual({ dx: 0, dy: 0 });
    expect(computeInterpolatedPlanetOffset(contact(), star, 0, 60))
      .toEqual({ dx: 0, dy: 0 });
    // Another star in the same snapshot does not validate the orbit target.
    expect(computeInterpolatedPlanetOffset(contact({ orbit }), contact({ entityId: '999' }), 0, 60))
      .toEqual({ dx: 0, dy: 0 });
  });

  it('computes contact shift using its star from the same snapshot', () => {
    const star = contact({ entityId: '100', glyph: 'g-star', orbit: null });
    const planet = contact({ orbit });
    expect(computeContactOrbitShift(planet, [star, planet], 0, 60))
      .toEqual(computeInterpolatedPlanetOffset(planet, star, 0, 60));
    expect(computeContactOrbitShift(planet, [planet], 0, 60))
      .toEqual(computeInterpolatedPlanetOffset(planet, null, 0, 60));
  });

  it('formats orbit labels for hover, target cards and atlas', () => {
    expect(formatOrbitPeriodDays(720)).toBe('30д');
    expect(formatOrbitPeriodDays(4)).toBe('0.2д');
    expect(formatOrbitSummary(orbit)).toBe('R 100 ед. · период 0.2д');
    expect(formatAtlasOrbit(orbit)).toBe('R 100 · 0.2д');
    expect(formatOrbitSummary(null)).toBe('');
  });
});

describe('orbitRenderer', () => {
  it('draws thin system orbit ring and culls oversized radii', () => {
    const snapshot: PolarSnapshot = {
      serverUtc: '2026-01-01T00:00:00Z',
      currentTurn: 1,
      simSeconds: 0,
      tickIntervalSeconds: 1,
      passiveRadius: 300,
      observer: {
        entityId: '10', currentGlyph: 'g-self', inTransit: false, courseMode: 'idle',
        speed: 0, maxSpeed: 7, speedUnit: 'ед./ч', remainingDistance: '0',
        antenna: { mode: 'receive', online: true, offlineUntilTurn: 0, listening: true, exposed: false },
      },
      contacts: [
        contact({ entityId: '100', glyph: 'g-star', orbit: null }),
        contact({ entityId: '101', glyph: 'g-planet', orbit }),
      ],
      waves: [],
      echoes: [],
    };
    const small = mockGraphics();
    drawOrbitRings(small.g, snapshot, 400, 300, 1, 0, 0, 800, 600);
    expect(small.circles).toHaveLength(1);
    expect(small.circles[0].r).toBe(100);
    expect(small.strokes[0]).toMatchObject({ width: 1, color: 0x63c7bd, alpha: 0.14 });

    const huge = mockGraphics();
    drawOrbitRings(huge.g, snapshot, 400, 300, 100, 0, 0, 800, 600);
    expect(huge.circles).toHaveLength(0);

    const arrow = mockGraphics();
    drawOrbitArrows(arrow.g, snapshot, 400, 300, 0.2, 0, 0, 60, 800, 600);
    expect(arrow.lines.length).toBeGreaterThanOrEqual(4);
    expect(arrow.strokes[0]).toMatchObject({ width: 1, color: 0x63c7bd, alpha: 0.45 });
  });
});
