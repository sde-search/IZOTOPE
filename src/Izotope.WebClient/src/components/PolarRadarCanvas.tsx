import { useEffect, useRef, useState } from 'react';
import type { FuelState, PolarEcho, PolarScanner, PolarSnapshot } from '../api/types';
import { RadarObserverHud } from './RadarObserverHud';
import { RadarHoverCard } from './RadarHoverCard';
import { estimateBurnForHours } from '../radar/contactMath';
import type { RadarDragState, RadarHoverState, RadarTarget } from '../radar/radarTypes';
import { createStarLayers } from '../radar/deepSpace';
import {
  interstellarDisplayRange,
  maxZoomForBeam,
  computeSceneViewRange,
  sceneSnapshotDistances,
  worldToScreen,
} from '../radar/radarMath';
import { FIXATION_MS } from '../radar/rendering/worldObjects';
import { ZERO_PAN, type PanOffset } from '../radar/panMath';
import { signatureKindLabel } from '../radar/echoAlertMath';
import { observerSpeedView } from '../radar/shipStatusMath';
import { renderDeepSpaceScene } from '../radar/rendering/sceneRenderer';
import { flightVectorGeometry } from '../radar/flightVectorMath';
import { useRadarScene } from '../hooks/useRadarScene';
import { useRadarInteraction } from '../hooks/useRadarInteraction';
import { useAppStore } from '../store';

export type { RadarTarget };

export interface PolarRadarProps {
  snapshot: PolarSnapshot | null;
  fuel?: FuelState | null;
  serverNow: () => number;
  onCourse: (glyph: string) => void;
  onHeading: (headingDeg: number, hours: number) => void;
  highlightGlyph?: string | null;
  busy?: boolean;
  pending?: boolean;
}

const DEFAULT_SCANNER: PolarScanner = {
  nearPassiveRadius: 300,
  baseRange360: 1000,
  maxBeamRange: 36000,
  minSectorDeg: 10,
  scannerPowerPercent: 100,
  pulseFuelCost: 100,
};

