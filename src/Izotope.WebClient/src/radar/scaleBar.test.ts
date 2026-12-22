import { describe, expect, it } from 'vitest';
import { computeScaleBar, computeTacticalRings, formatWorldUnits } from './scaleBar';
import { starFieldParallaxFactor } from './rendering/starField';

describe('scaleBar', () => {
  it('picks nice 1/2/5×10^k steps from galaxy to tactical zoom', () => {
    const galaxy = computeScaleBar(0.0001);
    expect(galaxy.worldUnits).toBe(1_000_000);
    expect(galaxy.pixelWidth).toBeCloseTo(100, 6);
    expect(galaxy.label).toBe('1M ед.');

    const system = computeScaleBar(0.05);
    expect(system.worldUnits).toBe(2_000);
    expect(system.pixelWidth).toBeCloseTo(100, 6);
    expect(system.label).toBe('2K ед.');

    const tactical50 = computeScaleBar(50);
    expect(tactical50.worldUnits).toBe(2);
    expect(tactical50.pixelWidth).toBeCloseTo(100, 6);
    expect(tactical50.label).toBe('2 ед.');

    const tactical100 = computeScaleBar(100);
    expect(tactical100.worldUnits).toBe(1);
    expect(tactical100.pixelWidth).toBeCloseTo(100, 6);
    expect(tactical100.label).toBe('1 ед.');

    expect(formatWorldUnits(5)).toBe('5 ед.');
    expect(formatWorldUnits(10)).toBe('10 ед.');
    expect(formatWorldUnits(50)).toBe('50 ед.');
    expect(formatWorldUnits(100)).toBe('100 ед.');
    expect(formatWorldUnits(1_000)).toBe('1K ед.');
    expect(formatWorldUnits(100_000)).toBe('100K ед.');
    expect(formatWorldUnits(1_000_000)).toBe('1M ед.');
    expect(() => computeScaleBar(0.05)).not.toThrow();
  });

  it('builds 2–3 visible tactical rings from pixelsPerUnit', () => {
    expect(computeTacticalRings(1, 300)).toEqual({ step: 0, radii: [] });
    const close = computeTacticalRings(50, 180);
    expect(close.step).toBe(1);
    expect(close.radii).toEqual([1, 2, 3]);
    const medium = computeTacticalRings(2, 320);
    expect(medium.step).toBe(50);
    expect(medium.radii.length).toBeGreaterThanOrEqual(2);
    expect(medium.radii.every((r) => r * 2 <= 320)).toBe(true);
  });

  it('clamps starfield parallax factor to zoom 4 and stays finite', () => {
    expect(starFieldParallaxFactor(0.26, 4)).toBeCloseTo(starFieldParallaxFactor(0.26, 2048), 10);
    expect(starFieldParallaxFactor(0.26, 2048)).toBeLessThanOrEqual(0.26 * 2.05);
    expect(starFieldParallaxFactor(0.14, Number.NaN)).toBeCloseTo(0.14 * 1.0, 10);
    expect(Number.isFinite(starFieldParallaxFactor(0.06, 4096))).toBe(true);
  });
});
