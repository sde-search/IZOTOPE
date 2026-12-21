import type { Graphics } from 'pixi.js';
import type { PolarContact, PolarEcho, PolarObserver, PolarSnapshot } from '../../api/types';
import { echoAlpha, worldToScreen } from '../radarMath';
import { flightVectorGeometry } from '../flightVectorMath';

const COLOR_SONAR = 0x4fa8a0;
const COLOR_AMBER = 0xd89a3c;
const COLOR_STAR = 0xf0b46a;
const COLOR_PLANET = 0x8fb8b0;
const COLOR_BASE = 0x6ad7e8;
const COLOR_PASSIVE = 0x8294a6;
export const FIXATION_MS = 6000;

export function drawEchoes(
  g: Graphics,
  echoes: PolarEcho[],
  cx: number,
  cy: number,
  scale: number,
  now: number,
  selectedEchoId: number | null,
  highlightGlyph: string | null,
): void {
  for (const echo of echoes) {
    const alpha = echoAlpha(echo, now);
    if (alpha <= 0.01) continue;
    const pos = worldToScreen(cx, cy, scale, echo.bearingDeg, echo.distance);
    const selected = selectedEchoId != null && selectedEchoId === echo.echoId;
    const highlighted = highlightGlyph === echo.glyph;
    const detectedMs = Date.parse(echo.detectedAtUtc);
    const age = Number.isFinite(detectedMs) ? now - detectedMs : 9999;
    if (age >= 0 && age < FIXATION_MS) {
      const progress = age / FIXATION_MS;
      const fixColor = echo.charted ? COLOR_SONAR : COLOR_AMBER;
      const pulse = 0.55 + 0.45 * Math.sin(now / 140);
      g.circle(pos.x, pos.y, 8 + progress * 46)
        .stroke({ width: 2.2, color: fixColor, alpha: (1 - progress) * 0.88 });
      g.circle(pos.x, pos.y, 4 + progress * 28)
        .stroke({ width: 1.4, color: fixColor, alpha: (1 - progress) * 0.55 });
      const arm = 10 + progress * 6;
      const gap = 4;
      const tickAlpha = (1 - progress) * pulse;
      g.moveTo(pos.x - arm, pos.y).lineTo(pos.x - gap, pos.y)
        .moveTo(pos.x + gap, pos.y).lineTo(pos.x + arm, pos.y)
        .moveTo(pos.x, pos.y - arm).lineTo(pos.x, pos.y - gap)
        .moveTo(pos.x, pos.y + gap).lineTo(pos.x, pos.y + arm)
        .stroke({ width: 1.8, color: fixColor, alpha: tickAlpha });
    }
    g.circle(pos.x, pos.y, 7).fill({ color: COLOR_AMBER, alpha: alpha * 0.16 });
    g.circle(pos.x, pos.y, 2.4 + echo.signalStrength * 1.4)
      .fill({ color: COLOR_AMBER, alpha: 0.55 + alpha * 0.45 });
    if (selected || highlighted) {
      g.circle(pos.x, pos.y, 12).stroke({ width: 1.8, color: COLOR_AMBER, alpha: 0.9 });
    }
  }
}

export function drawContacts(
  g: Graphics,
  contacts: PolarContact[],
  cx: number,
  cy: number,
  scale: number,
  selectedGlyph: string | null,
  highlightGlyph: string | null,
): void {
  for (const contact of contacts) {
    const pos = worldToScreen(cx, cy, scale, contact.bearingDeg, contact.distance);
    const selected = selectedGlyph != null && selectedGlyph === contact.glyph;
    const highlighted = highlightGlyph != null && highlightGlyph === contact.glyph;
    const color = contactColor(contact);
    const radius = contact.source === 'passive' ? 2.1 : 2.6;
    g.circle(pos.x, pos.y, 8).fill({ color, alpha: contact.source === 'passive' ? 0.08 : 0.14 });
    if (isTechMarker(contact)) {
      g.poly([
        pos.x, pos.y - radius - 0.9,
        pos.x + radius + 0.9, pos.y,
        pos.x, pos.y + radius + 0.9,
        pos.x - radius - 0.9, pos.y,
      ]).fill({ color, alpha: 0.95 });
    } else {
      g.circle(pos.x, pos.y, radius).fill({ color, alpha: 0.95 });
    }
    if (selected || highlighted) {
      g.circle(pos.x, pos.y, 11).stroke({ width: 1.8, color: COLOR_AMBER, alpha: 0.9 });
      g.moveTo(cx, cy).lineTo(pos.x, pos.y).stroke({ width: 1, color: COLOR_AMBER, alpha: 0.35 });
    }
  }
}

