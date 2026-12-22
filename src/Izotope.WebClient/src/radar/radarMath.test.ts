import { describe, expect, it } from 'vitest';
import type { PolarEcho, PolarWave } from '../api/types';
import {
  bearingFromCenter,
  beamRange,
  computeWaveRadius,
  echoAlpha,
  hoursFromDrag,
  interstellarBeamRange,
  normalizeDeg,
  sectorFromAim,
  sectorWidth,
  waveOriginScreen,
  worldToScreen,
} from './radarMath';

describe('radarMath', () => {
  it('maps cardinals to screen with 0°=+X and 90°=+Y', () => {
    expect(worldToScreen(100, 100, 1, 0, 50)).toEqual({ x: 150, y: 100 });
    const south = worldToScreen(100, 100, 1, 90, 50);
    expect(south.x).toBeCloseTo(100);
    expect(south.y).toBeCloseTo(150);
    expect(bearingFromCenter(100, 0)).toBe(0);
    expect(bearingFromCenter(0, 100)).toBe(90);
    expect(bearingFromCenter(-100, 0)).toBe(180);
    expect(bearingFromCenter(0, -100)).toBe(270);
  });

  it('normalizes degrees and matches server sector width', () => {
    expect(normalizeDeg(-10)).toBe(350);
    expect(sectorWidth(350, 10)).toBe(20);
    expect(sectorWidth(0, 360)).toBe(360);
    expect(sectorWidth(90, 90)).toBe(360);
    expect(sectorWidth(10, 200)).toBe(190);
  });

  it('advances wave radius from anchor UTC', () => {
    const wave: PolarWave = {
      waveId: 1, kind: 'scan_pulse', isOwn: true, originGlyph: 'g',
      originBearingDeg: 0, originDistance: 0, angleStart: 0, angleEnd: 360,
      currentRadius: 1000, maxRadius: 5000, speedPerTick: 46,
      waveSpeedUnitsPerSec: 46, emittedAtUtc: '2026-01-01T00:00:00Z',
      anchorUtc: '2026-01-01T00:00:00Z', expiresAtUtc: '2026-01-01T01:27:00Z',
    };
    const now = Date.parse('2026-01-01T00:00:10Z');
    expect(computeWaveRadius(wave, now)).toBe(1460);
    expect(computeWaveRadius(wave, Date.parse('2026-02-01T00:00:00Z'))).toBe(5000);
  });

  it('gives echo alpha power 1.5 and zero after expiry', () => {
    const echo: PolarEcho = {
      echoId: 1, waveId: 1, glyph: 'g', bearingDeg: 0, distance: 10,
      signalStrength: 1, signatureClass: 'Star',
      detectedAtUtc: '2026-01-01T00:00:00Z', expiresAtUtc: '2026-01-01T00:10:00Z',
    };
    const half = echoAlpha(echo, Date.parse('2026-01-01T00:05:00Z'));
    expect(half).toBeCloseTo(Math.pow(0.5, 1.5));
    expect(echoAlpha(echo, Date.parse('2026-01-01T00:11:00Z'))).toBe(0);
  });

  it('maps drag distance to hours clamped 1..720', () => {
    expect(hoursFromDrag(42 * 10, 42)).toBe(10);
    expect(hoursFromDrag(0, 42)).toBe(1);
    expect(hoursFromDrag(1e9, 42)).toBe(720);
    expect(hoursFromDrag(500, 0)).toBe(1);
  });

  it('computes proportional scanner beam range at 100% budget and 150% power', () => {
    expect(beamRange(1000, 360, 100, 36000)).toBe(1000);
    expect(beamRange(1000, 15, 100, 36000)).toBe(24000);
    expect(beamRange(1000, 45, 100, 36000)).toBe(8000);
    expect(beamRange(1000, 120, 100, 36000)).toBe(3000);
    expect(beamRange(1000, 10, 100, 36000)).toBe(36000);
    expect(beamRange(1000, 1, 100, 36000)).toBe(36000);
    expect(beamRange(1000, 15, 150, 36000)).toBe(36000);
    expect(beamRange(1000, 45, 150, 36000)).toBe(12000);
    expect(beamRange(1000, 360, 150, 36000)).toBe(1500);
    expect(beamRange(1000, 360, 0, 36000)).toBe(0);
    // Краевой случай зеркалит серверный Math.Max(1, raw).
    expect(beamRange(1, 360, 1, 0)).toBe(1);
  });

  it('computes interstellar sqrt-focus beam range and caps it', () => {
    expect(interstellarBeamRange(400000, 360, 2500000)).toBe(400000);
    expect(interstellarBeamRange(400000, 120, 2500000)).toBe(692000);
    expect(interstellarBeamRange(400000, 45, 2500000)).toBe(1128000);
    expect(interstellarBeamRange(400000, 15, 2500000)).toBe(1956000);
    expect(interstellarBeamRange(400000, 10, 2500000)).toBe(2400000);
    expect(interstellarBeamRange(400000, 1, 2500000)).toBe(2500000);
    expect(interstellarBeamRange(0, 360, 2500000)).toBe(0);
    expect(interstellarBeamRange(400000, 360, 0)).toBe(0);
    expect(interstellarBeamRange(800000, 360, 4000000)).toBe(800000);
  });

  it('builds aimed sector from width', () => {
    expect(sectorFromAim(90, 360)).toEqual({ start: 0, end: 360 });
    expect(sectorFromAim(100, 15)).toEqual({ start: 93, end: 108 });
    expect(sectorFromAim(355, 45)).toEqual({ start: 333, end: 18 });
  });

  it('places own wave at center and foreign wave around its origin', () => {
    expect(waveOriginScreen(100, 100, 1, { isOwn: true, originBearingDeg: 45, originDistance: 500 }))
      .toEqual({ x: 100, y: 100 });
    const foreign = waveOriginScreen(100, 100, 1, { isOwn: false, originBearingDeg: 90, originDistance: 300 });
    expect(foreign.x).toBeCloseTo(100);
    expect(foreign.y).toBeCloseTo(400);
  });
});
