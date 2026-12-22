import type { Graphics } from 'pixi.js';
import { describe, expect, it } from 'vitest';
import type { PolarContact } from '../../api/types';
import {
  MAX_CONTACT_MARKER_SCALE,
  contactMarkerHitRadius,
  contactMarkerScale,
  drawContactMarker,
} from './contactMarkers';
import { drawContacts, drawShip } from './worldObjects';

function contact(kind: string, extra: Partial<PolarContact> = {}): PolarContact {
  return {
    glyph: `g-${kind}`,
    bearingDeg: 0,
    distance: 0,
    explored: true,
    kind,
    source: 'charted',
    primaryColor: '#f0b46a',
    accentColor: '#ffe0b0',
    ...extra,
  };
}

function mockGraphics() {
  const circles: number[] = [];
  const strokes: number[] = [];
  const g = {
    circle(_x: number, _y: number, r: number) {
      circles.push(r);
      return g;
    },
    fill() { return g; },
    stroke(options?: { width?: number }) {
      if (options && typeof options.width === 'number') strokes.push(options.width);
      return g;
    },
    moveTo() { return g; },
    lineTo() { return g; },
    poly() { return g; },
    rect() { return g; },
  };
  return { g: g as unknown as Graphics, circles, strokes };
}

function drawToMock(polarContact: PolarContact, zoom: number) {
  const mock = mockGraphics();
  drawContactMarker(mock.g, polarContact, 100, 100, zoom);
  return mock;
}

describe('contactMarkerScale', () => {
  it('is 1 at zoom 1 and grows modestly at mid zooms', () => {
    expect(contactMarkerScale(1)).toBe(1);
    expect(contactMarkerScale(1.5)).toBeGreaterThan(1);
    expect(contactMarkerScale(2.56)).toBeCloseTo(MAX_CONTACT_MARKER_SCALE, 5);
    expect(contactMarkerScale(2.56)).toBeGreaterThan(contactMarkerScale(1));
    expect(MAX_CONTACT_MARKER_SCALE).toBeLessThanOrEqual(1.6);
  });

  it('is strictly capped at 1.6 and safe for invalid zoom values', () => {
    for (const zoom of [4, 16, 64, 1000, 1e9]) {
      expect(contactMarkerScale(zoom)).toBe(MAX_CONTACT_MARKER_SCALE);
      expect(contactMarkerScale(zoom)).toBeLessThanOrEqual(1.6);
    }
    expect(contactMarkerScale(1000)).toBe(contactMarkerScale(64));
    expect(contactMarkerScale(Number.NaN)).toBe(1);
    expect(contactMarkerScale(Number.POSITIVE_INFINITY)).toBe(1);
    expect(contactMarkerScale(0)).toBeGreaterThanOrEqual(0.75);
    expect(contactMarkerScale(-10)).toBeGreaterThanOrEqual(0.75);
  });
});

describe('contactMarkerHitRadius', () => {
  it('grows with zoom for star, planet and gas', () => {
    for (const kind of ['Star', 'Planet', 'GasPlanet']) {
      const c = contact(kind);
      const at1 = contactMarkerHitRadius(c, 1);
      const at4 = contactMarkerHitRadius(c, 4);
      const at16 = contactMarkerHitRadius(c, 16);
      expect(at4).toBeGreaterThan(at1);
      expect(at16).toBe(at4);
      expect(at16).toBeLessThanOrEqual(
        contactMarkerHitRadius(c, 1) * (MAX_CONTACT_MARKER_SCALE / 1) + 1e-9,
      );
      expect(contactMarkerHitRadius(c)).toBeCloseTo(at1, 5);
    }
  });

  it('keeps star larger than planet and planet larger than unknown', () => {
    const star = contactMarkerHitRadius(contact('Star'), 2);
    const planet = contactMarkerHitRadius(contact('Planet'), 2);
    const gas = contactMarkerHitRadius(contact('GasPlanet'), 2);
    const unknown = contactMarkerHitRadius(contact('unknown'), 2);
    expect(star).toBeGreaterThan(planet);
    expect(gas).toBeGreaterThan(planet);
    expect(planet).toBeGreaterThan(unknown);
  });
});

