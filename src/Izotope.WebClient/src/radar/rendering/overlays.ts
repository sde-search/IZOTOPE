import type { Graphics } from 'pixi.js';
import type { PolarObserver, PolarScanner } from '../../api/types';
import type { RadarDragState } from '../radarTypes';
import { computeTacticalRings } from '../scaleBar';
import {
  COLOR_INTERSTELLAR,
  COLOR_INTERSTELLAR_ACCENT,
  COLOR_INTERSTELLAR_GLOW,
  interstellarBeamRange,
  normalizeDeg,
  worldToScreen,
} from '../radarMath';

const COLOR_AMBER = 0xd89a3c;
const COLOR_SONAR = 0x4fa8a0;

/** Тонкий силуэт луча при открытом окне сканера (без постоянной сетки). */
export function drawAimBeam(
  g: Graphics,
  cx: number,
  cy: number,
  scale: number,
  widthDeg: number,
  aimDeg: number,
  scanner: PolarScanner,
  computeRange: (base: number, width: number, power: number, cap: number) => number,
  interstellar = false,
  bounds?: { width: number; height: number },
): void {
  const safeWidth = Math.max(1, Math.min(360, widthDeg));
  const rangeWorld = interstellar
    ? interstellarBeamRange(
        scanner.interstellar?.baseRange360 ?? 0,
        safeWidth,
        scanner.interstellar?.maxBeamRange ?? 0,
      )
    : computeRange(
        Math.max(1, scanner.baseRange360 || 1000),
        safeWidth,
        scanner.scannerPowerPercent,
        scanner.maxBeamRange || 0,
      );
  const rRaw = Math.max(6, rangeWorld * scale);
  const maxDim = bounds ? Math.max(bounds.width, bounds.height) : 0;
  const fullLimit = maxDim * 2.5;
  const sectorLimit = maxDim * 1.5;
  if (safeWidth >= 359 && bounds && rRaw > fullLimit) return;
  const r = bounds && safeWidth < 359 ? Math.min(rRaw, sectorLimit) : rRaw;
  const aim = normalizeDeg(aimDeg);
  const color = interstellar ? COLOR_INTERSTELLAR : COLOR_AMBER;
  const accent = interstellar ? COLOR_INTERSTELLAR_ACCENT : COLOR_AMBER;
  const glow = interstellar ? COLOR_INTERSTELLAR_GLOW : COLOR_AMBER;
  if (safeWidth >= 359) {
    g.circle(cx, cy, r).fill({ color: glow, alpha: interstellar ? 0.04 : 0.025 });
    if (interstellar) g.circle(cx, cy, r).stroke({ width: 6, color: glow, alpha: 0.12 });
    g.circle(cx, cy, r).stroke({ width: 1.2, color, alpha: 0.3 });
    if (r > 18) g.circle(cx, cy, r - 14).stroke({ width: 1, color: accent, alpha: 0.16 });
    return;
  }
  const a0 = ((aim - safeWidth / 2) * Math.PI) / 180;
  const a1 = ((aim + safeWidth / 2) * Math.PI) / 180;
  g.moveTo(cx, cy).arc(cx, cy, r, a0, a1).lineTo(cx, cy).fill({ color: glow, alpha: interstellar ? 0.075 : 0.055 });
  if (interstellar) g.arc(cx, cy, r, a0, a1).stroke({ width: 6, color: glow, alpha: 0.12 });
  g.arc(cx, cy, r, a0, a1).stroke({ width: 1.2, color, alpha: 0.4 });
  if (interstellar && r > 18) g.arc(cx, cy, r - 14, a0, a1).stroke({ width: 1, color: accent, alpha: 0.16 });
  g.moveTo(cx, cy).lineTo(cx + Math.cos(a0) * r, cy + Math.sin(a0) * r)
    .stroke({ width: 1, color, alpha: 0.25 });
  g.moveTo(cx, cy).lineTo(cx + Math.cos(a1) * r, cy + Math.sin(a1) * r)
    .stroke({ width: 1, color, alpha: 0.25 });
}

export function drawCourseDrag(
  g: Graphics,
  drag: RadarDragState | null,
  cx: number,
  cy: number,
  scale: number,
  observer: PolarObserver,
): void {
  if (!drag || drag.mode !== 'course') return;
  const speed = Math.max(0, observer.maxSpeed || 0);
  const end = speed > 0
    ? worldToScreen(cx, cy, scale, drag.bearingDeg, speed * drag.hours)
    : { x: drag.x, y: drag.y };
  const maxScreen = Math.hypot(cx, cy);
  const length = Math.hypot(end.x - cx, end.y - cy);
  const clamped = Math.max(0, Math.min(maxScreen, length));
  const display = speed > 0 && length > clamped
    ? {
        x: cx + Math.cos((drag.bearingDeg * Math.PI) / 180) * clamped,
        y: cy + Math.sin((drag.bearingDeg * Math.PI) / 180) * clamped,
      }
    : end;
  g.moveTo(cx, cy).lineTo(display.x, display.y).stroke({ width: 1.8, color: COLOR_AMBER, alpha: 0.9 });
  g.circle(display.x, display.y, 7).fill({ color: COLOR_AMBER, alpha: 0.22 });
  g.circle(display.x, display.y, 7).stroke({ width: 1.8, color: COLOR_AMBER, alpha: 0.95 });
}


/** Тонкие концентрические тактические кольца вокруг корабля на близком зуме (>= 2 px/ед.). */
export function drawTacticalRings(
  g: Graphics,
  cx: number,
  cy: number,
  pixelsPerUnit: number,
  width: number,
  height: number,
): void {
  if (!(pixelsPerUnit >= 2) || width <= 0 || height <= 0) return;
  const maxRadiusPx = Math.max(width, height) * 0.46;
  const { radii } = computeTacticalRings(pixelsPerUnit, maxRadiusPx, 3);
  if (radii.length === 0) return;
  for (const units of radii) {
    const r = units * pixelsPerUnit;
    if (!Number.isFinite(r) || r < 8 || r > maxRadiusPx) continue;
    g.circle(cx, cy, r).stroke({ width: 1, color: COLOR_SONAR, alpha: 0.1 });
  }
}
