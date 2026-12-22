import { describe, expect, it } from 'vitest';
import {
  MAX_TACTICAL_PX_PER_UNIT,
  MAX_ZOOM,
  MIN_ZOOM,
  ZERO_PAN,
  clampZoom,
  computeMaxZoomForScope,
  computeTacticalZoom,
  panByDrag,
  sceneCenter,
  stepZoom,
  zoomFromWheel,
} from './panMath';

describe('panMath', () => {
  it('moves the scene center by pan and returns to ship with zero pan', () => {
    expect(sceneCenter(800, 600, ZERO_PAN)).toEqual({ cx: 400, cy: 300 });
    expect(sceneCenter(800, 600, { x: 120, y: -45 })).toEqual({ cx: 520, cy: 255 });
    expect(sceneCenter(800, 600, ZERO_PAN)).toEqual({ cx: 400, cy: 300 });
  });

  it('accumulates pan from drag start', () => {
    expect(panByDrag({ x: 10, y: 20 }, 30, -5)).toEqual({ x: 40, y: 15 });
  });

  it('supports smooth multiplicative zoom up to x4096 and clamps bounds', () => {
    expect(MAX_ZOOM).toBe(4096);
    expect(MIN_ZOOM).toBe(0.3);
    let zoom = 1;
    for (let i = 0; i < 20; i++) zoom = zoomFromWheel(zoom, -120);
    expect(zoom).toBe(MAX_ZOOM);
    let out = 1;
    for (let i = 0; i < 40; i++) out = zoomFromWheel(out, 120);
    expect(out).toBe(0.3);
    expect(zoomFromWheel(60, -120)).toBeGreaterThan(60);
    expect(zoomFromWheel(MAX_ZOOM, -120)).toBe(MAX_ZOOM);
    expect(clampZoom(10000)).toBe(MAX_ZOOM);
    expect(stepZoom(1, 1)).toBe(1.5);
    expect(stepZoom(1, -1)).toBeCloseTo(1 / 1.5, 5);
    expect(zoomFromWheel(1, -120, 100)).toBeLessThanOrEqual(100);
    expect(zoomFromWheel(100, -120, 100)).toBe(100);
  });

  it('computes tactical zoom ~50 px/unit and adaptive max zoom <=120 px/unit', () => {
    for (const [width, height] of [[682, 386], [900, 650]]) {
      const zoom = computeTacticalZoom(width, height, 4000, 50);
      const scale = (Math.min(width, height) * 0.44 / 4000) * zoom;
      expect(scale).toBeCloseTo(50, 6);
      expect(1 * scale).toBeGreaterThanOrEqual(45);
      const maxZoom = computeMaxZoomForScope(width, height, 4000);
      const maxScale = (Math.min(width, height) * 0.44 / 4000) * maxZoom;
      expect(maxScale).toBeLessThanOrEqual(MAX_TACTICAL_PX_PER_UNIT + 1e-6);
      expect(maxScale).toBeGreaterThanOrEqual(MAX_TACTICAL_PX_PER_UNIT - 1e-6);
      expect(maxZoom).toBeLessThanOrEqual(MAX_ZOOM);
    }
  });
});
