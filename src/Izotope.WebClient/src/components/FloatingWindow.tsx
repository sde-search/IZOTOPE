import { useRef, type ReactNode } from 'react';
import {
  MAX_WINDOW_SCALE,
  MIN_WINDOW_SCALE,
  WINDOW_SCALE_STEP,
  clampWindowBox,
  type ModuleId,
  type Viewport,
  type WindowState,
} from '../windows/WindowManager';

interface Props {
  id: ModuleId;
  title: string;
  win: WindowState;
  viewport: Viewport;
  onFocus: () => void;
  onClose: () => void;
  onMove: (x: number, y: number) => void;
  onResize: (width: number, height: number) => void;
  onStepScale: (delta: number) => void;
  onResetScale: () => void;
  children: ReactNode;
}

/** Перетаскиваемое независимое мини-окно поверх полноэкранного космоса. */
export function FloatingWindow({
  id, title, win, viewport, onFocus, onClose, onMove, onResize, onStepScale, onResetScale, children,
}: Props) {
  const dragRef = useRef<{ dx: number; dy: number } | null>(null);
  const resizeRef = useRef<{ startX: number; startY: number; width: number; height: number } | null>(null);
  const scale = Number.isFinite(win.scale) ? win.scale : 1;
  const atMin = scale <= MIN_WINDOW_SCALE + 1e-9;
  const atMax = scale >= MAX_WINDOW_SCALE - 1e-9;
  const showScale = Math.abs(scale - 1) > 1e-9;

  const endDrag = () => {
    dragRef.current = null;
  };

  const endResize = () => {
    resizeRef.current = null;
  };

  return (
    <section
      className="floating-window"
      data-window-id={id}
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
          event.currentTarget.setPointerCapture(event.pointerId);
          onFocus();
        }}
        onPointerMove={(event) => {
          const drag = dragRef.current;
          if (!drag) return;
          const next = clampWindowBox({
            ...win,
            x: event.clientX - drag.dx,
            y: event.clientY - drag.dy,
          }, viewport, id);
          onMove(next.x, next.y);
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
        <div className="floating-window-actions">
          <button
            className="icon-btn window-action-btn"
            title={atMin ? `Минимальный масштаб содержимого (${Math.round(MIN_WINDOW_SCALE * 100)}%)` : `Уменьшить содержимое окна ${title} на 10%`}
            aria-label={`Уменьшить содержимое окна ${title}`}
            disabled={atMin}
            onClick={(event) => { event.stopPropagation(); onStepScale(-WINDOW_SCALE_STEP); }}
          >−</button>
          <button
            className="icon-btn window-action-btn"
            title={atMax ? `Максимальный масштаб содержимого (${Math.round(MAX_WINDOW_SCALE * 100)}%)` : `Увеличить содержимое окна ${title} на 10%`}
            aria-label={`Увеличить содержимое окна ${title}`}
            disabled={atMax}
            onClick={(event) => { event.stopPropagation(); onStepScale(WINDOW_SCALE_STEP); }}
          >+</button>
          {showScale && (
            <button
              className="icon-btn window-scale-indicator"
              title={`Сбросить масштаб содержимого окна ${title} до 100%`}
              aria-label={`Сбросить масштаб содержимого окна ${title} до 100%`}
              onClick={(event) => { event.stopPropagation(); onResetScale(); }}
            >{Math.round(scale * 100)}%</button>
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
        <div className="window-scale-root" style={{ zoom: scale }} data-scale={scale}>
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
          event.currentTarget.setPointerCapture(event.pointerId);
          onFocus();
        }}
        onPointerMove={(event) => {
          const resize = resizeRef.current;
          if (!resize) return;
          onResize(
            resize.width + (event.clientX - resize.startX),
            resize.height + (event.clientY - resize.startY),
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
