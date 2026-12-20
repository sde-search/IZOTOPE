import { useEffect, useRef, useState } from 'react';
import { Application, Container, Graphics } from 'pixi.js';
import type { FuelState, PolarContact, PolarEcho, PolarSnapshot, PolarWave } from '../api/types';
import { formatUInt128 } from '../realtime/bigint';
import {
  bearingFromCenter,
  computeWaveRadius,
  echoAlpha,
  hoursFromDrag,
  normalizeDeg,
  pointerToWorldDistance,
  sectorWidth,
  worldToScreen,
} from '../radar/radarMath';

export interface RadarTarget {
  kind: 'contact' | 'echo';
  echoId?: number;
  glyph: string;
  bearingDeg: number;
  distance: number;
  label: string;
  signalStrength?: number;
}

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

type InteractionMode = 'course' | 'sector' | 'inspect';

interface DragState {
  mode: 'course' | 'sector';
  startX: number;
  startY: number;
  x: number;
  y: number;
  bearingDeg: number;
  hours: number;
}

const COLOR_SONAR = 0x4fa8a0;
const COLOR_AMBER = 0xd89a3c;
const COLOR_DANGER = 0xc84b3e;
const COLOR_GRID = 0x222c36;
const COLOR_MUTED = 0x6c7b8a;

function clamp(value: number, min: number, max: number): number {
  return Math.max(min, Math.min(max, value));
}

