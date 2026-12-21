import { useEffect, useMemo, useState } from 'react';
import { api } from '../api/endpoints';
import type { FuelState, PolarObserver, RadarContactDetails } from '../api/types';
import type { RadarTarget } from '../radar/radarTypes';
import { formatExact, formatUInt128 } from '../realtime/bigint';
import { entityIconUrl, substanceIconUrl } from '../api/icons';
import { computeEtaSeconds, formatEta } from '../radar/shipStatusMath';
import {
  contactSourceLabel,
  formatBearingDistance,
  planFlightFuel,
  prepareComposition,
} from '../radar/contactMath';
import { SubstanceName } from './SubstanceName';
import { GlyphTag } from './GlyphTag';

interface Props {
  target: RadarTarget;
  observer: PolarObserver | null;
  fuel: FuelState | null;
  busy?: boolean;
  onCourse: (glyph: string) => void;
  onClose: () => void;
}

/** Карточка выбранной цели: ETA, топливо на перелёт, дистанция/пеленг и полный состав открытого объекта. */
export function RadarTargetCard({ target, observer, fuel, busy = false, onCourse, onClose }: Props) {
  const [details, setDetails] = useState<RadarContactDetails | null>(null);
  const [error, setError] = useState('');

  useEffect(() => {
    setDetails(null);
    setError('');
    if (!target.entityId || !observer?.entityId) return;
    let cancelled = false;
    const entityId = target.entityId;
    const observerId = observer.entityId;
    const load = () => {
      api.radarContact(entityId, observerId)
        .then((result) => { if (!cancelled) { setDetails(result); setError(''); } })
        .catch(() => { if (!cancelled) setError('Состав недоступен: объект не разведан.'); });
    };
    void load();
    const timer = setInterval(load, 5000);
    return () => { cancelled = true; clearInterval(timer); };
  }, [target.entityId, observer?.entityId]);

  const distance = details?.distance ?? target.distance;
  const bearingDeg = details?.bearingDeg ?? target.bearingDeg;
  const etaSeconds = useMemo(() => {
    const rounded = BigInt(Math.max(0, Math.round(distance)));
    return computeEtaSeconds(rounded, observer?.maxSpeed ?? 0);
  }, [distance, observer?.maxSpeed]);
  const fuelPlan = useMemo(() => planFlightFuel(fuel, etaSeconds), [fuel, etaSeconds]);
  const composition = useMemo(() => prepareComposition(details?.composition), [details]);

  const source = details?.source ?? target.source ?? (target.kind === 'echo' ? 'echo' : 'passive');
  const kindLabel = details?.kind ?? target.label;
  const speedUnit = observer?.speedUnit ?? 'ед./ч';

  return (
    <div className="radar-target-card rich">
      <div className="card-head">
        <span>{target.kind === 'echo' ? 'ЭХО' : 'ЦЕЛЬ'}</span>
        <button className="icon-btn" onClick={onClose}>×</button>
      </div>
      <div className="target-identity">
        {target.entityId && (
          <img className="target-entity-icon pixelated" src={entityIconUrl(target.entityId)} width={36} height={36} alt="" />
        )}
        <div className="glyph large"><GlyphTag glyph={target.glyph} onSetCourse={(glyph) => onCourse(glyph)} /></div>
      </div>

      <div className="target-primary">
        <div className="target-eta-row">
          <span className="metric-label">ВРЕМЯ ПОЛЁТА</span>
          <b className="target-eta">{formatEta(etaSeconds)}</b>
        </div>
        <div className="target-fuel-row">
          <span title={`${formatExact(fuelPlan.needed)} Protium 101`}>
            Топливо {formatUInt128(fuelPlan.needed)} <SubstanceName ledgerId={101} fallbackName="Protium" showId />
          </span>
          <b className={`target-fuel-status ${fuelPlan.status}`}>{fuelPlan.text}</b>
        </div>
        <div className="target-secondary">
          {formatBearingDistance(distance, bearingDeg, speedUnit)}
        </div>
      </div>

      <div className="target-meta">
        <div className="kv-row"><span>Имя</span><b>{details?.name ?? target.label}</b></div>
        <div className="kv-row"><span>Тип</span><b>{kindLabel}</b></div>
        <div className="kv-row"><span>Статус</span><b>{contactSourceLabel(source)}</b></div>
        {details && (
          <>
            <div className="kv-row">
              <span>Масса</span>
              <b title={formatExact(details.totalMass)}>{formatUInt128(details.totalMass)}</b>
            </div>
            {details.blueprintCode && (
              <div className="kv-row"><span>Чертёж</span><b className="mono">{details.blueprintCode}</b></div>
            )}
            {details.tiers.length > 0 && (
              <div className="target-tiers">
                <span className="metric-label">ТИРЫ ДОБЫЧИ</span>
                {details.tiers.map((tier) => <span key={tier} className="mini-tag sonar">T{tier}</span>)}
                {details.extractable && <span className="mini-tag amber">ДОБЫВАЕМО</span>}
              </div>
            )}
          </>
        )}
        {target.signalStrength != null && (
          <div className="kv-row"><span>Сигнал</span><b>{Math.round(target.signalStrength * 100)}%</b></div>
        )}
      </div>

      {details && composition.length > 0 && (
        <div className="target-composition">
          <div className="target-composition-head">СОСТАВ · {composition.length}</div>
          {composition.map((row) => (
            <div className="target-comp-row" key={row.substanceId}>
              <div className="target-comp-line">
                <img className="inline-icon pixelated" src={substanceIconUrl(row.substanceId)} width={18} height={18} alt="" />
                <span className="mini-tag dim">{row.tierLabel}</span>
                <SubstanceName ledgerId={row.substanceId} fallbackName={row.name} className="target-comp-name" />
                <span className="target-comp-share">{row.sharePercent}</span>
              </div>
              <div className="target-comp-bar">
                <div className="target-comp-bar-fill" style={{ width: `${Math.min(100, row.shareWidthPercent)}%` }} />
              </div>
              <div className="target-comp-amount" title={row.amountExact}>{row.amount}</div>
            </div>
          ))}
        </div>
      )}
      {error && <div className="hint">{error}</div>}
      {!details && !error && target.entityId && (
        <div className="hint">Загрузка состава…</div>
      )}

      <button
        className="btn primary full"
        disabled={busy}
        onClick={() => onCourse(target.glyph)}
      >ПРОЛОЖИТЬ КУРС</button>
    </div>
  );
}
