import type { PolarContact, PolarObserver } from '../api/types';
import { worldToScreen } from './radarMath';
import type { OrbitShift } from './orbitInterpolation';

export interface ScreenPoint {
  x: number;
  y: number;
}

export interface FlightVectorGeometry {
  from: ScreenPoint;
  /** Реальная точка назначения (может быть за пределами окна). */
  to: ScreenPoint;
  /** Конец видимого отрезка внутри окна с отступом 18 px (Liang–Barsky). */
  end: ScreenPoint;
  clipped: boolean;
  headingDeg: number;
  dirX: number;
  dirY: number;
  lengthPx: number;
  rawLengthPx: number;
  targetGlyph: string | null;
  targetEntityId: string | null;
  targetName: string | null;
  label: string;
}

export interface FlightVectorOptions {
  /** Сдвиг наблюдателя между снимками (мировые единицы), как в motionInterpolation. */
  motionShift?: { dx: number; dy: number } | null;
  orbitShifts?: Map<string, OrbitShift> | null;
}

const VIEW_PADDING_PX = 18;

function normalizeDeg(deg: number): number {
  if (!Number.isFinite(deg)) return 0;
  const value = deg % 360;
  return value < 0 ? value + 360 : value;
}

function parseDistance(value: string | number | null | undefined): number | null {
  if (value == null) return null;
  const n = typeof value === 'number' ? value : Number(value);
  return Number.isFinite(n) && n >= 0 ? n : null;
}

/**
 * Liang–Barsky: обрезает отрезок from→to прямоугольником окна с отступом padding.
 * Корабль (from) обычно в центре окна; возвращается точка выхода луча к краю.
 */
export function clampSegmentToViewport(
  from: ScreenPoint,
  to: ScreenPoint,
  width: number,
  height: number,
  padding = VIEW_PADDING_PX,
): { end: ScreenPoint; clipped: boolean } {
  const safeW = Number.isFinite(width) && width > 0 ? width : 1;
  const safeH = Number.isFinite(height) && height > 0 ? height : 1;
  const pad = Math.max(0, Math.min(padding, safeW / 2, safeH / 2));
  const minX = pad;
  const maxX = safeW - pad;
  const minY = pad;
  const maxY = safeH - pad;
  if (![from.x, from.y, to.x, to.y].every(Number.isFinite)) {
    return { end: { ...from }, clipped: true };
  }
  const dx = to.x - from.x;
  const dy = to.y - from.y;
  let t0 = 0;
  let t1 = 1;
  const clip = (p: number, q: number): boolean => {
    if (p === 0) return q >= 0;
    const r = q / p;
    if (p < 0) {
      if (r > t1) return false;
      if (r > t0) t0 = r;
    } else {
      if (r < t0) return false;
      if (r < t1) t1 = r;
    }
    return true;
  };
  const intersects = clip(-dx, from.x - minX)
    && clip(dx, maxX - from.x)
    && clip(-dy, from.y - minY)
    && clip(dy, maxY - from.y);
  if (!intersects || t1 < 0 || t0 > 1) {
    return { end: { ...from }, clipped: true };
  }
  const endT = Math.max(0, Math.min(1, t1));
  const end = {
    x: from.x + dx * endT,
    y: from.y + dy * endT,
  };
  const insideTo = to.x >= minX && to.x <= maxX && to.y >= minY && to.y <= maxY;
  return { end, clipped: !insideTo || t1 < 1 - 1e-9 };
}

function contactPosition(
  contact: PolarContact,
  cx: number,
  cy: number,
  scale: number,
  observer: PolarObserver,
  options: FlightVectorOptions,
): ScreenPoint {
  const pos = worldToScreen(cx, cy, scale, contact.bearingDeg, contact.distance);
  const self = Boolean(contact.entityId && contact.entityId === observer.entityId);
  const shiftX = (options.motionShift?.dx ?? 0) * scale;
  const shiftY = (options.motionShift?.dy ?? 0) * scale;
  if (!self) {
    pos.x -= shiftX;
    pos.y -= shiftY;
  }
  const orbitShift = options.orbitShifts?.get(contact.entityId ?? contact.glyph);
  if (orbitShift) {
    pos.x += orbitShift.dx * scale;
    pos.y += orbitShift.dy * scale;
  }
  return pos;
}

