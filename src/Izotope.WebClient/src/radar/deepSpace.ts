export interface DeepStar {
  x: number;
  y: number;
  radius: number;
  alpha: number;
}

export interface StarLayer {
  parallax: number;
  color: number;
  stars: DeepStar[];
}

/** Детерминированные слои далёких декоративных звёзд для параллакса глубокого космоса. */
export function createStarLayers(seed = 0x1a2b3c4d): StarLayer[] {
  let state = seed >>> 0;
  const random = () => {
    state = (state * 1664525 + 1013904223) >>> 0;
    return state / 4294967296;
  };

  const makeLayer = (
    count: number,
    parallax: number,
    color: number,
    minR: number,
    maxR: number,
    minA: number,
    maxA: number,
  ): StarLayer => {
    const stars: DeepStar[] = [];
    for (let i = 0; i < count; i++) {
      stars.push({
        x: (random() * 2 - 1) * 1.25,
        y: (random() * 2 - 1) * 1.25,
        radius: minR + random() * (maxR - minR),
        alpha: minA + random() * (maxA - minA),
      });
    }
    return { parallax, color, stars };
  };

  return [
    makeLayer(96, 0.06, 0x8fa6bc, 0.6, 0.9, 0.16, 0.34),
    makeLayer(58, 0.14, 0xbfd0e0, 0.75, 1.15, 0.24, 0.48),
    makeLayer(26, 0.26, 0xf2e8d5, 0.95, 1.4, 0.3, 0.58),
  ];
}

/** Стабильный сдвиг фона от глифа текущего сектора (без сырых координат). */
export function glyphParallaxShift(glyph: string): { x: number; y: number } {
  let hash = 2166136261;
  for (let i = 0; i < glyph.length; i++) {
    hash ^= glyph.charCodeAt(i);
    hash = Math.imul(hash, 16777619) >>> 0;
  }
  const nx = ((hash & 0xffff) / 0xffff) * 2 - 1;
  const ny = (((hash >>> 16) & 0xffff) / 0xffff) * 2 - 1;
  return { x: nx, y: ny };
}
