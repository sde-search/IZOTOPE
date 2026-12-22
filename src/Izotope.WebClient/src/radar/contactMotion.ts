import type { PolarContact, PolarSnapshot } from '../api/types';
import { normalizeDeg } from './radarMath';

export interface PolarMotionFields {
  bearingRateMicroDegPerSec?: number | null;
  distanceRateMicroUnitsPerSec?: number | null;
  motionValidUntilUtc?: string | null;
}

export interface PolarPosition {
  bearingDeg: number;
  distance: number;
}

export const MOTION_RATE_SCALE = 1_000_000;

/**
 * Линейная экстраполяция полярной позиции между снапшотами по серверным
 * скоростям (микро-единицы/с). Никогда не уходит дальше motionValidUntilUtc
 * (граница игрового часа) и не уходит в отрицательную дистанцию.
 */
export function contactPositionAt(
  base: { bearingDeg: number; distance: number },
  motion: PolarMotionFields,
  baseUtc: string | null | undefined,
  nowMs: number,
): PolarPosition {
  const bearing = Number.isFinite(base.bearingDeg) ? base.bearingDeg : 0;
  const distance = Number.isFinite(base.distance) ? Math.max(0, base.distance) : 0;
  const bearingRate = Number.isFinite(motion.bearingRateMicroDegPerSec)
    ? Number(motion.bearingRateMicroDegPerSec)
    : 0;
  const distanceRate = Number.isFinite(motion.distanceRateMicroUnitsPerSec)
    ? Number(motion.distanceRateMicroUnitsPerSec)
    : 0;
  if ((bearingRate === 0 && distanceRate === 0) || !baseUtc || !motion.motionValidUntilUtc) {
    return { bearingDeg: normalizeDeg(bearing), distance };
  }
  const startMs = Date.parse(baseUtc);
  const endMs = Date.parse(motion.motionValidUntilUtc);
  if (!Number.isFinite(startMs) || !Number.isFinite(endMs) || endMs <= startMs) {
    return { bearingDeg: normalizeDeg(bearing), distance };
  }
  const elapsedSeconds = Math.min(
    Math.max(0, (nowMs - startMs) / 1000),
    (endMs - startMs) / 1000,
  );
  if (elapsedSeconds <= 0) {
    return { bearingDeg: normalizeDeg(bearing), distance };
  }
  const nextBearing = bearing + (bearingRate / MOTION_RATE_SCALE) * elapsedSeconds;
  const nextDistance = Math.max(0, distance + (distanceRate / MOTION_RATE_SCALE) * elapsedSeconds);
  return { bearingDeg: normalizeDeg(nextBearing), distance: nextDistance };
}

/** Позиция контакта в полярных координатах на момент nowMs (server time). */
export function contactPosition(
  contact: PolarContact,
  serverUtc: string | null | undefined,
  nowMs: number,
): PolarPosition {
  return contactPositionAt(contact, contact, serverUtc, nowMs);
}

/** Контакты с учётом экстраполяции на nowMs; новые снапшоты сбрасывают базу. */
export function displayContactsAt(
  snapshot: PolarSnapshot,
  nowMs: number,
): PolarContact[] {
  let changed = false;
  const next = snapshot.contacts.map((contact) => {
    const pos = contactPositionAt(contact, contact, snapshot.serverUtc, nowMs);
    if (pos.bearingDeg === contact.bearingDeg && pos.distance === contact.distance) return contact;
    changed = true;
    return { ...contact, bearingDeg: pos.bearingDeg, distance: pos.distance };
  });
  return changed ? next : snapshot.contacts;
}