describe('drawContactMarker zoom scaling', () => {
  it('draws a larger star marker (radii and stroke) at higher zoom', () => {
    const star = contact('Star');
    const low = drawToMock(star, 1);
    const high = drawToMock(star, 4);
    expect(Math.max(...high.circles)).toBeGreaterThan(Math.max(...low.circles));
    expect(Math.max(...high.strokes)).toBeGreaterThan(Math.max(...low.strokes));
    // Базовый размер звезды: ореол r≈22 при scale=1.
    expect(Math.max(...low.circles)).toBeCloseTo(22, 4);
    // Потолок ×64: ореол растёт, но не бесконечно.
    const max = drawToMock(star, 64);
    expect(Math.max(...max.circles)).toBeLessThanOrEqual(22 * MAX_CONTACT_MARKER_SCALE + 0.01);
  });

  it('draws larger planet and gas markers at higher zoom', () => {
    for (const kind of ['Planet', 'GasPlanet']) {
      const c = contact(kind, { hasRings: true });
      const low = drawToMock(c, 1);
      const high = drawToMock(c, 4);
      expect(Math.max(...high.circles)).toBeGreaterThan(Math.max(...low.circles));
      expect(Math.max(...high.strokes)).toBeGreaterThan(Math.max(...low.strokes));
    }
  });

  it('still draws unknown contact and scales it', () => {
    const low = drawToMock(contact('unknown'), 1);
    const high = drawToMock(contact('unknown'), 4);
    expect(low.circles.length).toBe(2);
    expect(high.circles.length).toBe(2);
    expect(Math.max(...high.circles)).toBeGreaterThan(Math.max(...low.circles));
  });
});

describe('drawContacts', () => {
  it('passes zoom to markers and scales selection ring around selected contact', () => {
    const star = contact('Star', { distance: 0 });
    const low = mockGraphics();
    drawContacts(low.g, [star], 100, 100, 1, star.glyph, null, 1);
    const high = mockGraphics();
    drawContacts(high.g, [star], 100, 100, 1, star.glyph, null, 4);
    expect(Math.max(...high.circles)).toBeGreaterThan(Math.max(...low.circles));
    // Кольцо выделения не меньше хитрaдиуса маркера.
    expect(Math.max(...low.circles)).toBeGreaterThanOrEqual(contactMarkerHitRadius(star, 1));
    expect(Math.max(...high.circles)).toBeGreaterThanOrEqual(contactMarkerHitRadius(star, 4));
  });

  it('skips observer own ship marker (chevron drawShip represents it)', () => {
    const own = contact('PlayerShip', { entityId: '10', glyph: 'g-own', distance: 0 });
    const planet = contact('RockyPlanet', { entityId: '20', glyph: 'g-planet', distance: 0 });
    const test = mockGraphics();
    drawContacts(test.g, [own], 100, 100, 1, null, null, 1, 0xffaa00, {
      width: 400, height: 300, observerId: '10',
    });
    expect(test.circles).toHaveLength(0);
    drawContacts(test.g, [own, planet], 100, 100, 1, null, null, 1, 0xffaa00, {
      width: 400, height: 300, observerId: '10',
    });
    expect(test.circles.length).toBeGreaterThan(0);
  });
});

describe('drawShip planet landing ring', () => {
  const base = {
    entityId: '10', currentGlyph: 'g', inTransit: false, courseMode: 'idle',
    speed: 0, maxSpeed: 7, speedUnit: 'ед./ч', remainingDistance: '0',
    antenna: { mode: 'receive', online: true, offlineUntilTurn: 0, listening: false, exposed: false },
  } as const;

  it('draws landing ring only when observer is landed on planet', () => {
    const idle = mockGraphics();
    drawShip(idle.g, base, 100, 100);
    expect(idle.circles).not.toContain(13);
    const landed = mockGraphics();
    drawShip(landed.g, {
      ...base,
      planetStatus: 'landed', planetId: '20', planetName: 'Луна',
    }, 100, 100);
    expect(landed.circles).toContain(13);
    expect(landed.circles).toContain(18);
    expect(landed.strokes).toContain(1.4);
  });
});
