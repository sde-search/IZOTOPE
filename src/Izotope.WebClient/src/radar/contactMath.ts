import type { FuelState, PolarSnapshot, RadarContactSubstance } from '../api/types';
import { formatExact, formatUInt128, parseBigInt } from '../realtime/bigint';
import { computeEtaSeconds, formatEta } from './shipStatusMath';

export type FuelPlanStatus = 'tank' | 'transfer' | 'shortage' | 'no_engine' | 'unknown';

export interface FlightFuelPlan {
  needed: bigint;
  status: FuelPlanStatus;
  transferFromCargo: bigint;
  text: string;
}

/** Сколько Protium 101 нужно на перелёт: ceil(burnPerHour * etaSeconds / 3600). */
export function fuelNeededForFlight(burnPerHour: string | bigint, etaSeconds: bigint | null): bigint {
  if (etaSeconds === null || etaSeconds <= 0n) return 0n;
  const burn = parseBigInt(burnPerHour);
  if (burn <= 0n) return 0n;
  return (burn * etaSeconds + 3599n) / 3600n;
}

type FlightFuelInput = Pick<FuelState, 'protium' | 'cargoProtium' | 'burnPerHour' | 'tankCapacity'>;

/** Оценка топлива на перелёт: нет двигателя/данных → бак → ёмкость бака → перекачка из трюма → дрейф. */
export function planFlightFuel(fuel: FlightFuelInput | null, etaSeconds: bigint | null): FlightFuelPlan {
  if (etaSeconds === null) {
    return { needed: 0n, status: 'no_engine', transferFromCargo: 0n, text: 'Нет двигателя' };
  }
  if (!fuel) {
    return { needed: 0n, status: 'unknown', transferFromCargo: 0n, text: 'Нет данных о топливе' };
  }
  const burn = parseBigInt(fuel.burnPerHour);
  if (etaSeconds <= 0n) {
    return { needed: 0n, status: 'tank', transferFromCargo: 0n, text: 'Хватит из бака' };
  }
  if (burn <= 0n) {
    return { needed: 0n, status: 'tank', transferFromCargo: 0n, text: 'Расход не задан' };
  }

  const needed = (burn * etaSeconds + 3599n) / 3600n;
  const fill = parseBigInt(fuel.protium);
  const cargo = parseBigInt(fuel.cargoProtium);
  const capacity = parseBigInt(fuel.tankCapacity);
  if (fill >= needed) {
    return { needed, status: 'tank', transferFromCargo: 0n, text: 'Хватит из бака' };
  }
  if (capacity > 0n && needed > capacity) {
    return { needed, status: 'shortage', transferFromCargo: 0n, text: 'НЕ ХВАТИТ — ДРЕЙФ' };
  }
  if (fill + cargo >= needed) {
    const transfer = needed - fill;
    return {
      needed,
      status: 'transfer',
      transferFromCargo: transfer,
      text: `Нужна перекачка из трюма +${formatExact(transfer)}`,
    };
  }
  return { needed, status: 'shortage', transferFromCargo: 0n, text: 'НЕ ХВАТИТ — ДРЕЙФ' };
}

/** Оценка сгоревшего топлива за часы полёта (для drag-подписи и нижней строки радара). */
export function estimateBurnForHours(
  snapshot: PolarSnapshot | null,
  fuel: FuelState | null | undefined,
  hours: number,
): string {
  if (!snapshot || !fuel?.burnPerHour) return '0';
  return formatUInt128(parseBigInt(fuel.burnPerHour) * BigInt(Math.max(0, Math.round(hours))));
}

export function formatEtaForDistance(distance: number, maxSpeed: number): string {
  const rounded = BigInt(Math.max(0, Math.round(Number.isFinite(distance) ? distance : 0)));
  return formatEta(computeEtaSeconds(rounded, maxSpeed));
}

export function formatBearingDistance(distance: number, bearingDeg: number, speedUnit = 'ед./ч'): string {
  const unit = speedUnit.endsWith('/ч') ? speedUnit.slice(0, -2) : speedUnit || 'ед.';
  const distanceText = formatExact(Math.max(0, Math.round(Number.isFinite(distance) ? distance : 0)));
  const bearing = Number.isFinite(bearingDeg) ? bearingDeg.toFixed(1) : '0.0';
  return `${distanceText} ${unit} · ${bearing}°`;
}

export function contactSourceLabel(source: string): string {
  if (source === 'own') return 'Свой объект';
  if (source === 'charted') return 'Обнаружено сканером';
  if (source === 'passive') return 'Контакт вплотную';
  return 'Эхо сканера';
}

export function formatSharePercent(sharePermille: number): string {
  const safe = Number.isFinite(sharePermille) ? Math.max(0, Math.min(1000, sharePermille)) : 0;
  return `${(safe / 10).toFixed(1)}%`;
}

export interface CompositionDisplayRow {
  substanceId: string;
  name: string;
  tierLabel: string;
  amount: string;
  amountExact: string;
  sharePercent: string;
  shareWidthPercent: number;
}

/** Нормализация состава открытой цели для карточки (BigInt-строки не теряют точность). */
export function prepareComposition(rows: RadarContactSubstance[] | undefined): CompositionDisplayRow[] {
  if (!rows?.length) return [];
  return rows.map((row) => {
    const amount = parseBigInt(row.amount);
    const share = Math.max(0, Math.min(1000, Number.isFinite(row.sharePermille) ? row.sharePermille : 0));
    return {
      substanceId: row.substanceId,
      name: row.name || `?${row.substanceId}`,
      tierLabel: row.tier >= 0 ? `T${row.tier}` : '—',
      amount: formatUInt128(amount),
      amountExact: formatExact(amount),
      sharePercent: formatSharePercent(share),
      shareWidthPercent: share / 10,
    };
  });
}
