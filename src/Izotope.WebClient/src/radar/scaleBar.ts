export interface ScaleBarInfo {
  worldUnits: number;
  pixelWidth: number;
  label: string;
}

function niceCandidates(): number[] {
  const result: number[] = [];
  for (let exp = -2; exp <= 12; exp += 1) {
    const base = 10 ** exp;
    result.push(base, 2 * base, 5 * base);
  }
  return result;
}

function trimNumber(value: number): string {
  if (!Number.isFinite(value)) return '0';
  const rounded = Math.abs(value) >= 100 ? Math.round(value) : Math.round(value * 1000) / 1000;
  return String(rounded);
}

export function formatWorldUnits(worldUnits: number): string {
  if (!(worldUnits > 0) || !Number.isFinite(worldUnits)) return '0 ед.';
  if (worldUnits >= 1_000_000) return `${trimNumber(worldUnits / 1_000_000)}M ед.`;
  if (worldUnits >= 1_000) return `${trimNumber(worldUnits / 1_000)}K ед.`;
  return `${trimNumber(worldUnits)} ед.`;
}

/**
 * Красивая масштабная линейка: шаг 1/2/5×10^k, ширина в [minPx..maxPx]
 * (либо наибольший подходящий шаг <= maxPx на краях диапазона).
 */
export function computeScaleBar(
  pixelsPerUnit: number,
  minPx = 56,
  maxPx = 130,
): ScaleBarInfo {
  const ppu = Number.isFinite(pixelsPerUnit) ? Math.max(1e-12, pixelsPerUnit) : 1;
  const maxWidth = Math.max(1, Number.isFinite(maxPx) ? maxPx : 130);
  const minWidth = Math.max(1, Math.min(maxWidth, Number.isFinite(minPx) ? minPx : 56));
  const candidates = niceCandidates();
  let best: ScaleBarInfo | null = null;
  for (const units of candidates) {
    const pixelWidth = units * ppu;
    if (pixelWidth > maxWidth) break;
    best = { worldUnits: units, pixelWidth, label: formatWorldUnits(units) };
    if (pixelWidth >= minWidth) {
      // Продолжаем искать максимальный красивый шаг <= maxPx.
    }
  }
  if (!best) {
    const units = candidates[0];
    const pixelWidth = units * ppu;
    return { worldUnits: units, pixelWidth, label: formatWorldUnits(units) };
  }
  return best;
}

/** Шаг и радиусы (в мировых единицах) для 2–3 тактических колец вокруг корабля. */
export function computeTacticalRings(
  pixelsPerUnit: number,
  maxRadiusPx: number,
  maxRings = 3,
): { step: number; radii: number[] } {
  if (!(pixelsPerUnit >= 2) || !(maxRadiusPx > 0) || maxRings <= 0) return { step: 0, radii: [] };
  const steps = [1, 5, 10, 50, 100, 500, 1000, 5000, 10000, 50000, 100000, 500000, 1000000];
  const minRingPx = 40;
  const step = steps.find((value) => value * pixelsPerUnit >= minRingPx) ?? steps[steps.length - 1];
  const radii: number[] = [];
  for (let i = 1; i <= maxRings; i += 1) {
    const radius = step * i;
    if (radius * pixelsPerUnit > maxRadiusPx) break;
    radii.push(radius);
  }
  return { step, radii };
}
