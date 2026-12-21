import { describe, expect, it } from 'vitest';
import type { PolarContact, PolarObserver } from '../api/types';
import { MAX_VECTOR_PX, MIN_VECTOR_PX, flightVectorGeometry } from './flightVectorMath';

function observer(patch: Partial<PolarObserver> = {}): PolarObserver {
  return {
    entityId: '33720',
    currentGlyph: 'g-self',
    inTransit: true,
    courseMode: 'target',
    targetGlyph: 'g-target',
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

  it('points to charted target contact in target mode and carries heading label', () => {
    const vec = flightVectorGeometry(observer(), contacts, 100, 100, 1, 800, 600);
    expect(vec).not.toBeNull();
    expect(vec!.targetGlyph).toBe('g-target');
    expect(vec!.to.x).toBeCloseTo(100);
    expect(vec!.to.y).toBeCloseTo(300);
    expect(vec!.label).toContain('53°');
    expect(vec!.label).toContain('7 ед./ч');
  });

  it('draws a visible screen-length arrow when target body is not in contacts', () => {
    const vec = flightVectorGeometry(observer({ headingDeg: 0, targetGlyph: 'g-unknown' }), [], 200, 150, 0.05, 800, 600);
    expect(vec).not.toBeNull();
    expect(vec!.targetGlyph).toBeNull();
    expect(vec!.lengthPx).toBeGreaterThanOrEqual(MIN_VECTOR_PX);
    expect(vec!.lengthPx).toBeLessThanOrEqual(MAX_VECTOR_PX);
    expect(vec!.to.x).toBeGreaterThan(200 + 80);
    expect(vec!.to.y).toBeCloseTo(150, 5);
  });

  it('uses heading direction in heading mode regardless of contacts', () => {
    const vec = flightVectorGeometry(
      observer({ courseMode: 'heading', targetGlyph: null, headingDeg: 180 }),
      contacts, 100, 100, 0.05, 800, 600,
    );
    expect(vec).not.toBeNull();
    expect(vec!.to.x).toBeLessThan(100 - 80);
    expect(vec!.to.y).toBeCloseTo(100, 5);
    expect(vec!.label).toContain('180°');
  });
});
