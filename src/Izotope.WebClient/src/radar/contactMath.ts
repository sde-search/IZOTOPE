import type { FuelState, RadarContactSubstance } from '../api/types';
import { formatExact, formatUInt128, parseBigInt } from '../realtime/bigint';
import { computeEtaSeconds, formatEta } from './shipStatusMath';

export interface FlightFuelPlan {
  needed: bigint;
  status: 'tank' | 'transfer' | 'shortage';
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

/** Оценка топлива на перелёт: бак → перекачка из трюма → не хватит. */
export function planFlightFuel(
  fuel: Pick<FuelState, 'protium' | 'cargoProtium' | 'burnPerHour'> | null,
  etaSeconds: bigint | null,
): FlightFuelPlan {
  const needed = fuelNeededForFlight(fuel?.burnPerHour ?? '0', etaSeconds);
  const fill = parseBigInt(fuel?.protium ?? '0');
  const cargo = parseBigInt(fuel?.cargoProtium ?? '0');
  if (needed <= 0n || fill >= needed) {
    return { needed, status: 'tank', transferFromCargo: 0n, text: 'Хватит из бака' };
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
