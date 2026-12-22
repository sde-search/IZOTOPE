import { useRef, useState } from 'react';
import type React from 'react';
import type { Dispatch, MutableRefObject, SetStateAction } from 'react';
import type { PolarSnapshot } from '../api/types';
import type { RadarDragState, RadarHoverState, RadarTarget } from '../radar/radarTypes';
import { contactMarkerHitRadius } from '../radar/rendering/contactMarkers';
import {
  MAX_POINT_COURSE_DISTANCE,
  bearingFromCenter,
  bearingMillidegFromCenter,
  pointerToWorldDistance,
  worldToScreen,
} from '../radar/radarMath';
import { panByDrag, type PanOffset } from '../radar/panMath';
import type { OrbitShift } from '../radar/orbitInterpolation';

interface Options {
  wrapperRef: MutableRefObject<HTMLDivElement | null>;
  snapshotRef: MutableRefObject<PolarSnapshot | null>;
  viewportRef: MutableRefObject<{
    cx: number; cy: number; scale: number; width: number; height: number;
    viewRange: number; zoom?: number; pixelsPerUnit?: number;
    shiftScreenX?: number; shiftScreenY?: number;
    orbitShifts?: Map<string, OrbitShift>;
  }>;
  pointerRef: MutableRefObject<{ nx: number; ny: number }>;
  aimRef: MutableRefObject<number>;
  dragRef: MutableRefObject<RadarDragState | null>;
  panRef: MutableRefObject<PanOffset>;
  onPan: (pan: PanOffset) => void;
  scannerOpen: boolean;
  busy: boolean;
  setTarget: (target: RadarTarget | null) => void;
  setDrag: Dispatch<SetStateAction<RadarDragState | null>>;
  setHover: Dispatch<SetStateAction<RadarHoverState | null>>;
  hoverRef: MutableRefObject<RadarHoverState | null>;
  onPointCourse: (bearingMillideg: number, distance: number) => void;
  onAim?: (deg: number) => void;
}

const HINT_TIMEOUT_MS = 2800;

