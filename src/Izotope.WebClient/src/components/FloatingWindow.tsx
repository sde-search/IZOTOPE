import { useEffect, useRef, type ReactNode } from 'react';
import { entityIconUrl } from '../api/icons';
import {
  MAX_WINDOW_SCALE,
  MIN_WINDOW_SCALE,
  WINDOW_SCALE_STEP,
  type ModuleId,
  type Viewport,
  type WindowState,
} from '../windows/WindowManager';

export interface WindowZoomOverride {
  value: number;
  min: number;
  max: number;
  onStep: (direction: 1 | -1) => void;
  onReset: () => void;
  format: (value: number) => string;
}

export interface EntityBadge {
  entityId: string;
  name: string;
  tag?: string;
}

interface Props {
  id: ModuleId;
  title: string;
  win: WindowState;
  viewport: Viewport;
  onFocus: () => void;
  onClose: () => void;
  onMove: (x: number, y: number, snap?: boolean) => void;
  onResize: (width: number, height: number, snap?: boolean) => void;
  onStepScale: (delta: number) => void;
  onResetScale: () => void;
  attrs?: Record<string, string>;
  disableContentZoom?: boolean;
  zoomOverride?: WindowZoomOverride;
  entityBadge?: EntityBadge;
  focused?: boolean;
  children: ReactNode;
}

