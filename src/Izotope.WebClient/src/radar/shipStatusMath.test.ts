import { describe, expect, it } from 'vitest';
import {
  computeEtaSeconds,
  formatEta,
  formatFlowLine,
  formatPerTick,
  formatShortDuration,
  planetPositionLabel,
  shipBadges,
  timeToEmptySeconds,
  timeToFullSeconds,
} from './shipStatusMath';

describe('shipStatusMath', () => {
  it('computes ETA from BigInt distance and speed', () => {
    // 42 ед/ч: 1 ч 24 м 15 с = 5055 с -> 42 * 5055 / 3600 = 58.97 -> ceil 59 ед
    const seconds = computeEtaSeconds('59', 42);
    expect(seconds).toBe(5058n);
    expect(formatEta(seconds)).toBe('~1 ч 24 м 18 с');
    expect(formatEta(computeEtaSeconds('0', 42))).toBe('На месте');
    expect(formatEta(computeEtaSeconds('100', 0))).toBe('Нет двигателя');
    expect(formatEta(null)).toBe('Нет двигателя');
  });

  it('formats per-tick flow and time to drift', () => {
    expect(formatPerTick(1420n)).toBe('0.39');
    expect(formatPerTick(850n)).toBe('0.24');
    expect(formatFlowLine('1420', 'burn')).toBe('Расход: -1 420/ч (-0.39/тик)');
    expect(formatFlowLine('850', 'harvest')).toBe('Сбор: +850/ч (+0.24/тик)');
    expect(timeToEmptySeconds('1000', '410')).toBe((1000n * 3600n) / 410n);
    expect(timeToEmptySeconds('1000', '0')).toBeNull();
    expect(timeToFullSeconds('1000', '200', '400')).toBe(7200n);
    expect(formatShortDuration(13320n)).toBe('3 ч 42 м');
  });

  it('formats planet landing/orbit position labels', () => {
    expect(planetPositionLabel('landed', 'Луна-1')).toBe('НА ПЛАНЕТЕ · Луна-1');
    expect(planetPositionLabel('orbit', 'Луна-1')).toBe('НА ОРБИТЕ · Луна-1');
    expect(planetPositionLabel('landed', null)).toBe('НА ПЛАНЕТЕ');
    expect(planetPositionLabel('space', 'Луна-1')).toBeNull();
    expect(planetPositionLabel(undefined, null)).toBeNull();
  });

  it('derives active status badges including drift and idle', () => {
    expect(shipBadges({
      inTransit: false, fuelEmpty: false, miningActive: false,
      craftActive: false, constructionActive: false, aiRunning: false,
    }).map((item) => item.label)).toEqual(['СТОЯНКА']);

    const active = shipBadges({
      inTransit: true, fuelEmpty: true, miningActive: true,
      craftActive: true, constructionActive: true, aiRunning: true,
    });
    expect(active.map((item) => item.label)).toEqual([
      'В ПОЛЁТЕ', 'ДРЕЙФ (НЕТ ТОПЛИВА)', 'ДОБЫЧА', 'КРАФТ', 'СТРОЙКА', 'ИИ АКТИВЕН',
    ]);
    expect(active.find((item) => item.id === 'drift')?.tone).toBe('danger');
  });
});

describe('observerSpeedView', () => {
  it('reports zero current speed while idle and actual speed in transit', async () => {
    const { observerSpeedView } = await import('./shipStatusMath');
    expect(observerSpeedView({ inTransit: false, speed: 9, maxSpeed: 9 }))
      .toEqual({ inTransit: false, current: 0, max: 9 });
    expect(observerSpeedView({ inTransit: true, speed: 7, maxSpeed: 7 }))
      .toEqual({ inTransit: true, current: 7, max: 7 });
    expect(observerSpeedView(null)).toEqual({ inTransit: false, current: 0, max: 0 });
  });
});
