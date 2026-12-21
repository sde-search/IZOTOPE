import { useRef, type ReactNode } from 'react';
import { clampWindowBox, type ModuleId, type Viewport, type WindowState } from '../windows/WindowManager';

interface Props {
  id: ModuleId;
  title: string;
  win: WindowState;
  viewport: Viewport;
  onFocus: () => void;
  onClose: () => void;
  onMove: (x: number, y: number) => void;
  onResize: (width: number, height: number) => void;
  onScale: (factor: number) => void;
  children: ReactNode;
}

const SCALE_UP = 1.15;
const SCALE_DOWN = 1 / 1.15;

/** Перетаскиваемое независимое мини-окно поверх полноэкранного космоса. */
export function FloatingWindow({
  id, title, win, viewport, onFocus, onClose, onMove, onResize, onScale, children,
}: Props) {
  const dragRef = useRef<{ dx: number; dy: number } | null>(null);
  const resizeRef = useRef<{ startX: number; startY: number; width: number; height: number } | null>(null);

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
            title={`Уменьшить окно ${title} на 15%`}
            aria-label={`Уменьшить окно ${title}`}
            onClick={(event) => { event.stopPropagation(); onScale(SCALE_DOWN); }}
          >−</button>
          <button
            className="icon-btn window-action-btn"
            title={`Увеличить окно ${title} на 15%`}
            aria-label={`Увеличить окно ${title}`}
            onClick={(event) => { event.stopPropagation(); onScale(SCALE_UP); }}
          >+</button>
          <button
            className="icon-btn floating-window-close window-action-btn"
            title={`Закрыть окно ${title}`}
            aria-label={`Закрыть окно ${title}`}
            onClick={(event) => { event.stopPropagation(); onClose(); }}
          >×</button>
        </div>
      </header>
      <div className="floating-window-body">{children}</div>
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