/** Pointer-события глубокого космоса: Shift — точка курса, прицел, выбор цели, hover-подпись. */
export function useRadarInteraction(options: Options) {
  const {
    wrapperRef, snapshotRef, viewportRef, pointerRef, aimRef, dragRef, panRef, onPan,
    scannerOpen, busy, setTarget, setDrag, setHover, hoverRef, onPointCourse, onAim,
  } = options;
  const [panning, setPanning] = useState(false);
  const [shiftHint, setShiftHint] = useState<string | null>(null);
  const panDragRef = useRef<{ startX: number; startY: number; startPan: PanOffset } | null>(null);
  const pointerActiveRef = useRef(false);
  const hintTimerRef = useRef<number | null>(null);

  const showHint = (message: string) => {
    setShiftHint(message);
    if (hintTimerRef.current != null) window.clearTimeout(hintTimerRef.current);
    hintTimerRef.current = window.setTimeout(() => {
      setShiftHint(null);
      hintTimerRef.current = null;
    }, HINT_TIMEOUT_MS);
  };

  const localPoint = (event: React.PointerEvent<HTMLDivElement>) => {
    const rect = wrapperRef.current!.getBoundingClientRect();
    return { x: event.clientX - rect.left, y: event.clientY - rect.top };
  };

  const buildPointDrag = (
    point: { x: number; y: number },
    start: { x: number; y: number } = point,
  ): RadarDragState => {
    const { cx, cy, scale } = viewportRef.current;
    const dx = point.x - cx;
    const dy = point.y - cy;
    const rawDistance = pointerToWorldDistance(dx, dy, scale);
    const distance = Math.max(1, Math.min(MAX_POINT_COURSE_DISTANCE, Math.round(rawDistance)));
    const bearingMillideg = bearingMillidegFromCenter(dx, dy);
    return {
      mode: 'point',
      startX: start.x,
      startY: start.y,
      x: point.x,
      y: point.y,
      bearingDeg: bearingMillideg / 1000,
      bearingMillideg,
      distance,
    };
  };

  const hitTest = (x: number, y: number): RadarTarget | null => {
    const snap = snapshotRef.current;
    if (!snap) return null;
    const {
      cx, cy, scale, zoom: viewportZoom,
      shiftScreenX = 0, shiftScreenY = 0, orbitShifts,
    } = viewportRef.current;
    const markerZoom = viewportZoom ?? 1;
    const candidates: Array<{ target: RadarTarget; dist: number; isContact: boolean; priority: number }> = [];
    for (const echo of snap.echoes) {
      const pos = worldToScreen(cx, cy, scale, echo.bearingDeg, echo.distance);
      pos.x -= shiftScreenX;
      pos.y -= shiftScreenY;
      const d = Math.hypot(pos.x - x, pos.y - y);
      if (d <= 16) {
        candidates.push({
          isContact: false,
          dist: d,
          priority: 0,
          target: {
            kind: 'echo', echoId: echo.echoId, entityId: echo.entityId, glyph: echo.glyph,
            bearingDeg: echo.bearingDeg, distance: echo.distance, label: echo.signatureClass,
            signalStrength: echo.signalStrength, source: echo.charted ? 'charted' : 'echo',
            headingDeg: echo.headingDeg ?? null,
          },
        });
      }
    }
    for (const contact of snap.contacts) {
      const pos = worldToScreen(cx, cy, scale, contact.bearingDeg, contact.distance);
      if (!(contact.entityId && contact.entityId === snap.observer.entityId)) {
        pos.x -= shiftScreenX;
        pos.y -= shiftScreenY;
      }
      const orbitShift = orbitShifts?.get(contact.entityId ?? contact.glyph);
      if (orbitShift) {
        pos.x += orbitShift.dx * scale;
        pos.y += orbitShift.dy * scale;
      }
      const d = Math.hypot(pos.x - x, pos.y - y);
      const radius = Math.max(14, contactMarkerHitRadius(contact, markerZoom));
      if (d <= radius) {
        const observerPlanet = Boolean(
          snap.observer.planetStatus
          && snap.observer.planetStatus !== 'space'
          && snap.observer.planetId
          && contact.entityId === snap.observer.planetId,
        );
        candidates.push({
          isContact: true,
          dist: d,
          priority: observerPlanet ? 2 : 1,
          target: {
            kind: 'contact', entityId: contact.entityId, glyph: contact.glyph,
            bearingDeg: contact.bearingDeg, distance: contact.distance, label: contact.kind,
            source: contact.source,
            name: contact.name ?? null,
            primaryColor: contact.primaryColor ?? null,
            accentColor: contact.accentColor ?? null,
            hasRings: contact.hasRings ?? false,
            inTransit: contact.inTransit ?? false,
            courseMode: contact.courseMode ?? null,
            headingDeg: contact.headingDeg ?? null,
            targetGlyph: contact.targetGlyph ?? null,
            speed: contact.speed ?? null,
            orbit: contact.orbit ?? null,
          },
        });
      }
    }
    if (candidates.length === 0) return null;
    // Строго ближайший к курсору; при равной дистанции планета под кораблём важнее,
    // затем контакт (контейнер/модуль) важнее эха.
    candidates.sort((a, b) => {
      if (a.dist !== b.dist) return a.dist - b.dist;
      if (a.priority !== b.priority) return b.priority - a.priority;
      if (a.isContact !== b.isContact) return a.isContact ? -1 : 1;
      return 0;
    });
    return candidates[0].target;
  };

  const updatePointer = (point: { x: number; y: number }) => {
    const { cx, cy, width, height } = viewportRef.current;
    pointerRef.current = {
      nx: Math.max(-1, Math.min(1, (point.x - cx) / Math.max(1, width / 2))),
      ny: Math.max(-1, Math.min(1, (point.y - cy) / Math.max(1, height / 2))),
    };
  };

  const onPointerDown = (event: React.PointerEvent<HTMLDivElement>) => {
    const targetEl = event.target as Element | null;
    if (
      targetEl
      && typeof targetEl.closest === 'function'
      && targetEl.closest('button, a, input, select, textarea, .radar-target-card, .radar-observer, .substance-tooltip, .glyph-menu, .floating-window:not([data-window-id="map"])')
    ) {
      return;
    }
    if (event.button === 2) {
      event.preventDefault();
      event.stopPropagation();
      event.currentTarget.setPointerCapture(event.pointerId);
      panDragRef.current = {
        startX: event.clientX,
        startY: event.clientY,
        startPan: { x: panRef.current.x, y: panRef.current.y },
      };
      setPanning(true);
      return;
    }
    if (event.button !== 0) return;
    const point = localPoint(event);
    updatePointer(point);
    const { cx, cy } = viewportRef.current;
    if (event.shiftKey) {
      // Shift приоритетнее hit-test контактов и прицела сканера: всегда точка курса.
      if (busy) return;
      const snap = snapshotRef.current;
      if (!snap) return;
      if (snap.observer.inTransit) {
        showHint('Корабль в пути — смена курса недоступна');
        return;
      }
      if (hoverRef.current) {
        hoverRef.current = null;
        setHover(null);
      }
      event.currentTarget.setPointerCapture(event.pointerId);
      pointerActiveRef.current = true;
      const next = buildPointDrag(point, point);
      dragRef.current = next;
      setDrag(next);
      return;
    }
    const hit = hitTest(point.x, point.y);
    if (hit) { setTarget(hit); return; }
    if (busy) return;
    const bearing = bearingFromCenter(point.x - cx, point.y - cy);
    if (!scannerOpen) return;
    event.currentTarget.setPointerCapture(event.pointerId);
    pointerActiveRef.current = true;
    aimRef.current = bearing;
    onAim?.(bearing);
    dragRef.current = {
      mode: 'sector', startX: point.x, startY: point.y, x: point.x, y: point.y,
      bearingDeg: bearing, bearingMillideg: bearing * 1000, distance: 0,
    };
  };

  const onPointerMove = (event: React.PointerEvent<HTMLDivElement>) => {
    const targetEl = event.target as Element | null;
    if (
      targetEl
      && typeof targetEl.closest === 'function'
      && targetEl.closest('button, a, input, select, textarea, .radar-target-card, .radar-observer, .substance-tooltip, .glyph-menu, .floating-window:not([data-window-id="map"])')
    ) {
      return;
    }
    const panDrag = panDragRef.current;
    if (panDrag) {
      onPan(panByDrag(panDrag.startPan, event.clientX - panDrag.startX, event.clientY - panDrag.startY));
      return;
    }
    const point = localPoint(event);
    updatePointer(point);
    const { cx, cy } = viewportRef.current;
    const current = dragRef.current;
    if (current && pointerActiveRef.current) {
      const bearing = bearingFromCenter(point.x - cx, point.y - cy);
      if (current.mode === 'sector') {
        aimRef.current = bearing;
        onAim?.(bearing);
        dragRef.current = { ...current, x: point.x, y: point.y, bearingDeg: bearing, bearingMillideg: bearing * 1000 };
      } else {
        const next = buildPointDrag(point, { x: current.startX, y: current.startY });
        dragRef.current = next;
        setDrag(next);
      }
      return;
    }
    if (event.shiftKey) {
      // Живой предпросмотр точки назначения при наведении с Shift (без клика).
      if (busy) return;
      const snap = snapshotRef.current;
      if (!snap) return;
      if (snap.observer.inTransit) {
        if (shiftHint == null) showHint('Корабль в пути — смена курса недоступна');
        if (dragRef.current?.mode === 'point') {
          dragRef.current = null;
          setDrag(null);
        }
        return;
      }
      if (hoverRef.current) {
        hoverRef.current = null;
        setHover(null);
      }
      const next = buildPointDrag(point, point);
      dragRef.current = next;
      setDrag(next);
      return;
    }
    if (dragRef.current?.mode === 'point') {
      dragRef.current = null;
      setDrag(null);
    }
    if (current) return;
    const hit = hitTest(point.x, point.y);
    if (hit) {
      const previous = hoverRef.current;
      if (!previous || previous.target.glyph !== hit.glyph || Math.hypot(previous.x - point.x, previous.y - point.y) > 8) {
        const next: RadarHoverState = { target: hit, x: point.x, y: point.y };
        hoverRef.current = next;
        setHover(next);
      }
    } else if (hoverRef.current) {
      hoverRef.current = null;
      setHover(null);
    }
  };

  const onPointerUp = (event: React.PointerEvent<HTMLDivElement>) => {
    if (panDragRef.current) {
      panDragRef.current = null;
      setPanning(false);
      try { event.currentTarget.releasePointerCapture(event.pointerId); } catch { /* ignore */ }
      return;
    }
    const current = dragRef.current;
    const wasActive = pointerActiveRef.current;
    pointerActiveRef.current = false;
    dragRef.current = null;
    setDrag(null);
    if (!current || current.mode === 'sector' && !wasActive) return;
    try {
      event.currentTarget.releasePointerCapture(event.pointerId);
    } catch {
      // ignore
    }
    const point = localPoint(event);
    updatePointer(point);
    const { cx, cy, scale } = viewportRef.current;
    if (current.mode === 'sector') {
      // Только фиксируем направление луча; импульс запускается кнопкой «СКАНИРОВАТЬ».
      const bearing = bearingFromCenter(point.x - cx, point.y - cy);
      aimRef.current = bearing;
      onAim?.(bearing);
      return;
    }
    if (!wasActive) return;
    const snap = snapshotRef.current;
    if (!snap) return;
    if (snap.observer.inTransit) {
      showHint('Корабль в пути — смена курса недоступна');
      return;
    }
    if (busy) return;
    const dx = point.x - cx;
    const dy = point.y - cy;
    const distance = Math.max(
      1,
      Math.min(MAX_POINT_COURSE_DISTANCE, Math.round(pointerToWorldDistance(dx, dy, scale))),
    );
    onPointCourse(bearingMillidegFromCenter(dx, dy), distance);
  };

  const onPointerCancel = (event: React.PointerEvent<HTMLDivElement>) => {
    panDragRef.current = null;
    setPanning(false);
    pointerActiveRef.current = false;
    dragRef.current = null;
    setDrag(null);
    try {
      event.currentTarget.releasePointerCapture(event.pointerId);
    } catch {
      // ignore
    }
  };

  const onPointerLeave = () => {
    pointerRef.current = { nx: 0, ny: 0 };
    if (!pointerActiveRef.current && dragRef.current?.mode === 'point') {
      dragRef.current = null;
      setDrag(null);
    }
    if (hoverRef.current) {
      hoverRef.current = null;
      setHover(null);
    }
  };

  return {
    onPointerDown, onPointerMove, onPointerUp, onPointerCancel, onPointerLeave, panning,
    shiftHint,
  };
}