export function PolarRadarCanvas({
  snapshot, fuel, serverNow, onHeading,
  highlightGlyph, busy = false, pending = false,
}: PolarRadarProps) {
  const sectorWidthDeg = useAppStore((s) => s.scannerSectorWidthDeg);
  const setSectorWidthDeg = useAppStore((s) => s.setScannerSectorWidth);
  const scannerAimDeg = useAppStore((s) => s.scannerAimDeg);
  const setScannerAimDeg = useAppStore((s) => s.setScannerAimDeg);
  const activeTarget = useAppStore((s) => s.activeTarget);
  const setActiveTarget = useAppStore((s) => s.setActiveTarget);
  const scannerWindowOpen = useAppStore((s) => s.windows.scanner.open);
  const mapZoom = useAppStore((s) => s.mapZoom);
  const mapPan = useAppStore((s) => s.mapPan);
  const setMapZoom = useAppStore((s) => s.setMapZoom);
  const setMapPan = useAppStore((s) => s.setMapPan);
  const scannerBand = useAppStore((s) => s.scannerBand);
  const mapScope = useAppStore((s) => s.mapScope);
  const setMapScope = useAppStore((s) => s.setMapScope);
  const viewportRef = useRef({ cx: 0, cy: 0, scale: 1, width: 0, height: 0, viewRange: 4000, zoom: 1 });
  const snapshotRef = useRef<PolarSnapshot | null>(snapshot);
  const highlightRef = useRef<string | null | undefined>(highlightGlyph);
  const zoomRef = useRef(mapZoom);
  const dragRef = useRef<RadarDragState | null>(null);
  const targetRef = useRef<RadarTarget | null>(null);
  const serverNowRef = useRef(serverNow);
  const scannerRef = useRef<PolarScanner>(snapshot?.scanner ?? DEFAULT_SCANNER);
  const widthRef = useRef(45);
  const aimRef = useRef(0);
  const pointerRef = useRef({ nx: 0, ny: 0 });
  const hoverRef = useRef<RadarHoverState | null>(null);
  const starsRef = useRef<ReturnType<typeof createStarLayers> | null>(null);
  const fixationLabelRef = useRef<HTMLDivElement | null>(null);
  const vectorLabelRef = useRef<HTMLDivElement | null>(null);
  const prevWidthRef = useRef<number | null>(null);
  const prevBandRef = useRef<'system' | 'interstellar' | null>(null);
  if (!starsRef.current) starsRef.current = createStarLayers();
  const drawRef = useRef<() => void>(() => undefined);

  const panRef = useRef<PanOffset>(mapPan);
  zoomRef.current = mapZoom;
  panRef.current = mapPan;
  const [drag, setDrag] = useState<RadarDragState | null>(null);
  const [hover, setHover] = useState<RadarHoverState | null>(null);
  const { wrapperRef, canvasRef, graphicsRef } = useRadarScene({
    drawRef,
    zoomRef,
    onZoomChange: (zoom) => {
      zoomRef.current = zoom;
      setMapZoom(zoom);
    },
  });

  useEffect(() => {
    const state = useAppStore.getState();
    zoomRef.current = state.mapZoom;
    panRef.current = state.mapPan;
  }, [mapScope, scannerBand]);

  const scanner = snapshot?.scanner ?? DEFAULT_SCANNER;
  const minSectorDeg = Math.max(1, Math.min(360, scanner.minSectorDeg || 10));
  const effectiveWidth = Math.max(minSectorDeg, Math.min(360, sectorWidthDeg));

  snapshotRef.current = snapshot;
  highlightRef.current = highlightGlyph;
  targetRef.current = activeTarget;
  serverNowRef.current = serverNow;
  scannerRef.current = scanner;
  widthRef.current = effectiveWidth;
  if (!dragRef.current) aimRef.current = scannerAimDeg;

  // При смене ширины луча в межзвёздном/галактическом режиме мягко подгоняем зум,
  // если он обрезает конец луча; ручной зум после этого снова свободен.
  useEffect(() => {
    const prevWidth = prevWidthRef.current;
    const prevBand = prevBandRef.current;
    prevWidthRef.current = effectiveWidth;
    prevBandRef.current = scannerBand;
    if (prevWidth == null || prevBand == null) return;
    const astro = scannerBand === 'interstellar' || mapScope === 'galaxy';
    if (!astro || prevWidth === effectiveWidth) return;
    const wrapper = wrapperRef.current;
    if (!wrapper) return;
    const width = Math.max(1, wrapper.clientWidth);
    const height = Math.max(1, wrapper.clientHeight);
    const distances = sceneSnapshotDistances(snapshotRef.current, serverNowRef.current());
    const viewRange = computeSceneViewRange({
      scanner,
      scope: mapScope,
      scannerBand,
      widthDeg: effectiveWidth,
      maxDistance: distances.maxDistance,
      maxWaveRadius: distances.maxWaveRadius,
      hasInterstellarWave: distances.hasInterstellarWave,
    });
    const beamRange = interstellarDisplayRange(scanner, effectiveWidth, distances.maxDistance);
    const maxZoom = maxZoomForBeam(viewRange, beamRange);
    const currentZoom = useAppStore.getState().mapZoom;
    if (currentZoom > maxZoom + 1e-9) {
      zoomRef.current = maxZoom;
      setMapZoom(maxZoom);
    }
  }, [effectiveWidth, scannerBand, mapScope, scanner, setMapZoom, wrapperRef]);

  drawRef.current = () => {
    const g = graphicsRef.current;
    const wrapper = wrapperRef.current;
    if (!g || !wrapper) return;
    const width = Math.max(1, wrapper.clientWidth);
    const height = Math.max(1, wrapper.clientHeight);
    const result = renderDeepSpaceScene({
      g, width, height, snapshot: snapshotRef.current, scanner: scannerRef.current,
      starLayers: starsRef.current ?? [], now: serverNowRef.current(), zoom: zoomRef.current,
      pointer: pointerRef.current, widthDeg: widthRef.current,
      aimDeg: aimRef.current, drag: dragRef.current, target: targetRef.current,
      highlightGlyph: highlightRef.current ?? null,
      panX: panRef.current.x, panY: panRef.current.y,
      showAimBeam: scannerWindowOpen,
      scannerBand,
      scope: mapScope,
    });
    viewportRef.current = {
      cx: result.cx, cy: result.cy, scale: result.scale, width, height,
      viewRange: result.viewRange, zoom: result.zoom,
    };
    const label = fixationLabelRef.current;
    if (label) {
      const now = serverNowRef.current();
      let active: PolarEcho | null = null;
      let bestAge = Infinity;
      for (const echo of snapshotRef.current?.echoes ?? []) {
        const detected = Date.parse(echo.detectedAtUtc);
        if (!Number.isFinite(detected)) continue;
        const age = now - detected;
        if (age >= 0 && age < FIXATION_MS && age < bestAge) {
          active = echo;
          bestAge = age;
        }
      }
      if (active) {
        const pos = worldToScreen(result.cx, result.cy, result.scale, active.bearingDeg, active.distance);
        label.style.display = 'block';
        label.style.left = `${Math.round(pos.x + 14)}px`;
        label.style.top = `${Math.round(pos.y - 24)}px`;
        const text = `ОБНАРУЖЕНО · ${signatureKindLabel(active.signatureClass)} · ${Math.round(active.bearingDeg)}°`;
        if (label.textContent !== text) label.textContent = text;
      } else {
        label.style.display = 'none';
      }
    }
    const vectorLabel = vectorLabelRef.current;
    if (vectorLabel) {
      const snap = snapshotRef.current;
      const obs = snap?.observer;
      if (snap && obs?.inTransit && obs.headingDeg != null) {
        const vec = flightVectorGeometry(obs, snap.contacts, result.cx, result.cy, result.scale, width, height);
        if (vec) {
          const midX = (vec.from.x + vec.to.x) / 2;
          const midY = (vec.from.y + vec.to.y) / 2;
          vectorLabel.style.display = 'block';
          vectorLabel.style.left = `${Math.round(midX)}px`;
          vectorLabel.style.top = `${Math.round(midY)}px`;
          const text = `${Math.round(obs.headingDeg)}° · ${observerSpeedView(obs).current} ед./ч`;
          if (vectorLabel.textContent !== text) vectorLabel.textContent = text;
        } else {
          vectorLabel.style.display = 'none';
        }
      } else {
        vectorLabel.style.display = 'none';
      }
    }
  };

  const updatePan = (next: PanOffset) => {
    panRef.current = next;
    setMapPan(next);
  };
  const { onPointerDown, onPointerMove, onPointerUp, onPointerCancel, onPointerLeave, panning } = useRadarInteraction({
    wrapperRef, snapshotRef, viewportRef, pointerRef, aimRef, dragRef, panRef, onPan: updatePan,
    scannerOpen: scannerWindowOpen, busy, setTarget: setActiveTarget, setDrag, setHover, hoverRef, onHeading,
    onAim: setScannerAimDeg,
  });

  useEffect(() => {
    if (!snapshot) return;
    const prev = useAppStore.getState().activeTarget;
    if (!prev) return;
    if (prev.kind === 'contact') {
      const match = snapshot.contacts.find((c) => (prev.entityId && c.entityId === prev.entityId) || c.glyph === prev.glyph);
      if (!match) return;
      if (match.bearingDeg === prev.bearingDeg && match.distance === prev.distance && match.kind === prev.label) return;
      setActiveTarget({
        ...prev,
        bearingDeg: match.bearingDeg,
        distance: match.distance,
        label: match.kind,
        source: match.source ?? prev.source,
        entityId: match.entityId ?? prev.entityId,
      });
      return;
    }
    const match = snapshot.echoes.find((e) => (prev.echoId != null && e.echoId === prev.echoId) || e.glyph === prev.glyph);
    if (!match) return;
    if (match.bearingDeg === prev.bearingDeg && match.distance === prev.distance) return;
    setActiveTarget({
      ...prev,
      bearingDeg: match.bearingDeg,
      distance: match.distance,
      signalStrength: match.signalStrength,
      source: match.charted ? 'charted' : prev.source,
    });
  }, [snapshot, setActiveTarget]);

  const observer = snapshot?.observer;
  const speedView = observerSpeedView(observer);

  return (
    <div className="radar-shell deep-space">
      <div className="radar-toolbar">
        <button
          className="chip"
          title="Вернуть камеру к кораблю (panX=0, panY=0)"
          onClick={() => updatePan(ZERO_PAN)}
        >К КОРАБЛЮ</button>
        <button
          className="chip"
          title="Сбросить зум (×1) и смещение камеры — показать все открытые объекты и волны"
          onClick={() => { zoomRef.current = 1; setMapZoom(1); updatePan(ZERO_PAN); }}
        >ПОКАЗАТЬ ОТКРЫТЫЕ</button>
        <div className="radar-scope-toggle" role="group" aria-label="Масштаб карты">
          <button
            type="button"
            className={`chip ${mapScope === 'system' ? 'active' : ''}`}
            title="Локальный масштаб системы"
            onClick={() => setMapScope('system')}
          >СИСТЕМА</button>
          <button
            type="button"
            className={`chip interstellar ${mapScope === 'galaxy' ? 'active' : ''}`}
            title="Галактический масштаб (scope=galaxy, до 200 контактов)"
            onClick={() => setMapScope('galaxy')}
          >ГАЛАКТИКА</button>
        </div>
        <span className="radar-scale">
          {mapScope === 'galaxy' ? 'ГАЛАКТИКА' : 'СИСТЕМА'}
          {scannerBand === 'interstellar' ? ' · МЕЖЗВЁЗДНЫЙ' : ''}
          {' · '}МОЩНОСТЬ {scanner.scannerPowerPercent}% · ×{mapZoom.toFixed(2)}
        </span>
        {pending && <span className="radar-pending">PENDING…</span>}
      </div>
      <div
        ref={wrapperRef}
        className={`radar-viewport deep-space ${panning ? 'panning' : ''}`}
        onPointerDown={onPointerDown}
        onPointerMove={onPointerMove}
        onPointerUp={onPointerUp}
        onPointerCancel={onPointerCancel}
        onPointerLeave={onPointerLeave}
        onContextMenu={(event) => event.preventDefault()}
      >
        <canvas ref={canvasRef} className="radar-canvas" />
        {!snapshot && <div className="radar-empty">ТИШИНА · НЕТ ДАННЫХ</div>}
        <RadarObserverHud observer={observer ?? null} />
        {drag?.mode === 'course' && snapshot && (
          <div className="radar-drag-label" style={{ left: drag.x, top: drag.y + (drag.y > viewportRef.current.cy ? -42 : 42) }}>
            <b>{drag.bearingDeg}°</b> · {drag.hours} ч · {estimateBurnForHours(snapshot, fuel, drag.hours)} квант
            <small>отпустите для курса · дрейф в точке маркера</small>
          </div>
        )}
        {hover && (
          <RadarHoverCard
            target={hover.target}
            x={hover.x}
            y={hover.y}
            observer={observer ?? null}
            fuel={fuel ?? null}
            bounds={{ width: viewportRef.current.width, height: viewportRef.current.height }}
          />
        )}
        <div ref={vectorLabelRef} className="radar-vector-label mono" style={{ display: 'none' }} />
        <div ref={fixationLabelRef} className="radar-fixation-label" style={{ display: 'none' }} />
        <div className="radar-hint">
          ЛКМ по контакту — карточка цели;{' '}
          {scannerWindowOpen ? 'ЛКМ/drag по пустому — навести луч (выстрел кнопкой «СКАНИРОВАТЬ»); ' : ''}
          Shift+drag — курс; ПКМ — панорама; колесо — зум.
        </div>
      </div>
      <div className="radar-burn-line">
        <span>РАСХОД {estimateBurnForHours(snapshot, fuel, 1)} квант/ч</span>
        <span>{observer?.inTransit ? 'СЖИГАЕТ ТОПЛИВО' : 'СБОР / ОЖИДАНИЕ'}</span>
        <span>
          СКОРОСТЬ {speedView.current} ед./ч
          {!speedView.inTransit && speedView.max > 0 ? ` · МАКС. ${speedView.max}` : ''}
        </span>
      </div>
    </div>
  );
}
