import { describe, expect, it } from 'vitest';
import { computeObserverSubUnitShift } from './motionInterpolation';
import { worldToScreen } from './radarMath';

describe('motionInterpolation', () => {
  it('returns zero shift when idle or speed is zero', () => {
    expect(computeObserverSubUnitShift({ inTransit: false, speed: 7, headingDeg: 90, subUnitPermille: 500 }, 0, 5000))
      .toEqual({ dx: 0, dy: 0, totalSubUnits: 0 });
    expect(computeObserverSubUnitShift({ inTransit: true, speed: 0, headingDeg: 90, subUnitPermille: 500 }, 0, 5000))
      .toEqual({ dx: 0, dy: 0, totalSubUnits: 0 });
    expect(computeObserverSubUnitShift(null, 0, 5000))
      .toEqual({ dx: 0, dy: 0, totalSubUnits: 0 });
  });

  it('moves stationary contact away behind ship for cardinal headings (0/90/180/270)', () => {
    const scale = 1;
    for (const heading of [0, 90, 180, 270]) {
      const behind = (heading + 180) % 360;
      const observer = {
        inTransit: true,
        speed: 360,
        headingDeg: heading,
        subUnitPermille: 0,
      };
      const initial = worldToScreen(100, 100, scale, behind, 1);
      const distBefore = Math.hypot(initial.x - 100, initial.y - 100);
      const shift = computeObserverSubUnitShift(observer, 0, 10_000); // 360*10/3600 = 1 unit
      expect(shift.totalSubUnits).toBeCloseTo(1, 6);
      // В системе отсчёта наблюдателя стационарный контакт сдвигается на -shift.
      const moved = { x: initial.x - shift.dx * scale, y: initial.y - shift.dy * scale };
      const distAfter = Math.hypot(moved.x - 100, moved.y - 100);
      expect(distAfter).toBeGreaterThan(distBefore);
      expect(distAfter).toBeCloseTo(distBefore + shift.totalSubUnits, 6);
      // Направление отхода контакта противоположно heading корабля.
      const headingRad = (heading * Math.PI) / 180;
      const dot = ((moved.x - initial.x) * Math.cos(headingRad) + (moved.y - initial.y) * Math.sin(headingRad))
        / Math.hypot(moved.x - initial.x, moved.y - initial.y);
      expect(dot).toBeLessThan(-0.999);
    }
  });

  it('is continuous across integer-coordinate boundary (<0.002 units)', () => {
    const before = computeObserverSubUnitShift(
      { inTransit: true, speed: 7, headingDeg: 0, subUnitPermille: 999 }, 0, 0,
    );
    const after = computeObserverSubUnitShift(
      { inTransit: true, speed: 7, headingDeg: 0, subUnitPermille: 0 }, 0, 0,
    );
    // Контакт за кормой: дистанция в снимке выросла на 1 ед., остаток сбросился 0.999 -> 0.
    const behindBefore = 1 + before.totalSubUnits;
    const behindAfter = 2 + after.totalSubUnits;
    expect(Math.abs(behindAfter - behindBefore)).toBeLessThan(0.002);
  });

  it('caps extrapolation at 15 seconds and 1.5 units', () => {
    const observer = { inTransit: true, speed: 3600, headingDeg: 90, subUnitPermille: 0 };
    const at15 = computeObserverSubUnitShift(observer, 0, 15_000);
    const at60 = computeObserverSubUnitShift(observer, 0, 60_000);
    expect(at15.totalSubUnits).toBe(1.5);
    expect(at60.totalSubUnits).toBe(1.5);
    expect(at60).toEqual(at15);
    const slow = computeObserverSubUnitShift(
      { inTransit: true, speed: 7, headingDeg: 0, subUnitPermille: 999 }, 0, 100_000,
    );
    expect(slow.totalSubUnits).toBeCloseTo(0.999 + 7 * 15 / 3600, 6);
  });
});
