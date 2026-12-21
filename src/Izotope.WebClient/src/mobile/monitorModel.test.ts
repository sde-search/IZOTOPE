import { describe, expect, it } from 'vitest';
import { AuthError } from '../api/client';
import { ApiError, type MiningChannel, type MiningStatus, type OwnedObject, type PolarSnapshot } from '../api/types';
import { shortGlyph } from '../utils/glyphFormat';
import {
  blockedReasonLabels,
  buildMiningChannelSummary,
  describeError,
  etaFromSnapshot,
  flightSummary,
  formatMilliRate,
  formatProgressPercent,
  miningChannels,
} from './monitorModel';

const GLYPH = '⟨✸◈3Σ 1Ψ7Ω Ξ7Π✶ 519※ ΦΠ✦8 ✦7◇Ψ ◇4Ψ4 А✸6⌬ ◇ЖΩ✧ ◆2ЖΨ ✸ΩΦ9 9Ω0◇ ББ◈0 ◈Ω✶Π ◇7ΦБ ✸◈✶✧ 95◈✦ ◆◆4⟩';
const TARGET = '⟨007⟁ 77◆9 ЖЖΦ⬢ 6Σ◇Π ✧✧◆Φ ⬢2⬡⬢ ✸7Λ⬢ 42ΦΦ 7⬡◆Λ Ω✶80 ◈ΠΞΩ ⬢1✦✸ ◆✶92 ✶3◈✧ ※Ж6Б ✸АΣЖ ΩА✧Ψ ⟁3Ξ⟩';

function makeObject(overrides: Partial<OwnedObject> = {}): OwnedObject {
  return {
    id: '34062',
    name: 'SHP-26XR',
    displayName: 'Разведчик',
    templateName: 'Ship',
    blueprintId: 'bp_lab_n_193784f4',
    glyph: GLYPH,
    isShip: true,
    hasAi: false,
    hasMining: false,
    hasCargo: true,
    hasSpeed: true,
    inTransit: false,
    courseMode: 'idle',
    mechanics: ['cargo', 'speed'],
    ...overrides,
  };
}

function makeRadar(overrides: {
  inTransit?: boolean;
  isDrifting?: boolean;
  speed?: number;
  maxSpeed?: number;
  remainingDistance?: string;
  estimatedArrivalUtc?: string | null;
  serverUtc?: string;
  targetGlyph?: string | null;
  headingDeg?: number | null;
  courseMode?: string;
} = {}): PolarSnapshot {
  return {
    serverUtc: overrides.serverUtc ?? '2026-12-21T10:00:00Z',
    currentTurn: 100,
    tickIntervalSeconds: 1,
    observer: {
      entityId: '34062',
      currentGlyph: GLYPH,
      inTransit: overrides.inTransit ?? true,
      isDrifting: overrides.isDrifting ?? false,
      courseMode: overrides.courseMode ?? 'target',
      targetGlyph: overrides.targetGlyph ?? TARGET,
      headingDeg: overrides.headingDeg ?? 90,
      speed: overrides.speed ?? 7,
      maxSpeed: overrides.maxSpeed ?? 7,
      speedUnit: 'ед./ч',
      remainingDistance: overrides.remainingDistance ?? '4200',
      estimatedArrivalUtc: overrides.estimatedArrivalUtc === undefined
        ? '2026-12-21T11:00:00Z'
        : overrides.estimatedArrivalUtc,
      antenna: {
        mode: 'receive',
        online: true,
        offlineUntilTurn: 0,
        listening: true,
        exposed: false,
      },
    },
    passiveRadius: 15000,
    contacts: [],
    waves: [],
    echoes: [],
  };
}

function makeChannel(overrides: Partial<MiningChannel> = {}): MiningChannel {
  return {
    key: 'mining.t1',
    tier: 1,
    enabled: true,
    covered: true,
    efficiencyPermille: 500,
    powerSubstance: 110,
    powerSharePermille: 250,
    radiusDays: 3,
    radiusUnits: 3000,
    selectedSubstance: 101,
    selectedSubstanceName: 'T1_Protium',
    allowedSubstances: [
      { ledgerId: 101, name: 'T1_Protium' },
      { ledgerId: 102, name: 'T1_Aqua' },
    ],
    nominalRatePerHour: '100',
    effectiveNumeratorPerHour: '21250',
    effectiveRateMilliPerHour: '60500',
    progress: { value: '425000', scale: 1_000_000, permille: 425 },
    target: {
      id: '40',
      name: 'PL-40',
      displayName: 'Планета-40',
      templateName: 'RockyPlanet',
      glyph: TARGET,
      distanceUnits: 1200,
      inRange: true,
      distanceFactorPermille: 600,
    },
    destination: {
      kind: 'cargo',
      entityId: '34062',
      limited: true,
      capacity: '50000',
      used: '5400',
      free: '44600',
    },
    blockedReasons: [],
    ...overrides,
  };
}

