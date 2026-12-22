import type { Graphics } from 'pixi.js';
import type { PolarEcho, PolarObserver, PolarSnapshot } from '../../api/types';
import { echoAlpha, worldToScreen } from '../radarMath';
import { clampSegmentToViewport, flightVectorGeometry, type FlightVectorOptions } from '../flightVectorMath';
import { drawDashedLine } from '../dashedLine';
import type { OrbitShift } from '../orbitInterpolation';
import { COLOR_AMBER, COLOR_SONAR, contactMarkerHitRadius, drawContactMarker } from './contactMarkers';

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
  ringColor = COLOR_AMBER,
  view?: { width: number; height: number; shiftX?: number; shiftY?: number },
): void {
  for (const echo of echoes) {
    const alpha = echoAlpha(echo, now);
    if (alpha <= 0.01) continue;
    const pos = worldToScreen(cx, cy, scale, echo.bearingDeg, echo.distance);
    if (view) {
      pos.x -= (view.shiftX ?? 0) * scale;
      pos.y -= (view.shiftY ?? 0) * scale;
      if (pos.x < -140 || pos.y < -140 || pos.x > view.width + 140 || pos.y > view.height + 140) continue;
    }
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
      g.circle(pos.x, pos.y, 12).stroke({ width: 1.8, color: ringColor, alpha: 0.9 });
    }
  }
}

export function drawContacts(
  g: Graphics,
  contacts: PolarSnapshot['contacts'],
  cx: number,
  cy: number,
  scale: number,
  selectedGlyph: string | null,
  highlightGlyph: string | null,
  zoom = 1,
  ringColor = COLOR_AMBER,
  view?: {
    width: number; height: number; shiftX?: number; shiftY?: number; observerId?: string;
    orbitShifts?: Map<string, OrbitShift>;
  },
): void {
  for (const contact of contacts) {
    // Свой корабль-наблюдатель рисуется шевроном drawShip (центр), без дубля маркера контакта.
    if (view?.observerId && contact.entityId === view.observerId) continue;
    const pos = worldToScreen(cx, cy, scale, contact.bearingDeg, contact.distance);
    if (view) {
      const self = Boolean(contact.entityId && contact.entityId === view.observerId);
      if (!self) {
        pos.x -= (view.shiftX ?? 0) * scale;
        pos.y -= (view.shiftY ?? 0) * scale;
      }
      const orbitShift = view.orbitShifts?.get(contact.entityId ?? contact.glyph);
      if (orbitShift) {
        pos.x += orbitShift.dx * scale;
        pos.y += orbitShift.dy * scale;
      }
      if (pos.x < -140 || pos.y < -140 || pos.x > view.width + 140 || pos.y > view.height + 140) continue;
    }
    const selected = selectedGlyph != null && selectedGlyph === contact.glyph;
    const highlighted = highlightGlyph != null && highlightGlyph === contact.glyph;
    drawContactMarker(g, contact, pos.x, pos.y, zoom);
    if (selected || highlighted) {
      const ring = Math.max(11, contactMarkerHitRadius(contact, zoom) + 2);
      g.circle(pos.x, pos.y, ring).stroke({ width: 1.8, color: ringColor, alpha: 0.9 });
      g.moveTo(cx, cy).lineTo(pos.x, pos.y).stroke({ width: 1, color: ringColor, alpha: 0.35 });
    }
  }
}

/** Тонкий пунктирный маршрут наблюдателя до точки назначения (Liang–Barsky клип у края). */
export function drawFlightVector(
  g: Graphics,
  snapshot: PolarSnapshot,
  cx: number,
  cy: number,
  scale: number,
  width: number,
  height: number,
  options: FlightVectorOptions = {},
): void {
  const vec = flightVectorGeometry(
    snapshot.observer, snapshot.contacts, cx, cy, scale, width, height, options,
  );
  if (!vec) return;
  drawDashedLine(g, vec.from.x, vec.from.y, vec.end.x, vec.end.y, {
    color: COLOR_AMBER, alpha: 0.72, width: 1, dashPx: 5, gapPx: 4,
  });
  if (vec.clipped) {
    drawRouteArrow(g, vec.end, vec.dirX, vec.dirY, COLOR_AMBER, 0.9);
    g.circle(vec.end.x, vec.end.y, 2.2).fill({ color: COLOR_AMBER, alpha: 0.85 });
  } else {
    g.circle(vec.end.x, vec.end.y, 7).stroke({ width: 1, color: COLOR_AMBER, alpha: 0.55 });
    g.circle(vec.end.x, vec.end.y, 2.2).fill({ color: COLOR_AMBER, alpha: 0.9 });
  }
}

