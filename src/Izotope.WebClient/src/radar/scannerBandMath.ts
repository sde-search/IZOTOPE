import type { PolarInterstellarScanner } from '../api/types';

/** Запасной блок interstellar, если сервер ещё не отдал scanner.interstellar. */
export const DEFAULT_INTERSTELLAR_SCANNER: PolarInterstellarScanner = {
  available: false,
  reason: 'no_interstellar_scanner',
  requiresIdle: true,
  baseRange360: 0,
  maxBeamRange: 0,
  waveSpeedUnitsPerSec: 30000,
  pulseSubstanceId: 101,
  pulseCost: '200',
  pulseCostMultiplier: 2,
  availableProtium: '0',
  resourceSource: 'none',
};

export function interstellarReasonLabel(reason?: string | null): string {
  switch (reason) {
    case 'no_interstellar_scanner':
      return 'нет свойства межзвёздного сканирования (scan)';
    case 'no_useful_mass':
      return 'нулевая полезная масса свойства scan';
    default:
      return reason && reason.trim() !== '' ? reason : 'межзвёздный сканер не установлен';
  }
}

export function fuelSourceLabel(source?: string | null): string {
  if (source === 'cargo') return 'трюме';
  if (source === 'flagship_cargo') return 'трюме флагмана';
  return 'трюме';
}
