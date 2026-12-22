import type { Graphics } from 'pixi.js';
import type { PolarWave } from '../../api/types';
import {
  COLOR_INTERSTELLAR,
  COLOR_INTERSTELLAR_ACCENT,
  COLOR_INTERSTELLAR_GLOW,
  computeWaveRadius,
  sectorWidth,
  waveOriginScreen,
} from '../radarMath';

const COLOR_SONAR = 0x4fa8a0;
const COLOR_AMBER = 0xd89a3c;

/** Видимые волны импульсов/чата 60 FPS; чужая волна рисуется вокруг своего origin. */
export function drawWaves(
  g: Graphics,
  waves: PolarWave[],
  cx: number,
  cy: number,
  scale: number,
  width: number,
  height: number,
  now: number,
): void {
  const maxScreen = Math.hypot(width, height) * 1.8;
  for (const wave of waves) {
    const radiusWorld = computeWaveRadius(wave, now);
    if (radiusWorld <= 0) continue;
    const r = radiusWorld * scale;
    if (r > maxScreen) continue;
    const origin = waveOriginScreen(cx, cy, scale, wave);
    const expiresMs = Date.parse(wave.expiresAtUtc);
    const remaining = Number.isFinite(expiresMs) ? clamp((expiresMs - now) / 8000, 0.2, 1) : 0.7;
    const interstellar = wave.kind === 'interstellar_scan';
    const ownColor = interstellar ? COLOR_INTERSTELLAR : COLOR_SONAR;
    const color = wave.isOwn ? ownColor : (interstellar ? COLOR_INTERSTELLAR_ACCENT : COLOR_AMBER);
    const glow = interstellar ? COLOR_INTERSTELLAR_GLOW : color;
    const alpha = (wave.isOwn ? 0.85 : 0.55) * remaining;
    const widthDeg = sectorWidth(wave.angleStart, wave.angleEnd);
    if (widthDeg >= 359) {
      g.circle(origin.x, origin.y, r).fill({ color: glow, alpha: 0.03 * remaining });
      if (interstellar) g.circle(origin.x, origin.y, r).stroke({ width: 16, color: glow, alpha: 0.11 * remaining });
      g.circle(origin.x, origin.y, r).stroke({ width: 9, color, alpha: 0.12 * remaining });
      g.circle(origin.x, origin.y, r).stroke({ width: 2.2, color, alpha });
      if (r > 12) g.circle(origin.x, origin.y, r - 10).stroke({ width: 1.2, color, alpha: alpha * 0.35 });
      if (r > 26) g.circle(origin.x, origin.y, r - 22).stroke({ width: 1, color, alpha: alpha * 0.18 });
    } else {
      const a0 = (wave.angleStart * Math.PI) / 180;
      const a1 = ((wave.angleStart + widthDeg) * Math.PI) / 180;
      g.moveTo(origin.x, origin.y).arc(origin.x, origin.y, r, a0, a1).lineTo(origin.x, origin.y)
        .fill({ color: glow, alpha: 0.07 * remaining });
      if (interstellar) g.arc(origin.x, origin.y, r, a0, a1).stroke({ width: 16, color: glow, alpha: 0.12 * remaining });
      g.arc(origin.x, origin.y, r, a0, a1).stroke({ width: 9, color, alpha: 0.14 * remaining });
      g.arc(origin.x, origin.y, r, a0, a1).stroke({ width: 2.5, color, alpha });
      if (r > 12) g.arc(origin.x, origin.y, r - 10, a0, a1).stroke({ width: 1.2, color, alpha: alpha * 0.35 });
      if (r > 26) g.arc(origin.x, origin.y, r - 22, a0, a1).stroke({ width: 1, color, alpha: alpha * 0.18 });
      const startX = origin.x + Math.cos(a0) * r;
      const startY = origin.y + Math.sin(a0) * r;
      const endX = origin.x + Math.cos(a1) * r;
      const endY = origin.y + Math.sin(a1) * r;
      g.moveTo(origin.x, origin.y).lineTo(startX, startY).stroke({ width: 1, color, alpha: alpha * 0.22 });
      g.moveTo(origin.x, origin.y).lineTo(endX, endY).stroke({ width: 1, color, alpha: alpha * 0.22 });
    }
  }
}

function clamp(value: number, min: number, max: number): number {
  return Math.max(min, Math.min(max, value));
}