function drawRouteArrow(
  g: Graphics,
  end: { x: number; y: number },
  dirX: number,
  dirY: number,
  color: number,
  alpha: number,
): void {
  const angle = Math.atan2(dirY, dirX);
  const len = 9;
  const a1 = angle + 2.55;
  const a2 = angle - 2.55;
  g.moveTo(end.x + Math.cos(a1) * len, end.y + Math.sin(a1) * len)
    .lineTo(end.x, end.y)
    .lineTo(end.x + Math.cos(a2) * len, end.y + Math.sin(a2) * len)
    .stroke({ width: 1.5, color, alpha });
}

function shiftedContactPos(
  contact: PolarSnapshot['contacts'][number],
  observerId: string,
  cx: number,
  cy: number,
  scale: number,
  options: FlightVectorOptions,
): { x: number; y: number } {
  const pos = worldToScreen(cx, cy, scale, contact.bearingDeg, contact.distance);
  const self = Boolean(contact.entityId && contact.entityId === observerId);
  if (!self) {
    pos.x -= (options.motionShift?.dx ?? 0) * scale;
    pos.y -= (options.motionShift?.dy ?? 0) * scale;
  }
  const orbitShift = options.orbitShifts?.get(contact.entityId ?? contact.glyph);
  if (orbitShift) {
    pos.x += orbitShift.dx * scale;
    pos.y += orbitShift.dy * scale;
  }
  return pos;
}

function shortHeadingTick(
  from: { x: number; y: number },
  headingDeg: number,
  length = 18,
): { x: number; y: number } {
  const rad = (headingDeg * Math.PI) / 180;
  return {
    x: from.x + Math.cos(rad) * length,
    y: from.y + Math.sin(rad) * length,
  };
}

/** Пунктирные маршруты всех видимых/контролируемых кораблей; при неизвестной цели — короткая засечка. */
export function drawContactVectors(
  g: Graphics,
  snapshot: PolarSnapshot,
  cx: number,
  cy: number,
  scale: number,
  width: number,
  height: number,
  options: FlightVectorOptions = {},
): void {
  const observerId = snapshot.observer.entityId;
  for (const contact of snapshot.contacts) {
    if (!contact.inTransit || contact.headingDeg == null || !Number.isFinite(contact.headingDeg)) continue;
    if (contact.entityId && contact.entityId === observerId) continue;
    const isOwn = contact.source === 'own';
    const color = isOwn ? COLOR_SONAR : 0xd8a05a;
    const from = shiftedContactPos(contact, observerId, cx, cy, scale, options);
    if (from.x < -120 || from.y < -120 || from.x > width + 120 || from.y > height + 120) continue;
    const target = contact.targetGlyph
      ? snapshot.contacts.find((item) => item.glyph === contact.targetGlyph) ?? null
      : null;
    if (target) {
      const to = shiftedContactPos(target, observerId, cx, cy, scale, options);
      const dx = to.x - from.x;
      const dy = to.y - from.y;
      const rawLen = Math.hypot(dx, dy);
      if (!(rawLen > 1e-6)) continue;
      const clamped = clampSegmentToViewport(from, to, width, height);
      drawDashedLine(g, from.x, from.y, clamped.end.x, clamped.end.y, {
        color, alpha: isOwn ? 0.6 : 0.45, width: 1, dashPx: 4, gapPx: 4,
      });
      if (clamped.clipped) {
        drawRouteArrow(g, clamped.end, dx / rawLen, dy / rawLen, color, isOwn ? 0.8 : 0.6);
      }
      g.circle(clamped.end.x, clamped.end.y, 1.6).fill({ color, alpha: isOwn ? 0.8 : 0.6 });
    } else {
      const to = shortHeadingTick(from, contact.headingDeg, 18);
      g.moveTo(from.x, from.y).lineTo(to.x, to.y).stroke({
        width: 1, color, alpha: isOwn ? 0.55 : 0.4,
      });
      g.circle(to.x, to.y, 1.2).fill({ color, alpha: isOwn ? 0.7 : 0.5 });
    }
  }

  for (const echo of snapshot.echoes) {
    const heading = echo.headingDeg;
    if (heading == null || !Number.isFinite(heading)) continue;
    const from = worldToScreen(cx, cy, scale, echo.bearingDeg, echo.distance);
    from.x -= (options.motionShift?.dx ?? 0) * scale;
    from.y -= (options.motionShift?.dy ?? 0) * scale;
    if (from.x < -120 || from.y < -120 || from.x > width + 120 || from.y > height + 120) continue;
    const to = shortHeadingTick(from, heading, 16);
    g.moveTo(from.x, from.y).lineTo(to.x, to.y).stroke({ width: 1, color: 0xd8a05a, alpha: 0.4 });
  }
}

export function drawShip(g: Graphics, observer: PolarObserver, cx: number, cy: number): void {
  if (observer.planetStatus === 'landed') {
    // Посадочное кольцо: планета остаётся под шевроном, корабль без дубля маркера.
    g.circle(cx, cy, 13).stroke({ width: 1.4, color: COLOR_SONAR, alpha: 0.85 });
    g.circle(cx, cy, 18).stroke({ width: 1, color: COLOR_SONAR, alpha: 0.35 });
  }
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
