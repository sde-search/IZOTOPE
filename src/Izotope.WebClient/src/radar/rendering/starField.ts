import type { Graphics } from 'pixi.js';
import type { StarLayer } from '../deepSpace';
import { glyphParallaxShift } from '../deepSpace';

export const SPACE_BACKGROUND = 0x04060a;

/** Параллакс фоновых звёзд ограничен: при тактическом зуме 500–4096 фон не разлетается. */
export function starFieldParallaxFactor(layerParallax: number, zoom: number): number {
  const z = Number.isFinite(zoom) ? Math.max(0, Math.min(zoom, 4)) : 1;
  return layerParallax * (0.65 + z * 0.35);
}

/** Фон глубокого космоса + декоративные звёзды с параллаксом (без сетки/колец). */
export function drawStarField(
  g: Graphics,
  layers: StarLayer[],
  width: number,
  height: number,
  cx: number,
  cy: number,
  zoom: number,
  pointer: { nx: number; ny: number },
  glyph: string,
  panX = 0,
  panY = 0,
): void {
  g.rect(0, 0, width, height).fill({ color: SPACE_BACKGROUND, alpha: 1 });
  if (layers.length === 0) return;
  const shift = glyphParallaxShift(glyph);
  for (const layer of layers) {
    const factor = starFieldParallaxFactor(layer.parallax, zoom);
    const ox = (-pointer.nx * 34 - shift.x * 10) * factor;
    const oy = (-pointer.ny * 34 - shift.y * 10) * factor;
    for (const star of layer.stars) {
      const sx = cx + panX * layer.parallax + star.x * width * 0.55 + ox;
      const sy = cy + panY * layer.parallax + star.y * height * 0.55 + oy;
      if (sx < -2 || sy < -2 || sx > width + 2 || sy > height + 2) continue;
      g.circle(sx, sy, star.radius).fill({ color: layer.color, alpha: star.alpha });
    }
  }
}
