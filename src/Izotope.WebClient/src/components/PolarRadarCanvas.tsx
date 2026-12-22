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
import {
  MAX_ZOOM, ZERO_PAN, computeMaxZoomForScope, computeTacticalZoom, type PanOffset,
} from '../radar/panMath';
import { computeScaleBar } from '../radar/scaleBar';
import { signatureKindLabel } from '../radar/echoAlertMath';
import { observerSpeedView } from '../radar/shipStatusMath';
import type { OrbitShift } from '../radar/orbitInterpolation';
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
  const snapshotServerUtcMs = useAppStore((s) => s.snapshotServerUtcMs);
  const viewportRef = useRef({
    cx: 0, cy: 0, scale: 1, pixelsPerUnit: 1, width: 0, height: 0, viewRange: 4000, zoom: 1,
    shiftScreenX: 0, shiftScreenY: 0,
    orbitShifts: new Map<string, OrbitShift>(),
  });
  const snapshotRef = useRef<PolarSnapshot | null>(snapshot);
  const snapshotServerUtcRef = useRef<number | null>(snapshotServerUtcMs);
  const highlightRef = useRef<string | null | undefined>(highlightGlyph);
  const zoomRef = useRef(mapZoom);
  const maxZoomRef = useRef(MAX_ZOOM);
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
  const scaleBarRef = useRef<HTMLDivElement | null>(null);
  const scaleBarLineRef = useRef<HTMLSpanElement | null>(null);
  const scaleBarLabelRef = useRef<HTMLSpanElement | null>(null);
  const closeLabelsRef = useRef<HTMLDivElement | null>(null);
  const closeLabelElsRef = useRef<Map<string, HTMLDivElement>>(new Map());
  const prevWidthRef = useRef<number | null>(null);
  const prevBandRef = useRef<'system' | 'interstellar' | null>(null);
  const tacticalViewRangeRef = useRef<number | null>(null);
  if (!starsRef.current) starsRef.current = createStarLayers();
  const drawRef = useRef<() => void>(() => undefined);

  const panRef = useRef<PanOffset>(mapPan);
  zoomRef.current = mapZoom;
  panRef.current = mapPan;
  const [drag, setDrag] = useState<RadarDragState | null>(null);
  const [hover, setHover] = useState<RadarHoverState | null>(null);
  const updatePan = (next: PanOffset) => {
    panRef.current = next;
    setMapPan(next);
  };
  const { wrapperRef, canvasRef, graphicsRef } = useRadarScene({
    drawRef,
    zoomRef,
    maxZoomRef,
    panRef,
    onPan: updatePan,
    onZoomChange: (zoom) => {
      zoomRef.current = zoom;
      setMapZoom(zoom);
    },
  });

  useEffect(() => {
    if (mapScope !== 'system' || scannerBand !== 'system') tacticalViewRangeRef.current = null;
  }, [mapScope, scannerBand]);

  useEffect(() => {
    const state = useAppStore.getState();
    zoomRef.current = state.mapZoom;
    panRef.current = state.mapPan;
  }, [mapScope, scannerBand]);

  const scanner = snapshot?.scanner ?? DEFAULT_SCANNER;
  const minSectorDeg = Math.max(1, Math.min(360, scanner.minSectorDeg || 10));
  const effectiveWidth = Math.max(minSectorDeg, Math.min(360, sectorWidthDeg));

  snapshotRef.current = snapshot;
  snapshotServerUtcRef.current = snapshotServerUtcMs;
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
      snapshotServerUtcMs: snapshotServerUtcRef.current,
      viewRangeOverride: mapScope === 'system' && scannerBand === 'system'
        ? tacticalViewRangeRef.current
        : null,
    });
    const shiftScreenX = result.motionShift.dx * result.scale;
    const shiftScreenY = result.motionShift.dy * result.scale;
    viewportRef.current = {
      cx: result.cx, cy: result.cy, scale: result.scale, pixelsPerUnit: result.pixelsPerUnit,
      width, height, viewRange: result.viewRange, zoom: result.zoom,
      shiftScreenX, shiftScreenY, orbitShifts: result.orbitShifts,
    };
    const maxZoom = computeMaxZoomForScope(width, height, result.viewRange);
    maxZoomRef.current = maxZoom;
    if (zoomRef.current > maxZoom + 1e-6) {
      zoomRef.current = maxZoom;
      setMapZoom(maxZoom);
    }
    const scaleBar = computeScaleBar(result.pixelsPerUnit);
    if (scaleBarLineRef.current) scaleBarLineRef.current.style.width = `${Math.round(scaleBar.pixelWidth)}px`;
    if (scaleBarLabelRef.current) scaleBarLabelRef.current.textContent = scaleBar.label;
    if (scaleBarRef.current) scaleBarRef.current.style.display = 'flex';
    const closeLayer = closeLabelsRef.current;
    const closeMap = closeLabelElsRef.current;
    if (closeLayer) {
      const snap = snapshotRef.current;
      if (result.pixelsPerUnit < 15 || !snap) {
        for (const el of closeMap.values()) el.style.display = 'none';
      } else {
        const seen = new Set<string>();
        const labelKind = (kind: string) => {
          const k = (kind || '').toLowerCase();
          if (k.includes('module') || k.includes('container')) return 'Контейнер';
          if (k.includes('base') || k.includes('station')) return 'База';
          if (k.includes('ship')) return 'Корабль';
          if (k.includes('star')) return 'Звезда';
          if (k.includes('planet') || k.includes('gas')) return 'Планета';
          return kind || 'Объект';
        };
        let count = 0;
        for (const contact of snap.contacts) {
          if (contact.entityId && contact.entityId === snap.observer.entityId) continue;
          const pos = worldToScreen(result.cx, result.cy, result.scale, contact.bearingDeg, contact.distance);
          if (!(contact.entityId && contact.entityId === snap.observer.entityId)) {
            pos.x -= shiftScreenX;
            pos.y -= shiftScreenY;
          }
          const orbitShift = result.orbitShifts.get(contact.entityId ?? contact.glyph);
          if (orbitShift) {
            pos.x += orbitShift.dx * result.scale;
            pos.y += orbitShift.dy * result.scale;
          }
          if (pos.x < -40 || pos.y < -40 || pos.x > width + 40 || pos.y > height + 40) continue;
          const key = contact.entityId || contact.glyph || `c-${count}`;
          seen.add(key);
          let el = closeMap.get(key);
          if (!el) {
            el = document.createElement('div');
            el.className = 'radar-close-label';
            closeLayer.appendChild(el);
            closeMap.set(key, el);
          }
          const label = contact.name?.trim() || labelKind(contact.kind);
          if (el.textContent !== label) el.textContent = label;
          el.style.transform = `translate(${Math.round(pos.x + 10)}px, ${Math.round(pos.y - 8)}px)`;
          el.style.display = 'block';
          count += 1;
          if (count >= 24) break;
        }
        for (const [key, el] of closeMap) {
          if (!seen.has(key)) el.style.display = 'none';
        }
      }
    }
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
        pos.x -= shiftScreenX;
        pos.y -= shiftScreenY;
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
        orbit: match.orbit ?? prev.orbit ?? null,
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

  const applyTacticalZoom = () => {
    const wrapper = wrapperRef.current;
    const width = Math.max(1, wrapper?.clientWidth ?? 682);
    const height = Math.max(1, wrapper?.clientHeight ?? 386);
    const scan = snapshotRef.current?.scanner ?? scannerRef.current;
    const baseViewRange = computeSceneViewRange({
      scanner: scan,
      scope: 'system',
      scannerBand: 'system',
      widthDeg: widthRef.current,
      maxDistance: 0,
      maxWaveRadius: 0,
      hasInterstellarWave: false,
    });
    const zoom = computeTacticalZoom(width, height, baseViewRange, 50);
    const store = useAppStore.getState();
    store.setScannerBand('system');
    store.setMapScope('system');
    store.setMapPan(ZERO_PAN);
    store.setMapZoom(zoom);
    zoomRef.current = zoom;
    panRef.current = ZERO_PAN;
    tacticalViewRangeRef.current = baseViewRange;
  };

  useEffect(() => () => {
    closeLabelElsRef.current.clear();
  }, []);

  return (
    <div className="radar-shell deep-space">
      <div className="radar-toolbar">
        <button
          className="chip"
          title="Вернуть камеру к кораблю (panX=0, panY=0)"
          onClick={() => { tacticalViewRangeRef.current = null; updatePan(ZERO_PAN); }}
        >К КОРАБЛЮ</button>
        <button
          className="chip"
          title="Тактический ближний зум: ~50 px на 1 ед. (видно контейнер в 1 ед. от корабля)"
          onClick={applyTacticalZoom}
        >БЛИЖНИЙ</button>
        <button
          className="chip"
          title="Сбросить зум (×1) и смещение камеры — показать все открытые объекты и волны"
          onClick={() => {
            tacticalViewRangeRef.current = null;
            zoomRef.current = 1;
            setMapZoom(1);
            updatePan(ZERO_PAN);
          }}
        >ПОКАЗАТЬ ОТКРЫТЫЕ</button>
        <div className="radar-scope-toggle" role="group" aria-label="Масштаб карты">
          <button
            type="button"
            className={`chip ${mapScope === 'system' ? 'active' : ''}`}
            title="Локальный масштаб системы"
            onClick={() => { tacticalViewRangeRef.current = null; setMapScope('system'); }}
          >СИСТЕМА</button>
          <button
            type="button"
            className={`chip interstellar ${mapScope === 'galaxy' ? 'active' : ''}`}
            title="Галактический масштаб (scope=galaxy, до 200 контактов)"
            onClick={() => { tacticalViewRangeRef.current = null; setMapScope('galaxy'); }}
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
        <div className="radar-close-labels" ref={closeLabelsRef} aria-hidden="true" />
        <div className="radar-scale-bar" ref={scaleBarRef} aria-hidden="true">
          <span className="radar-scale-bar-line" ref={scaleBarLineRef} />
          <span className="radar-scale-bar-label mono" ref={scaleBarLabelRef} />
        </div>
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
