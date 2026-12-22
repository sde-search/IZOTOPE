import { describe, expect, it } from 'vitest';
import type { PolarContact, PolarSnapshot } from '../api/types';
import { contactPosition, contactPositionAt, displayContactsAt } from './contactMotion';

const BASE_UTC = '2026-01-01T00:00:00Z';
const VALID_UNTIL = '2026-01-01T01:00:00Z';

function contact(overrides: Partial<PolarContact> = {}): PolarContact {
  return {
    entityId: '40',
    glyph: '⟨⟐entity⟩',
    bearingDeg: 10,
    distance: 1000,
    explored: true,
    kind: 'RockyPlanet',
    source: 'charted',
    ...overrides,
  };
}

function snapshot(contacts: PolarContact[], serverUtc = BASE_UTC): PolarSnapshot {
  return {
    serverUtc,
    currentTurn: 1,
    tickIntervalSeconds: 1,
    observer: {
      entityId: '10',
      currentGlyph: '⟨self⟩',
      inTransit: false,
      courseMode: 'idle',
      speed: 0,
      maxSpeed: 42,
      speedUnit: 'ед./ч',
      remainingDistance: '0',
      antenna: { mode: 'receive', online: true, offlineUntilTurn: 0, listening: true, exposed: false },
    },
    passiveRadius: 300,
    contacts,
    waves: [],
    echoes: [],
  };
}

describe('contactMotion', () => {
  it('extrapolates bearing and distance from server micro rates at 60 FPS', () => {
    const c = contact({
      bearingRateMicroDegPerSec: 100_000, // 0.1 °/с
      distanceRateMicroUnitsPerSec: -500_000, // -0.5 ед./с
      motionValidUntilUtc: VALID_UNTIL,
    });
    const atStart = contactPosition(c, BASE_UTC, Date.parse(BASE_UTC));
    expect(atStart.bearingDeg).toBe(10);
    expect(atStart.distance).toBe(1000);

    const atOneSecond = contactPosition(c, BASE_UTC, Date.parse('2026-01-01T00:00:01Z'));
    expect(atOneSecond.bearingDeg).toBeCloseTo(10.1, 6);
    expect(atOneSecond.distance).toBeCloseTo(999.5, 6);

    const at60Fps = contactPosition(c, BASE_UTC, Date.parse(BASE_UTC) + Math.round(1000 / 60));
    expect(at60Fps.bearingDeg).toBeCloseTo(10 + 0.1 * 0.017, 5);
    expect(at60Fps.distance).toBeCloseTo(1000 - 0.5 * 0.017, 5);
  });

  it('normalizes bearing across 360 and keeps distance non-negative', () => {
    const result = contactPositionAt(
      { bearingDeg: 359.9, distance: 0.1 },
      {
        bearingRateMicroDegPerSec: 500_000, // +0.5 °/с
        distanceRateMicroUnitsPerSec: -500_000,
        motionValidUntilUtc: VALID_UNTIL,
      },
      BASE_UTC,
      Date.parse('2026-01-01T00:00:01Z'),
    );
    expect(result.bearingDeg).toBeCloseTo(0.4, 6);
    expect(result.distance).toBe(0);
  });

  it('stops extrapolation at motionValidUntilUtc (next hourly step)', () => {
    const c = contact({
      bearingRateMicroDegPerSec: 1_000, // 0.001 °/с -> +3.6° за час
      distanceRateMicroUnitsPerSec: 1_000, // 0.001 ед./с -> +3.6 ед. за час
      motionValidUntilUtc: VALID_UNTIL,
    });
    const atBoundary = contactPosition(c, BASE_UTC, Date.parse(VALID_UNTIL));
    expect(atBoundary.bearingDeg).toBeCloseTo(13.6, 6);
    expect(atBoundary.distance).toBeCloseTo(1003.6, 6);
    const muchLater = contactPosition(c, BASE_UTC, Date.parse(VALID_UNTIL) + 60_000);
    expect(muchLater.bearingDeg).toBeCloseTo(atBoundary.bearingDeg, 6);
    expect(muchLater.distance).toBeCloseTo(atBoundary.distance, 6);
  });

  it('resets extrapolation when a new snapshot arrives', () => {
    const c = contact({
      bearingRateMicroDegPerSec: 1_000_000,
      distanceRateMicroUnitsPerSec: 0,
      motionValidUntilUtc: VALID_UNTIL,
    });
    const first = snapshot([c], BASE_UTC);
    const moved = displayContactsAt(first, Date.parse('2026-01-01T00:00:10Z'));
    expect(moved[0].bearingDeg).toBeCloseTo(20, 6);

    const nextBase = contact({ bearingDeg: 20.02, distanceRateMicroUnitsPerSec: 0, bearingRateMicroDegPerSec: 1_000_000, motionValidUntilUtc: '2026-01-01T01:00:10Z' });
    const next = snapshot([nextBase], '2026-01-01T00:00:10Z');
    const fresh = displayContactsAt(next, Date.parse('2026-01-01T00:00:10Z'));
    expect(fresh[0].bearingDeg).toBeCloseTo(20.02, 6);
    const later = displayContactsAt(next, Date.parse('2026-01-01T00:00:11Z'));
    expect(later[0].bearingDeg).toBeCloseTo(21.02, 6);
  });

  it('keeps static contacts unchanged and ignores interpolation without validUntil', () => {
    const staticContact = contact();
    expect(contactPosition(staticContact, BASE_UTC, Date.parse('2026-01-01T00:30:00Z'))).toEqual({
      bearingDeg: 10, distance: 1000,
    });
    const noValidity = contact({ bearingRateMicroDegPerSec: 1_000_000, distanceRateMicroUnitsPerSec: 0 });
    expect(contactPosition(noValidity, BASE_UTC, Date.parse('2026-01-01T00:00:10Z')).bearingDeg).toBe(10);
    const unchanged = displayContactsAt(snapshot([staticContact]), Date.parse('2026-01-01T00:30:00Z'));
    expect(unchanged[0]).toBe(staticContact);
  });
});
