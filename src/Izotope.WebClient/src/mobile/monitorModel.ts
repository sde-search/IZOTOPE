import type { AntennaStatus, CargoState, EntityDetails, FuelState, MiningChannel, MiningStatus, OwnedObject, PolarSnapshot } from '../api/types';
import { computeEtaSeconds, formatEta, observerSpeedView } from '../radar/shipStatusMath';
import { shortGlyph } from '../utils/glyphFormat';
import {
  blockedReasonLabels,
  formatMilliRate,
  formatPermillePercent,
  formatProgressPercent,
} from './monitorFormat';

export {
  blockedReasonLabel,
  blockedReasonLabels,
  describeError,
  formatClockTime,
  formatDateTime,
  formatMilliRate,
  formatPermillePercent,
  formatProgressPercent,
  isUnauthorizedError,
} from './monitorFormat';

export interface LiveAssetData {
  radar?: PolarSnapshot;
  radarFetchedAt?: number;
  mining?: MiningStatus;
  radarError?: string;
  miningError?: string;
}

export type DetailKey = 'radar' | 'antenna' | 'fuel' | 'cargo' | 'entity' | 'mining';

export interface AssetDetails {
  radar?: PolarSnapshot;
  antenna?: AntennaStatus;
  fuel?: FuelState;
  cargo?: CargoState;
  entity?: EntityDetails;
  mining?: MiningStatus;
  errors: Partial<Record<DetailKey, string>>;
  loading: boolean;
}

export type FlightStatusKind = 'transit' | 'drift' | 'idle';

export interface FlightSummary {
  kind: FlightStatusKind;
  label: 'В ПУТИ' | 'ДРЕЙФ' | 'СТОЯНКА';
  inTransit: boolean;
  isDrifting: boolean;
  courseMode: string | null;
  targetGlyph: string | null;
  headingDeg: number | null;
  speed: number;
  maxSpeed: number;
  speedUnit: string;
  speedKnown: boolean;
  remainingDistance: string | null;
  etaSeconds: bigint | null;
  etaText: string | null;
}

export interface MiningChannelSummary {
  key: string;
  tier: number;
  enabled: boolean;
  covered: boolean;
  efficiencyPermille: number;
  efficiencyText: string;
  selectedSubstanceName: string | null;
  allowedSubstanceNames: string[];
  targetGlyph: string | null;
  targetShortGlyph: string | null;
  targetName: string | null;
  targetTemplateName: string | null;
  distanceUnits: number | null;
  inRange: boolean | null;
  distanceFactorPermille: number | null;
  progressPermille: number;
  progressText: string;
  nominalRatePerHour: string;
  effectiveRateMilliPerHour: string;
  effectiveRateText: string;
  blockedReasons: string[];
  blockedLabels: string[];
  statusText: string;
  channel: MiningChannel;
}

export interface EtaSnapshotOptions {
  fetchedAtMs?: number | null;
  nowMs?: number | null;
}

/** ETA из estimatedArrivalUtc/serverUtc снапшота, иначе по расстоянию и скорости. */
export function etaFromSnapshot(
  snapshot: PolarSnapshot | null | undefined,
  opts: EtaSnapshotOptions = {},
): bigint | null {
  if (!snapshot) return null;
  const arrivalRaw = snapshot.observer.estimatedArrivalUtc;
  if (arrivalRaw && snapshot.serverUtc) {
    const arrivalMs = Date.parse(arrivalRaw);
    const serverMs = Date.parse(snapshot.serverUtc);
    if (Number.isFinite(arrivalMs) && Number.isFinite(serverMs)) {
      let remainingMs = arrivalMs - serverMs;
      const fetchedAtMs = opts.fetchedAtMs;
      const nowMs = opts.nowMs;
      if (
        typeof fetchedAtMs === 'number' && Number.isFinite(fetchedAtMs)
        && typeof nowMs === 'number' && Number.isFinite(nowMs)
      ) {
        remainingMs -= Math.max(0, nowMs - fetchedAtMs);
      }
      const seconds = Math.floor(Math.max(0, remainingMs) / 1000);
      return seconds > 0 ? BigInt(seconds) : 0n;
    }
  }
  return computeEtaSeconds(snapshot.observer.remainingDistance, snapshot.observer.maxSpeed);
}

export function flightSummary(
  object: OwnedObject,
  radar?: PolarSnapshot | null,
  radarFetchedAt?: number | null,
  nowMs?: number | null,
): FlightSummary {
  const observer = radar?.observer;
  const inTransit = object.inTransit === false ? false : (observer?.inTransit ?? Boolean(object.inTransit));
  const isDrifting = Boolean(observer?.isDrifting) && inTransit;
  const kind: FlightStatusKind = isDrifting ? 'drift' : inTransit ? 'transit' : 'idle';
  const speedView = observerSpeedView(observer);
  const etaSeconds = inTransit && !isDrifting
    ? etaFromSnapshot(radar, { fetchedAtMs: radarFetchedAt, nowMs })
    : null;
  return {
    kind,
    label: kind === 'drift' ? 'ДРЕЙФ' : kind === 'transit' ? 'В ПУТИ' : 'СТОЯНКА',
    inTransit,
    isDrifting,
    courseMode: observer?.courseMode ?? object.courseMode ?? null,
    targetGlyph: observer?.targetGlyph ?? null,
    headingDeg: observer?.headingDeg ?? null,
    speed: speedView.current,
    maxSpeed: speedView.max,
    speedUnit: observer?.speedUnit ?? 'ед./ч',
    speedKnown: Boolean(observer),
    remainingDistance: observer?.remainingDistance ?? null,
    etaSeconds,
    etaText: etaSeconds !== null ? formatEta(etaSeconds) : null,
  };
}

export function buildMiningChannelSummary(channel: MiningChannel): MiningChannelSummary {
  const target = channel.target ?? null;
  const blockedReasons = [...(channel.blockedReasons ?? [])];
  const blockedLabels = blockedReasonLabels(blockedReasons);
  return {
    key: channel.key,
    tier: channel.tier,
    enabled: channel.enabled,
    covered: channel.covered,
    efficiencyPermille: channel.efficiencyPermille,
    efficiencyText: formatPermillePercent(channel.efficiencyPermille),
    selectedSubstanceName: channel.selectedSubstanceName ?? null,
    allowedSubstanceNames: (channel.allowedSubstances ?? []).map((item) => item.name),
    targetGlyph: target?.glyph ?? null,
    targetShortGlyph: target?.glyph ? shortGlyph(target.glyph) : null,
    targetName: target ? (target.displayName || target.name) : null,
    targetTemplateName: target?.templateName ?? null,
    distanceUnits: target?.distanceUnits ?? null,
    inRange: target?.inRange ?? null,
    distanceFactorPermille: target?.distanceFactorPermille ?? null,
    progressPermille: channel.progress?.permille ?? 0,
    progressText: formatProgressPercent(channel.progress?.permille ?? 0),
    nominalRatePerHour: channel.nominalRatePerHour,
    effectiveRateMilliPerHour: channel.effectiveRateMilliPerHour,
    effectiveRateText: formatMilliRate(channel.effectiveRateMilliPerHour),
    blockedReasons,
    blockedLabels,
    statusText: blockedLabels.length > 0 ? blockedLabels.join(', ') : 'норма',
    channel,
  };
}

export function miningChannels(status: MiningStatus | null | undefined): MiningChannelSummary[] {
  return (status?.channels ?? []).map(buildMiningChannelSummary);
}
