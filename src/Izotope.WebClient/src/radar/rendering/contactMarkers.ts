import type { Graphics } from 'pixi.js';
import type { PolarContact } from '../../api/types';

export const COLOR_SONAR = 0x4fa8a0;
export const COLOR_AMBER = 0xd89a3c;
export const COLOR_STAR = 0xf0b46a;
export const COLOR_PLANET = 0x9fb8b0;
export const COLOR_BASE = 0x6ad7e8;
export const COLOR_PASSIVE = 0x8294a6;

export type ContactShapeKind = 'star' | 'gas' | 'planet' | 'base' | 'ship' | 'unknown' | 'other';

export function parseHexColor(value: string | null | undefined, fallback: number): number {
  if (!value) return fallback;
  const match = /^#([0-9a-f]{6})$/i.exec(value.trim());
  if (!match) return fallback;
  const parsed = Number.parseInt(match[1], 16);
  return Number.isFinite(parsed) ? parsed : fallback;
}

export function contactKind(contact: PolarContact): ContactShapeKind {
  const kind = (contact.kind || '').toLowerCase();
  if (!kind || kind === 'unknown') return 'unknown';
  if (kind.includes('star')) return 'star';
  if (kind.includes('gas')) return 'gas';
  if (kind.includes('planet') || kind.includes('rocky')) return 'planet';
  if (kind.includes('base') || kind.includes('station') || kind.includes('module')) return 'base';
  if (kind.includes('ship')) return 'ship';
  return 'other';
}

function fallbackColor(contact: PolarContact): number {
  const source = contact.source ?? 'passive';
  if (source === 'own') return COLOR_SONAR;
  if (source !== 'charted') return COLOR_PASSIVE;
  const kind = contactKind(contact);
  if (kind === 'star') return COLOR_STAR;
  if (kind === 'planet' || kind === 'gas') return COLOR_PLANET;
  if (kind === 'base') return COLOR_BASE;
  return 0xa8b8c8;
}

export function contactColor(contact: PolarContact): number {
  return parseHexColor(contact.primaryColor, fallbackColor(contact));
}

export function contactAccent(contact: PolarContact): number {
  const fallback = contactColor(contact);
  return parseHexColor(contact.accentColor, fallback);
}

function drawTiltedRing(
  g: Graphics,
  x: number,
  y: number,
  rx: number,
  ry: number,
  color: number,
  alpha: number,
  width: number,
): void {
  const points = 32;
  const tilt = -0.35;
  const cosT = Math.cos(tilt);
  const sinT = Math.sin(tilt);
  for (let i = 0; i <= points; i += 1) {
    const angle = (Math.PI * 2 * i) / points;
    const ex = Math.cos(angle) * rx;
    const ey = Math.sin(angle) * ry;
    const px = x + ex * cosT - ey * sinT;
    const py = y + ex * sinT + ey * cosT;
    if (i === 0) g.moveTo(px, py);
    else g.lineTo(px, py);
  }
  g.stroke({ width, color, alpha });
}

function drawHexCore(
  g: Graphics,
  x: number,
  y: number,
  radius: number,
  color: number,
  accent: number,
  scale: number,
): void {
  const points: number[] = [];
  for (let i = 0; i < 6; i += 1) {
    const angle = (Math.PI / 3) * i - Math.PI / 6;
    points.push(x + Math.cos(angle) * radius, y + Math.sin(angle) * radius);
  }
  g.poly(points).fill({ color, alpha: 0.95 });
  g.rect(x - 1.3 * scale, y - 1.3 * scale, 2.6 * scale, 2.6 * scale)
    .fill({ color: accent, alpha: 0.9 });
}

/** Жёсткие границы экранного масштаба маркеров: не даём планетам/звёздам раздуваться в пол-экрана. */
export const MIN_CONTACT_MARKER_SCALE = 0.75;
export const MAX_CONTACT_MARKER_SCALE = 1.6;

/** Плавный масштаб маркеров от зума: ×1 → 1, ×2.56 → 1.6, дальше строгий потолок 1.6. */
export function contactMarkerScale(zoom: number): number {
  const z = Number.isFinite(zoom) ? Math.max(0.05, zoom) : 1;
  const scaled = Math.sqrt(z);
  return Math.min(MAX_CONTACT_MARKER_SCALE, Math.max(MIN_CONTACT_MARKER_SCALE, Number.isFinite(scaled) ? scaled : 1));
}

