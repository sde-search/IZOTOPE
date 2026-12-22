export interface PanOffset {
  x: number;
  y: number;
}

export const ZERO_PAN: PanOffset = { x: 0, y: 0 };
export const MIN_ZOOM = 0.3;
export const MAX_ZOOM = 4096;
export const MAX_TACTICAL_PX_PER_UNIT = 120;
export const TACTICAL_PX_PER_UNIT = 50;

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

export function clampZoom(value: number, maxZoom = MAX_ZOOM): number {
  if (!Number.isFinite(value)) return 1;
  const cap = Number.isFinite(maxZoom) && maxZoom > 0 ? Math.min(MAX_ZOOM, maxZoom) : MAX_ZOOM;
  return Math.max(MIN_ZOOM, Math.min(cap, value));
}

/** Адаптивный верхний зум: не выше MAX_TACTICAL_PX_PER_UNIT экранных px на 1 ед. (и не выше MAX_ZOOM). */
export function computeMaxZoomForScope(
  width: number,
  height: number,
  viewRange: number,
  maxPxPerUnit = MAX_TACTICAL_PX_PER_UNIT,
): number {
  const minDim = Math.min(Math.max(1, width), Math.max(1, height));
  if (!(viewRange > 0) || !(maxPxPerUnit > 0)) return MAX_ZOOM;
  const pxPerUnitAtZoom1 = (minDim * 0.44) / viewRange;
  if (!Number.isFinite(pxPerUnitAtZoom1) || pxPerUnitAtZoom1 <= 0) return MAX_ZOOM;
  return clampZoom(maxPxPerUnit / pxPerUnitAtZoom1);
}

/** Зум, дающий targetPxPerUnit экранных пикселей на 1 мировую единицу (БЛИЖНИЙ: 50 px/ед.). */
export function computeTacticalZoom(
  width: number,
  height: number,
  viewRange: number,
  targetPxPerUnit = TACTICAL_PX_PER_UNIT,
): number {
  const minDim = Math.min(Math.max(1, width), Math.max(1, height));
  if (!(viewRange > 0) || !(targetPxPerUnit > 0)) return 1;
  const raw = (targetPxPerUnit * viewRange) / (minDim * 0.44);
  return clampZoom(Number.isFinite(raw) ? raw : 1);
}

/** Плавный мультипликативный шаг колеса мыши: ~×2.5 на полный щелчок, мелкие дельты — плавно. */
export function zoomFromWheel(current: number, deltaY: number, maxZoom = MAX_ZOOM): number {
  const normalized = Math.max(-1, Math.min(1, (Number.isFinite(deltaY) ? deltaY : 0) / 120));
  const factor = Math.exp(-normalized * 1.1);
  return clampZoom((Number.isFinite(current) ? current : 1) * factor, maxZoom);
}

/** Шаг камеры кнопками −/+ окна КАРТА (×1.5 за клик, обратный шаг 1/1.5). */
export function stepZoom(current: number, direction: 1 | -1, maxZoom = MAX_ZOOM): number {
  const base = Number.isFinite(current) && current > 0 ? current : 1;
  return clampZoom(base * (direction > 0 ? 1.5 : 1 / 1.5), maxZoom);
}
