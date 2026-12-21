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
  const [headingDraft, setHeadingDraft] = useState('');
  const [hoursDraft, setHoursDraft] = useState('');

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

  const headingValue = headingDraft.trim() === '' ? NaN : Number(headingDraft);
  const hoursValue = hoursDraft.trim() === '' ? NaN : Number(hoursDraft);
  const headingValid = Number.isInteger(headingValue) && headingValue >= 0 && headingValue <= 359;
  const hoursValid = Number.isInteger(hoursValue) && hoursValue >= 1 && hoursValue <= 720;
  const headingDisabled = busy || !entityId || !headingValid || !hoursValid;

  const submitHeading = () => {
    if (headingDisabled || !entityId || !headingValid || !hoursValid) return;
    void useAppStore.getState().setHeading(headingValue, hoursValue, entityId);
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
      <div className="ship-heading-row">
        <input
          type="number"
          className="text-input mono small"
          aria-label="Азимут курса"
          placeholder="0–359°"
          min={0}
          max={359}
          step={1}
          value={headingDraft}
          onChange={(event) => setHeadingDraft(event.target.value)}
          onKeyDown={(event) => { if (event.key === 'Enter') submitHeading(); }}
        />
        <input
          type="number"
          className="text-input mono small"
          aria-label="Часы курса"
          placeholder="1–720 ч"
          min={1}
          max={720}
          step={1}
          value={hoursDraft}
          onChange={(event) => setHoursDraft(event.target.value)}
          onKeyDown={(event) => { if (event.key === 'Enter') submitHeading(); }}
        />
        <button
          className="btn small"
          disabled={headingDisabled}
          title="Курс по азимуту 0–359° на заданное число часов"
          onClick={submitHeading}
        >КУРС ПО АЗИМУТУ</button>
      </div>
    </div>
  );
}
