import { useEffect, useState } from 'react';
import type { PolarObserver } from '../api/types';
import { useAppStore } from '../store';
import { formatUInt128 } from '../realtime/bigint';
import { formatEta, observerSpeedView } from '../radar/shipStatusMath';
import { GlyphTag } from './GlyphTag';

interface Props {
  observer: PolarObserver | null;
  clockTurn: number | null;
  inTransit: boolean;
  etaSeconds: bigint | null;
  busy: boolean;
}

export function ShipNavSection({ observer, clockTurn, inTransit, etaSeconds, busy }: Props) {
  const glyphDraft = useAppStore((s) => s.glyphDraft);
  const setGlyphDraft = useAppStore((s) => s.setGlyphDraft);
  const setHighlightGlyph = useAppStore((s) => s.setHighlightGlyph);
  const setCourse = useAppStore((s) => s.setCourse);
  const entityId = useAppStore((s) => s.selectedEntityId);
  const [courseDraft, setCourseDraft] = useState(() => glyphDraft);

  useEffect(() => {
    setCourseDraft(glyphDraft);
  }, [glyphDraft]);

  const submitCourse = () => {
    const glyph = courseDraft.trim();
    if (!glyph || !entityId) return;
    void setCourse(glyph, entityId);
  };

  const resetCourseDraft = () => {
    setCourseDraft('');
    setGlyphDraft('');
    setHighlightGlyph(null);
  };

  const speed = observerSpeedView(observer);
  const targetLabel = observer?.inTransit
    ? observer.courseMode === 'heading'
      ? `Азимут ${observer.headingDeg ?? 0}°`
      : observer.targetGlyph
        ? <>Глиф <GlyphTag glyph={observer.targetGlyph} /></>
        : '—'
    : '—';

  return (
    <div className="ship-section ship-nav-section">
      <div className="ship-section-head">
        НАВИГАЦИЯ
        {clockTurn != null && <span className="ship-section-turn">ход #{clockTurn}</span>}
      </div>
      <div className="ship-kv">
        <span>Сектор</span>
        <b className="glyph">
          {observer?.currentGlyph ? <GlyphTag glyph={observer.currentGlyph} /> : '—'}
        </b>
      </div>
      <div className="ship-kv"><span>Цель / курс</span><b>{targetLabel}</b></div>
      <div className="ship-kv">
        <span>Скорость</span>
        <b>{speed.current} / {speed.max} {observer?.speedUnit ?? 'ед./ч'}</b>
      </div>
      <div className="ship-kv">
        <span>Остаток пути</span>
        <b>{formatUInt128(observer?.remainingDistance ?? '0')}</b>
      </div>
      <div className={`ship-eta ${inTransit ? 'amber' : ''}`}>
        <span>ETA</span>
        <b>{inTransit || (observer?.remainingDistance && observer.remainingDistance !== '0') ? formatEta(etaSeconds) : formatEta(0n)}</b>
      </div>
      <div className="ship-course-row">
        <input
          className="text-input mono small"
          placeholder="Глиф курса ⟨…⟩"
          value={courseDraft}
          onChange={(event) => setCourseDraft(event.target.value)}
          onKeyDown={(event) => { if (event.key === 'Enter') submitCourse(); }}
        />
        <button className="btn small" disabled={busy || !entityId || !courseDraft.trim()} onClick={submitCourse}>КУРС</button>
        <button className="btn small ghost" onClick={resetCourseDraft}>СБРОС</button>
      </div>
    </div>
  );
}
