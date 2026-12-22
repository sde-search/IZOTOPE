import type { PolarEcho, PolarScanner, PolarSnapshot, PolarWave } from '../api/types';
import { clampZoom } from './panMath';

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

export const INTERSTELLAR_FALLBACK_RANGE = 200_000;
export const VIEW_FIT_FACTOR = 0.44;
export const BEAM_FIT_LIMIT_FACTOR = 0.46;
export const VIEW_RANGE_MARGIN = 1.12;
export const GALACTIC_VIEW_RANGE_MARGIN = 1.08;
export const MAX_POINT_COURSE_DISTANCE = 10_000_000;

/**
 * Межзвёздный луч (mirrors server InterstellarScanMath.ComputeBeamRange):
 * линейный закон фокусировки range = min(maxBeam, base * 360 / width), целочисленно.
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
  let raw = (BigInt(base) * 360n) / BigInt(width);
  if (raw > BigInt(cap)) raw = BigInt(cap);
  if (raw < 1n) return 1;
  return Number(raw);
}

/**
 * Дальность для отображения луча в межзвёздном/галактическом режиме:
 * interstellarBeamRange по блоку scanner.interstellar, иначе (нет блока/нули)
 * fallback на max(maxContactDistance, 400_000).
 */
export function interstellarDisplayRange(
  scanner: PolarScanner,
  sectorWidthDeg: number,
  maxContactDistance = 0,
): number {
  const inter = scanner.interstellar;
  const computed = inter
    ? interstellarBeamRange(inter.baseRange360, sectorWidthDeg, inter.maxBeamRange)
    : 0;
  if (computed > 0) return computed;
  return Math.max(
    Number.isFinite(maxContactDistance) ? Math.max(0, maxContactDistance) : 0,
    INTERSTELLAR_FALLBACK_RANGE,
  );
}

export interface SceneRangeInput {
  scanner: PolarScanner;
  scope?: 'system' | 'galaxy';
  scannerBand?: 'system' | 'interstellar';
  widthDeg: number;
  maxDistance: number;
  maxWaveRadius: number;
  hasInterstellarWave: boolean;
}

/** Режим, в котором карта обязана вмещать весь межзвёздный луч и активную волну. */
export function isGalacticViewMode(input: Pick<SceneRangeInput, 'scope' | 'scannerBand' | 'hasInterstellarWave'>): boolean {
  return input.scope === 'galaxy' || input.scannerBand === 'interstellar' || input.hasInterstellarWave;
}

/**
 * Диапазон мира (viewRange в единицах), который должна вмещать сцена.
 * В галактическом/межзвёздном режиме диапазон фиксирован по максимальному лучу
 * (maxBeamRange * 1.08) и не зависит от ширины луча, волн и дальних контактов:
 * смена ползунка ширины меняет только дальность луча, но не масштаб карты.
 */
export function computeSceneViewRange(input: SceneRangeInput): number {
  const { scanner } = input;
  const baseRange360 = Math.max(1, scanner.baseRange360 || 1000);
  const maxBeam = Math.max(baseRange360, scanner.maxBeamRange || 36000);
  const nearRange = (scanner.nearPassiveRadius || 300) * 4;
  if (isGalacticViewMode(input)) {
    const interCap = scanner.interstellar?.maxBeamRange && scanner.interstellar.maxBeamRange > 0
      ? scanner.interstellar.maxBeamRange
      : Math.max(maxBeam, INTERSTELLAR_FALLBACK_RANGE);
    return Math.max(1, interCap * GALACTIC_VIEW_RANGE_MARGIN);
  }
  return Math.max(
    baseRange360 * 4,
    Math.min(
      maxBeam,
      Math.max(baseRange360 * 4, Math.max(0, input.maxDistance) * 1.15, nearRange),
    ),
  );
}

/** Максимальный зум, при котором луч/волна ещё целиком помещается в поле окна (0.46 * min(w,h)). */
export function maxZoomForBeam(viewRange: number, beamRange: number): number {
  if (!(viewRange > 0) || !(beamRange > 0)) return 1;
  const limit = (BEAM_FIT_LIMIT_FACTOR * viewRange) / (VIEW_FIT_FACTOR * beamRange);
  return clampZoom(Number.isFinite(limit) ? limit : 1);
}

/** Максимальный экранный радиус луча при заданных размерах окна и зуме. */
export function beamScreenRadius(
  beamRange: number,
  viewRange: number,
  width: number,
  height: number,
  zoom = 1,
): number {
  if (!(beamRange > 0) || !(viewRange > 0)) return 0;
  const scale = (Math.min(width, height) * VIEW_FIT_FACTOR / viewRange) * zoom;
  return beamRange * scale;
}

/** Сводные дистанции снимка: максимальный контакт/эхо и максимальный радиус активных волн. */
export function sceneSnapshotDistances(
  snapshot: PolarSnapshot | null,
  nowMs: number,
): { maxDistance: number; maxWaveRadius: number; hasInterstellarWave: boolean } {
  if (!snapshot) return { maxDistance: 0, maxWaveRadius: 0, hasInterstellarWave: false };
  let maxDistance = 0;
  for (const contact of snapshot.contacts) maxDistance = Math.max(maxDistance, contact.distance);
  for (const echo of snapshot.echoes) maxDistance = Math.max(maxDistance, echo.distance);
  let maxWaveRadius = 0;
  let hasInterstellarWave = false;
  for (const wave of snapshot.waves) {
    const current = computeWaveRadius(wave, nowMs);
    const interstellar = wave.kind === 'interstellar_scan';
    if (interstellar) hasInterstellarWave = true;
    maxWaveRadius = Math.max(maxWaveRadius, current, interstellar ? wave.maxRadius : 0);
  }
  return { maxDistance, maxWaveRadius, hasInterstellarWave };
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

/** Точный пеленг в тысячных долях градуса (0..359999) для POST /api/navigation/point. */
export function bearingMillidegFromCenter(dx: number, dy: number): number {
  if (dx === 0 && dy === 0) return 0;
  const raw = Math.round(((Math.atan2(dy, dx) * 180) / Math.PI) * 1000);
  return ((raw % 360_000) + 360_000) % 360_000;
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
