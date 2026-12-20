import { useEffect, useRef, useState } from 'react';
import type { FuelState, PolarScanner, PolarSnapshot } from '../api/types';
import { RadarTargetCard } from './RadarTargetCard';
import { RadarObserverHud } from './RadarObserverHud';
import { ScannerPanel } from './ScannerPanel';
import { estimateBurnForHours } from '../radar/contactMath';
import type { InteractionMode, RadarDragState, RadarTarget } from '../radar/radarTypes';
import { beamRange, sectorFromAim } from '../radar/radarMath';
import { createStarLayers } from '../radar/deepSpace';
import { renderDeepSpaceScene } from '../radar/rendering/sceneRenderer';
import { useRadarScene } from '../hooks/useRadarScene';
import { useRadarInteraction } from '../hooks/useRadarInteraction';

export type { RadarTarget };

export interface PolarRadarProps {
  snapshot: PolarSnapshot | null;
  fuel?: FuelState | null;
  serverNow: () => number;
  onCourse: (glyph: string) => void;
  onHeading: (headingDeg: number, hours: number) => void;
  onPulse: (angleStart: number, angleEnd: number) => void;
  onChat: (angleStart: number, angleEnd: number, message: string) => void;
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
  snapshot, fuel, serverNow, onCourse, onHeading, onPulse, onChat,
  highlightGlyph, busy = false, pending = false,
}: PolarRadarProps) {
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
  if (!starsRef.current) starsRef.current = createStarLayers();
  const drawRef = useRef<() => void>(() => undefined);

  const [mode, setMode] = useState<InteractionMode>('course');
  const [zoom, setZoom] = useState(1);
  const [drag, setDrag] = useState<RadarDragState | null>(null);
  const [target, setTarget] = useState<RadarTarget | null>(null);
  const [sectorWidthDeg, setSectorWidthDeg] = useState(45);
  const [hover, setHover] = useState<{ glyph: string; x: number; y: number } | null>(null);
  const { wrapperRef, canvasRef, graphicsRef } = useRadarScene({ drawRef, zoomRef, onZoomChange: setZoom });

  const scanner = snapshot?.scanner ?? DEFAULT_SCANNER;
  const minSectorDeg = Math.max(1, Math.min(360, scanner.minSectorDeg || 10));
  const effectiveWidth = Math.max(minSectorDeg, Math.min(360, sectorWidthDeg));
  const beamRangeNow = beamRange(scanner.baseRange360, effectiveWidth, scanner.scannerPowerPercent, scanner.maxBeamRange);

  snapshotRef.current = snapshot;
  highlightRef.current = highlightGlyph;
  modeRef.current = mode;
  targetRef.current = target;
  serverNowRef.current = serverNow;
  scannerRef.current = scanner;
  widthRef.current = effectiveWidth;

  drawRef.current = () => {
    const g = graphicsRef.current;
    const wrapper = wrapperRef.current;
    if (!g || !wrapper) return;
    const width = Math.max(1, wrapper.clientWidth);
    const height = Math.max(1, wrapper.clientHeight);
    const cx = width / 2;
    const cy = height / 2;
    const result = renderDeepSpaceScene({
      g, width, height, snapshot: snapshotRef.current, scanner: scannerRef.current,
      starLayers: starsRef.current ?? [], now: serverNowRef.current(), zoom: zoomRef.current,
      pointer: pointerRef.current, mode: modeRef.current, widthDeg: widthRef.current,
      aimDeg: aimRef.current, drag: dragRef.current, target: targetRef.current,
      highlightGlyph: highlightRef.current ?? null,
    });
    viewportRef.current = { cx, cy, scale: result.scale, width, height, viewRange: result.viewRange };
  };

  const chooseWidth = (value: number) => {
    const next = Math.max(minSectorDeg, Math.min(360, Math.round(value)));
    widthRef.current = next;
    setSectorWidthDeg(next);
  };

  const { onPointerDown, onPointerMove, onPointerUp, onPointerLeave } = useRadarInteraction({
    wrapperRef, snapshotRef, viewportRef, pointerRef, aimRef, widthRef, dragRef,
    mode, busy, setTarget, setDrag, setHover, hoverRef, onPulse, onHeading,
  });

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

  const observer = snapshot?.observer;
  const speed = observer?.maxSpeed ?? 0;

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
        <span className="radar-scale">МОЩНОСТЬ {scanner.scannerPowerPercent}% · ×{zoom.toFixed(2)}</span>
        {pending && <span className="radar-pending">PENDING…</span>}
      </div>
      <div
        ref={wrapperRef}
        className={`radar-viewport deep-space mode-${mode}`}
        onPointerDown={onPointerDown}
        onPointerMove={onPointerMove}
        onPointerUp={onPointerUp}
        onPointerCancel={onPointerUp}
        onPointerLeave={onPointerLeave}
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
        <ScannerPanel
          mode={mode}
          scanner={scanner}
          minSectorDeg={minSectorDeg}
          effectiveWidth={effectiveWidth}
          rangeNow={beamRangeNow}
          busy={busy}
          onWidthChange={chooseWidth}
          onChat={(message) => {
            const sector = sectorFromAim(aimRef.current, effectiveWidth);
            onChat(sector.start, sector.end, message);
          }}
        />
        {drag?.mode === 'course' && snapshot && (
          <div className="radar-drag-label" style={{ left: drag.x, top: drag.y + (drag.y > viewportRef.current.cy ? -42 : 42) }}>
            <b>{drag.bearingDeg}°</b> · {drag.hours} ч · {estimateBurnForHours(snapshot, fuel, drag.hours)} квант
            <small>отпустите для курса · дрейф в точке маркера</small>
          </div>
        )}
        {hover && (
          <div className="radar-hover-label" style={{ left: hover.x + 12, top: hover.y - 10 }}>{hover.glyph}</div>
        )}
        <div className="radar-hint">
          {mode === 'course' && 'Потяните от центра для азимута; клик по точке — карточка цели.'}
          {mode === 'sector' && 'Наведите прицел и кликните — волна выбранной ширины и дальности.'}
          {mode === 'inspect' && 'Клик по открытой точке или эху — карточка цели и состав.'}
        </div>
      </div>
      <div className="radar-burn-line">
        <span>РАСХОД {estimateBurnForHours(snapshot, fuel, 1)} квант/ч</span>
        <span>{observer?.inTransit ? 'СЖИГАЕТ ТОПЛИВО' : 'СБОР / ОЖИДАНИЕ'}</span>
        <span>СКОРОСТЬ {speed} ед./ч</span>
      </div>
    </div>
  );
}