/** Перетаскиваемое независимое мини-окно поверх рабочего стола с сеткой. */
export function FloatingWindow({
  id, title, win, viewport, onFocus, onClose, onMove, onResize,
  onStepScale, onResetScale, attrs, disableContentZoom = false, zoomOverride, entityBadge, focused = false, children,
}: Props) {
  const sectionRef = useRef<HTMLElement | null>(null);
  const dragRef = useRef<{ dx: number; dy: number } | null>(null);
  const resizeRef = useRef<{ startX: number; startY: number; width: number; height: number } | null>(null);
  const scale = Number.isFinite(win.scale) ? win.scale : 1;
  const zoomValue = zoomOverride ? zoomOverride.value : scale;
  const atMin = zoomOverride ? zoomValue <= zoomOverride.min + 1e-9 : scale <= MIN_WINDOW_SCALE + 1e-9;
  const atMax = zoomOverride ? zoomValue >= zoomOverride.max - 1e-9 : scale >= MAX_WINDOW_SCALE - 1e-9;
  const showScale = zoomOverride
    ? Math.abs(zoomValue - 1) > 1e-9
    : Math.abs(scale - 1) > 1e-9;
  const scaleLabel = zoomOverride ? zoomOverride.format(zoomValue) : `${Math.round(scale * 100)}%`;
  const stepScale = (direction: 1 | -1) => {
    if (zoomOverride) zoomOverride.onStep(direction);
    else onStepScale(direction * WINDOW_SCALE_STEP);
  };
  const resetScale = () => {
    if (zoomOverride) zoomOverride.onReset();
    else onResetScale();
  };

  const setDragging = (active: boolean) => {
    const bridge = sectionRef.current?.closest('.bridge-app');
    if (bridge) bridge.setAttribute('data-window-dragging', active ? 'true' : 'false');
  };

  const endDrag = () => {
    dragRef.current = null;
    setDragging(false);
  };

  const endResize = () => {
    resizeRef.current = null;
    setDragging(false);
  };

  useEffect(() => () => setDragging(false), []);

  return (
    <section
      ref={sectionRef}
      className="floating-window"
      data-window-id={id}
      data-focused={focused ? 'true' : 'false'}
      {...attrs}
      style={{
        left: win.x,
        top: win.y,
        width: win.width,
        height: win.height,
        zIndex: win.zIndex,
      }}
      onPointerDown={() => onFocus()}
      onClick={(event) => event.stopPropagation()}
      onWheel={(event) => event.stopPropagation()}
    >
      <header
        className="floating-window-head"
        onPointerDown={(event) => {
          if (event.button !== 0) return;
          if ((event.target as HTMLElement).closest('button, input, select, textarea, a')) return;
          event.preventDefault();
          event.stopPropagation();
          dragRef.current = { dx: event.clientX - win.x, dy: event.clientY - win.y };
          setDragging(true);
          event.currentTarget.setPointerCapture(event.pointerId);
          onFocus();
        }}
        onPointerMove={(event) => {
          const drag = dragRef.current;
          if (!drag) return;
          onMove(event.clientX - drag.dx, event.clientY - drag.dy, !event.altKey);
        }}
        onPointerUp={(event) => {
          endDrag();
          try { event.currentTarget.releasePointerCapture(event.pointerId); } catch { /* ignore */ }
        }}
        onPointerCancel={(event) => {
          endDrag();
          try { event.currentTarget.releasePointerCapture(event.pointerId); } catch { /* ignore */ }
        }}
      >
        <span className="floating-window-title">{title}</span>
        {entityBadge && (
          <>
            <span className="floating-window-entity-sep" aria-hidden="true">·</span>
            <span
              className="floating-window-entity"
              title={entityBadge.tag ? `${entityBadge.name} · ${entityBadge.tag}` : entityBadge.name}
            >
              <img
                className="floating-window-entity-icon pixelated"
                src={entityIconUrl(entityBadge.entityId)}
                width={18}
                height={18}
                alt=""
              />
              <span className="floating-window-entity-name">{entityBadge.name}</span>
              {entityBadge.tag && <span className="floating-window-entity-tag">{entityBadge.tag}</span>}
            </span>
          </>
        )}
        <div className="floating-window-actions">
          <button
            className="icon-btn window-action-btn"
            title={atMin
              ? (zoomOverride ? 'Минимальный зум камеры' : `Минимальный масштаб содержимого (${Math.round(MIN_WINDOW_SCALE * 100)}%)`)
              : (zoomOverride ? `Уменьшить масштаб камеры окна ${title}` : `Уменьшить содержимое окна ${title} на 10%`)}
            aria-label={zoomOverride ? `Уменьшить масштаб камеры окна ${title}` : `Уменьшить содержимое окна ${title}`}
            disabled={atMin}
            onClick={(event) => { event.stopPropagation(); stepScale(-1); }}
          >−</button>
          <button
            className="icon-btn window-action-btn"
            title={atMax
              ? (zoomOverride ? 'Максимальный зум камеры' : `Максимальный масштаб содержимого (${Math.round(MAX_WINDOW_SCALE * 100)}%)`)
              : (zoomOverride ? `Увеличить масштаб камеры окна ${title}` : `Увеличить содержимое окна ${title} на 10%`)}
            aria-label={zoomOverride ? `Увеличить масштаб камеры окна ${title}` : `Увеличить содержимое окна ${title}`}
            disabled={atMax}
            onClick={(event) => { event.stopPropagation(); stepScale(1); }}
          >+</button>
          {showScale && (
            <button
              className="icon-btn window-scale-indicator"
              title={zoomOverride ? `Сбросить зум камеры окна ${title} до ×1` : `Сбросить масштаб содержимого окна ${title} до 100%`}
              aria-label={zoomOverride ? `Сбросить зум камеры окна ${title}` : `Сбросить масштаб содержимого окна ${title} до 100%`}
              onClick={(event) => { event.stopPropagation(); resetScale(); }}
            >{scaleLabel}</button>
          )}
          <button
            className="icon-btn floating-window-close window-action-btn"
            title={`Закрыть окно ${title}`}
            aria-label={`Закрыть окно ${title}`}
            onClick={(event) => { event.stopPropagation(); onClose(); }}
          >×</button>
        </div>
      </header>
      <div className="floating-window-body">
        <div
          className="window-scale-root"
          style={disableContentZoom ? undefined : { zoom: scale }}
          data-scale={disableContentZoom ? 1 : scale}
        >
          {children}
        </div>
      </div>
      <div
        className="floating-window-resize"
        title="Потяните, чтобы изменить размер окна"
        aria-hidden="true"
        onPointerDown={(event) => {
          if (event.button !== 0) return;
          event.preventDefault();
          event.stopPropagation();
          resizeRef.current = {
            startX: event.clientX,
            startY: event.clientY,
            width: win.width,
            height: win.height,
          };
          setDragging(true);
          event.currentTarget.setPointerCapture(event.pointerId);
          onFocus();
        }}
        onPointerMove={(event) => {
          const resize = resizeRef.current;
          if (!resize) return;
          onResize(
            resize.width + (event.clientX - resize.startX),
            resize.height + (event.clientY - resize.startY),
            !event.altKey,
          );
        }}
        onPointerUp={(event) => {
          endResize();
          try { event.currentTarget.releasePointerCapture(event.pointerId); } catch { /* ignore */ }
        }}
        onPointerCancel={(event) => {
          endResize();
          try { event.currentTarget.releasePointerCapture(event.pointerId); } catch { /* ignore */ }
        }}
      />
    </section>
  );
}
