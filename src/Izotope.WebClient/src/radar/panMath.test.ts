import { describe, expect, it } from 'vitest';
import {
  MAX_ZOOM,
  MIN_ZOOM,
  ZERO_PAN,
  clampZoom,
  panByDrag,
  sceneCenter,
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

  it('supports smooth exponential zoom up to x64 and clamps bounds', () => {
    expect(MAX_ZOOM).toBe(64);
    expect(MIN_ZOOM).toBe(0.3);
    let zoom = 1;
    for (let i = 0; i < 40; i++) zoom = zoomFromWheel(zoom, -120);
    expect(zoom).toBe(64);
    let out = 1;
    for (let i = 0; i < 80; i++) out = zoomFromWheel(out, 120);
    expect(out).toBe(0.3);
    expect(zoomFromWheel(60, -120)).toBeGreaterThan(60);
    expect(zoomFromWheel(64, -120)).toBe(64);
    expect(clampZoom(100)).toBe(64);
  });
});
