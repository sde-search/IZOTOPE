import { useEffect, useMemo, useRef, useState, type ReactNode } from 'react';
import { createPortal } from 'react-dom';
import { useAppStore } from '../store';
import { substanceIconUrl } from '../api/icons';

interface Props {
  ledgerId: number | string;
  fallbackName?: string;
  showId?: boolean;
  className?: string;
}

function tierNumber(rowTier: string | undefined, ledgerId: string): number {
  const parsed = /tier(\d)/.exec(rowTier ?? '');
  if (parsed) return Number(parsed[1]);
  const id = Number(ledgerId);
  if (id >= 1 && id <= 8) return 0;
  if (id >= 101 && id <= 112) return 1;
  if (id >= 201 && id <= 216) return 2;
  if (id >= 301 && id <= 322) return 3;
  return -1;
}

function clampPosition(rect: DOMRect): { left: number; top: number } {
  const width = 380;
  const height = 360;
  const vw = typeof window !== 'undefined' ? window.innerWidth : 1440;
  const vh = typeof window !== 'undefined' ? window.innerHeight : 900;
  const left = Math.min(Math.max(8, rect.left), Math.max(8, vw - width - 8));
  const top = Math.min(Math.max(8, rect.bottom + 6), Math.max(8, vh - height - 8));
  return { left, top };
}

/** Единое имя вещества с портальным тултипом состава/рецепта по наведению или фокусу. */
export function SubstanceName({ ledgerId, fallbackName, showId = false, className = '' }: Props) {
  const id = String(ledgerId);
  const row = useAppStore((s) => s.substancesById[id]);
  const loadSubstances = useAppStore((s) => s.loadSubstances);
  const triggerRef = useRef<HTMLSpanElement | null>(null);
  const closeTimerRef = useRef<number | null>(null);
  const [open, setOpen] = useState(false);
  const [position, setPosition] = useState({ left: 8, top: 8 });

  useEffect(() => {
    if (!row) void loadSubstances();
  }, [row, loadSubstances]);

  useEffect(() => () => {
    if (closeTimerRef.current != null) window.clearTimeout(closeTimerRef.current);
  }, []);

  const name = row?.name ?? fallbackName ?? `#${id}`;
  const tier = tierNumber(row?.tier, id);
  const isSlag = row?.isSlag ?? id === '216';
  const recipe = row?.recipe ?? null;
  const traits = row?.traits ?? null;
  const traitLine = traits
    ? Object.entries(traits).filter(([, value]) => value !== 0).map(([key, value]) => `${key} ${value}`).join(' · ')
    : '';

  const openTooltip = () => {
    if (closeTimerRef.current != null) window.clearTimeout(closeTimerRef.current);
    const rect = triggerRef.current?.getBoundingClientRect();
    if (rect) setPosition(clampPosition(rect));
    setOpen(true);
  };
  const scheduleClose = () => {
    if (closeTimerRef.current != null) window.clearTimeout(closeTimerRef.current);
    closeTimerRef.current = window.setTimeout(() => setOpen(false), 120);
  };

  const content = (
    <div
      className="substance-tooltip"
      role="tooltip"
      style={{ left: position.left, top: position.top }}
      onMouseEnter={() => { if (closeTimerRef.current != null) window.clearTimeout(closeTimerRef.current); }}
      onMouseLeave={scheduleClose}
      onPointerDown={(event) => event.stopPropagation()}
      onPointerMove={(event) => event.stopPropagation()}
      onPointerUp={(event) => event.stopPropagation()}
      onClick={(event) => event.stopPropagation()}
      onWheel={(event) => event.stopPropagation()}
    >
      <div className="substance-tooltip-head">
        <img className="inline-icon pixelated" src={substanceIconUrl(Number(id) || id)} width={22} height={22} alt="" />
        <div>
          <b>{name}</b>
          <span className="mono">ID {id} · T{Math.max(0, tier)}</span>
        </div>
      </div>
      {isSlag && (
        <div className="substance-tooltip-slag">ШЛАК · не кормит свойства, не тратится</div>
      )}
      {!recipe ? (
        <div className="substance-tooltip-note">Базовый элемент (T0)</div>
      ) : (
        <>
          <section className="substance-tooltip-section">
            <div className="substance-tooltip-title">РЕЦЕПТ (ВЫХОД ×{recipe.outputAmount})</div>
            {recipe.inputs.map((input) => (
              <div className="substance-tooltip-row" key={`${input.ledgerId}-${input.amount}`}>
                <img className="inline-icon pixelated" src={substanceIconUrl(Number(input.ledgerId) || input.ledgerId)} width={16} height={16} alt="" />
                <span>{input.name}</span>
                <b className="mono">×{input.amount}</b>
              </div>
            ))}
          </section>
          <section className="substance-tooltip-section">
            <div className="substance-tooltip-title">БАЗОВЫЕ ПРЕКУРСОРЫ T0 (НА ПАРТИЮ {recipe.batch})</div>
            {recipe.precursors.map((precursor) => (
              <div className="substance-tooltip-row" key={`${precursor.ledgerId}-${precursor.amount}`}>
                <img className="inline-icon pixelated" src={substanceIconUrl(Number(precursor.ledgerId) || precursor.ledgerId)} width={16} height={16} alt="" />
                <span>{precursor.name}</span>
                <b className="mono">×{precursor.amount}</b>
              </div>
            ))}
          </section>
        </>
      )}
      {traitLine && <div className="substance-tooltip-traits">{traitLine}</div>}
    </div>
  );

  return (
    <>
      <span
        ref={triggerRef}
        className={`substance-name ${className}`.trim()}
        tabIndex={0}
        onMouseEnter={openTooltip}
        onMouseLeave={scheduleClose}
        onFocus={openTooltip}
        onBlur={scheduleClose}
        onPointerDown={(event) => event.stopPropagation()}
        onPointerMove={(event) => event.stopPropagation()}
        onPointerUp={(event) => event.stopPropagation()}
        onClick={(event) => event.stopPropagation()}
        onWheel={(event) => event.stopPropagation()}
      >
        {name}
        {showId && <span className="ledger-id">{id}</span>}
      </span>
      {open && typeof document !== 'undefined' && createPortal(content, document.body)}
    </>
  );
}
