import { api } from '../api/endpoints';
import type { AntennaStatus, CargoState, EntityDetails, FuelState, MiningStatus, OwnedObject, PolarSnapshot } from '../api/types';
import { describeError, isUnauthorizedError, type AssetDetails, type DetailKey, type LiveAssetData } from './monitorModel';

interface DetailTask {
  key: DetailKey;
  promise: Promise<unknown>;
}

interface DetailResult {
  key: DetailKey;
  value?: unknown;
  error?: string;
}

export interface DetailFetchResult {
  patch: Partial<AssetDetails>;
  errors: Partial<Record<DetailKey, string>>;
  unauthorized?: boolean;
}

export interface LiveFetchEntry {
  id: string;
  radarRequested: boolean;
  miningRequested: boolean;
  entry: LiveAssetData;
  unauthorized?: boolean;
}

export async function fetchAssetDetails(object: OwnedObject): Promise<DetailFetchResult> {
  const id = object.id;
  const tasks: DetailTask[] = [
    { key: 'radar', promise: api.radar(id) },
    { key: 'antenna', promise: api.antenna(id) },
    { key: 'fuel', promise: api.fuel(id) },
    { key: 'cargo', promise: api.cargo(id) },
    { key: 'entity', promise: api.entity(id) },
  ];
  if (object.hasMining) tasks.push({ key: 'mining', promise: api.miningStatus(id) });

  let unauthorized = false;
  const results: DetailResult[] = await Promise.all(tasks.map(async (task) => {
    try {
      return { key: task.key, value: await task.promise };
    } catch (error) {
      if (isUnauthorizedError(error)) unauthorized = true;
      return { key: task.key, error: describeError(error) };
    }
  }));

  const patch: Partial<AssetDetails> = {};
  const errors: Partial<Record<DetailKey, string>> = {};
  for (const result of results) {
    if (result.error !== undefined) {
      errors[result.key] = result.error;
      continue;
    }
    switch (result.key) {
      case 'radar':
        patch.radar = result.value as PolarSnapshot;
        break;
      case 'antenna':
        patch.antenna = result.value as AntennaStatus;
        break;
      case 'fuel':
        patch.fuel = result.value as FuelState;
        break;
      case 'cargo':
        patch.cargo = result.value as CargoState;
        break;
      case 'entity':
        patch.entity = result.value as EntityDetails;
        break;
      case 'mining':
        patch.mining = result.value as MiningStatus;
        break;
    }
  }
  return { patch, errors, unauthorized: unauthorized || undefined };
}

export async function fetchLiveEntries(objects: OwnedObject[]): Promise<LiveFetchEntry[]> {
  return Promise.all(objects.map(async (object) => {
    const entry: LiveAssetData = {};
    const radarRequested = Boolean(object.inTransit);
    const miningRequested = Boolean(object.hasMining);
    let unauthorized = false;
    const jobs: Array<Promise<void>> = [];
    if (radarRequested) {
      jobs.push(api.radar(object.id).then(
        (radar) => {
          entry.radar = radar;
          entry.radarFetchedAt = Date.now();
        },
        (error) => {
          if (isUnauthorizedError(error)) unauthorized = true;
          entry.radarError = describeError(error);
        },
      ));
    }
    if (miningRequested) {
      jobs.push(api.miningStatus(object.id).then(
        (mining) => { entry.mining = mining; },
        (error) => {
          if (isUnauthorizedError(error)) unauthorized = true;
          entry.miningError = describeError(error);
        },
      ));
    }
    await Promise.all(jobs);
    return { id: object.id, radarRequested, miningRequested, entry, unauthorized: unauthorized || undefined };
  }));
}

export function mergeLiveEntries(
  prev: Record<string, LiveAssetData>,
  entries: LiveFetchEntry[],
): Record<string, LiveAssetData> {
  const merged: Record<string, LiveAssetData> = {};
  for (const { id, radarRequested, miningRequested, entry } of entries) {
    const old = prev[id];
    const next: LiveAssetData = {};
    if (radarRequested) {
      const radar = entry.radar ?? old?.radar;
      const fetchedAt = entry.radar
        ? (entry.radarFetchedAt ?? old?.radarFetchedAt)
        : old?.radarFetchedAt;
      if (radar) next.radar = radar;
      if (radar && fetchedAt != null) next.radarFetchedAt = fetchedAt;
      if (entry.radarError) next.radarError = entry.radarError;
    }
    if (miningRequested) {
      const mining = entry.mining ?? old?.mining;
      if (mining) next.mining = mining;
      if (entry.miningError) next.miningError = entry.miningError;
    }
    merged[id] = next;
  }
  return merged;
}
