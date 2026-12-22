import type { PolarEcho, PolarWave } from '../api/types';

export const FULL_CIRCLE_DEG = 360;

/** Фиолетовая палитра межзвёздного сканера: основной, светлый акцент, свечение. */
export const COLOR_INTERSTELLAR = 0xb3a6f5;
export const COLOR_INTERSTELLAR_ACCENT = 0xd8b4fe;
export const COLOR_INTERSTELLAR_GLOW = 0x7c3aed;

export function normalizeDeg(deg: number): number {
  if (!Number.isFinite(deg)) return 0;
  const value = deg % 360;
  return value < 0 ? value + 360 : value;
}

/**
 * Proportional scanner beam budget (mirrors server ScannerPowerMath):
 * beamRange = baseRange360 * 360 * scannerPowerPercent / (sectorWidth * 100), floor, optional cap.
 */
export function beamRange(
  baseRange360: number,
  sectorWidthDeg: number,
  scannerPowerPercent: number,
  maxBeamRange: number,
): number {
  const base = Math.max(1, Math.trunc(Number.isFinite(baseRange360) ? baseRange360 : 1));
  const width = Math.max(1, Math.min(360, Math.trunc(Number.isFinite(sectorWidthDeg) ? sectorWidthDeg : 360)));
  const power = Math.max(0, Math.trunc(Number.isFinite(scannerPowerPercent) ? scannerPowerPercent : 100));
  if (power === 0) return 0;
  const raw = (BigInt(base) * 360n * BigInt(power)) / (BigInt(width) * 100n);
  const cap = Math.max(0, Math.trunc(Number.isFinite(maxBeamRange) ? maxBeamRange : 0));
  if (cap > 0 && raw > BigInt(cap)) return cap;
  return Math.max(1, Number(raw));
}

/**
 * Межзвёздный луч (mirrors server InterstellarScanMath.ComputeBeamRange):
 * focus = floor(sqrt(floor(360 * 10000 / width))), range = min(maxBeam, base * focus / 100).
 * При base <= 0 или maxBeam <= 0 дальность 0 (нет свойства scan / нулевая полезная масса).
 */
export function interstellarBeamRange(
  baseRange360: number,
  sectorWidthDeg: number,
  maxBeamRange: number,
): number {
  const base = Math.max(0, Math.trunc(Number.isFinite(baseRange360) ? baseRange360 : 0));
  const cap = Math.max(0, Math.trunc(Number.isFinite(maxBeamRange) ? maxBeamRange : 0));
  if (base <= 0 || cap <= 0) return 0;
  const width = Math.max(1, Math.min(360, Math.trunc(Number.isFinite(sectorWidthDeg) ? sectorWidthDeg : 360)));
  const ratio = Math.floor((360 * 10000) / width);
  let focus = Math.floor(Math.sqrt(ratio));
  while ((focus + 1) * (focus + 1) <= ratio) focus += 1;
  while (focus * focus > ratio) focus -= 1;
  const raw = (BigInt(base) * BigInt(focus)) / 100n;
  if (raw > BigInt(cap)) return cap;
  if (raw < 1n) return 1;
  return Number(raw);
}

/** Экранная точка origin волны: своя — центр наблюдателя, чужая — её originBearingDeg/originDistance. */
export function waveOriginScreen(
  cx: number,
  cy: number,
  scale: number,
  wave: { isOwn: boolean; originBearingDeg: number; originDistance: number },
): { x: number; y: number } {
  if (wave.isOwn) return { x: cx, y: cy };
  return worldToScreen(cx, cy, scale, wave.originBearingDeg, wave.originDistance);
}

/** Sector [start,end] centered on aim bearing with given width; 360° → [0,360]. */
export function sectorFromAim(aimDeg: number, widthDeg: number): { start: number; end: number } {
  const width = Math.max(1, Math.min(360, Math.round(widthDeg)));
  if (width >= 360) return { start: 0, end: 360 };
  const aim = normalizeDeg(Math.round(aimDeg));
  const half = width / 2;
  const start = normalizeDeg(Math.round(aim - half));
  const end = normalizeDeg(Math.round(aim + half));
  return { start, end };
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
