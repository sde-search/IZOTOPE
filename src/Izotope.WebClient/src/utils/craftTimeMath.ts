import { parseBigInt, type BigIntLike } from '../realtime/bigint';

/** Точное время до окончания крафта в секундах (ceil(mass * 3600 / ratePerHour)). */
export function craftRemainingSeconds(
  remainingMass: BigIntLike,
  ratePerHour: BigIntLike,
): bigint | null {
  const mass = parseBigInt(remainingMass);
  const rate = parseBigInt(ratePerHour);
  if (mass <= 0n) return 0n;
  if (rate <= 0n) return null;
  return (mass * 3600n + rate - 1n) / rate;
}

/** Точное время строительства в секундах по массе, скорости за тик и единице тика. */
export function constructionRemainingSeconds(
  remainingMass: BigIntLike,
  ratePerTick: BigIntLike,
  tickUnit: string,
): bigint | null {
  const mass = parseBigInt(remainingMass);
  const rate = parseBigInt(ratePerTick);
  if (mass <= 0n) return 0n;
  if (rate <= 0n) return null;
  const secondsPerTick = tickUnit === 'day' ? 86_400n : 3_600n;
  return (mass * secondsPerTick + rate - 1n) / rate;
}

/** Расчётный общий расход топлива за длительность (ceil(burnPerHour * seconds / 3600)). */
export function estimatedFuelTotal(
  durationSeconds: bigint | null,
  burnPerHour: BigIntLike,
): bigint {
  const seconds = durationSeconds ?? 0n;
  const burn = parseBigInt(burnPerHour);
  if (seconds <= 0n || burn <= 0n) return 0n;
  return (burn * seconds + 3599n) / 3600n;
}

/**
 * Компактный формат времени без ведущих нулевых компонентов:
 * 3 мин 13 с, 1 ч 12 мин 5 с, 2 д 4 ч 10 мин; null/неизвестно — «—».
 */
export function formatCompactDuration(seconds: bigint | null): string {
  if (seconds == null) return '—';
  if (seconds <= 0n) return '0 с';
  const days = seconds / 86_400n;
  const restDays = seconds % 86_400n;
  const hours = restDays / 3_600n;
  const restHours = restDays % 3_600n;
  const minutes = restHours / 60n;
  const secs = restHours % 60n;
  if (days > 0n) return `${days.toString()} д ${hours.toString()} ч ${minutes.toString()} мин`;
  if (hours > 0n) return `${hours.toString()} ч ${minutes.toString()} мин ${secs.toString()} с`;
  if (minutes > 0n) return `${minutes.toString()} мин ${secs.toString()} с`;
  return `${secs.toString()} с`;
}