export function drawFlightVector(
  g: Graphics,
  snapshot: PolarSnapshot,
  cx: number,
  cy: number,
  scale: number,
  width: number,
  height: number,
): void {
  const vec = flightVectorGeometry(
    snapshot.observer, snapshot.contacts, cx, cy, scale, width, height,
  );
  if (!vec) return;
  const { from, to, dirX, dirY, lengthPx } = vec;
  g.moveTo(from.x, from.y).lineTo(to.x, to.y)
    .stroke({ width: 7, color: COLOR_AMBER, alpha: 0.14 });
  g.moveTo(from.x, from.y).lineTo(to.x, to.y)
    .stroke({ width: 2.2, color: COLOR_AMBER, alpha: 0.92 });
  g.circle(from.x, from.y, 3.5).fill({ color: COLOR_AMBER, alpha: 0.85 });
  const head = Math.max(9, Math.min(18, lengthPx * 0.3));
  const half = head * 0.48;
  const perpX = -dirY;
  const perpY = dirX;
  const baseX = to.x - dirX * head;
  const baseY = to.y - dirY * head;
  g.poly([
    to.x, to.y,
    baseX + perpX * half, baseY + perpY * half,
    baseX - perpX * half, baseY - perpY * half,
  ]).fill({ color: COLOR_AMBER, alpha: 0.96 });
  if (vec.targetGlyph) {
    g.circle(to.x, to.y, 9).stroke({ width: 1.4, color: COLOR_AMBER, alpha: 0.75 });
  }
}

export function drawShip(g: Graphics, observer: PolarObserver, cx: number, cy: number): void {
  g.circle(cx, cy, 8).fill({ color: COLOR_AMBER, alpha: 0.12 });
  const headingRad = observer.headingDeg != null && Number.isFinite(observer.headingDeg)
    ? (observer.headingDeg * Math.PI) / 180
    : 0;
  const tip = { x: cx + Math.cos(headingRad) * 8, y: cy + Math.sin(headingRad) * 8 };
  const left = {
    x: cx + Math.cos(headingRad + 2.5) * 5.5,
    y: cy + Math.sin(headingRad + 2.5) * 5.5,
  };
  const right = {
    x: cx + Math.cos(headingRad - 2.5) * 5.5,
    y: cy + Math.sin(headingRad - 2.5) * 5.5,
  };
  g.poly([tip.x, tip.y, left.x, left.y, cx, cy, right.x, right.y]).fill({ color: COLOR_AMBER, alpha: 0.95 });
  g.circle(cx, cy, 1.6).fill({ color: 0xfff1dc, alpha: 0.95 });
}

function contactColor(contact: PolarContact): number {
  const source = contact.source ?? 'passive';
  if (source === 'own') return COLOR_SONAR;
  if (source !== 'charted') return COLOR_PASSIVE;
  const kind = (contact.kind || '').toLowerCase();
  if (kind.includes('star')) return COLOR_STAR;
  if (kind.includes('planet')) return COLOR_PLANET;
  if (kind.includes('base') || kind.includes('station') || kind.includes('module')) return COLOR_BASE;
  return 0xa8b8c8;
}

function isTechMarker(contact: PolarContact): boolean {
  const source = contact.source ?? 'passive';
  if (source === 'own') return true;
  const kind = (contact.kind || '').toLowerCase();
  return kind.includes('base') || kind.includes('station') || kind.includes('module');
}
