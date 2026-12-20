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

export type InteractionMode = 'course' | 'sector' | 'inspect';