export function PolarRadarCanvas({
  snapshot,
  fuel,
  serverNow,
  onCourse,
  onHeading,
  onPulse,
  onChat,
  highlightGlyph,
  busy = false,
  pending = false,
}: PolarRadarProps) {
  const wrapperRef = useRef<HTMLDivElement | null>(null);
  const canvasRef = useRef<HTMLCanvasElement | null>(null);
  const graphicsRef = useRef<Graphics | null>(null);
  const viewportRef = useRef({ cx: 0, cy: 0, scale: 1, width: 0, height: 0 });
  const snapshotRef = useRef<PolarSnapshot | null>(snapshot);
  const fuelRef = useRef<FuelState | null | undefined>(fuel);
  const highlightRef = useRef<string | null | undefined>(highlightGlyph);
  const zoomRef = useRef(1);
  const modeRef = useRef<InteractionMode>('course');
  const dragRef = useRef<DragState | null>(null);
  const targetRef = useRef<RadarTarget | null>(null);
  const sectorRef = useRef<{ start: number; end: number } | null>(null);
  const serverNowRef = useRef(serverNow);

  const [mode, setMode] = useState<InteractionMode>('course');
  const [zoom, setZoom] = useState(1);
  const [drag, setDrag] = useState<DragState | null>(null);
  const [target, setTarget] = useState<RadarTarget | null>(null);
  const [sector, setSector] = useState<{ start: number; end: number } | null>(null);
  const [chatMessage, setChatMessage] = useState('');

  snapshotRef.current = snapshot;
  fuelRef.current = fuel;
  highlightRef.current = highlightGlyph;
  modeRef.current = mode;
  targetRef.current = target;
  sectorRef.current = sector;
  serverNowRef.current = serverNow;

  useEffect(() => {
    const canvas = canvasRef.current;
    const wrapper = wrapperRef.current;
    if (!canvas || !wrapper) return;

    let disposed = false;
    let app: Application | null = null;
    let ro: ResizeObserver | null = null;

    const init = async () => {
      const instance = new Application();
      await instance.init({
        canvas,
        backgroundAlpha: 0,
        antialias: true,
        autoDensity: true,
        resolution: Math.min(2, window.devicePixelRatio || 1),
        width: Math.max(1, wrapper.clientWidth),
        height: Math.max(1, wrapper.clientHeight),
      });
      if (disposed) {
        instance.destroy(false, { children: true });
        return;
      }
      app = instance;
      const root = new Container();
      const graphics = new Graphics();
      root.addChild(graphics);
      instance.stage.addChild(root);
      graphicsRef.current = graphics;

      const resize = () => {
        if (!app) return;
        const w = Math.max(1, wrapper.clientWidth);
        const h = Math.max(1, wrapper.clientHeight);
        app.renderer.resize(w, h);
      };
      ro = new ResizeObserver(resize);
      ro.observe(wrapper);
      resize();

      instance.ticker.add(() => drawRadar());
    };

    init().catch(() => undefined);
    return () => {
      disposed = true;
      ro?.disconnect();
      graphicsRef.current = null;
      if (app) {
        app.destroy(false, { children: true });
        app = null;
      }
    };
    // eslint-disable-next-line react-hooks/exhaustive-deps
  }, []);

  useEffect(() => {
    const wrapper = wrapperRef.current;
    if (!wrapper) return;
    const onWheel = (event: WheelEvent) => {
      event.preventDefault();
      const next = clamp(zoomRef.current * (event.deltaY < 0 ? 1.14 : 0.88), 0.5, 7);
      zoomRef.current = next;
      setZoom(next);
    };
    wrapper.addEventListener('wheel', onWheel, { passive: false });
    return () => wrapper.removeEventListener('wheel', onWheel);
  }, []);

  const drawRadar = () => {
    const g = graphicsRef.current;
    const wrapper = wrapperRef.current;
    if (!g || !wrapper) return;
    const width = wrapper.clientWidth;
    const height = wrapper.clientHeight;
    if (width <= 0 || height <= 0) return;
    const cx = width / 2;
    const cy = height / 2;
    const snap = snapshotRef.current;
    const passiveRadius = Math.max(1000, snap?.passiveRadius ?? 15000);
    const baseRadius = Math.max(80, Math.min(width, height) * 0.42);
    const scale = (baseRadius / passiveRadius) * zoomRef.current;
    viewportRef.current = { cx, cy, scale, width, height };
    const now = serverNowRef.current();
    const currentTarget = targetRef.current;
    const currentSector = sectorRef.current;

    g.clear();

    // Background instrumentation rings + crosshair
    for (const fraction of [0.25, 0.5, 0.75, 1]) {
      const r = baseRadius * zoomRef.current * fraction;
      if (r <= 0 || r > Math.max(width, height)) continue;
      g.circle(cx, cy, r).stroke({ width: fraction === 1 ? 1.4 : 1, color: COLOR_GRID, alpha: 0.9 });
    }
    g.moveTo(cx - baseRadius * zoomRef.current, cy)
      .lineTo(cx + baseRadius * zoomRef.current, cy)
      .moveTo(cx, cy - baseRadius * zoomRef.current)
      .lineTo(cx, cy + baseRadius * zoomRef.current)
      .stroke({ width: 1, color: COLOR_GRID, alpha: 0.55 });

    // Azimuth ticks every 15°
    for (let deg = 0; deg < 360; deg += 15) {
      const isMajor = deg % 90 === 0;
      const len = isMajor ? 11 : deg % 45 === 0 ? 7 : 4;
      const outer = baseRadius * zoomRef.current;
      const p1 = worldToScreen(cx, cy, zoomRef.current, deg, baseRadius - len);
      const p2 = worldToScreen(cx, cy, zoomRef.current, deg, baseRadius);
      g.moveTo(p1.x, p1.y).lineTo(p2.x, p2.y)
        .stroke({ width: isMajor ? 1.5 : 1, color: isMajor ? COLOR_SONAR : COLOR_MUTED, alpha: isMajor ? 0.85 : 0.45 });
      void outer;
    }

    if (!snap) {
      g.circle(cx, cy, 3).fill({ color: COLOR_SONAR, alpha: 0.8 });
      return;
    }

    // Sector wedge selection / live drag
    const activeSector = dragRef.current?.mode === 'sector'
      ? {
          start: bearingFromCenter(
            dragRef.current.startX - cx,
            dragRef.current.startY - cy,
          ),
          end: bearingFromCenter(dragRef.current.x - cx, dragRef.current.y - cy),
        }
      : currentSector;
    if (activeSector) {
      const widthDeg = sectorWidth(activeSector.start, activeSector.end);
      const a0 = (activeSector.start * Math.PI) / 180;
      const a1 = ((activeSector.start + widthDeg) * Math.PI) / 180;
      const wedgeR = Math.min(baseRadius * zoomRef.current, Math.max(40, Math.hypot(cx, cy)));
      if (widthDeg >= 359) {
        g.circle(cx, cy, wedgeR).fill({ color: COLOR_AMBER, alpha: 0.07 });
        g.circle(cx, cy, wedgeR).stroke({ width: 1.2, color: COLOR_AMBER, alpha: 0.65 });
      } else {
        g.moveTo(cx, cy)
          .arc(cx, cy, wedgeR, a0, a1)
          .lineTo(cx, cy)
          .fill({ color: COLOR_AMBER, alpha: 0.08 });
        g.arc(cx, cy, wedgeR, a0, a1).stroke({ width: 1.2, color: COLOR_AMBER, alpha: 0.7 });
      }
    }

    // Own active waves + heard foreign waves: R(t) from anchor UTC
    for (const wave of snap.waves as PolarWave[]) {
      const radius = computeWaveRadius(wave, now);
      if (radius <= 0) continue;
      const r = radius * scale;
      if (r > Math.max(width, height) * 1.8) continue;
      const expiresMs = Date.parse(wave.expiresAtUtc);
      const remaining = Number.isFinite(expiresMs)
        ? clamp((expiresMs - now) / 10000, 0, 1)
        : 0.7;
      const alpha = wave.isOwn ? 0.55 + remaining * 0.4 : 0.35 + remaining * 0.45;
      const color = wave.isOwn ? COLOR_SONAR : COLOR_AMBER;
      const widthDeg = sectorWidth(wave.angleStart, wave.angleEnd);
      const a0 = (wave.angleStart * Math.PI) / 180;
      if (widthDeg >= 359) {
        g.circle(cx, cy, r).stroke({ width: wave.isOwn ? 1.8 : 1.4, color, alpha });
      } else {
        const a1 = ((wave.angleStart + widthDeg) * Math.PI) / 180;
        g.arc(cx, cy, r, a0, a1).stroke({ width: wave.isOwn ? 1.8 : 1.4, color, alpha });
      }
    }

    // Echo signatures with alpha(t) = remaining^1.5
    for (const echo of snap.echoes as PolarEcho[]) {
      const alpha = echoAlpha(echo, now);
      if (alpha <= 0.01) continue;
      const pos = worldToScreen(cx, cy, scale, echo.bearingDeg, echo.distance);
      const selected = currentTarget?.kind === 'echo' && currentTarget.echoId === echo.echoId;
      const highlighted = highlightRef.current === echo.glyph;
      const size = 3.5 + echo.signalStrength * 4;
      g.circle(pos.x, pos.y, size + 4)
        .stroke({ width: 1, color: COLOR_SONAR, alpha: alpha * 0.55 });
      g.moveTo(pos.x - size, pos.y).lineTo(pos.x + size, pos.y)
        .moveTo(pos.x, pos.y - size).lineTo(pos.x, pos.y + size)
        .stroke({ width: 1.3, color: COLOR_SONAR, alpha });
      if (selected || highlighted) {
        g.circle(pos.x, pos.y, size + 9).stroke({ width: 2, color: COLOR_AMBER, alpha: 0.95 });
      }
    }

    // Contacts
    for (const contact of snap.contacts as PolarContact[]) {
      const pos = worldToScreen(cx, cy, scale, contact.bearingDeg, contact.distance);
      const selected = currentTarget?.kind === 'contact' && currentTarget.glyph === contact.glyph;
      const highlighted = highlightRef.current === contact.glyph;
      const color = contact.kind === 'unknown' ? COLOR_MUTED : COLOR_SONAR;
      g.circle(pos.x, pos.y, selected || highlighted ? 4.2 : 3).fill({ color, alpha: 0.95 });
      if (selected || highlighted) {
        g.circle(pos.x, pos.y, 11).stroke({ width: 2, color: COLOR_AMBER, alpha: 0.95 });
        g.moveTo(cx, cy).lineTo(pos.x, pos.y)
          .stroke({ width: 1, color: COLOR_AMBER, alpha: 0.4 });
      }
    }

    // Highlight glyph that matches a contact/echo (from clicking glyph in event log)
    if (highlightRef.current) {
      const contact = snap.contacts.find((item) => item.glyph === highlightRef.current);
      const echo = snap.echoes.find((item) => item.glyph === highlightRef.current);
      const point = contact
        ? worldToScreen(cx, cy, scale, contact.bearingDeg, contact.distance)
        : echo
          ? worldToScreen(cx, cy, scale, echo.bearingDeg, echo.distance)
          : null;
      if (point) {
        g.moveTo(cx, cy).lineTo(point.x, point.y)
          .stroke({ width: 1.5, color: COLOR_AMBER, alpha: 0.55 });
      }
    }

    // Current flight vector
    if (snap.observer.inTransit) {
      const speed = Math.max(0, snap.observer.maxSpeed || snap.observer.speed || 0);
      if (snap.observer.courseMode === 'heading' && snap.observer.headingDeg != null) {
        const distance = Math.min(passiveRadius, Math.max(500, speed * 8));
        const end = worldToScreen(cx, cy, scale, snap.observer.headingDeg, distance);
        g.moveTo(cx, cy).lineTo(end.x, end.y)
          .stroke({ width: 2, color: COLOR_AMBER, alpha: 0.85 });
        g.circle(end.x, end.y, 4).fill({ color: COLOR_AMBER, alpha: 0.9 });
      } else if (snap.observer.targetGlyph) {
        const match = snap.contacts.find((item) => item.glyph === snap.observer.targetGlyph);
        if (match) {
          const end = worldToScreen(cx, cy, scale, match.bearingDeg, match.distance);
          g.moveTo(cx, cy).lineTo(end.x, end.y)
            .stroke({ width: 2, color: COLOR_AMBER, alpha: 0.85 });
        }
      }
    }

    // Live heading drag vector + drift marker directly at cursor
    const activeDrag = dragRef.current;
    if (activeDrag && activeDrag.mode === 'course') {
      const speed = Math.max(0, snap.observer.maxSpeed || 0);
      const maxDragDist = speed > 0
        ? Math.min(
            Math.hypot(cx, cy),
            speed * activeDrag.hours * scale,
          )
        : Math.hypot(activeDrag.x - cx, activeDrag.y - cy);
      const end = speed > 0
        ? worldToScreen(cx, cy, scale, activeDrag.bearingDeg, speed * activeDrag.hours)
        : { x: activeDrag.x, y: activeDrag.y };
      const clamped = speed > 0
        ? clamp(maxDragDist, 0, Math.hypot(cx, cy))
        : 0;
      const display = speed > 0 && Math.hypot(end.x - cx, end.y - cy) > clamped
        ? {
            x: cx + Math.cos((activeDrag.bearingDeg * Math.PI) / 180) * clamped,
            y: cy + Math.sin((activeDrag.bearingDeg * Math.PI) / 180) * clamped,
          }
        : end;
      g.moveTo(cx, cy).lineTo(display.x, display.y)
        .stroke({ width: 2.2, color: COLOR_AMBER, alpha: 0.95 });
      g.circle(display.x, display.y, 7).fill({ color: COLOR_AMBER, alpha: 0.25 });
      g.circle(display.x, display.y, 7).stroke({ width: 2, color: COLOR_AMBER, alpha: 0.95 });
      g.moveTo(display.x - 11, display.y).lineTo(display.x + 11, display.y)
        .moveTo(display.x, display.y - 11).lineTo(display.x, display.y + 11)
        .stroke({ width: 1.2, color: COLOR_AMBER, alpha: 0.8 });
    }

    // Center ship marker
    g.circle(cx, cy, 4.5).fill({ color: COLOR_AMBER, alpha: 0.95 });
    g.circle(cx, cy, 9).stroke({ width: 1, color: COLOR_AMBER, alpha: 0.55 });
  };

  const localPoint = (event: React.PointerEvent<HTMLDivElement>) => {
    const rect = wrapperRef.current!.getBoundingClientRect();
    return { x: event.clientX - rect.left, y: event.clientY - rect.top };
  };

  const hitTest = (x: number, y: number): RadarTarget | null => {
    const snap = snapshotRef.current;
    if (!snap) return null;
    const { cx, cy, scale } = viewportRef.current;
    let best: { target: RadarTarget; dist: number } | null = null;
    for (const echo of snap.echoes) {
      const pos = worldToScreen(cx, cy, scale, echo.bearingDeg, echo.distance);
      const d = Math.hypot(pos.x - x, pos.y - y);
      if (d <= 16 && (!best || d < best.dist)) {
        best = {
          dist: d,
          target: {
            kind: 'echo', echoId: echo.echoId, glyph: echo.glyph, bearingDeg: echo.bearingDeg,
            distance: echo.distance, label: echo.signatureClass,
            signalStrength: echo.signalStrength,
          },
        };
      }
    }
    for (const contact of snap.contacts) {
      const pos = worldToScreen(cx, cy, scale, contact.bearingDeg, contact.distance);
      const d = Math.hypot(pos.x - x, pos.y - y);
      if (d <= 14 && (!best || d < best.dist)) {
        best = {
          dist: d,
          target: {
            kind: 'contact', glyph: contact.glyph, bearingDeg: contact.bearingDeg,
            distance: contact.distance, label: contact.kind,
          },
        };
      }
    }
    return best?.target ?? null;
  };

  const onPointerDown = (event: React.PointerEvent<HTMLDivElement>) => {
    if (busy) return;
    const point = localPoint(event);
    const { cx, cy, scale } = viewportRef.current;
    if (mode === 'inspect' || mode === 'course') {
      const hit = hitTest(point.x, point.y);
      if (hit) {
        setTarget(hit);
        return;
      }
      if (mode === 'inspect') {
        setTarget(null);
        return;
      }
    }
    event.currentTarget.setPointerCapture(event.pointerId);
    const dragMode = mode === 'sector' ? 'sector' : 'course';
    const bearing = bearingFromCenter(point.x - cx, point.y - cy);
    const snap = snapshotRef.current;
    const speed = snap?.observer.maxSpeed ?? 0;
    const distance = pointerToWorldDistance(point.x - cx, point.y - cy, scale);
    const next: DragState = {
      mode: dragMode,
      startX: dragMode === 'sector' ? point.x : cx,
      startY: dragMode === 'sector' ? point.y : cy,
      x: point.x,
      y: point.y,
      bearingDeg: dragMode === 'sector' ? bearingFromCenter(point.x - cx, point.y - cy) : bearing,
      hours: hoursFromDrag(distance, speed),
    };
    dragRef.current = next;
    setDrag(next);
  };

  const onPointerMove = (event: React.PointerEvent<HTMLDivElement>) => {
    const current = dragRef.current;
    if (!current) return;
    const point = localPoint(event);
    const { cx, cy, scale } = viewportRef.current;
    const snap = snapshotRef.current;
    const speed = snap?.observer.maxSpeed ?? 0;
    const bearing = bearingFromCenter(point.x - cx, point.y - cy);
    const distance = pointerToWorldDistance(point.x - cx, point.y - cy, scale);
    const next: DragState = {
      ...current,
      x: point.x,
      y: point.y,
      bearingDeg: current.mode === 'sector' ? current.bearingDeg : bearing,
      hours: hoursFromDrag(distance, speed),
    };
    dragRef.current = next;
    setDrag(next);
  };

  const onPointerUp = (event: React.PointerEvent<HTMLDivElement>) => {
    const current = dragRef.current;
    dragRef.current = null;
    setDrag(null);
    if (!current) return;
    try {
      event.currentTarget.releasePointerCapture(event.pointerId);
    } catch {
      // ignore
    }
    const point = localPoint(event);
    const { cx, cy, scale } = viewportRef.current;
    const moved = Math.hypot(point.x - current.startX, point.y - current.startY);
    if (current.mode === 'sector') {
      if (moved < 5) return;
      const start = bearingFromCenter(current.startX - cx, current.startY - cy);
      const end = bearingFromCenter(point.x - cx, point.y - cy);
      setSector({ start, end });
      return;
    }
    if (moved < 6) return;
    const snap = snapshotRef.current;
    if (!snap || !snap.observer.maxSpeed) {
      setTarget(null);
      return;
    }
    const distance = pointerToWorldDistance(point.x - cx, point.y - cy, scale);
    const hours = hoursFromDrag(distance, snap.observer.maxSpeed);
    const heading = bearingFromCenter(point.x - cx, point.y - cy);
    onHeading(heading, hours);
  };

  const activeSectorWidth = sector ? sectorWidth(sector.start, sector.end) : 0;
  const observer = snapshot?.observer;
  const burn = fuel?.burnPerHour ? formatUInt128(fuel.burnPerHour) : '0';
  const speed = observer?.maxSpeed ?? 0;
  const dragHoursEstimate = drag?.mode === 'course' ? drag.hours : 0;
  const dragBurnEstimate = drag?.mode === 'course' && speed > 0 && fuel?.burnPerHour
    ? formatUInt128((BigInt(fuel.burnPerHour) * BigInt(dragHoursEstimate)).toString())
    : '0';
  const pitchOffset = drag?.mode === 'course' && drag
    ? drag.y > viewportRef.current.cy ? -42 : 42
    : 0;

  return (
    <div className="radar-shell">
      <div className="radar-toolbar">
        <div className="radar-modes">
          <button
            className={`chip ${mode === 'course' ? 'active' : ''}`}
            onClick={() => { setMode('course'); setDrag(null); dragRef.current = null; }}
          >КУРС</button>
          <button
            className={`chip ${mode === 'sector' ? 'active' : ''}`}
            onClick={() => { setMode('sector'); setDrag(null); dragRef.current = null; }}
          >СЕКТОР</button>
          <button
            className={`chip ${mode === 'inspect' ? 'active' : ''}`}
            onClick={() => { setMode('inspect'); setDrag(null); dragRef.current = null; }}
          >ОСМОТР</button>
        </div>
        <span className="radar-scale">R {formatUInt128(snapshot?.passiveRadius ?? 0)} · ×{zoom.toFixed(2)}</span>
        {pending && <span className="radar-pending">PENDING…</span>}
      </div>

      <div
        ref={wrapperRef}
        className={`radar-viewport mode-${mode}`}
        onPointerDown={onPointerDown}
        onPointerMove={onPointerMove}
        onPointerUp={onPointerUp}
        onPointerCancel={onPointerUp}
      >
        <canvas ref={canvasRef} className="radar-canvas" />
        <span className="radar-bearing n">0°</span>
        <span className="radar-bearing e">90°</span>
        <span className="radar-bearing s">180°</span>
        <span className="radar-bearing w">270°</span>

        {!snapshot && <div className="radar-empty">НЕТ ДАННЫХ РАДАРА</div>}

        {observer && (
          <div className="radar-observer">
            <span className="glyph">{observer.currentGlyph}</span>
            <span className={`badge ${observer.inTransit ? 'amber' : ''}`}>
              {observer.inTransit ? `В ПУТИ ${observer.courseMode === 'heading' ? `${observer.headingDeg}°` : 'К ГЛИФУ'}` : 'ДРЕЙФ'}
            </span>
            <span>{speed} {observer.speedUnit || 'ед./ч'}</span>
            {observer.inTransit && observer.remainingDistance && (
              <span>ост. {formatUInt128(observer.remainingDistance)}</span>
            )}
          </div>
        )}

        {target && (
          <div className="radar-target-card">
            <div className="card-head">
              <span>{target.kind === 'echo' ? 'ЭХО' : 'КОНТАКТ'}</span>
              <button className="icon-btn" onClick={() => setTarget(null)}>×</button>
            </div>
            <div className="glyph large">{target.glyph}</div>
            <div className="kv-row"><span>Класс</span><b>{target.label}</b></div>
            <div className="kv-row"><span>Пеленг</span><b>{target.bearingDeg.toFixed(1)}°</b></div>
            <div className="kv-row"><span>Дистанция</span><b>{formatUInt128(Math.round(target.distance))}</b></div>
            {target.signalStrength != null && (
              <div className="kv-row"><span>Сигнал</span><b>{Math.round(target.signalStrength * 100)}%</b></div>
            )}
            <button
              className="btn primary full"
              disabled={busy}
              onClick={() => onCourse(target.glyph)}
            >ПРОЛОЖИТЬ КУРС</button>
          </div>
        )}

        {mode === 'sector' && (
          <div className="radar-sector-panel">
            <div className="card-head">
              <span>СЕКТОР ПЕРЕДАЧИ</span>
              {sector && <button className="icon-btn" onClick={() => setSector(null)}>×</button>}
            </div>
            {sector ? (
              <>
                <div className="kv-row"><span>Дуга</span><b>{sector.start}° → {sector.end}°</b></div>
                <div className="kv-row"><span>Ширина</span><b>{activeSectorWidth}°</b></div>
              </>
            ) : (
              <div className="hint">Потяните «веер» от центра радара, чтобы задать сектор.</div>
            )}
            <div className="sector-actions">
              <button
                className="btn"
                onClick={() => setSector({ start: 0, end: 360 })}
              >360°</button>
              <button
                className="btn primary"
                disabled={busy || !sector}
                onClick={() => sector && onPulse(sector.start, sector.end)}
              >ИМПУЛЬС</button>
            </div>
            <div className="chat-row">
              <input
                value={chatMessage}
                maxLength={280}
                placeholder="Сообщение в эфир…"
                onChange={(event) => setChatMessage(event.target.value)}
              />
              <button
                className="btn"
                disabled={busy || !sector || !chatMessage.trim()}
                onClick={() => {
                  if (!sector) return;
                  onChat(sector.start, sector.end, chatMessage.trim());
                  setChatMessage('');
                }}
              >ЧАТ</button>
            </div>
          </div>
        )}

        {drag?.mode === 'course' && snapshot && (
          <div
            className="radar-drag-label"
            style={{ left: drag.x, top: drag.y + pitchOffset }}
          >
            <b>{drag.bearingDeg}°</b> · {drag.hours} ч · {dragBurnEstimate} квант
            <small>отпустите для курса · дрейф в точке маркера</small>
          </div>
        )}

        <div className="radar-hint">
          {mode === 'course' && 'Потяните от центра для азимута; клик по контакту — карточка.'}
          {mode === 'sector' && 'Потяните веер для сектора импульса/чата.'}
          {mode === 'inspect' && 'Клик по контакту или эху — карточка цели.'}
        </div>
      </div>
      <div className="radar-burn-line">
        <span>РАСХОД {burn} квант/ч</span>
        <span>{observer?.inTransit ? 'СЖИГАЕТ ТОПЛИВО' : 'СБОР / ОЖИДАНИЕ'}</span>
        <span>СКОРОСТЬ {speed} ед./ч</span>
      </div>
    </div>
  );
}
