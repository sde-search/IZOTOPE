import { describe, expect, it } from 'vitest';
import {
  constructionRemainingSeconds,
  craftRemainingSeconds,
  estimatedFuelTotal,
  formatCompactDuration,
} from './craftTimeMath';

describe('craftTimeMath', () => {
  it('computes exact craft seconds from mass and hourly effective rate', () => {
    expect(craftRemainingSeconds('6', '112')).toBe(193n);
    expect(craftRemainingSeconds('3', '112')).toBe(97n);
    expect(craftRemainingSeconds('11', '112')).toBe(354n);
    expect(formatCompactDuration(craftRemainingSeconds('6', '112'))).toBe('3 мин 13 с');
    expect(formatCompactDuration(craftRemainingSeconds('3', '112'))).toBe('1 мин 37 с');
    expect(formatCompactDuration(craftRemainingSeconds('11', '112'))).toBe('5 мин 54 с');
  });

  it('handles zero rate safely and compact day/hour formatting', () => {
    expect(craftRemainingSeconds('6', '0')).toBeNull();
    expect(formatCompactDuration(null)).toBe('—');
    expect(formatCompactDuration(0n)).toBe('0 с');
    expect(formatCompactDuration(4325n)).toBe('1 ч 12 мин 5 с');
    expect(formatCompactDuration(187800n)).toBe('2 д 4 ч 10 мин');
    expect(craftRemainingSeconds('0', '0')).toBe(0n);
  });

  it('computes construction seconds from tick rate and tick unit', () => {
    expect(constructionRemainingSeconds('250', '100', 'hour')).toBe(9000n);
    expect(formatCompactDuration(constructionRemainingSeconds('250', '100', 'hour'))).toBe('2 ч 30 мин 0 с');
    expect(constructionRemainingSeconds('11', '100', 'hour')).toBe(396n);
    expect(formatCompactDuration(constructionRemainingSeconds('11', '100', 'hour'))).toBe('6 мин 36 с');
    expect(constructionRemainingSeconds('100', '100', 'day')).toBe(86400n);
    expect(constructionRemainingSeconds('100', '0', 'hour')).toBeNull();
  });

  it('estimates total fuel consumption over production time', () => {
    expect(estimatedFuelTotal(193n, '4')).toBe(1n);
    expect(estimatedFuelTotal(354n, '4')).toBe(1n);
    expect(estimatedFuelTotal(900n, '4')).toBe(1n);
    expect(estimatedFuelTotal(901n, '4')).toBe(2n);
    expect(estimatedFuelTotal(9000n, '4')).toBe(10n);
    expect(estimatedFuelTotal(null, '4')).toBe(0n);
    expect(estimatedFuelTotal(3600n, '0')).toBe(0n);
  });
});
