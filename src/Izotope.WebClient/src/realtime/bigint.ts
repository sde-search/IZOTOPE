/** Strict BigInt helpers for UInt128 values coming from the server as strings. */

export type BigIntLike = string | number | bigint | null | undefined;

export function parseBigInt(value: BigIntLike, fallback: bigint = 0n): bigint {
  if (typeof value === 'bigint') return value;
  if (typeof value === 'number') {
    if (!Number.isFinite(value)) return fallback;
    return BigInt(Math.trunc(value));
  }
  if (typeof value !== 'string') return fallback;
  const trimmed = value.trim();
  if (!/^[+-]?\d+$/.test(trimmed)) return fallback;
  try {
    return BigInt(trimmed);
  } catch {
    return fallback;
  }
}

export function formatExact(value: BigIntLike): string {
  const integer = parseBigInt(value);
  const sign = integer < 0n ? '-' : '';
  const digits = (integer < 0n ? -integer : integer).toString();
  return sign + digits.replace(/\B(?=(\d{3})+(?!\d))/g, ' ');
}

const SUFFIXES: ReadonlyArray<[bigint, string]> = [
  [10n ** 36n, 'Ud'],
  [10n ** 33n, 'Dc'],
  [10n ** 30n, 'No'],
  [10n ** 27n, 'Oc'],
  [10n ** 24n, 'Sp'],
  [10n ** 21n, 'Sx'],
  [10n ** 18n, 'Qi'],
  [10n ** 15n, 'Qa'],
  [10n ** 12n, 'T'],
  [10n ** 9n, 'B'],
  [10n ** 6n, 'M'],
  [10n ** 3n, 'K'],
];

/**
 * Compact UInt128 rendering with one decimal via integer math (no Number(value)).
 * Values below 1000 are returned exactly.
 */
export function formatUInt128(value: BigIntLike): string {
  const integer = parseBigInt(value);
  const negative = integer < 0n;
  const abs = negative ? -integer : integer;
  if (abs < 1000n) return (negative ? '-' : '') + abs.toString();

  for (const [unit, suffix] of SUFFIXES) {
    if (abs < unit) continue;
    const whole = abs / unit;
    const fraction = ((abs % unit) * 10n) / unit;
    const body = fraction > 0n ? `${whole}.${fraction}` : whole.toString();
    return `${negative ? '-' : ''}${body}${suffix}`;
  }
  return (negative ? '-' : '') + abs.toString();
}

export function formatSignedCompact(delta: bigint): string {
  if (delta === 0n) return '0';
  return (delta > 0n ? '+' : '') + formatUInt128(delta);
}

/**
 * BigInt interpolation using fixed-point [0..1_000_000] t; safe for 128-bit deltas.
 */
export function interpolateBigInt(from: bigint, to: bigint, t: number): bigint {
  const clamped = Number.isFinite(t) ? Math.min(1, Math.max(0, t)) : 0;
  if (clamped <= 0) return from;
  if (clamped >= 1) return to;
  const scale = 1_000_000n;
  const fixed = BigInt(Math.round(clamped * 1_000_000));
  const diff = to - from;
  return from + (diff * fixed) / scale;
}

/** Convert duration seconds to "N д N ч N мин N с" (non-negative). */
export function formatDuration(totalSeconds: number): string {
  const seconds = Math.max(0, Math.floor(Number.isFinite(totalSeconds) ? totalSeconds : 0));
  const d = Math.floor(seconds / 86400);
  const h = Math.floor((seconds % 86400) / 3600);
  const m = Math.floor((seconds % 3600) / 60);
  const s = seconds % 60;
  return `${d} д ${h} ч ${m} мин ${s} с`;
}