function makeMining(channels: MiningChannel[]): MiningStatus {
  return { entityId: '34062', channels };
}

describe('flightSummary', () => {
  it('uses estimatedArrivalUtc and serverUtc for ETA in transit', () => {
    const radar = makeRadar();
    const flight = flightSummary(makeObject({ inTransit: true, courseMode: 'target' }), radar);
    expect(flight.kind).toBe('transit');
    expect(flight.label).toBe('В ПУТИ');
    expect(flight.etaSeconds).toBe(3600n);
    expect(flight.etaText).toBe('~1 ч');
    expect(flight.targetGlyph).toBe(TARGET);
    expect(flight.speed).toBe(7);
    expect(flight.maxSpeed).toBe(7);
    expect(flight.remainingDistance).toBe('4200');
    expect(flight.courseMode).toBe('target');
  });

  it('falls back to distance/speed ETA when arrival is missing', () => {
    const radar = makeRadar({
      estimatedArrivalUtc: null,
      remainingDistance: '59',
      maxSpeed: 42,
      speed: 42,
    });
    expect(etaFromSnapshot(radar)).toBe(5058n);
    const flight = flightSummary(makeObject({ inTransit: true }), radar);
    expect(flight.etaText).toBe('~1 ч 24 м 18 с');
  });

  it('reports drift without a false ETA', () => {
    const radar = makeRadar({ isDrifting: true, remainingDistance: '4200' });
    const flight = flightSummary(makeObject({ inTransit: true }), radar);
    expect(flight.kind).toBe('drift');
    expect(flight.label).toBe('ДРЕЙФ');
    expect(flight.isDrifting).toBe(true);
    expect(flight.etaSeconds).toBeNull();
    expect(flight.etaText).toBeNull();
  });

  it('reports idle with zero current speed and no ETA', () => {
    const radar = makeRadar({ inTransit: false, speed: 9, maxSpeed: 9, remainingDistance: '0' });
    const flight = flightSummary(makeObject({ inTransit: false }), radar);
    expect(flight.kind).toBe('idle');
    expect(flight.label).toBe('СТОЯНКА');
    expect(flight.speed).toBe(0);
    expect(flight.maxSpeed).toBe(9);
    expect(flight.etaText).toBeNull();
  });

  it('subtracts elapsed wall time from snapshot ETA when timestamps are given', () => {
    const radar = makeRadar();
    expect(etaFromSnapshot(radar)).toBe(3600n);
    const fetchedAtMs = 1_000_000;
    expect(etaFromSnapshot(radar, { fetchedAtMs, nowMs: fetchedAtMs + 1000 })).toBe(3599n);
    expect(etaFromSnapshot(radar, { fetchedAtMs, nowMs: fetchedAtMs + 60_000 })).toBe(3540n);
    expect(etaFromSnapshot(radar, { fetchedAtMs, nowMs: fetchedAtMs - 5000 })).toBe(3600n);
    expect(etaFromSnapshot(radar, { fetchedAtMs, nowMs: fetchedAtMs + 3_600_000 })).toBe(0n);
    expect(etaFromSnapshot(radar, { fetchedAtMs: null, nowMs: 123 })).toBe(3600n);
  });

  it('passes fetchedAt and now through flightSummary for a live ETA', () => {
    const radar = makeRadar();
    const fetchedAtMs = 5_000_000;
    const flight = flightSummary(
      makeObject({ inTransit: true }),
      radar,
      fetchedAtMs,
      fetchedAtMs + 1000,
    );
    expect(flight.etaSeconds).toBe(3599n);
    expect(flight.etaText).toBe('~59 м 59 с');
    const withoutNow = flightSummary(makeObject({ inTransit: true }), radar, fetchedAtMs);
    expect(withoutNow.etaSeconds).toBe(3600n);
    expect(withoutNow.etaText).toBe('~1 ч');
  });

  it('handles missing radar and keeps huge BigInt strings intact', () => {
    const huge = '123456789012345678901234567890';
    const withoutRadar = flightSummary(makeObject({ inTransit: true }), null);
    expect(withoutRadar.kind).toBe('transit');
    expect(withoutRadar.speedKnown).toBe(false);
    expect(withoutRadar.etaText).toBeNull();

    const withHuge = flightSummary(
      makeObject({ inTransit: true }),
      makeRadar({ remainingDistance: huge, estimatedArrivalUtc: null }),
    );
    expect(withHuge.remainingDistance).toBe(huge);
  });
});

