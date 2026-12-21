import { useEffect, useRef, useState } from 'react';
import type { FuelState, PolarEcho, PolarScanner, PolarSnapshot } from '../api/types';
import { RadarTargetCard } from './RadarTargetCard';
import { RadarObserverHud } from './RadarObserverHud';
import { estimateBurnForHours } from '../radar/contactMath';
import type { InteractionMode, RadarDragState, RadarTarget } from '../radar/radarTypes';
import { createStarLayers } from '../radar/deepSpace';
import { worldToScreen } from '../radar/radarMath';
import { FIXATION_MS } from '../radar/rendering/worldObjects';
import { ZERO_PAN, type PanOffset } from '../radar/panMath';
import { signatureKindLabel } from '../radar/echoAlertMath';
import { observerSpeedView } from '../radar/shipStatusMath';
import { renderDeepSpaceScene } from '../radar/rendering/sceneRenderer';
import { useRadarScene } from '../hooks/useRadarScene';
import { useRadarInteraction } from '../hooks/useRadarInteraction';
import { shortGlyph } from '../utils/glyphFormat';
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
  snapshot, fuel, serverNow, onCourse, onHeading,
  highlightGlyph, busy = false, pending = false,
}: PolarRadarProps) {
  const mode = useAppStore((s) => s.scannerMode);
  const setMode = useAppStore((s) => s.setScannerMode);
  const sectorWidthDeg = useAppStore((s) => s.scannerSectorWidthDeg);
  const setSectorWidthDeg = useAppStore((s) => s.setScannerSectorWidth);
  const scannerAimDeg = useAppStore((s) => s.scannerAimDeg);
  const setScannerAimDeg = useAppStore((s) => s.setScannerAimDeg);
  const pendingTarget = useAppStore((s) => s.pendingTarget);
  const clearPendingTarget = useAppStore((s) => s.clearPendingTarget);
  const scannerWindowOpen = useAppStore((s) => s.windows.scanner.open);
  const viewportRef = useRef({ cx: 0, cy: 0, scale: 1, width: 0, height: 0, viewRange: 4000 });
  const snapshotRef = useRef<PolarSnapshot | null>(snapshot);
  const highlightRef = useRef<string | null | undefined>(highlightGlyph);
  const zoomRef = useRef(1);
  const modeRef = useRef<InteractionMode>('course');
  const dragRef = useRef<RadarDragState | null>(null);
  const targetRef = useRef<RadarTarget | null>(null);
  const serverNowRef = useRef(serverNow);
  const scannerRef = useRef<PolarScanner>(snapshot?.scanner ?? DEFAULT_SCANNER);
  const widthRef = useRef(45);
  const aimRef = useRef(0);
  const pointerRef = useRef({ nx: 0, ny: 0 });
  const hoverRef = useRef<{ glyph: string; x: number; y: number } | null>(null);
  const starsRef = useRef<ReturnType<typeof createStarLayers> | null>(null);
  const fixationLabelRef = useRef<HTMLDivElement | null>(null);
  if (!starsRef.current) starsRef.current = createStarLayers();
  const drawRef = useRef<() => void>(() => undefined);

  const [zoom, setZoom] = useState(1);
  const [pan, setPan] = useState<PanOffset>(ZERO_PAN);
  const panRef = useRef<PanOffset>(ZERO_PAN);
  const [drag, setDrag] = useState<RadarDragState | null>(null);
  const [target, setTarget] = useState<RadarTarget | null>(null);
  const [hover, setHover] = useState<{ glyph: string; x: number; y: number } | null>(null);
  const { wrapperRef, canvasRef, graphicsRef } = useRadarScene({ drawRef, zoomRef, onZoomChange: setZoom });

  const scanner = snapshot?.scanner ?? DEFAULT_SCANNER;
  const minSectorDeg = Math.max(1, Math.min(360, scanner.minSectorDeg || 10));
  const effectiveWidth = Math.max(minSectorDeg, Math.min(360, sectorWidthDeg));

  snapshotRef.current = snapshot;
  highlightRef.current = highlightGlyph;
  modeRef.current = mode;
  targetRef.current = target;
  serverNowRef.current = serverNow;
  scannerRef.current = scanner;
  widthRef.current = effectiveWidth;
  if (!dragRef.current) aimRef.current = scannerAimDeg;

  drawRef.current = () => {
    const g = graphicsRef.current;
    const wrapper = wrapperRef.current;
    if (!g || !wrapper) return;
    const width = Math.max(1, wrapper.clientWidth);
    const height = Math.max(1, wrapper.clientHeight);
    const result = renderDeepSpaceScene({
      g, width, height, snapshot: snapshotRef.current, scanner: scannerRef.current,
      starLayers: starsRef.current ?? [], now: serverNowRef.current(), zoom: zoomRef.current,
      pointer: pointerRef.current, mode: modeRef.current, widthDeg: widthRef.current,
      aimDeg: aimRef.current, drag: dragRef.current, target: targetRef.current,
      highlightGlyph: highlightRef.current ?? null,
      panX: panRef.current.x, panY: panRef.current.y,
      showAimBeam: modeRef.current === 'sector' || scannerWindowOpen,
    });
    viewportRef.current = { cx: result.cx, cy: result.cy, scale: result.scale, width, height, viewRange: result.viewRange };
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
  };


  const updatePan = (next: PanOffset) => {
    panRef.current = next;
    setPan(next);
  };
  const { onPointerDown, onPointerMove, onPointerUp, onPointerLeave, panning } = useRadarInteraction({
    wrapperRef, snapshotRef, viewportRef, pointerRef, aimRef, dragRef, panRef, onPan: updatePan,
    mode, busy, setTarget, setDrag, setHover, hoverRef, onHeading,
    onAim: setScannerAimDeg,
  });
  useEffect(() => {
    panRef.current = pan;
  }, [pan]);

  useEffect(() => {
    if (!snapshot) return;
    setTarget((prev) => {
      if (!prev) return prev;
      if (prev.kind === 'contact') {
        const match = snapshot.contacts.find((c) => (prev.entityId && c.entityId === prev.entityId) || c.glyph === prev.glyph);
        if (!match) return prev;
        if (match.bearingDeg === prev.bearingDeg && match.distance === prev.distance && match.kind === prev.label) return prev;
        return { ...prev, bearingDeg: match.bearingDeg, distance: match.distance, label: match.kind, source: match.source ?? prev.source, entityId: match.entityId ?? prev.entityId };
      }
      const match = snapshot.echoes.find((e) => (prev.echoId != null && e.echoId === prev.echoId) || e.glyph === prev.glyph);
      if (!match) return prev;
      if (match.bearingDeg === prev.bearingDeg && match.distance === prev.distance) return prev;
      return { ...prev, bearingDeg: match.bearingDeg, distance: match.distance, signalStrength: match.signalStrength, source: match.charted ? 'charted' : prev.source };
    });
  }, [snapshot]);

  useEffect(() => {
    if (!pendingTarget) return;
    setTarget(pendingTarget);
    clearPendingTarget();
  }, [pendingTarget, clearPendingTarget]);

  const observer = snapshot?.observer;
  const speedView = observerSpeedView(observer);

  return (
    <div className="radar-shell deep-space">
      <div className="radar-toolbar">
        <div className="radar-modes">
          {(['course', 'sector', 'inspect'] as InteractionMode[]).map((item) => (
            <button
              key={item}
              className={`chip ${mode === item ? 'active' : ''}`}
              onClick={() => { setMode(item); dragRef.current = null; setDrag(null); }}
            >{item === 'course' ? 'КУРС' : item === 'sector' ? 'СКАНЕР' : 'ОСМОТР'}</button>
          ))}
        </div>
        <button
          className="chip"
          title="Вернуть камеру к кораблю (panX=0, panY=0)"
          onClick={() => updatePan(ZERO_PAN)}
        >К КОРАБЛЮ</button>
        <button
          className="chip"
          title="Сбросить зум (×1) и смещение камеры — показать все открытые объекты и волны"
          onClick={() => { zoomRef.current = 1; setZoom(1); updatePan(ZERO_PAN); }}
        >ПОКАЗАТЬ ОТКРЫТЫЕ</button>
        <span className="radar-scale">МОЩНОСТЬ {scanner.scannerPowerPercent}% · ×{zoom.toFixed(2)}</span>
        {pending && <span className="radar-pending">PENDING…</span>}
      </div>
      <div
        ref={wrapperRef}
        className={`radar-viewport deep-space mode-${mode} ${panning ? 'panning' : ''}`}
        onPointerDown={onPointerDown}
        onPointerMove={onPointerMove}
        onPointerUp={onPointerUp}
        onPointerCancel={onPointerUp}
        onPointerLeave={onPointerLeave}
        onContextMenu={(event) => event.preventDefault()}
      >
        <canvas ref={canvasRef} className="radar-canvas" />
        {!snapshot && <div className="radar-empty">ТИШИНА · НЕТ ДАННЫХ</div>}
        <RadarObserverHud observer={observer ?? null} />
        {target && (
          <RadarTargetCard
            target={target}
            observer={observer ?? null}
            fuel={fuel ?? null}
            busy={busy}
            onCourse={onCourse}
            onClose={() => setTarget(null)}
          />
        )}
        {drag?.mode === 'course' && snapshot && (
          <div className="radar-drag-label" style={{ left: drag.x, top: drag.y + (drag.y > viewportRef.current.cy ? -42 : 42) }}>
            <b>{drag.bearingDeg}°</b> · {drag.hours} ч · {estimateBurnForHours(snapshot, fuel, drag.hours)} квант
            <small>отпустите для курса · дрейф в точке маркера</small>
          </div>
        )}
        {hover && (
          <div className="radar-hover-label" style={{ left: hover.x + 12, top: hover.y - 10 }} title={hover.glyph}>{shortGlyph(hover.glyph)}</div>
        )}
        {observer?.inTransit && observer.headingDeg != null && (
          <div
            className="radar-vector-label mono"
            style={{
              left: `calc(50% + ${pan.x + Math.cos((observer.headingDeg * Math.PI) / 180) * 112}px)`,
              top: `calc(50% + ${pan.y + Math.sin((observer.headingDeg * Math.PI) / 180) * 112}px)`,
            }}
          >
            {Math.round(observer.headingDeg)}° · {speedView.current} ед./ч
          </div>
        )}
        <div ref={fixationLabelRef} className="radar-fixation-label" style={{ display: 'none' }} />
        <div className="radar-hint">
          {mode === 'course' && 'ЛКМ: потяните от центра для азимута; ПКМ: панорамирование; клик по точке — карточка цели.'}
          {mode === 'sector' && 'ЛКМ: задайте направление луча; запуск — кнопкой «СКАНИРОВАТЬ» в окне СКАНЕР; ПКМ: панорамирование.'}
          {mode === 'inspect' && 'Клик по открытой точке или эху — карточка цели; ПКМ: панорамирование.'}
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
