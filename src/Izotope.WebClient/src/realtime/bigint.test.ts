import { describe, expect, it } from 'vitest';
import {
  formatDuration,
  formatExact,
  formatSignedCompact,
  formatUInt128,
  interpolateBigInt,
  parseBigInt,
} from './bigint';

describe('BigInt formatting', () => {
  it('formats UInt128 strings without Number()', () => {
    const huge = '1234567890123456789012345678901';
    expect(formatUInt128(huge)).toBe('1.2No');
    expect(formatUInt128('0')).toBe('0');
    expect(formatUInt128('999')).toBe('999');
    expect(formatUInt128('1000')).toBe('1K');
    expect(formatUInt128('14200')).toBe('14.2K');
    expect(formatUInt128('-2500')).toBe('-2.5K');
  });

  it('formats exact grouped digits and signed deltas', () => {
    expect(formatExact('1234567')).toBe('1 234 567');
    expect(formatExact(-42n)).toBe('-42');
    expect(formatSignedCompact(14200n)).toBe('+14.2K');
    expect(formatSignedCompact(-1000n)).toBe('-1K');
    expect(formatSignedCompact(0n)).toBe('0');
  });

  it('parses invalid input safely', () => {
    expect(parseBigInt('not-a-number')).toBe(0n);
    expect(parseBigInt('42')).toBe(42n);
    expect(parseBigInt(123)).toBe(123n);
  });

  it('interpolates endpoints and midpoints losslessly for 128-bit values', () => {
    const from = 10n ** 30n;
    const to = from + 9_999_999n;
    expect(interpolateBigInt(from, to, 0)).toBe(from);
    expect(interpolateBigInt(from, to, 1)).toBe(to);
    expect(interpolateBigInt(from, to, -1)).toBe(from);
    expect(interpolateBigInt(from, to, 2)).toBe(to);
    const mid = interpolateBigInt(from, to, 0.5);
    expect(mid).toBe(from + 4_999_999n);
    expect(mid >= from && mid <= to).toBe(true);
  });

  it('formats durations', () => {
    expect(formatDuration(3661)).toBe('0 д 1 ч 1 мин 1 с');
    expect(formatDuration(-5)).toBe('0 д 0 ч 0 мин 0 с');
  });
});
