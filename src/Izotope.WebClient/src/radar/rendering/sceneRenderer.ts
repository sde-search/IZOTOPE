import type { Graphics } from 'pixi.js';
import type { PolarScanner, PolarSnapshot } from '../../api/types';
import type { StarLayer } from '../deepSpace';
import type { RadarDragState, RadarTarget } from '../radarTypes';
import {
  beamRange,
  COLOR_INTERSTELLAR,
  computeSceneViewRange,
  sceneSnapshotDistances,
} from '../radarMath';
import { sceneCenter } from '../panMath';
import { computeObserverSubUnitShift } from '../motionInterpolation';
import { computeContactOrbitShift, orbitElapsedSecFromNow, type OrbitShift } from '../orbitInterpolation';
import { drawStarField } from './starField';
import { drawWaves } from './waveRenderer';
import { drawContacts, drawContactVectors, drawEchoes, drawFlightVector, drawShip } from './worldObjects';
import { drawAimBeam, drawCourseDrag, drawTacticalRings } from './overlays';
import { drawOrbitArrows, drawOrbitRings } from './orbitRenderer';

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
  scannerBand?: 'system' | 'interstellar';
  scope?: 'system' | 'galaxy';
  snapshotServerUtcMs?: number | null;
  /** Тактический режим БЛИЖНИЙ: фиксированный системный диапазон, чтобы масштаб был ровно ~50 px/ед. */
  viewRangeOverride?: number | null;
}

/** Один кадр глубокого космоса; возвращает масштаб для hit-test/оверлеев. */
export function renderDeepSpaceScene(input: SceneRenderInput): {
  scale: number;
  pixelsPerUnit: number;
  viewRange: number;
  cx: number;
  cy: number;
  zoom: number;
  motionShift: { dx: number; dy: number; totalSubUnits: number };
  orbitElapsedSec: number;
  orbitShifts: Map<string, OrbitShift>;
} {
  const { g, width, height, snapshot, scanner } = input;
  const baseCx = width / 2;
  const baseCy = height / 2;
  const { cx, cy } = sceneCenter(width, height, { x: input.panX ?? 0, y: input.panY ?? 0 });
  g.clear();
  drawStarField(g, input.starLayers, width, height, baseCx, baseCy, input.zoom, input.pointer, snapshot?.observer.currentGlyph ?? '', input.panX ?? 0, input.panY ?? 0);
  if (!snapshot) {
    g.circle(cx, cy, 2.8).fill({ color: 0xd89a3c, alpha: 0.95 });
    return {
      scale: 1, pixelsPerUnit: 1, viewRange: 4000, cx, cy, zoom: input.zoom,
      motionShift: { dx: 0, dy: 0, totalSubUnits: 0 },
      orbitElapsedSec: 0, orbitShifts: new Map(),
    };
  }

  const distances = sceneSnapshotDistances(snapshot, input.now);
  const computedRange = computeSceneViewRange({
    scanner,
    scope: input.scope,
    scannerBand: input.scannerBand,
    widthDeg: input.widthDeg,
    maxDistance: distances.maxDistance,
    maxWaveRadius: distances.maxWaveRadius,
    hasInterstellarWave: distances.hasInterstellarWave,
  });
  const viewRange = input.viewRangeOverride && input.viewRangeOverride > 0
    ? input.viewRangeOverride
    : computedRange;
  const scale = (Math.min(width, height) * 0.44 / viewRange) * input.zoom;
  const serverSnapshotMs = input.snapshotServerUtcMs
    ?? (snapshot.serverUtc ? Date.parse(snapshot.serverUtc) : Number.NaN);
  const motionShift = computeObserverSubUnitShift(
    snapshot.observer,
    Number.isFinite(serverSnapshotMs) ? serverSnapshotMs : input.now,
    input.now,
  );
  const interstellar = input.scannerBand === 'interstellar';
  const ringColor = interstellar ? COLOR_INTERSTELLAR : 0xd89a3c;
  const orbitElapsedSec = orbitElapsedSecFromNow(
    Number.isFinite(serverSnapshotMs) ? serverSnapshotMs : input.now,
    input.now,
  );
  const showOrbitGuides = input.scope !== 'galaxy';
  const orbitShifts = new Map<string, OrbitShift>();
  const snapshotSimSeconds = Number(snapshot.simSeconds);
  if (showOrbitGuides && Number.isFinite(snapshotSimSeconds)) {
    for (const contact of snapshot.contacts) {
      if (!contact.orbit) continue;
      const shift = computeContactOrbitShift(
        contact, snapshot.contacts, snapshotSimSeconds, orbitElapsedSec,
      );
      if (shift.dx !== 0 || shift.dy !== 0) {
        orbitShifts.set(contact.entityId ?? contact.glyph, shift);
      }
    }
    drawOrbitRings(
      g, snapshot, cx, cy, scale,
      motionShift.dx * scale, motionShift.dy * scale,
      width, height,
    );
  }

  drawWaves(g, snapshot.waves, cx, cy, scale, width, height, input.now);
  drawTacticalRings(g, cx, cy, scale, width, height);
  drawEchoes(
    g, snapshot.echoes, cx, cy, scale, input.now,
    input.target?.kind === 'echo' ? input.target.echoId ?? null : null,
    input.highlightGlyph,
    ringColor,
    { width, height, shiftX: motionShift.dx, shiftY: motionShift.dy },
  );
  drawContacts(
    g, snapshot.contacts, cx, cy, scale,
    input.target?.kind === 'contact' ? input.target.glyph : null,
    input.highlightGlyph,
    input.zoom,
    ringColor,
    {
      width, height,
      shiftX: motionShift.dx,
      shiftY: motionShift.dy,
      observerId: snapshot.observer.entityId,
      orbitShifts,
    },
  );
  if (showOrbitGuides) {
    drawOrbitArrows(
      g, snapshot, cx, cy, scale,
      motionShift.dx * scale, motionShift.dy * scale,
      orbitElapsedSec, width, height, orbitShifts,
    );
  }
  drawFlightVector(g, snapshot, cx, cy, scale, width, height, { motionShift, orbitShifts });
  drawContactVectors(g, snapshot, cx, cy, scale, width, height, { motionShift, orbitShifts });
  if (input.showAimBeam) {
    drawAimBeam(g, cx, cy, scale, input.widthDeg, input.aimDeg, scanner, beamRange, interstellar, { width, height });
  }
  drawCourseDrag(g, input.drag, cx, cy, scale, width, height);
  drawShip(g, snapshot.observer, cx, cy);
  return {
    scale, pixelsPerUnit: scale, viewRange, cx, cy, zoom: input.zoom,
    motionShift, orbitElapsedSec, orbitShifts,
  };
}
