import { describe, expect, it } from 'vitest';
import { median } from './signalr';

describe('signalr helpers', () => {
  it('returns median of time samples', () => {
    expect(median([])).toBe(0);
    expect(median([5, 1, 3])).toBe(3);
    expect(median([10, 2, 8, 4])).toBe(8);
  });
});
