export interface ObserverMotionInput {
  inTransit?: boolean;
  speed?: number | null;
  headingDeg?: number | null;
  subUnitPermille?: number | null;
}

export interface MotionShift {
  /** Смещение наблюдателя в мировых единицах по направлению headingDeg. */
  dx: number;
  dy: number;
  /** Полное суб-единичное смещение в мировых единицах (0..1.5). */
  totalSubUnits: number;
}

const MAX_EXTRAPOLATION_SECONDS = 15;
const MAX_TOTAL_SUB_UNITS = 1.5;

function clamp(value: number, min: number, max: number): number {
  return Math.max(min, Math.min(max, value));
}

/**
 * Дробное смещение корабля между целочисленными тиками: subUnitPermille из
 * DistRemainder + экстраполяция по speed/heading от момента снимка (до 15 с).
 * Соглашение осей: 0°=+X (вправо), 90°=+Y (вниз) — как в PolarProjection/worldToScreen.
 */
export function computeObserverSubUnitShift(
  observer: ObserverMotionInput | null | undefined,
  snapshotUtcMs: number,
  nowMs: number,
): MotionShift {
  const speed = Number(observer?.speed ?? 0);
  const heading = Number(observer?.headingDeg);
  if (
    !observer?.inTransit
    || !Number.isFinite(speed)
    || speed <= 0
    || observer.headingDeg == null
    || !Number.isFinite(heading)
  ) {
    return { dx: 0, dy: 0, totalSubUnits: 0 };
  }
  const rawBase = Number(observer.subUnitPermille ?? 0);
  const baseSubUnits = Number.isFinite(rawBase) ? clamp(rawBase / 1000, 0, 0.999) : 0;
  const elapsedRaw = Number.isFinite(snapshotUtcMs) && Number.isFinite(nowMs)
    ? (nowMs - snapshotUtcMs) / 1000
    : 0;
  const elapsedSec = clamp(elapsedRaw, 0, MAX_EXTRAPOLATION_SECONDS);
  const totalSubUnits = Math.min(
    MAX_TOTAL_SUB_UNITS,
    baseSubUnits + (speed * elapsedSec) / 3600,
  );
  const rad = (heading * Math.PI) / 180;
  return {
    dx: Math.cos(rad) * totalSubUnits,
    dy: Math.sin(rad) * totalSubUnits,
    totalSubUnits,
  };
}
