import { describe, expect, it } from 'vitest';
import { echoAlertSummary, signatureKindLabel } from './echoAlertMath';

describe('echoAlertMath', () => {
  it('maps signature classes to human kind labels and summary', () => {
    expect(signatureKindLabel('RockyPlanet')).toBe('ПЛАНЕТА');
    expect(signatureKindLabel('Star')).toBe('ЗВЕЗДА');
    expect(signatureKindLabel('Base')).toBe('БАЗА');
    expect(signatureKindLabel('unknown_mass')).toBe('СИГНАЛ');
    expect(echoAlertSummary({ kindLabel: 'ПЛАНЕТА', bearingDeg: 41.6 })).toBe('ОБНАРУЖЕНО · ПЛАНЕТА · 42°');
  });
});
