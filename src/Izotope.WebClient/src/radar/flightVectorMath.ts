import type { PolarContact, PolarObserver } from '../api/types';
import { worldToScreen } from './radarMath';

export interface FlightVectorGeometry {
  from: { x: number; y: number };
  to: { x: number; y: number };
  headingDeg: number;
  dirX: number;
  dirY: number;
  lengthPx: number;
  targetGlyph: string | null;
  label: string;
}

export const MIN_VECTOR_PX = 84;
export const MAX_VECTOR_PX = 140;

/** Вектор полёта: всегда при inTransit и известном headingDeg (target или heading). */
export function flightVectorGeometry(
  observer: PolarObserver | null | undefined,
  contacts: PolarContact[],
  cx: number,
  cy: number,
  scale: number,
  width: number,
  height: number,
): FlightVectorGeometry | null {
  if (!observer?.inTransit) return null;
  const headingRaw = observer.headingDeg;
  const hasHeading = typeof headingRaw === 'number' && Number.isFinite(headingRaw);
  const match = observer.courseMode === 'target' && observer.targetGlyph
    ? contacts.find((item) => item.glyph === observer.targetGlyph) ?? null
    : null;
  if (!hasHeading && !match) return null;

  const heading = hasHeading ? headingRaw! : match!.bearingDeg;
  const headingDeg = ((heading % 360) + 360) % 360;
  const rad = (headingDeg * Math.PI) / 180;
  const dirX = Math.cos(rad);
  const dirY = Math.sin(rad);
  const speed = observer.inTransit ? (observer.speed ?? observer.maxSpeed ?? 0) : 0;
  const label = `КУРС ${Math.round(headingDeg)}° · ${speed} ед./ч`;

  if (match) {
    const to = worldToScreen(cx, cy, scale, match.bearingDeg, match.distance);
    const lengthPx = Math.hypot(to.x - cx, to.y - cy);
    return {
      from: { x: cx, y: cy }, to, headingDeg, dirX, dirY, lengthPx,
      targetGlyph: match.glyph, label,
    };
  }

  const screenLength = Math.max(MIN_VECTOR_PX, Math.min(MAX_VECTOR_PX, Math.min(width, height) * 0.12));
  return {
    from: { x: cx, y: cy },
    to: { x: cx + dirX * screenLength, y: cy + dirY * screenLength },
    headingDeg, dirX, dirY, lengthPx: screenLength, targetGlyph: null, label,
  };
}
