import type { Graphics } from 'pixi.js';
import type { PolarScanner, PolarSnapshot } from '../../api/types';
import type { StarLayer } from '../deepSpace';
import type { RadarDragState, RadarTarget } from '../radarTypes';
import { beamRange } from '../radarMath';
import { displayContactsAt } from '../contactMotion';
import { sceneCenter } from '../panMath';
import { drawStarField } from './starField';
import { drawWaves } from './waveRenderer';
import { drawContacts, drawContactVectors, drawEchoes, drawFlightVector, drawShip } from './worldObjects';
import { drawAimBeam, drawCourseDrag } from './overlays';

export interface SceneRenderInput {
  g: Graphics;
  width: number;
  height: number;
  snapshot: PolarSnapshot | null;
  scanner: PolarScanner;
  starLayers: StarLayer[];
  now: number;
  zoom: number;
  pointer: { nx: number; ny: number };
  widthDeg: number;
  aimDeg: number;
  drag: RadarDragState | null;
  target: RadarTarget | null;
  highlightGlyph: string | null;
  panX?: number;
  panY?: number;
  showAimBeam?: boolean;
}

/** Один кадр глубокого космоса; возвращает масштаб для hit-test/оверлеев. */
export function renderDeepSpaceScene(input: SceneRenderInput): {
  scale: number;
  viewRange: number;
  cx: number;
  cy: number;
  zoom: number;
} {
  const { g, width, height, snapshot, scanner } = input;
  const baseCx = width / 2;
  const baseCy = height / 2;
  const { cx, cy } = sceneCenter(width, height, { x: input.panX ?? 0, y: input.panY ?? 0 });
  g.clear();
  drawStarField(g, input.starLayers, width, height, baseCx, baseCy, input.zoom, input.pointer, snapshot?.observer.currentGlyph ?? '', input.panX ?? 0, input.panY ?? 0);
  if (!snapshot) {
    g.circle(cx, cy, 2.8).fill({ color: 0xd89a3c, alpha: 0.95 });
    return { scale: 1, viewRange: 4000, cx, cy, zoom: input.zoom };
  }

  const contacts = displayContactsAt(snapshot, input.now);
  const renderSnapshot = contacts === snapshot.contacts ? snapshot : { ...snapshot, contacts };
  const baseRange360 = Math.max(1, scanner.baseRange360 || 1000);
  const maxBeam = Math.max(baseRange360, scanner.maxBeamRange || 36000);
  let maxDistance = 0;
  for (const contact of contacts) maxDistance = Math.max(maxDistance, contact.distance);
  for (const echo of snapshot.echoes) maxDistance = Math.max(maxDistance, echo.distance);
  const viewRange = Math.max(
    baseRange360 * 4,
    Math.min(maxBeam, Math.max(baseRange360 * 4, maxDistance * 1.15, (scanner.nearPassiveRadius || 300) * 4)),
  );
  const scale = (Math.min(width, height) * 0.44 / viewRange) * input.zoom;

  drawWaves(g, snapshot.waves, cx, cy, scale, width, height, input.now);
  drawEchoes(
    g, snapshot.echoes, cx, cy, scale, input.now,
    input.target?.kind === 'echo' ? input.target.echoId ?? null : null,
    input.highlightGlyph,
  );
  drawContacts(
    g, contacts, cx, cy, scale,
    input.target?.kind === 'contact' ? input.target.glyph : null,
    input.highlightGlyph,
    input.zoom,
  );
  drawFlightVector(g, renderSnapshot, cx, cy, scale, width, height);
  drawContactVectors(g, renderSnapshot, cx, cy, scale, width, height);
  if (input.showAimBeam) {
    drawAimBeam(g, cx, cy, scale, input.widthDeg, input.aimDeg, scanner, beamRange);
  }
  drawCourseDrag(g, input.drag, cx, cy, scale, snapshot.observer);
  drawShip(g, snapshot.observer, cx, cy);
  return { scale, viewRange, cx, cy, zoom: input.zoom };
}