/**
 * Единый пунктирный маршрут «корабль → точка назначения».
 * target: контакт по targetEntityId/targetGlyph (с orbit/motion сдвигами), иначе targetBearingDeg/targetDistance;
 * heading: headingDeg × remainingDistance. Без фиксированной 84–140 px заглушки.
 */
export function flightVectorGeometry(
  observer: PolarObserver | null | undefined,
  contacts: PolarContact[],
  cx: number,
  cy: number,
  scale: number,
  width: number,
  height: number,
  options: FlightVectorOptions = {},
): FlightVectorGeometry | null {
  if (!observer?.inTransit) return null;
  const shiftX = (options.motionShift?.dx ?? 0) * scale;
  const shiftY = (options.motionShift?.dy ?? 0) * scale;
  const headingRaw = observer.headingDeg;
  const observerHeading = typeof headingRaw === 'number' && Number.isFinite(headingRaw)
    ? normalizeDeg(headingRaw)
    : null;
  const speed = observer.speed ?? observer.maxSpeed ?? 0;

  let rawDestination: ScreenPoint | null = null;
  let targetGlyph: string | null = observer.targetGlyph ?? null;
  let targetEntityId: string | null = observer.targetEntityId ?? null;
  let targetName: string | null = observer.targetName ?? null;

  if (observer.courseMode === 'target') {
    const match = (observer.targetEntityId
      ? contacts.find((item) => item.entityId === observer.targetEntityId)
      : undefined)
      ?? (observer.targetGlyph
        ? contacts.find((item) => item.glyph === observer.targetGlyph)
        : undefined)
      ?? null;
    if (match) {
      rawDestination = contactPosition(match, cx, cy, scale, observer, options);
      targetGlyph = match.glyph ?? targetGlyph;
      targetEntityId = match.entityId ?? targetEntityId;
      targetName = match.name ?? targetName;
    } else if (
      typeof observer.targetBearingDeg === 'number'
      && Number.isFinite(observer.targetBearingDeg)
      && typeof observer.targetDistance === 'number'
      && Number.isFinite(observer.targetDistance)
      && observer.targetDistance >= 0
    ) {
      rawDestination = worldToScreen(cx, cy, scale, observer.targetBearingDeg, observer.targetDistance);
      rawDestination.x -= shiftX;
      rawDestination.y -= shiftY;
    } else if (observerHeading != null) {
      const remaining = parseDistance(observer.remainingDistance);
      if (remaining != null && remaining > 0) {
        rawDestination = worldToScreen(cx, cy, scale, observerHeading, remaining);
        rawDestination.x -= shiftX;
        rawDestination.y -= shiftY;
      }
    }
  } else if (observer.courseMode === 'heading') {
    const heading = observerHeading;
    if (heading != null) {
      const remaining = parseDistance(observer.remainingDistance)
        ?? parseDistance(observer.targetDistance);
      if (remaining != null && remaining > 0) {
        rawDestination = worldToScreen(cx, cy, scale, heading, remaining);
        rawDestination.x -= shiftX;
        rawDestination.y -= shiftY;
      }
    }
    targetGlyph = null;
    targetEntityId = null;
    targetName = null;
  }

  if (!rawDestination) return null;
  const from: ScreenPoint = { x: cx, y: cy };
  const rawDx = rawDestination.x - from.x;
  const rawDy = rawDestination.y - from.y;
  const rawLengthPx = Math.hypot(rawDx, rawDy);
  if (!(rawLengthPx > 1e-6)) return null;
  const dirX = rawDx / rawLengthPx;
  const dirY = rawDy / rawLengthPx;
  const routeBearing = normalizeDeg((Math.atan2(rawDy, rawDx) * 180) / Math.PI);
  const headingDeg = observerHeading ?? routeBearing;
  const clamped = clampSegmentToViewport(from, rawDestination, width, height);
  const lengthPx = Math.hypot(clamped.end.x - from.x, clamped.end.y - from.y);
  return {
    from,
    to: rawDestination,
    end: clamped.end,
    clipped: clamped.clipped,
    headingDeg,
    dirX,
    dirY,
    lengthPx,
    rawLengthPx,
    targetGlyph,
    targetEntityId,
    targetName,
    label: `КУРС ${Math.round(headingDeg)}° · ${speed} ед./ч`,
  };
}

export const VIEW_ROUTE_PADDING_PX = VIEW_PADDING_PX;
