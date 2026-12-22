import type { Graphics } from 'pixi.js';
import type { PolarSnapshot } from '../../api/types';
import { worldToScreen } from '../radarMath';
import { computeOrbitAngleRad, type OrbitShift } from '../orbitInterpolation';

const ORBIT_COLOR = 0x63c7bd;
const RING_ALPHA = 0.14;
const ARROW_ALPHA = 0.45;
const MAX_RING_SCREEN_RADIUS_FACTOR = 2.5;

/** Тонкие орбитальные кольца вокруг родительских звёзд в системном режиме. */
export function drawOrbitRings(
  g: Graphics,
  snapshot: PolarSnapshot,
  cx: number,
  cy: number,
  scale: number,
  shiftX: number,
  shiftY: number,
  width: number,
  height: number,
): void {
  const maxDim = Math.max(width, height);
  if (!(maxDim > 0)) return;
  const seen = new Set<string>();
  for (const contact of snapshot.contacts) {
    const orbit = contact.orbit;
    if (!orbit) continue;
    const star = snapshot.contacts.find((item) => item.entityId === orbit.starEntityId);
    if (!star) continue;
    const ringKey = `${orbit.starEntityId}:${orbit.radius}`;
    if (seen.has(ringKey)) continue;
    seen.add(ringKey);
    const radiusPx = orbit.radius * scale;
    if (!Number.isFinite(radiusPx) || radiusPx <= 0) continue;
    if (radiusPx > maxDim * MAX_RING_SCREEN_RADIUS_FACTOR) continue;
    const center = worldToScreen(cx, cy, scale, star.bearingDeg, star.distance);
    center.x -= shiftX;
    center.y -= shiftY;
    g.circle(center.x, center.y, radiusPx).stroke({
      width: 1,
      color: ORBIT_COLOR,
      alpha: RING_ALPHA,
    });
  }
}

/** Короткая стрелка направления движения рядом с орбитальной планетой. */
export function drawOrbitArrows(
  g: Graphics,
  snapshot: PolarSnapshot,
  cx: number,
  cy: number,
  scale: number,
  shiftX: number,
  shiftY: number,
  elapsedSec: number,
  width: number,
  height: number,
  orbitShifts?: Map<string, OrbitShift>,
): void {
  const snapshotSimSeconds = Number(snapshot.simSeconds);
  if (!Number.isFinite(snapshotSimSeconds)) return;
  for (const contact of snapshot.contacts) {
    const orbit = contact.orbit;
    if (!orbit) continue;
    const pos = worldToScreen(cx, cy, scale, contact.bearingDeg, contact.distance);
    if (!(contact.entityId && contact.entityId === snapshot.observer.entityId)) {
      pos.x -= shiftX;
      pos.y -= shiftY;
    }
    const shift = orbitShifts?.get(contact.entityId ?? contact.glyph);
    if (shift) {
      pos.x += shift.dx * scale;
      pos.y += shift.dy * scale;
    }
    if (pos.x < -30 || pos.y < -30 || pos.x > width + 30 || pos.y > height + 30) continue;
    const angle = computeOrbitAngleRad(orbit, snapshotSimSeconds + elapsedSec);
    const tx = -Math.sin(angle);
    const ty = Math.cos(angle);
    const startX = pos.x + tx * 10;
    const startY = pos.y + ty * 10;
    const endX = pos.x + tx * 22;
    const endY = pos.y + ty * 22;
    const headAngle = Math.atan2(ty, tx);
    const headLength = 4;
    const spread = 0.6;
    const h1x = endX - Math.cos(headAngle - spread) * headLength;
    const h1y = endY - Math.sin(headAngle - spread) * headLength;
    const h2x = endX - Math.cos(headAngle + spread) * headLength;
    const h2y = endY - Math.sin(headAngle + spread) * headLength;
    g.moveTo(startX, startY).lineTo(endX, endY)
      .moveTo(endX, endY).lineTo(h1x, h1y)
      .moveTo(endX, endY).lineTo(h2x, h2y)
      .stroke({ width: 1, color: ORBIT_COLOR, alpha: ARROW_ALPHA });
  }
}
