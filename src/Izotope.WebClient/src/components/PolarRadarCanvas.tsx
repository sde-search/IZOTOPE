import { useEffect, useRef, useState } from 'react';
import { Application, Container, Graphics } from 'pixi.js';
import type { FuelState, PolarContact, PolarEcho, PolarScanner, PolarSnapshot, PolarWave } from '../api/types';
import { formatExact, formatUInt128 } from '../realtime/bigint';
import { RadarTargetCard, type RadarTarget } from './RadarTargetCard';
import {
  bearingFromCenter,
  beamRange,
  computeWaveRadius,
  echoAlpha,
  hoursFromDrag,
  normalizeDeg,
  pointerToWorldDistance,
  sectorFromAim,
  sectorWidth,
  worldToScreen,
} from '../radar/radarMath';
import { createStarLayers, glyphParallaxShift } from '../radar/deepSpace';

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

const DEFAULT_SCANNER: PolarScanner = {
  nearPassiveRadius: 300,
  baseRange360: 1000,
  maxBeamRange: 36000,
  minSectorDeg: 10,
  scannerPowerPercent: 100,
  pulseFuelCost: 100,
};

const COLOR_SPACE = 0x04060a;
const COLOR_SONAR = 0x4fa8a0;
const COLOR_AMBER = 0xd89a3c;
const COLOR_STAR = 0xf0b46a;
const COLOR_PLANET = 0x8fb8b0;
const COLOR_BASE = 0x6ad7e8;
const COLOR_PASSIVE = 0x8294a6;

const SCANNER_PRESETS = [
  { width: 15, label: '15° УЗКИЙ' },
  { width: 45, label: '45°' },
  { width: 120, label: '120°' },
  { width: 360, label: '360° КРУГ' },
];

function clamp(value: number, min: number, max: number): number {
  return Math.max(min, Math.min(max, value));
}

function contactColor(contact: PolarContact): number {
  const source = contact.source ?? 'passive';
  if (source === 'own') return COLOR_SONAR;
  if (source !== 'charted') return COLOR_PASSIVE;
  const kind = (contact.kind || '').toLowerCase();
  if (kind.includes('star')) return COLOR_STAR;
  if (kind.includes('planet')) return COLOR_PLANET;
  if (kind.includes('base') || kind.includes('station') || kind.includes('module')) return COLOR_BASE;
  return 0xa8b8c8;
}

