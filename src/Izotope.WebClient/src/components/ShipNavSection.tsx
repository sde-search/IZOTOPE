import { useEffect, useState } from 'react';
import type { PolarObserver } from '../api/types';
import { MAX_MOUNTED_MODULES } from '../api/types';
import { useAppStore } from '../store';
import { formatUInt128 } from '../realtime/bigint';
import { formatEta, observerSpeedView, planetPositionLabel } from '../radar/shipStatusMath';
import { GlyphTag } from './GlyphTag';
import { StopShipConfirm } from './StopShipConfirm';

interface Props {
  observer: PolarObserver | null;
  clockTurn: number | null;
  inTransit: boolean;
  etaSeconds: bigint | null;
  busy: boolean;
  aiRunning?: boolean;
  onStop?: () => Promise<unknown> | void;
  onPauseAi?: () => Promise<unknown> | void;
}

export function ShipNavSection({
  observer, clockTurn, inTransit, etaSeconds, busy,
  aiRunning = false, onStop, onPauseAi,
}: Props) {
  const glyphDraft = useAppStore((s) => s.glyphDraft);
  const setGlyphDraft = useAppStore((s) => s.setGlyphDraft);
  const setHighlightGlyph = useAppStore((s) => s.setHighlightGlyph);
  const setCourse = useAppStore((s) => s.setCourse);
  const entityId = useAppStore((s) => s.selectedEntityId);
  const fuel = useAppStore((s) => s.fuel);
  const stopCourse = useAppStore((s) => s.stopCourse);
  const land = useAppStore((s) => s.land);
  const takeoff = useAppStore((s) => s.takeoff);
  const objects = useAppStore((s) => s.objects);
  const mountModule = useAppStore((s) => s.mountModule);
  const unmountModule = useAppStore((s) => s.unmountModule);
  const pending = useAppStore((s) => s.pending);
  const [courseDraft, setCourseDraft] = useState(() => glyphDraft);
  const [headingDraft, setHeadingDraft] = useState('');
  const [hoursDraft, setHoursDraft] = useState('');
  const [stopConfirm, setStopConfirm] = useState(false);
  const [stopSubmitting, setStopSubmitting] = useState(false);

  useEffect(() => {
    setCourseDraft(glyphDraft);
  }, [glyphDraft]);

  useEffect(() => {
    if (!inTransit) setStopConfirm(false);
  }, [inTransit]);

  const confirmStop = async (pauseAi: boolean) => {
    if (stopSubmitting) return;
    setStopSubmitting(true);
    try {
      if (pauseAi && aiRunning && onPauseAi) await onPauseAi();
      if (onStop) await onStop();
      else if (entityId) await stopCourse(entityId);
    } catch {
      // ошибка команды уже записана в live-лог store
    } finally {
      setStopSubmitting(false);
      setStopConfirm(false);
    }
  };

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
  const activeObject = objects.find((item) => item.id === entityId) ?? null;
  const isModuleSelected = activeObject?.templateName === 'ShipModule';
  const isShipSelected = Boolean(activeObject && !isModuleSelected && (
    activeObject.isShip || activeObject.templateName === 'PlayerShip' || activeObject.templateName === 'Ship'));
  const flagship = objects.find((item) => item.id === activeObject?.parentEntityId)
    ?? objects.find((item) => item.isShip)
    ?? null;
  const mountedModules = activeObject?.mountedModules ?? [];
  const looseModules = isShipSelected
    ? objects.filter((item) => item.templateName === 'ShipModule' && !item.parentEntityId)
    : [];
  const moduleBusy = pending.some(
    (item) => item.label === 'Монтаж модуля' || item.label === 'Демонтаж модуля',
  );
  const planetBusy = pending.some(
    (item) => item.label === 'Посадка на планету' || item.label === 'Взлёт с планеты',
  );
  const planetLabel = planetPositionLabel(observer?.planetStatus, observer?.planetName);
  const planetName = observer?.planetName?.trim() || 'ПЛАНЕТУ';
  const planetActionEntityId = observer?.entityId ?? entityId;
  const mountedOnName = activeObject?.parentEntityId
    ? activeObject.parentName
      || objects.find((item) => item.id === activeObject.parentEntityId)?.name
      || activeObject.parentEntityId
    : null;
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
      {planetLabel && (
        <div className="ship-kv ship-planet-status">
          <span>Положение</span>
          <b>{planetLabel}</b>
        </div>
      )}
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
      {!inTransit && observer?.planetStatus === 'orbit' && planetActionEntityId && (
        <button
          type="button"
          className="btn small ship-planet-btn full"
          disabled={busy || planetBusy}
          onClick={() => void land(planetActionEntityId)}
        >ПОСАДКА НА {planetName}</button>
      )}
      {!inTransit && observer?.planetStatus === 'landed' && planetActionEntityId && (
        <button
          type="button"
          className="btn small ship-planet-btn full"
          disabled={busy || planetBusy}
          onClick={() => void takeoff(planetActionEntityId)}
        >ВЗЛЁТ НА ОРБИТУ</button>
      )}
      {inTransit && (
        stopConfirm ? (
          <StopShipConfirm
            fuel={fuel}
            aiRunning={aiRunning}
            submitting={stopSubmitting}
            onConfirm={(pauseAi) => void confirmStop(pauseAi)}
            onCancel={() => setStopConfirm(false)}
          />
        ) : (
          <button
            type="button"
            className="btn stop-ship-btn full"
            disabled={busy || stopSubmitting}
            onClick={() => setStopConfirm(true)}
          >ОСТАНОВИТЬ КОРАБЛЬ</button>
        )
      )}
      <div className="ship-course-row">
        <input
          className="text-input mono small"
          placeholder="Глиф курса ⟨…⟩"
          value={courseDraft}
          onChange={(event) => setCourseDraft(event.target.value)}
          onKeyDown={(event) => { if (event.key === 'Enter') submitCourse(); }}
        />
        <button className="btn small" disabled={busy || !entityId || !courseDraft.trim()} onClick={submitCourse}>КУРС</button>
        <button
          className="btn small ghost"
          title="Очистить черновик курса"
          onClick={resetCourseDraft}
        >ОЧИСТИТЬ</button>
      </div>
      {activeObject && (isShipSelected || isModuleSelected) && (
        <div className="ship-section ship-modules-section">
          <div className="ship-section-head">
            МОДУЛИ НА БОРТУ ({mountedModules.length} / {MAX_MOUNTED_MODULES})
          </div>
          {isModuleSelected ? (
            <div className="ship-module-row">
              <span className="ship-module-name">{activeObject?.name}</span>
              <span className="mini-tag dim">
                {mountedOnName ? `НА БОРТУ · ${mountedOnName}` : 'НЕ СМОНТИРОВАН'}
              </span>
              {mountedOnName ? (
                <button
                  type="button"
                  className="btn small"
                  disabled={moduleBusy}
                  onClick={() => { if (activeObject) void unmountModule(activeObject.id); }}
                >СНЯТЬ</button>
              ) : flagship ? (
                <button
                  type="button"
                  className="btn small"
                  disabled={moduleBusy || flagship.id === activeObject?.id}
                  onClick={() => { if (activeObject) void mountModule(flagship.id, activeObject.id); }}
                >УСТАНОВИТЬ</button>
              ) : null}
            </div>
          ) : (
            <>
              {mountedModules.length === 0 && <div className="hint">Нет модулей на борту.</div>}
              {mountedModules.map((mod) => (
                <div className="ship-module-row" key={mod.id}>
                  <span className="ship-module-name">{mod.name}</span>
                  <span className="mini-tag dim">{mod.mechanics.join(' · ') || '—'}</span>
                  <button
                    type="button"
                    className="btn small"
                    disabled={moduleBusy}
                    onClick={() => void unmountModule(mod.id)}
                  >СНЯТЬ</button>
                </div>
              ))}
              {looseModules.length > 0 && (
                <>
                  <div className="ship-section-subhead">СВОБОДНЫЕ МОДУЛИ</div>
                  {looseModules.map((mod) => (
                    <div className="ship-module-row" key={mod.id}>
                      <span className="ship-module-name">{mod.name}</span>
                      <button
                        type="button"
                        className="btn small"
                        disabled={moduleBusy}
                        onClick={() => { if (activeObject) void mountModule(activeObject.id, mod.id); }}
                      >УСТАНОВИТЬ</button>
                    </div>
                  ))}
                </>
              )}
            </>
          )}
        </div>
      )}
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
