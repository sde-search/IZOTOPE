import { useEffect, useMemo, useRef, useState, type ReactNode } from 'react';
import { createPortal } from 'react-dom';
import { shortGlyph } from '../utils/glyphFormat';
import { copyTextToClipboard } from '../utils/clipboard';

interface Props {
  glyph: string;
  className?: string;
  onSetCourse?: (fullGlyph: string) => void;
  onInsertDraft?: (fullGlyph: string) => void;
}

function clampMenu(rect: DOMRect): { left: number; top: number } {
  const width = 360;
  const height = 230;
  const vw = typeof window !== 'undefined' ? window.innerWidth : 1440;
  const vh = typeof window !== 'undefined' ? window.innerHeight : 900;
  const left = Math.min(Math.max(8, rect.left), Math.max(8, vw - width - 8));
  const top = Math.min(Math.max(8, rect.bottom + 6), Math.max(8, vh - height - 8));
  return { left, top };
}

/** Короткий алиас полного глифа; ЛКМ открывает меню с копированием полного глифа. */
export function GlyphTag({ glyph, className = '', onSetCourse, onInsertDraft }: Props) {
  const triggerRef = useRef<HTMLSpanElement | null>(null);
  const [open, setOpen] = useState(false);
  const [position, setPosition] = useState({ left: 8, top: 8 });
  const [copied, setCopied] = useState<'idle' | 'ok' | 'fail'>('idle');
  const alias = useMemo(() => shortGlyph(glyph), [glyph]);

  useEffect(() => {
    if (!open) return;
    const close = (event?: Event) => {
      if (event && triggerRef.current?.contains(event.target as Node)) return;
      setOpen(false);
    };
    const closeOnEscape = (event: KeyboardEvent) => {
      if (event.key === 'Escape') setOpen(false);
    };
    document.addEventListener('pointerdown', close);
    document.addEventListener('keydown', closeOnEscape);
    window.addEventListener('scroll', close, true);
    window.addEventListener('resize', close);
    return () => {
      document.removeEventListener('pointerdown', close);
      document.removeEventListener('keydown', closeOnEscape);
      window.removeEventListener('scroll', close, true);
      window.removeEventListener('resize', close);
    };
  }, [open]);

  useEffect(() => {
    if (copied === 'idle') return;
    const timer = window.setTimeout(() => setCopied('idle'), 1500);
    return () => window.clearTimeout(timer);
  }, [copied]);

  const openMenu = () => {
    const rect = triggerRef.current?.getBoundingClientRect();
    if (rect) setPosition(clampMenu(rect));
    setCopied('idle');
    setOpen((value) => !value);
  };

  const copy = async () => {
    const ok = await copyTextToClipboard(glyph);
    setCopied(ok ? 'ok' : 'fail');
  };

  const menu: ReactNode = open && typeof document !== 'undefined' ? createPortal(
    <div
      className="glyph-menu"
      role="menu"
      style={{ left: position.left, top: position.top }}
      onPointerDown={(event) => event.stopPropagation()}
      onPointerMove={(event) => event.stopPropagation()}
      onPointerUp={(event) => event.stopPropagation()}
      onWheel={(event) => event.stopPropagation()}
      onClick={(event) => event.stopPropagation()}
    >
      <div className="glyph-menu-full mono">{glyph}</div>
      <button type="button" className="btn primary small glyph-menu-copy" onClick={() => void copy()}>
        {copied === 'ok' ? 'СКОПИРОВАНО ✓' : copied === 'fail' ? 'НЕ СКОПИРОВАНО' : 'КОПИРОВАТЬ'}
      </button>
      {(onInsertDraft || onSetCourse) && (
        <div className="glyph-menu-actions">
          {onInsertDraft && (
            <button
              type="button"
              className="btn small"
              onClick={() => { onInsertDraft(glyph); setOpen(false); }}
            >В КУРС</button>
          )}
          {onSetCourse && (
            <button
              type="button"
              className="btn small"
              onClick={() => { onSetCourse(glyph); setOpen(false); }}
            >ПРОЛОЖИТЬ КУРС</button>
          )}
        </div>
      )}
    </div>,
    document.body,
  ) : null;

  return (
    <>
      <span
        ref={triggerRef}
        role="button"
        tabIndex={0}
        className={`glyph-tag ${className}`.trim()}
        title={glyph}
        onPointerDown={(event) => event.stopPropagation()}
        onPointerMove={(event) => event.stopPropagation()}
        onPointerUp={(event) => event.stopPropagation()}
        onWheel={(event) => event.stopPropagation()}
        onClick={(event) => { event.stopPropagation(); openMenu(); }}
        onKeyDown={(event) => {
          if (event.key === 'Enter' || event.key === ' ') {
            event.preventDefault();
            event.stopPropagation();
            openMenu();
          }
        }}
      >
        {alias}
      </span>
      {menu}
    </>
  );
}
