import type { OrbitInfo } from '../api/types';

export interface RadarTarget {
  kind: 'contact' | 'echo';
  echoId?: number;
  entityId?: string;
  source?: string;
  glyph: string;
  bearingDeg: number;
  distance: number;
  label: string;
  signalStrength?: number;
  name?: string | null;
  primaryColor?: string | null;
  accentColor?: string | null;
  hasRings?: boolean;
  inTransit?: boolean;
  courseMode?: string | null;
  headingDeg?: number | null;
  targetGlyph?: string | null;
  speed?: number | null;
  orbit?: OrbitInfo | null;
}

export interface RadarHoverState {
  target: RadarTarget;
  x: number;
  y: number;
}

export interface RadarDragState {
  mode: 'course' | 'sector';
  startX: number;
  startY: number;
  x: number;
  y: number;
  bearingDeg: number;
  hours: number;
}

/** Легаси-режим переключателя (кнопки удалены в RT-10.2); хранится в store только для совместимости. */
export type InteractionMode = 'course' | 'sector' | 'inspect';
