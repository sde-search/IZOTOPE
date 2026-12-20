import type { PolarEcho, PolarWave } from '../api/types';

export const FULL_CIRCLE_DEG = 360;

export function normalizeDeg(deg: number): number {
  if (!Number.isFinite(deg)) return 0;
  const value = deg % 360;
  return value < 0 ? value + 360 : value;
}

/** Mirrors server WaveGeometry.SectorWidth: positive clockwise width 1..360. */
export function sectorWidth(startDeg: number, endDeg: number): number {
  if (Math.round(endDeg - startDeg) >= 360) return 360;
  const start = normalizeDeg(startDeg);
  const end = normalizeDeg(endDeg);
  let diff = end - start;
  if (diff <= 0) diff += 360;
  return Math.round(diff);
}

export function bearingFromCenter(dx: number, dy: number): number {
  if (dx === 0 && dy === 0) return 0;
  return Math.round(normalizeDeg((Math.atan2(dy, dx) * 180) / Math.PI)) % 360;
}

/** Polar projection: 0° = +X (right), 90° = +Y (down), matching DirectionTable. */
export function worldToScreen(
  cx: number,
  cy: number,
  scale: number,
  bearingDeg: number,
  distance: number,
): { x: number; y: number } {
  const rad = (bearingDeg * Math.PI) / 180;
  return {
    x: cx + Math.cos(rad) * distance * scale,
    y: cy + Math.sin(rad) * distance * scale,
  };
}

export function pointerToWorldDistance(
  dx: number,
  dy: number,
  scale: number,
): number {
  if (scale <= 0) return 0;
  return Math.hypot(dx, dy) / scale;
}

export function computeWaveRadius(wave: PolarWave, nowMs: number): number {
  const anchorMs = Date.parse(wave.anchorUtc);
  const elapsed = Number.isFinite(anchorMs) ? Math.max(0, (nowMs - anchorMs) / 1000) : 0;
  const radius = wave.currentRadius + wave.waveSpeedUnitsPerSec * elapsed;
  return Math.max(0, Math.min(wave.maxRadius || radius, radius));
}

export function echoAlpha(echo: PolarEcho, nowMs: number): number {
  const detected = Date.parse(echo.detectedAtUtc);
  const expires = Date.parse(echo.expiresAtUtc);
  if (!Number.isFinite(detected) || !Number.isFinite(expires) || expires <= detected) return 0;
  const remaining = Math.max(0, Math.min(1, (expires - nowMs) / (expires - detected)));
  return Math.pow(remaining, 1.5);
}

/** Heading drag: cursor distance maps to flight hours at max speed, clamped 1..720. */
export function hoursFromDrag(
  distanceWorldUnits: number,
  maxSpeed: number,
): number {
  if (!Number.isFinite(maxSpeed) || maxSpeed <= 0) return 1;
  const raw = Math.round(distanceWorldUnits / maxSpeed);
  return Math.max(1, Math.min(720, raw));
}
