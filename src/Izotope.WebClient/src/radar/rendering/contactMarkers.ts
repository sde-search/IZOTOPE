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
  g.stroke({ width: 1, color, alpha });
}

function drawHexCore(g: Graphics, x: number, y: number, radius: number, color: number, accent: number): void {
  const points: number[] = [];
  for (let i = 0; i < 6; i += 1) {
    const angle = (Math.PI / 3) * i - Math.PI / 6;
    points.push(x + Math.cos(angle) * radius, y + Math.sin(angle) * radius);
  }
  g.poly(points).fill({ color, alpha: 0.95 });
  g.rect(x - 1.3, y - 1.3, 2.6, 2.6).fill({ color: accent, alpha: 0.9 });
}

/** Рисует маркер контакта в экранной точке pos (без кольца выделения). */
export function drawContactMarker(
  g: Graphics,
  contact: PolarContact,
  x: number,
  y: number,
): void {
  const source = contact.source ?? 'passive';
  const kind = contactKind(contact);
  if (kind === 'unknown') {
    g.circle(x, y, 6).fill({ color: COLOR_PASSIVE, alpha: 0.07 });
    g.circle(x, y, 2.1).fill({ color: COLOR_PASSIVE, alpha: 0.72 });
    return;
  }
  const color = contactColor(contact);
  const accent = contactAccent(contact);

  if (kind === 'star') {
    g.circle(x, y, 10).fill({ color, alpha: 0.14 });
    g.circle(x, y, 4.2).fill({ color, alpha: 0.98 });
    const arm = 8.2;
    g.moveTo(x - arm, y).lineTo(x - 5.2, y)
      .moveTo(x + 5.2, y).lineTo(x + arm, y)
      .moveTo(x, y - arm).lineTo(x, y - 5.2)
      .moveTo(x, y + 5.2).lineTo(x, y + arm)
      .stroke({ width: 1.2, color, alpha: 0.78 });
    g.circle(x, y, 1.5).fill({ color: accent, alpha: 0.85 });
    return;
  }

  if (kind === 'gas') {
    g.circle(x, y, 9).fill({ color, alpha: 0.13 });
    g.circle(x, y, 3.8).fill({ color, alpha: 0.96 });
    drawTiltedRing(g, x, y, 7.2, 2.5, accent, contact.hasRings ? 0.92 : 0.4);
    if (contact.hasRings) drawTiltedRing(g, x, y, 5.3, 1.6, color, 0.55);
    g.circle(x - 1, y - 1, 1.1).fill({ color: 0xffffff, alpha: 0.35 });
    return;
  }

  if (kind === 'planet') {
    g.circle(x, y, 8).fill({ color, alpha: 0.11 });
    g.circle(x, y, 3.4).fill({ color, alpha: 0.96 });
    g.circle(x, y, 3.4).stroke({ width: 0.8, color: accent, alpha: 0.65 });
    g.circle(x - 1.1, y - 1.1, 0.9).fill({ color: accent, alpha: 0.75 });
    return;
  }

  if (kind === 'base') {
    g.circle(x, y, 9).fill({ color: source === 'own' ? COLOR_SONAR : color, alpha: 0.12 });
    drawHexCore(g, x, y, 4.6, source === 'own' ? COLOR_SONAR : color, accent);
    return;
  }

  if (kind === 'ship' || source === 'own') {
    const heading = typeof contact.headingDeg === 'number' && Number.isFinite(contact.headingDeg)
      ? (contact.headingDeg * Math.PI) / 180
      : 0;
    g.circle(x, y, 8).fill({ color, alpha: 0.12 });
    const tip = { x: x + Math.cos(heading) * 5.2, y: y + Math.sin(heading) * 5.2 };
    const left = { x: x + Math.cos(heading + 2.4) * 3.6, y: y + Math.sin(heading + 2.4) * 3.6 };
    const right = { x: x + Math.cos(heading - 2.4) * 3.6, y: y + Math.sin(heading - 2.4) * 3.6 };
    g.poly([tip.x, tip.y, left.x, left.y, x, y, right.x, right.y]).fill({ color, alpha: 0.96 });
    g.circle(x, y, 1.1).fill({ color: 0xfff1dc, alpha: 0.9 });
    return;
  }

  g.circle(x, y, 7).fill({ color, alpha: 0.1 });
  g.circle(x, y, 2.8).fill({ color, alpha: 0.95 });
}
