export interface PanOffset {
  x: number;
  y: number;
}

export const ZERO_PAN: PanOffset = { x: 0, y: 0 };
export const MIN_ZOOM = 0.3;
export const MAX_ZOOM = 64;

/** Центр сцены (корабль) с учётом смещения камеры в пикселях экрана. */
export function sceneCenter(width: number, height: number, pan: PanOffset): { cx: number; cy: number } {
  return {
    cx: Math.max(0, width) / 2 + (Number.isFinite(pan.x) ? pan.x : 0),
    cy: Math.max(0, height) / 2 + (Number.isFinite(pan.y) ? pan.y : 0),
  };
}

export function panByDrag(start: PanOffset, dx: number, dy: number): PanOffset {
  return {
    x: start.x + (Number.isFinite(dx) ? dx : 0),
    y: start.y + (Number.isFinite(dy) ? dy : 0),
  };
}

export function clampZoom(value: number): number {
  if (!Number.isFinite(value)) return 1;
  return Math.max(MIN_ZOOM, Math.min(MAX_ZOOM, value));
}

/** Плавный экспоненциальный шаг колеса мыши с потолком ×64. */
export function zoomFromWheel(current: number, deltaY: number): number {
  const normalized = Math.max(-1, Math.min(1, (Number.isFinite(deltaY) ? deltaY : 0) / 400));
  const factor = Math.exp(-normalized * 0.45);
  return clampZoom((Number.isFinite(current) ? current : 1) * factor);
}

/** Шаг камеры кнопками −/+ окна КАРТА (×1.25 за клик). */
export function stepZoom(current: number, direction: 1 | -1): number {
  const base = Number.isFinite(current) && current > 0 ? current : 1;
  return clampZoom(base * (direction > 0 ? 1.25 : 0.8));
}
