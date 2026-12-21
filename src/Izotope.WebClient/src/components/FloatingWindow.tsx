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
  children: ReactNode;
}

/** Перетаскиваемое независимое мини-окно поверх полноэкранного космоса. */
export function FloatingWindow({
  id, title, win, viewport, onFocus, onClose, onMove, children,
}: Props) {
  const dragRef = useRef<{ dx: number; dy: number } | null>(null);

  const endDrag = () => {
    dragRef.current = null;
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
          }, viewport);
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
        <button
          className="icon-btn floating-window-close"
          title={`Закрыть окно ${title}`}
          onClick={(event) => { event.stopPropagation(); onClose(); }}
        >×</button>
      </header>
      <div className="floating-window-body">{children}</div>
    </section>
  );
}