describe('rate and progress formatting', () => {
  it('formats milli-quanta per hour without Number()', () => {
    expect(formatMilliRate('60500')).toBe('60.5');
    expect(formatMilliRate('1234')).toBe('1.234');
    expect(formatMilliRate('1000')).toBe('1');
    expect(formatMilliRate('0')).toBe('0');
    expect(formatMilliRate('123456789012345678901234567890123'))
      .toBe('123456789012345678901234567890.123');
  });

  it('formats progress permille as percent with one decimal', () => {
    expect(formatProgressPercent(425)).toBe('42.5%');
    expect(formatProgressPercent(1000)).toBe('100.0%');
    expect(formatProgressPercent(0)).toBe('0.0%');
  });
});

describe('mining summary', () => {
  it('translates blocked reasons and keeps unknown ones', () => {
    expect(blockedReasonLabels([
      'disabled', 'not_covered', 'zero_rate', 'no_substance', 'no_target',
      'out_of_range', 'zero_distance_factor', 'target_no_substance',
      'no_destination', 'cargo_full', 'custom_reason',
    ])).toEqual([
      'выключено', 'канал не покрыт', 'ставка 0', 'вещество не выбрано', 'нет цели',
      'цель вне радиуса', 'нулевой коэффициент дистанции', 'у цели нет выбранного вещества',
      'нет назначения', 'трюм полон', 'custom_reason',
    ]);
  });

  it('builds channel summary with target, progress, rate and labels', () => {
    const status = makeMining([makeChannel()]);
    const [summary] = miningChannels(status);
    expect(summary.key).toBe('mining.t1');
    expect(summary.selectedSubstanceName).toBe('T1_Protium');
    expect(summary.allowedSubstanceNames).toEqual(['T1_Protium', 'T1_Aqua']);
    expect(summary.targetGlyph).toBe(TARGET);
    expect(summary.targetShortGlyph).toBe(shortGlyph(TARGET));
    expect(summary.targetName).toBe('Планета-40');
    expect(summary.distanceUnits).toBe(1200);
    expect(summary.inRange).toBe(true);
    expect(summary.progressPermille).toBe(425);
    expect(summary.progressText).toBe('42.5%');
    expect(summary.effectiveRateText).toBe('60.5');
    expect(summary.nominalRatePerHour).toBe('100');
    expect(summary.efficiencyText).toBe('50.0%');
    expect(summary.blockedLabels).toEqual([]);
    expect(summary.statusText).toBe('норма');
  });

  it('surfaces blocked reasons on a channel', () => {
    const summary = buildMiningChannelSummary(makeChannel({
      enabled: false,
      blockedReasons: ['disabled', 'cargo_full'],
    }));
    expect(summary.enabled).toBe(false);
    expect(summary.blockedLabels).toEqual(['выключено', 'трюм полон']);
    expect(summary.statusText).toBe('выключено, трюм полон');
    expect(miningChannels(null)).toEqual([]);
  });
});

describe('describeError', () => {
  it('maps auth, network and HTTP errors to readable text', () => {
    expect(describeError(new AuthError('Ключ пуст.'))).toBe('Ключ пуст.');
    expect(describeError(new ApiError(401, { error: 'no' }))).toContain('401');
    expect(describeError(new ApiError(403, { error: 'no' }))).toContain('403');
    expect(describeError(new ApiError(503, {}))).toContain('503');
    expect(describeError(new ApiError(0, { error: 'Сервер недоступен (сетевая ошибка).' })))
      .toBe('Сервер недоступен (сетевая ошибка).');
    expect(describeError(new ApiError(500, { errors: ['a', 'b'] }))).toBe('a; b');
  });
});