function isTechMarker(contact: PolarContact): boolean {
  const source = contact.source ?? 'passive';
  if (source === 'own') return true;
  const kind = (contact.kind || '').toLowerCase();
  return kind.includes('base') || kind.includes('station') || kind.includes('module');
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
  const viewportRef = useRef({ cx: 0, cy: 0, scale: 1, width: 0, height: 0, viewRange: 4000 });
  const snapshotRef = useRef<PolarSnapshot | null>(snapshot);
  const fuelRef = useRef<FuelState | null | undefined>(fuel);
  const highlightRef = useRef<string | null | undefined>(highlightGlyph);
  const zoomRef = useRef(1);
  const modeRef = useRef<InteractionMode>('course');
  const dragRef = useRef<DragState | null>(null);
  const targetRef = useRef<RadarTarget | null>(null);
  const serverNowRef = useRef(serverNow);
  const scannerRef = useRef<PolarScanner>(snapshot?.scanner ?? DEFAULT_SCANNER);
  const widthRef = useRef(45);
  const aimRef = useRef(0);
  const pointerRef = useRef({ nx: 0, ny: 0 });
  const hoverRef = useRef<{ glyph: string; x: number; y: number } | null>(null);
  const starsRef = useRef(createStarLayers());

  const [mode, setMode] = useState<InteractionMode>('course');
  const [zoom, setZoom] = useState(1);
  const [drag, setDrag] = useState<DragState | null>(null);
  const [target, setTarget] = useState<RadarTarget | null>(null);
  const [sectorWidthDeg, setSectorWidthDeg] = useState(45);
  const [chatMessage, setChatMessage] = useState('');
  const [hover, setHover] = useState<{ glyph: string; x: number; y: number } | null>(null);

  const scanner = snapshot?.scanner ?? DEFAULT_SCANNER;
  const minSectorDeg = Math.max(1, Math.min(360, scanner.minSectorDeg || 10));
  const effectiveWidth = clamp(sectorWidthDeg, minSectorDeg, 360);
  const beamRangeNow = beamRange(
    scanner.baseRange360,
    effectiveWidth,
    scanner.scannerPowerPercent,
    scanner.maxBeamRange,
  );

  snapshotRef.current = snapshot;
  fuelRef.current = fuel;
  highlightRef.current = highlightGlyph;
  modeRef.current = mode;
  targetRef.current = target;
  serverNowRef.current = serverNow;
  scannerRef.current = scanner;
  widthRef.current = effectiveWidth;

  const chooseWidth = (value: number) => {
    const next = clamp(Math.round(value), minSectorDeg, 360);
    widthRef.current = next;
    setSectorWidthDeg(next);
  };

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
        app.renderer.resize(Math.max(1, wrapper.clientWidth), Math.max(1, wrapper.clientHeight));
      };
      ro = new ResizeObserver(resize);
      ro.observe(wrapper);
      resize();
      instance.ticker.add(() => drawDeepSpace());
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
      const next = clamp(zoomRef.current * (event.deltaY < 0 ? 1.14 : 0.88), 0.3, 8);
      zoomRef.current = next;
      setZoom(next);
    };
    wrapper.addEventListener('wheel', onWheel, { passive: false });
    return () => wrapper.removeEventListener('wheel', onWheel);
  }, []);

  const drawDeepSpace = () => {
    const g = graphicsRef.current;
    const wrapper = wrapperRef.current;
    if (!g || !wrapper) return;
    const width = wrapper.clientWidth;
    const height = wrapper.clientHeight;
    if (width <= 0 || height <= 0) return;
    const cx = width / 2;
    const cy = height / 2;
    const snap = snapshotRef.current;
    const cfg = scannerRef.current;
    const now = serverNowRef.current();
    const zoomNow = zoomRef.current;
    const baseRange360 = Math.max(1, cfg.baseRange360 || 1000);
    const maxBeam = Math.max(baseRange360, cfg.maxBeamRange || 36000);

    g.clear();
    g.rect(0, 0, width, height).fill({ color: COLOR_SPACE, alpha: 1 });

    // 1. Дальние декоративные звёзды с параллаксом (зум, наведение/сдвиг, движение корабля).
    const glyph = snap?.observer.currentGlyph ?? '';
    const glyphShift = glyphParallaxShift(glyph);
    const px = pointerRef.current.nx;
    const py = pointerRef.current.ny;
    for (const layer of starsRef.current) {
      const factor = layer.parallax * (0.65 + zoomNow * 0.35);
      const ox = (-px * 34 - glyphShift.x * 10) * factor;
      const oy = (-py * 34 - glyphShift.y * 10) * factor;
      for (const star of layer.stars) {
        const sx = cx + star.x * width * 0.55 + ox;
        const sy = cy + star.y * height * 0.55 + oy;
        if (sx < -2 || sy < -2 || sx > width + 2 || sy > height + 2) continue;
        g.circle(sx, sy, star.radius).fill({ color: layer.color, alpha: star.alpha });
      }
    }

    if (!snap) {
      g.circle(cx, cy, 2.8).fill({ color: COLOR_AMBER, alpha: 0.95 });
      return;
    }

    let maxDistance = 0;
    for (const contact of snap.contacts) maxDistance = Math.max(maxDistance, contact.distance);
    for (const echo of snap.echoes) maxDistance = Math.max(maxDistance, echo.distance);
    const viewRange = clamp(
      Math.max(baseRange360 * 4, maxDistance * 1.15, (cfg.nearPassiveRadius || 300) * 4),
      baseRange360 * 4,
      maxBeam,
    );
    const baseRadius = Math.min(width, height) * 0.44;
    const scale = (baseRadius / viewRange) * zoomNow;
    viewportRef.current = { cx, cy, scale, width, height, viewRange };

    // 2. Волны импульсов/чата: заметный расширяющийся фронт 60 FPS.
    for (const wave of snap.waves as PolarWave[]) {
      const radiusWorld = computeWaveRadius(wave, now);
      if (radiusWorld <= 0) continue;
      const r = radiusWorld * scale;
      if (r > Math.hypot(width, height) * 1.8) continue;
      const expiresMs = Date.parse(wave.expiresAtUtc);
      const remaining = Number.isFinite(expiresMs) ? clamp((expiresMs - now) / 8000, 0.2, 1) : 0.7;
      const color = wave.isOwn ? COLOR_SONAR : COLOR_AMBER;
      const alpha = (wave.isOwn ? 0.85 : 0.55) * remaining;
      const widthDeg = sectorWidth(wave.angleStart, wave.angleEnd);
      if (widthDeg >= 359) {
        g.circle(cx, cy, r).fill({ color, alpha: 0.025 * remaining });
        g.circle(cx, cy, r).stroke({ width: 9, color, alpha: 0.12 * remaining });
        g.circle(cx, cy, r).stroke({ width: 2.2, color, alpha });
        if (r > 12) g.circle(cx, cy, r - 10).stroke({ width: 1.2, color, alpha: alpha * 0.35 });
        if (r > 26) g.circle(cx, cy, r - 22).stroke({ width: 1, color, alpha: alpha * 0.18 });
      } else {
        const a0 = (wave.angleStart * Math.PI) / 180;
        const a1 = ((wave.angleStart + widthDeg) * Math.PI) / 180;
        g.moveTo(cx, cy).arc(cx, cy, r, a0, a1).lineTo(cx, cy).fill({ color, alpha: 0.07 * remaining });
        g.arc(cx, cy, r, a0, a1).stroke({ width: 9, color, alpha: 0.14 * remaining });
        g.arc(cx, cy, r, a0, a1).stroke({ width: 2.5, color, alpha });
        if (r > 12) g.arc(cx, cy, r - 10, a0, a1).stroke({ width: 1.2, color, alpha: alpha * 0.35 });
        if (r > 26) g.arc(cx, cy, r - 22, a0, a1).stroke({ width: 1, color, alpha: alpha * 0.18 });
        const endX = cx + Math.cos(a0) * r;
        const endY = cy + Math.sin(a0) * r;
        const endX2 = cx + Math.cos(a1) * r;
        const endY2 = cy + Math.sin(a1) * r;
        g.moveTo(cx, cy).lineTo(endX, endY).stroke({ width: 1, color, alpha: alpha * 0.22 });
        g.moveTo(cx, cy).lineTo(endX2, endY2).stroke({ width: 1, color, alpha: alpha * 0.22 });
      }
    }

    // 3. Временные эхо: янтарные затухающие вспышки + короткий отклик.
    for (const echo of snap.echoes as PolarEcho[]) {
      const alpha = echoAlpha(echo, now);
      if (alpha <= 0.01) continue;
      const pos = worldToScreen(cx, cy, scale, echo.bearingDeg, echo.distance);
      const selected = targetRef.current?.kind === 'echo' && targetRef.current.echoId === echo.echoId;
      const highlighted = highlightRef.current === echo.glyph;
      const detectedMs = Date.parse(echo.detectedAtUtc);
      const age = Number.isFinite(detectedMs) ? now - detectedMs : 9999;
      if (age >= 0 && age < 1500) {
        const progress = age / 1500;
        g.circle(pos.x, pos.y, 6 + progress * 28)
          .stroke({ width: 1.6, color: COLOR_AMBER, alpha: (1 - progress) * 0.8 });
      }
      g.circle(pos.x, pos.y, 7).fill({ color: COLOR_AMBER, alpha: alpha * 0.16 });
      g.circle(pos.x, pos.y, 2.4 + echo.signalStrength * 1.4)
        .fill({ color: COLOR_AMBER, alpha: 0.55 + alpha * 0.45 });
      if (selected || highlighted) {
        g.circle(pos.x, pos.y, 12).stroke({ width: 1.8, color: COLOR_AMBER, alpha: 0.9 });
      }
    }

    // 4. Реальные открытые/свои контакты (необнаруженные не приходят и не рисуются).
    for (const contact of snap.contacts as PolarContact[]) {
      const pos = worldToScreen(cx, cy, scale, contact.bearingDeg, contact.distance);
      const selected = targetRef.current?.kind === 'contact' && targetRef.current.glyph === contact.glyph;
      const highlighted = highlightRef.current === contact.glyph;
      const color = contactColor(contact);
      const radius = contact.source === 'passive' ? 2.1 : 2.6;
      g.circle(pos.x, pos.y, 8).fill({ color, alpha: contact.source === 'passive' ? 0.08 : 0.14 });
      if (isTechMarker(contact)) {
        g.poly([pos.x, pos.y - radius - 0.9, pos.x + radius + 0.9, pos.y, pos.x, pos.y + radius + 0.9, pos.x - radius - 0.9, pos.y])
          .fill({ color, alpha: 0.95 });
      } else {
        g.circle(pos.x, pos.y, radius).fill({ color, alpha: 0.95 });
      }
      if (selected || highlighted) {
        g.circle(pos.x, pos.y, 11).stroke({ width: 1.8, color: COLOR_AMBER, alpha: 0.9 });
        g.moveTo(cx, cy).lineTo(pos.x, pos.y).stroke({ width: 1, color: COLOR_AMBER, alpha: 0.35 });
      }
    }

    // 5. Текущий вектор полёта (тонкая линия, без сетки).
    if (snap.observer.inTransit) {
      const speed = Math.max(0, snap.observer.maxSpeed || snap.observer.speed || 0);
      if (snap.observer.courseMode === 'heading' && snap.observer.headingDeg != null) {
        const distance = Math.min(viewRange, Math.max(500, speed * 8));
        const end = worldToScreen(cx, cy, scale, snap.observer.headingDeg, distance);
        g.moveTo(cx, cy).lineTo(end.x, end.y).stroke({ width: 1.5, color: COLOR_AMBER, alpha: 0.7 });
      } else if (snap.observer.targetGlyph) {
        const match = snap.contacts.find((item) => item.glyph === snap.observer.targetGlyph);
        if (match) {
          const end = worldToScreen(cx, cy, scale, match.bearingDeg, match.distance);
          g.moveTo(cx, cy).lineTo(end.x, end.y).stroke({ width: 1.5, color: COLOR_AMBER, alpha: 0.65 });
        }
      }
    }

    // 6. Силуэт луча только во время прицеливания (режим СКАНЕР), без постоянной сетки.
    if (modeRef.current === 'sector') {
      const widthDeg = clamp(widthRef.current, 1, 360);
      const rangeWorld = beamRange(baseRange360, widthDeg, cfg.scannerPowerPercent, cfg.maxBeamRange);
      const r = Math.max(6, rangeWorld * scale);
      const aim = normalizeDeg(aimRef.current);
      if (widthDeg >= 359) {
        g.circle(cx, cy, r).stroke({ width: 1.2, color: COLOR_AMBER, alpha: 0.3 });
        g.circle(cx, cy, r).fill({ color: COLOR_AMBER, alpha: 0.025 });
      } else {
        const a0 = ((aim - widthDeg / 2) * Math.PI) / 180;
        const a1 = ((aim + widthDeg / 2) * Math.PI) / 180;
        g.moveTo(cx, cy).arc(cx, cy, r, a0, a1).lineTo(cx, cy).fill({ color: COLOR_AMBER, alpha: 0.055 });
        g.arc(cx, cy, r, a0, a1).stroke({ width: 1.2, color: COLOR_AMBER, alpha: 0.4 });
        g.moveTo(cx, cy).lineTo(cx + Math.cos(a0) * r, cy + Math.sin(a0) * r)
          .stroke({ width: 1, color: COLOR_AMBER, alpha: 0.25 });
        g.moveTo(cx, cy).lineTo(cx + Math.cos(a1) * r, cy + Math.sin(a1) * r)
          .stroke({ width: 1, color: COLOR_AMBER, alpha: 0.25 });
      }
    }

    // 7. Живой перетаскиваемый вектор курса.
    const activeDrag = dragRef.current;
    if (activeDrag && activeDrag.mode === 'course') {
      const speed = Math.max(0, snap.observer.maxSpeed || 0);
      const end = speed > 0
        ? worldToScreen(cx, cy, scale, activeDrag.bearingDeg, speed * activeDrag.hours)
        : { x: activeDrag.x, y: activeDrag.y };
      const maxScreen = Math.hypot(cx, cy);
      const clamped = clamp(Math.hypot(end.x - cx, end.y - cy), 0, maxScreen);
      const display = speed > 0 && Math.hypot(end.x - cx, end.y - cy) > clamped
        ? {
            x: cx + Math.cos((activeDrag.bearingDeg * Math.PI) / 180) * clamped,
            y: cy + Math.sin((activeDrag.bearingDeg * Math.PI) / 180) * clamped,
          }
        : end;
      g.moveTo(cx, cy).lineTo(display.x, display.y).stroke({ width: 1.8, color: COLOR_AMBER, alpha: 0.9 });
      g.circle(display.x, display.y, 7).fill({ color: COLOR_AMBER, alpha: 0.22 });
      g.circle(display.x, display.y, 7).stroke({ width: 1.8, color: COLOR_AMBER, alpha: 0.95 });
    }

    // 8. Свой корабль в центре: минималистичная точка/шеврон.
    g.circle(cx, cy, 8).fill({ color: COLOR_AMBER, alpha: 0.12 });
    const headingRad = snap.observer.courseMode === 'heading' && snap.observer.headingDeg != null
      ? ((snap.observer.headingDeg - 90) * Math.PI) / 180
      : 0;
    const tip = { x: cx + Math.cos(headingRad) * 8, y: cy + Math.sin(headingRad) * 8 };
    const left = {
      x: cx + Math.cos(headingRad + 2.5) * 5.5,
      y: cy + Math.sin(headingRad + 2.5) * 5.5,
    };
    const right = {
      x: cx + Math.cos(headingRad - 2.5) * 5.5,
      y: cy + Math.sin(headingRad - 2.5) * 5.5,
    };
    g.poly([tip.x, tip.y, left.x, left.y, cx, cy, right.x, right.y]).fill({ color: COLOR_AMBER, alpha: 0.95 });
    g.circle(cx, cy, 1.6).fill({ color: 0xfff1dc, alpha: 0.95 });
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
            kind: 'echo', echoId: echo.echoId, entityId: echo.entityId, glyph: echo.glyph,
            bearingDeg: echo.bearingDeg, distance: echo.distance, label: echo.signatureClass,
            signalStrength: echo.signalStrength, source: echo.charted ? 'charted' : 'echo',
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
            kind: 'contact', entityId: contact.entityId, glyph: contact.glyph,
            bearingDeg: contact.bearingDeg, distance: contact.distance, label: contact.kind,
            source: contact.source,
          },
        };
      }
    }
    return best?.target ?? null;
  };

  const updatePointer = (point: { x: number; y: number }) => {
    const { cx, cy, width, height } = viewportRef.current;
    pointerRef.current = {
      nx: clamp((point.x - cx) / Math.max(1, width / 2), -1, 1),
      ny: clamp((point.y - cy) / Math.max(1, height / 2), -1, 1),
    };
  };

  const onPointerDown = (event: React.PointerEvent<HTMLDivElement>) => {
    if (busy) return;
    const point = localPoint(event);
    updatePointer(point);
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
    const bearing = bearingFromCenter(point.x - cx, point.y - cy);
    if (mode === 'sector') {
      aimRef.current = bearing;
      dragRef.current = {
        mode: 'sector', startX: point.x, startY: point.y, x: point.x, y: point.y,
        bearingDeg: bearing, hours: 0,
      };
      return;
    }

    const snap = snapshotRef.current;
    const speed = snap?.observer.maxSpeed ?? 0;
    const distance = pointerToWorldDistance(point.x - cx, point.y - cy, scale);
    const next: DragState = {
      mode: 'course', startX: cx, startY: cy, x: point.x, y: point.y,
      bearingDeg: bearing, hours: hoursFromDrag(distance, speed),
    };
    dragRef.current = next;
    setDrag(next);
  };

  const onPointerMove = (event: React.PointerEvent<HTMLDivElement>) => {
    const point = localPoint(event);
    updatePointer(point);
    const { cx, cy, scale } = viewportRef.current;
    const current = dragRef.current;
    if (current) {
      const bearing = bearingFromCenter(point.x - cx, point.y - cy);
      if (current.mode === 'sector') {
        aimRef.current = bearing;
        dragRef.current = { ...current, x: point.x, y: point.y, bearingDeg: bearing };
      } else {
        const snap = snapshotRef.current;
        const speed = snap?.observer.maxSpeed ?? 0;
        const distance = pointerToWorldDistance(point.x - cx, point.y - cy, scale);
        const next: DragState = {
          ...current, x: point.x, y: point.y, bearingDeg: bearing,
          hours: hoursFromDrag(distance, speed),
        };
        dragRef.current = next;
        setDrag(next);
      }
      return;
    }

    const hit = hitTest(point.x, point.y);
    if (hit) {
      const previous = hoverRef.current;
      if (!previous || previous.glyph !== hit.glyph || Math.hypot(previous.x - point.x, previous.y - point.y) > 8) {
        const next = { glyph: hit.glyph, x: point.x, y: point.y };
        hoverRef.current = next;
        setHover(next);
      }
    } else if (hoverRef.current) {
      hoverRef.current = null;
      setHover(null);
    }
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
    updatePointer(point);
    const { cx, cy, scale } = viewportRef.current;
    const moved = Math.hypot(point.x - current.startX, point.y - current.startY);

    if (current.mode === 'sector') {
      const bearing = bearingFromCenter(point.x - cx, point.y - cy);
      aimRef.current = bearing;
      const widthDeg = widthRef.current;
      const sector = sectorFromAim(bearing, widthDeg);
      onPulse(sector.start, sector.end);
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

  const onPointerLeave = () => {
    pointerRef.current = { nx: 0, ny: 0 };
    if (hoverRef.current) {
      hoverRef.current = null;
      setHover(null);
    }
  };

  const observer = snapshot?.observer;
  const speed = observer?.maxSpeed ?? 0;
  const dragEstimate = drag?.mode === 'course'
    ? snapObserverBurn(snapshot, fuel, drag.hours)
    : null;
  const aimBearing = Math.round(normalizeDeg(aimRef.current));

  return (
    <div className="radar-shell deep-space">
      <div className="radar-toolbar">
        <div className="radar-modes">
          <button
            className={`chip ${mode === 'course' ? 'active' : ''}`}
            onClick={() => { setMode('course'); dragRef.current = null; setDrag(null); }}
          >КУРС</button>
          <button
            className={`chip ${mode === 'sector' ? 'active' : ''}`}
            onClick={() => { setMode('sector'); dragRef.current = null; setDrag(null); }}
          >СКАНЕР</button>
          <button
            className={`chip ${mode === 'inspect' ? 'active' : ''}`}
            onClick={() => { setMode('inspect'); dragRef.current = null; setDrag(null); }}
          >ОСМОТР</button>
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
          <RadarTargetCard
            target={target}
            observer={observer ?? null}
            fuel={fuel ?? null}
            busy={busy}
            onCourse={onCourse}
            onClose={() => setTarget(null)}
          />
        )}

        <div className="scanner-panel">
          <div className="scanner-presets">
            {SCANNER_PRESETS.map((preset) => (
              <button
                key={preset.width}
                className={`chip ${effectiveWidth === preset.width ? 'active' : ''}`}
                onClick={() => chooseWidth(preset.width)}
              >{preset.label}</button>
            ))}
          </div>
          <div className="scanner-slider-row">
            <input
              type="range"
              min={minSectorDeg}
              max={360}
              step={1}
              value={effectiveWidth}
              onChange={(event) => chooseWidth(Number(event.target.value))}
              aria-label="Ширина сектора сканера"
            />
            <span className="mono">{effectiveWidth}°</span>
          </div>
          <div className="scanner-readout mono">
            МОЩНОСТЬ: {scanner.scannerPowerPercent}% ·{' '}
            {effectiveWidth >= 360
              ? `Круг 360° → дальность ${formatExact(Math.round(beamRangeNow))} ед.`
              : `Луч ${effectiveWidth}° → дальность ${formatExact(Math.round(beamRangeNow))} ед.`}
          </div>
          {mode === 'sector' && (
            <div className="scanner-aim">
              <div className="scanner-aim-line">
                <span>Прицел {aimBearing}°</span>
                <span>клик по космосу — импульс</span>
              </div>
              <div className="chat-row">
                <input
                  value={chatMessage}
                  maxLength={280}
                  placeholder="Сообщение в эфир…"
                  onChange={(event) => setChatMessage(event.target.value)}
                />
                <button
                  className="btn small"
                  disabled={busy || !chatMessage.trim()}
                  onClick={() => {
                    const sector = sectorFromAim(aimRef.current, effectiveWidth);
                    onChat(sector.start, sector.end, chatMessage.trim());
                    setChatMessage('');
                  }}
                >ЧАТ</button>
              </div>
            </div>
          )}
        </div>

        {drag?.mode === 'course' && snapshot && (
          <div className="radar-drag-label" style={{ left: drag.x, top: drag.y + (drag.y > viewportRef.current.cy ? -42 : 42) }}>
            <b>{drag.bearingDeg}°</b> · {drag.hours} ч · {dragEstimate ?? '0'} квант
            <small>отпустите для курса · дрейф в точке маркера</small>
          </div>
        )}

        {hover && (
          <div className="radar-hover-label" style={{ left: hover.x + 12, top: hover.y - 10 }}>
            {hover.glyph}
          </div>
        )}

        <div className="radar-hint">
          {mode === 'course' && 'Потяните от центра для азимута; клик по точке — карточка цели.'}
          {mode === 'sector' && 'Наведите прицел и кликните — волна выбранной ширины и дальности.'}
          {mode === 'inspect' && 'Клик по открытой точке или эху — карточка цели и состав.'}
        </div>
      </div>
      <div className="radar-burn-line">
        <span>РАСХОД {snapObserverBurn(snapshot, fuel, 1) ?? '0'} квант/ч</span>
        <span>{observer?.inTransit ? 'СЖИГАЕТ ТОПЛИВО' : 'СБОР / ОЖИДАНИЕ'}</span>
        <span>СКОРОСТЬ {speed} ед./ч</span>
      </div>
    </div>
  );
}

function snapObserverBurn(snapshot: PolarSnapshot | null, fuel: FuelState | null | undefined, hours: number): string {
  if (!snapshot || !fuel?.burnPerHour) return '0';
  try {
    const total = BigInt(fuel.burnPerHour) * BigInt(Math.max(0, Math.round(hours)));
    return formatUInt128(total);
  } catch {
    return '0';
  }
}
