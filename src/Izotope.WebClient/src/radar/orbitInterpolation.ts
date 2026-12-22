import type { OrbitInfo, PolarContact } from '../api/types';

export const MAX_ORBIT_EXTRAPOLATION_SECONDS = 120;
const SECONDS_PER_GAME_HOUR = 3600;

export interface OrbitShift {
  /** Сдвиг планеты в мировых единицах: 0°=+X, 90°=+Y (вниз на экране). */
  dx: number;
  dy: number;
}

const ZERO: OrbitShift = { dx: 0, dy: 0 };

export function clampOrbitElapsedSec(elapsedSec: number): number {
  if (!Number.isFinite(elapsedSec)) return 0;
  return Math.max(0, Math.min(MAX_ORBIT_EXTRAPOLATION_SECONDS, elapsedSec));
}

/**
 * Угол планеты на орбите в радианах; повторяет OrbitMath.AngleUnits:
 * periodHours — период в игровых часах, epochTurn — эпоха в игровых часах,
 * phasePermille — начальная фаза 0..999, 0°=+X, рост угла к +Y.
 */
export function computeOrbitAngleRad(
  orbit: OrbitInfo | null | undefined,
  simSecondsExact: number,
): number {
  if (!orbit || !Number.isFinite(simSecondsExact)) return 0;
  const periodHours = Number(orbit.periodHours);
  const epochTurn = Number(orbit.epochTurn);
  const phasePermille = Number(orbit.phasePermille);
  if (!Number.isFinite(periodHours) || periodHours <= 0) return 0;
  const periodSeconds = periodHours * SECONDS_PER_GAME_HOUR;
  const epochSeconds = (Number.isFinite(epochTurn) ? epochTurn : 0) * SECONDS_PER_GAME_HOUR;
  const elapsed = simSecondsExact - epochSeconds;
  let rem = elapsed % periodSeconds;
  if (rem < 0) rem += periodSeconds;
  const turnFraction = rem / periodSeconds;
  const phaseFraction = Number.isFinite(phasePermille) ? phasePermille / 1000 : 0;
  const total = (turnFraction + phaseFraction) % 1;
  return (total < 0 ? total + 1 : total) * Math.PI * 2;
}

/**
 * Орбитальный сдвиг планеты от снимка к моменту snapshot + elapsedSec
 * (мировые единицы относительно наблюдателя). При отсутствии орбиты или
 * некорректных параметрах — нулевой сдвиг.
 */
export function computeInterpolatedPlanetOffset(
  contact: Pick<PolarContact, 'orbit' | 'bearingDeg' | 'distance'> | null | undefined,
  starContact: Pick<PolarContact, 'entityId' | 'bearingDeg' | 'distance'> | null | undefined,
  snapshotSimSeconds: number,
  elapsedSec: number,
): OrbitShift {
  const orbit = contact?.orbit ?? null;
  if (!contact || !orbit || !Number.isFinite(snapshotSimSeconds)) return ZERO;
  if (
    starContact?.entityId
    && orbit.starEntityId
    && starContact.entityId !== orbit.starEntityId
  ) {
    return ZERO;
  }
  const radius = Number(orbit.radius);
  if (!Number.isFinite(radius) || radius <= 0) return ZERO;
  const elapsed = clampOrbitElapsedSec(elapsedSec);
  if (elapsed <= 0) return ZERO;
  const a0 = computeOrbitAngleRad(orbit, snapshotSimSeconds);
  const a1 = computeOrbitAngleRad(orbit, snapshotSimSeconds + elapsed);
  return {
    dx: radius * (Math.cos(a1) - Math.cos(a0)),
    dy: radius * (Math.sin(a1) - Math.sin(a0)),
  };
}

/** Сдвиг контакта-планеты с учётом её родительской звезды из того же снимка. */
export function computeContactOrbitShift(
  contact: PolarContact,
  contacts: PolarContact[],
  snapshotSimSeconds: number,
  elapsedSec: number,
): OrbitShift {
  const orbit = contact.orbit;
  if (!orbit) return ZERO;
  const star = contacts.find((item) => item.entityId === orbit.starEntityId) ?? null;
  return computeInterpolatedPlanetOffset(contact, star, snapshotSimSeconds, elapsedSec);
}

export function orbitElapsedSecFromNow(
  snapshotServerUtcMs: number | null | undefined,
  nowMs: number,
): number {
  if (snapshotServerUtcMs == null || !Number.isFinite(snapshotServerUtcMs) || !Number.isFinite(nowMs)) {
    return 0;
  }
  return clampOrbitElapsedSec((nowMs - snapshotServerUtcMs) / 1000);
}

export function formatOrbitPeriodDays(periodHours: number): string {
  if (!Number.isFinite(periodHours) || periodHours <= 0) return '—';
  const days = periodHours / 24;
  const rounded = days >= 10 ? Math.round(days) : Number(days.toFixed(1));
  return `${rounded}д`;
}

export function formatOrbitSummary(orbit: OrbitInfo | null | undefined): string {
  if (!orbit) return '';
  return `R ${orbit.radius} ед. · период ${formatOrbitPeriodDays(orbit.periodHours)}`;
}

export function formatAtlasOrbit(orbit: OrbitInfo | null | undefined): string {
  if (!orbit) return '';
  return `R ${orbit.radius} · ${formatOrbitPeriodDays(orbit.periodHours)}`;
}