/** Радиус зоны попадания маркера контакта в экранных px (растёт вместе с маркером). */
export function contactMarkerHitRadius(contact: PolarContact, zoom = 1): number {
  const m = contactMarkerScale(zoom);
  const kind = contactKind(contact);
  if (kind === 'unknown') return 8 * m;
  if (kind === 'star') return 24 * m;
  if (kind === 'gas') return 20 * m;
  if (kind === 'planet') return 17 * m;
  if (kind === 'base') return 12 * m;
  if (kind === 'ship' || contact.source === 'own') return 11 * m;
  return 10 * m;
}

function scaledStroke(base: number, m: number): number {
  return Math.max(1, base * m);
}

/** Рисует маркер контакта в экранной точке pos (без кольца выделения). */
export function drawContactMarker(
  g: Graphics,
  contact: PolarContact,
  x: number,
  y: number,
  zoom = 1,
): void {
  const source = contact.source ?? 'passive';
  const kind = contactKind(contact);
  const m = contactMarkerScale(zoom);
  if (kind === 'unknown') {
    const mu = m * 1.05;
    g.circle(x, y, 6 * mu).fill({ color: COLOR_PASSIVE, alpha: 0.07 });
    g.circle(x, y, 2.1 * mu).fill({ color: COLOR_PASSIVE, alpha: 0.72 });
    return;
  }
  const color = contactColor(contact);
  const accent = contactAccent(contact);

  if (kind === 'star') {
    const core = 8 * m;
    const arm = 19 * m;
    const inner = 9.5 * m;
    g.circle(x, y, 22 * m).fill({ color, alpha: 0.14 });
    g.circle(x, y, core).fill({ color, alpha: 0.98 });
    g.moveTo(x - arm, y).lineTo(x - inner, y)
      .moveTo(x + inner, y).lineTo(x + arm, y)
      .moveTo(x, y - arm).lineTo(x, y - inner)
      .moveTo(x, y + inner).lineTo(x, y + arm)
      .stroke({ width: scaledStroke(1.5, m), color, alpha: 0.78 });
    g.circle(x, y, 2.6 * m).fill({ color: accent, alpha: 0.85 });
    return;
  }

  if (kind === 'gas') {
    g.circle(x, y, 18 * m).fill({ color, alpha: 0.13 });
    g.circle(x, y, 7.5 * m).fill({ color, alpha: 0.96 });
    drawTiltedRing(g, x, y, 14 * m, 5 * m, accent, contact.hasRings ? 0.92 : 0.4, scaledStroke(1.2, m));
    if (contact.hasRings) {
      drawTiltedRing(g, x, y, 10 * m, 3.4 * m, color, 0.55, scaledStroke(1.1, m));
    }
    g.circle(x - 1.8 * m, y - 1.8 * m, 2.1 * m).fill({ color: 0xffffff, alpha: 0.35 });
    return;
  }

  if (kind === 'planet') {
    g.circle(x, y, 16 * m).fill({ color, alpha: 0.12 });
    g.circle(x, y, 6.5 * m).fill({ color, alpha: 0.96 });
    g.circle(x, y, 6.5 * m).stroke({ width: scaledStroke(1.3, m), color: accent, alpha: 0.65 });
    g.circle(x - 2.1 * m, y - 2.1 * m, 1.6 * m).fill({ color: accent, alpha: 0.75 });
    return;
  }

  if (kind === 'base') {
    const ms = m * 1.05;
    g.circle(x, y, 9 * ms).fill({ color: source === 'own' ? COLOR_SONAR : color, alpha: 0.12 });
    drawHexCore(g, x, y, 4.8 * ms, source === 'own' ? COLOR_SONAR : color, accent, ms);
    return;
  }

  if (kind === 'ship' || source === 'own') {
    const ms = m * 1.05;
    const heading = typeof contact.headingDeg === 'number' && Number.isFinite(contact.headingDeg)
      ? (contact.headingDeg * Math.PI) / 180
      : 0;
    g.circle(x, y, 8 * ms).fill({ color, alpha: 0.12 });
    const tip = { x: x + Math.cos(heading) * 5.4 * ms, y: y + Math.sin(heading) * 5.4 * ms };
    const left = { x: x + Math.cos(heading + 2.4) * 3.7 * ms, y: y + Math.sin(heading + 2.4) * 3.7 * ms };
    const right = { x: x + Math.cos(heading - 2.4) * 3.7 * ms, y: y + Math.sin(heading - 2.4) * 3.7 * ms };
    g.poly([tip.x, tip.y, left.x, left.y, x, y, right.x, right.y]).fill({ color, alpha: 0.96 });
    g.circle(x, y, 1.15 * ms).fill({ color: 0xfff1dc, alpha: 0.9 });
    return;
  }

  g.circle(x, y, 7 * m).fill({ color, alpha: 0.1 });
  g.circle(x, y, 2.8 * m).fill({ color, alpha: 0.95 });
}
