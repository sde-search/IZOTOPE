import type { Graphics } from 'pixi.js';

export interface DashSegment {
  x1: number;
  y1: number;
  x2: number;
  y2: number;
}

export interface DashStyle {
  color: number;
  alpha?: number;
  width?: number;
  dashPx?: number;
  gapPx?: number;
  maxDashes?: number;
}

/** Разбивает отрезок на короткие штрихи (чистая функция, детерминированная). */
export function buildDashSegments(
  x1: number,
  y1: number,
  x2: number,
  y2: number,
  dashPx = 5,
  gapPx = 4,
  maxDashes = 160,
): DashSegment[] {
  if (![x1, y1, x2, y2].every((value) => Number.isFinite(value))) return [];
  if (!Number.isFinite(maxDashes) || maxDashes <= 0) return [];
  const length = Math.hypot(x2 - x1, y2 - y1);
  if (length <= 1e-6) return [];
  const dash = Number.isFinite(dashPx) && dashPx > 0 ? dashPx : 5;
  const gap = Number.isFinite(gapPx) && gapPx >= 0 ? gapPx : 4;
  const period = dash + gap;
  const step = period > 0 ? period : dash;
  const dx = (x2 - x1) / length;
  const dy = (y2 - y1) / length;
  const limit = Math.min(Math.ceil(length / step), Math.floor(maxDashes));
  const segments: DashSegment[] = [];
  for (let i = 0; i < limit; i += 1) {
    const start = i * step;
    if (start >= length) break;
    const end = Math.min(length, start + dash);
    if (end <= start + 0.01) continue;
    segments.push({
      x1: x1 + dx * start,
      y1: y1 + dy * start,
      x2: x1 + dx * end,
      y2: y1 + dy * end,
    });
  }
  return segments;
}

/** Рисует тонкую пунктирную линию одним stroke на все штрихи. */
export function drawDashedLine(
  g: Graphics,
  x1: number,
  y1: number,
  x2: number,
  y2: number,
  style: DashStyle,
): void {
  const segments = buildDashSegments(
    x1, y1, x2, y2,
    style.dashPx ?? 5,
    style.gapPx ?? 4,
    style.maxDashes ?? 160,
  );
  if (segments.length === 0) return;
  for (const segment of segments) {
    g.moveTo(segment.x1, segment.y1).lineTo(segment.x2, segment.y2);
  }
  g.stroke({
    width: style.width ?? 1,
    color: style.color,
    alpha: style.alpha ?? 0.65,
  });
}
