import { describe, expect, it } from 'vitest';
import type { PolarContact, PolarObserver } from '../api/types';
import {
  clampSegmentToViewport,
  flightVectorGeometry,
  VIEW_ROUTE_PADDING_PX,
} from './flightVectorMath';

function observer(patch: Partial<PolarObserver> = {}): PolarObserver {
  return {
    entityId: '33720',
    currentGlyph: 'g-self',
    inTransit: true,
    courseMode: 'target',
    targetGlyph: 'g-target',
    targetEntityId: '40040',
    headingDeg: 53,
    speed: 7,
    maxSpeed: 7,
    speedUnit: 'ед./ч',
    remainingDistance: '500',
    antenna: { mode: 'silence', online: true, offlineUntilTurn: 0, listening: false, exposed: false },
    ...patch,
  };
}

const contacts: PolarContact[] = [
  { entityId: '40040', glyph: 'g-target', bearingDeg: 90, distance: 200, explored: true, kind: 'RockyPlanet', source: 'charted' },
];

describe('flightVectorGeometry', () => {
  it('returns null when idle', () => {
    expect(flightVectorGeometry(observer({ inTransit: false, courseMode: 'idle' }), contacts, 100, 100, 1, 800, 600)).toBeNull();
  });

  it('points to target contact by targetEntityId and keeps route label', () => {
    const vec = flightVectorGeometry(observer(), contacts, 100, 100, 1, 800, 600);
    expect(vec).not.toBeNull();
    expect(vec!.targetGlyph).toBe('g-target');
    expect(vec!.targetEntityId).toBe('40040');
    expect(vec!.to.x).toBeCloseTo(100);
    expect(vec!.to.y).toBeCloseTo(300);
    expect(vec!.end.x).toBeCloseTo(100);
    expect(vec!.end.y).toBeCloseTo(300);
    expect(vec!.clipped).toBe(false);
    expect(vec!.label).toContain('53°');
    expect(vec!.label).toContain('7 ед./ч');
  });

  it('applies motionShift and orbitShift to the destination point', () => {
    const vec = flightVectorGeometry(
      observer({ targetEntityId: '40040', targetGlyph: 'g-target' }),
      contacts, 100, 100, 1, 800, 600,
      {
        motionShift: { dx: 10, dy: -5 },
        orbitShifts: new Map([['40040', { dx: 30, dy: 20 }]]),
      },
    );
    expect(vec).not.toBeNull();
    expect(vec!.to.x).toBeCloseTo(120);
    expect(vec!.to.y).toBeCloseTo(325);
  });

  it('uses targetBearingDeg/targetDistance when target body is not in contacts', () => {
    const vec = flightVectorGeometry(
      observer({
        targetGlyph: 'g-unknown', targetEntityId: '999',
        targetBearingDeg: 0, targetDistance: 1000,
      }),
      [], 200, 150, 0.05, 800, 600,
      { motionShift: { dx: 10, dy: 0 } },
    );
    expect(vec).not.toBeNull();
    expect(vec!.to.x).toBeCloseTo(200 + 50 - 0.5);
    expect(vec!.to.y).toBeCloseTo(150);
    expect(vec!.lengthPx).toBeGreaterThan(0);
  });

  it('uses heading direction and remainingDistance without a fixed 84-140 px stub', () => {
    const vec = flightVectorGeometry(
      observer({ courseMode: 'heading', targetGlyph: null, targetEntityId: null, headingDeg: 180 }),
      contacts, 100, 100, 0.05, 800, 600,
    );
    expect(vec).not.toBeNull();
    expect(vec!.to.x).toBeCloseTo(75);
    expect(vec!.to.y).toBeCloseTo(100);
    expect(vec!.label).toContain('180°');
  });

  it('clamps off-screen destination with Liang-Barsky and 18px padding', () => {
    const from = { x: 100, y: 100 };
    const to = { x: 2000, y: 100 };
    const clipped = clampSegmentToViewport(from, to, 400, 300);
    expect(clipped.clipped).toBe(true);
    expect(clipped.end.x).toBeCloseTo(400 - VIEW_ROUTE_PADDING_PX);
    expect(clipped.end.y).toBeCloseTo(100);
    const inside = clampSegmentToViewport(from, { x: 200, y: 150 }, 400, 300);
    expect(inside.clipped).toBe(false);
    expect(inside.end).toEqual({ x: 200, y: 150 });

    const vec = flightVectorGeometry(
      observer({ targetBearingDeg: 0, targetDistance: 10_000 }),
      [], 100, 100, 1, 400, 300,
    );
    expect(vec).not.toBeNull();
    expect(vec!.clipped).toBe(true);
    expect(vec!.end.x).toBeCloseTo(400 - VIEW_ROUTE_PADDING_PX);
    expect(vec!.dirX).toBeCloseTo(1);
    expect(vec!.dirY).toBeCloseTo(0);
  });
});
