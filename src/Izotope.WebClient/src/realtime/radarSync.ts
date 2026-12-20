import type { PolarWave } from '../api/types';

/**
 * `radar.waves.synced` приходит только для собственных волн сущности.
 * Заменяем свои волны синхронизированным списком, сохраняя чужие волны,
 * которые пришли в REST-снимке /api/radar/polar.
 */
export function mergeSyncedWaves(
  current: PolarWave[],
  synced: PolarWave[],
): PolarWave[] {
  const foreign = current.filter((wave) => !wave.isOwn);
  const syncedIds = new Set(synced.map((wave) => wave.waveId));
  return [
    ...synced,
    ...foreign.filter((wave) => !syncedIds.has(wave.waveId)),
  ];
}
