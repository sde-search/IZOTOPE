import { describe, expect, it } from 'vitest';
import type { FuelState, RadarContactSubstance } from '../api/types';
import {
  contactSourceLabel,
  formatBearingDistance,
  formatEtaForDistance,
  formatSharePercent,
  fuelNeededForFlight,
  planFlightFuel,
  prepareComposition,
} from './contactMath';

function fuel(
  protium: string,
  cargoProtium: string,
  burnPerHour = '410',
  tankCapacity = '50000',
): Pick<FuelState, 'protium' | 'cargoProtium' | 'burnPerHour' | 'tankCapacity'> {
  return { protium, cargoProtium, burnPerHour, tankCapacity };
}

describe('contactMath', () => {
  it('computes ETA and BigInt fuel needed for a flight', () => {
    const eta = 5058n; // ~1 ч 24 м 18 с
    expect(fuelNeededForFlight('410', eta)).toBe(577n); // ceil(410*5058/3600)=577
    expect(fuelNeededForFlight('0', eta)).toBe(0n);
    expect(fuelNeededForFlight('410', 0n)).toBe(0n);
    expect(formatEtaForDistance(0, 42)).toBe('На месте');
    expect(formatEtaForDistance(100, 0)).toBe('Нет двигателя');
  });

  it('plans tank / cargo transfer / drift shortage', () => {
    const eta = 5058n;
    const fromTank = planFlightFuel(fuel('1000', '0'), eta);
    expect(fromTank.status).toBe('tank');
    expect(fromTank.text).toBe('Хватит из бака');

    const fromCargo = planFlightFuel(fuel('100', '1000'), eta);
    expect(fromCargo.status).toBe('transfer');
    expect(fromCargo.transferFromCargo).toBe(477n);
    expect(fromCargo.text).toBe('Нужна перекачка из трюма +477');

    const shortage = planFlightFuel(fuel('100', '50'), eta);
    expect(shortage.status).toBe('shortage');
    expect(shortage.text).toBe('НЕ ХВАТИТ — ДРЕЙФ');

    const tooBigForTank = planFlightFuel(fuel('100', '1000', '410', '500'), eta);
    expect(tooBigForTank.status).toBe('shortage');
    expect(tooBigForTank.needed).toBe(577n);

    expect(planFlightFuel(null, eta)).toMatchObject({ status: 'unknown', text: 'Нет данных о топливе' });
    expect(planFlightFuel(fuel('100', '0', '0'), eta)).toMatchObject({ status: 'tank', text: 'Расход не задан' });
    expect(planFlightFuel(fuel('100', '0'), null)).toMatchObject({ status: 'no_engine', text: 'Нет двигателя' });
  });

  it('formats distance/bearing and parses discovered target composition', () => {
    expect(formatBearingDistance(1420, 142.5, 'ед./ч')).toBe('1 420 ед. · 142.5°');
    expect(contactSourceLabel('charted')).toBe('Обнаружено сканером');
    expect(contactSourceLabel('own')).toBe('Свой объект');
    expect(formatSharePercent(600)).toBe('60.0%');

    const rows: RadarContactSubstance[] = [
      { substanceId: '101', name: 'T1_Protium', tier: 1, amount: '1000000', sharePermille: 600 },
      { substanceId: '206', name: 'T2_Helios', tier: 2, amount: '400', sharePermille: 400 },
    ];
    const prepared = prepareComposition(rows);
    expect(prepared).toHaveLength(2);
    expect(prepared[0]).toMatchObject({
      tierLabel: 'T1', amount: '1M', amountExact: '1 000 000', sharePercent: '60.0%', shareWidthPercent: 60,
    });
    expect(prepared[1]).toMatchObject({
      tierLabel: 'T2', amount: '400', amountExact: '400', sharePercent: '40.0%', shareWidthPercent: 40,
    });
    expect(prepareComposition([])).toEqual([]);
  });
});
