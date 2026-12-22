import { useEffect, useMemo, useState, type SyntheticEvent } from 'react';
import { api } from '../api/endpoints';
import type { FuelState, PolarObserver, RadarContactDetails } from '../api/types';
import type { RadarTarget } from '../radar/radarTypes';
import { formatExact, formatUInt128 } from '../realtime/bigint';
import { entityIconUrl, substanceIconUrl } from '../api/icons';
import {
  computeEtaSeconds,
  formatEta,
  formatFlowLine,
  formatShortDuration,
  timeToEmptySeconds,
} from '../radar/shipStatusMath';
import {
  contactSourceLabel,
  formatBearingDistance,
  planFlightFuel,
  prepareComposition,
} from '../radar/contactMath';
import { useAppStore } from '../store';
import { SubstanceName } from './SubstanceName';
import { GlyphTag } from './GlyphTag';
import { contactPositionAt } from '../radar/contactMotion';
import { StopShipConfirm } from './StopShipConfirm';

interface Props {
  target: RadarTarget;
  observer: PolarObserver | null;
  fuel: FuelState | null;
  busy?: boolean;
  onCourse: (glyph: string) => void;
  onClose: () => void;
}

type SpoilerKey = 'fuel' | 'cargo' | 'composition';

function flowSummary(burnPerHour: string, harvestPerHour: string): string {
  const burn = burnPerHour && burnPerHour !== '0' ? `-${formatUInt128(burnPerHour)}/ч` : '';
  const harvest = harvestPerHour && harvestPerHour !== '0' ? `+${formatUInt128(harvestPerHour)}/ч` : '';
  return burn || harvest || '0/ч';
}

/** Карточка выбранной цели: имя, короткий глиф, полёт, свёрнутые спойлеры топлива/трюма/состава. */
export function RadarTargetCard({ target, observer, fuel, busy = false, onCourse, onClose }: Props) {
  const [details, setDetails] = useState<RadarContactDetails | null>(null);
  const [error, setError] = useState('');
  const [open, setOpen] = useState<Record<SpoilerKey, boolean>>({ fuel: false, cargo: false, composition: false });
  const [now, setNow] = useState(() => Date.now());
  const [stopConfirm, setStopConfirm] = useState(false);
  const [stopSubmitting, setStopSubmitting] = useState(false);
  const timeOffsetMs = useAppStore((s) => s.timeOffsetMs);
  const radarServerUtc = useAppStore((s) => s.radar?.serverUtc ?? null);
  const stopCourse = useAppStore((s) => s.stopCourse);

  useEffect(() => {
    setDetails(null);
    setError('');
    setOpen({ fuel: false, cargo: false, composition: false });
    setStopConfirm(false);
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

  useEffect(() => {
    const timer = setInterval(() => setNow(Date.now()), 1000);
    return () => clearInterval(timer);
  }, []);

  const hasTargetMotion = target.bearingRateMicroDegPerSec != null
    || target.distanceRateMicroUnitsPerSec != null
    || target.motionValidUntilUtc != null;
  const motionFields = hasTargetMotion
    ? {
        bearingRateMicroDegPerSec: target.bearingRateMicroDegPerSec ?? null,
        distanceRateMicroUnitsPerSec: target.distanceRateMicroUnitsPerSec ?? null,
        motionValidUntilUtc: target.motionValidUntilUtc ?? null,
      }
    : {
        bearingRateMicroDegPerSec: details?.bearingRateMicroDegPerSec ?? null,
        distanceRateMicroUnitsPerSec: details?.distanceRateMicroUnitsPerSec ?? null,
        motionValidUntilUtc: details?.motionValidUntilUtc ?? null,
      };
  const motionBaseUtc = hasTargetMotion
    ? (target.motionBaseUtc ?? radarServerUtc)
    : (details?.observedAtUtc ?? target.motionBaseUtc ?? radarServerUtc);
  const displayed = contactPositionAt(
    hasTargetMotion || !details
      ? { bearingDeg: target.bearingDeg, distance: target.distance }
      : { bearingDeg: details.bearingDeg, distance: details.distance },
    motionFields,
    motionBaseUtc,
    now + timeOffsetMs,
  );
  const distance = displayed.distance;
  const bearingDeg = displayed.bearingDeg;
  const orbitRadius = target.orbitRadius ?? details?.orbitRadius ?? null;
  const orbitPeriodSeconds = target.orbitPeriodSeconds ?? details?.orbitPeriodSeconds ?? null;
  const motionLabel = useMemo(() => {
    const bearingRate = motionFields.bearingRateMicroDegPerSec;
    const distanceRate = motionFields.distanceRateMicroUnitsPerSec;
    if ((bearingRate == null || !Number.isFinite(bearingRate))
      && (distanceRate == null || !Number.isFinite(distanceRate))) return '';
    const bearingPerHour = ((bearingRate ?? 0) * 3600) / 1_000_000;
    const distancePerHour = ((distanceRate ?? 0) * 3600) / 1_000_000;
    const fmt = (value: number) => `${value >= 0 ? '+' : ''}${value.toFixed(2)}`;
    const orbit = orbitRadius != null && orbitPeriodSeconds != null
      ? ` · орбита R=${orbitRadius}, T=${Math.round(orbitPeriodSeconds / 3600)} ч`
      : '';
    return `Дрейф: пеленг ${fmt(bearingPerHour)}°/ч · дистанция ${fmt(distancePerHour)} ед./ч${orbit}`;
  }, [motionFields.bearingRateMicroDegPerSec, motionFields.distanceRateMicroUnitsPerSec, orbitRadius, orbitPeriodSeconds]);
  const etaSeconds = useMemo(() => {
    const rounded = BigInt(Math.max(0, Math.round(distance)));
    return computeEtaSeconds(rounded, observer?.maxSpeed ?? 0);
  }, [distance, observer?.maxSpeed]);
  const fuelPlan = useMemo(() => planFlightFuel(fuel, etaSeconds), [fuel, etaSeconds]);
  const composition = useMemo(() => prepareComposition(details?.composition), [details]);
  const navigation = details?.navigation ?? null;
  const fuelBlock = details?.fuel ?? null;
  const cargoBlock = details?.cargo ?? null;

  const targetEtaSeconds = useMemo(() => {
    if (!navigation?.inTransit || !navigation.estimatedArrivalUtc) return null;
    const arrival = Date.parse(navigation.estimatedArrivalUtc);
    if (!Number.isFinite(arrival)) return null;
    return BigInt(Math.max(0, Math.ceil((arrival - (now + timeOffsetMs)) / 1000)));
  }, [navigation?.inTransit, navigation?.estimatedArrivalUtc, now, timeOffsetMs]);

  const isSelf = Boolean(
    target.entityId
    && (observer?.entityId === target.entityId || (!observer && target.source === 'own')),
  );
  const stopPropagation = (event: SyntheticEvent) => event.stopPropagation();
  const source = details?.source ?? target.source ?? (target.kind === 'echo' ? 'echo' : 'passive');
  const kindLabel = details?.kind ?? target.label;
  const name = details?.name || kindLabel || 'Объект';
  const speedUnit = observer?.speedUnit ?? 'ед./ч';
  const toggle = (key: SpoilerKey) => setOpen((prev) => ({ ...prev, [key]: !prev[key] }));
  const stopEntityId = target.entityId ?? observer?.entityId ?? null;
  const confirmStop = async () => {
    if (stopSubmitting || !stopEntityId) return;
    setStopSubmitting(true);
    try {
      await stopCourse(stopEntityId);
    } catch {
      // ошибка команды уже записана в live-лог store
    } finally {
      setStopSubmitting(false);
      setStopConfirm(false);
    }
  };

  const navStatus = navigation?.isDrifting
    ? { label: 'ДРЕЙФ', tone: 'danger' }
    : navigation?.inTransit
      ? { label: 'В ПУТИ', tone: 'amber' }
      : { label: 'СТОЯНКА', tone: '' };

  return (
    <div
      className="radar-target-card rich"
      onPointerDown={stopPropagation}
      onPointerMove={stopPropagation}
      onPointerUp={stopPropagation}
      onClick={stopPropagation}
      onWheel={stopPropagation}
    >
      <div className="card-head">
        <span>{target.kind === 'echo' ? 'ЭХО' : 'ЦЕЛЬ'}</span>
        <button className="icon-btn" onClick={onClose}>×</button>
      </div>

      <div className="target-identity">
        {target.entityId && (
          <img className="target-entity-icon pixelated" src={entityIconUrl(target.entityId)} width={36} height={36} alt="" />
        )}
        <div className="target-identity-text">
          <b className="target-name">{name}</b>
          <div className="target-glyph-line">
            <GlyphTag glyph={target.glyph} onSetCourse={isSelf ? undefined : onCourse} />
          </div>
        </div>
      </div>

      {navigation && (
        <div className="target-flight-block">
          <div className="target-flight-head">
            <span className={`status-badge ${navStatus.tone}`}>{navStatus.label}</span>
            <span className="target-flight-eta">
              ETA {navigation.inTransit ? formatEta(targetEtaSeconds) : '—'}
            </span>
          </div>
          <div className="ship-kv">
            <span>Курс</span>
            <b>
              {navigation.courseMode === 'heading'
                ? `Азимут ${navigation.headingDeg ?? 0}°`
                : navigation.targetGlyph
                  ? (
                    <>
                      <GlyphTag glyph={navigation.targetGlyph} />
                      {navigation.headingDeg != null ? ` · ${navigation.headingDeg}°` : ''}
                    </>
                  )
                  : '—'}
            </b>
          </div>
          <div className="ship-kv">
            <span>Скорость</span>
            <b>{navigation.speed} / {navigation.maxSpeed} {navigation.speedUnit || 'ед./ч'}</b>
          </div>
          <div className="ship-kv">
            <span>Остаток</span>
            <b>{formatUInt128(navigation.remainingDistance)}</b>
          </div>
          {isSelf && Boolean(navigation.inTransit || observer?.inTransit) && (
            stopConfirm ? (
              <StopShipConfirm
                fuel={fuel}
                submitting={stopSubmitting}
                onConfirm={() => { void confirmStop(); }}
                onCancel={() => setStopConfirm(false)}
              />
            ) : (
              <button
                type="button"
                className="btn small stop-ship-btn full"
                disabled={busy || stopSubmitting}
                onClick={() => setStopConfirm(true)}
              >ОСТАНОВИТЬ КОРАБЛЬ</button>
            )
          )}
        </div>
      )}

      {isSelf ? (
        <div className="target-self-note">Активный объект</div>
      ) : (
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
          {motionLabel && <div className="target-motion">{motionLabel}</div>}
        </div>
      )}

      <div className="target-meta">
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

      {fuelBlock && (
        <section className="target-spoiler">
          <button
            type="button"
            className="target-spoiler-head"
            aria-expanded={open.fuel}
            onClick={() => toggle('fuel')}
          >
            <span>{open.fuel ? '▾' : '▸'} ТОПЛИВО</span>
            <span className="target-spoiler-summary">
              {formatUInt128(fuelBlock.protium)} / {formatUInt128(fuelBlock.tankCapacity)} · {flowSummary(fuelBlock.burnPerHour, fuelBlock.harvestPerHour)}
            </span>
          </button>
          {open.fuel && (
            <div className="target-spoiler-body">
              <div className="ship-kv">
                <span>Бак</span>
                <b><SubstanceName ledgerId={101} fallbackName="Protium" showId /> · {formatUInt128(fuelBlock.protium)} / {formatUInt128(fuelBlock.tankCapacity)}</b>
              </div>
              <div className="ship-kv">
                <span>В трюме</span>
                <b>{formatUInt128(fuelBlock.cargoProtium)} <SubstanceName ledgerId={101} fallbackName="Protium" /></b>
              </div>
              <div className="target-flow-line">{formatFlowLine(fuelBlock.burnPerHour, 'burn')}</div>
              <div className="target-flow-line sonar">{formatFlowLine(fuelBlock.harvestPerHour, 'harvest')}</div>
              <div className="ship-kv">
                <span>До дрейфа</span>
                <b>
                  {(() => {
                    const seconds = timeToEmptySeconds(fuelBlock.protium, fuelBlock.burnPerHour);
                    return seconds == null ? '—' : formatShortDuration(seconds);
                  })()}
                </b>
              </div>
              <div className="ship-kv">
                <span>Шлак</span>
                <b><SubstanceName ledgerId={216} fallbackName="шлак" showId /> · {formatUInt128(fuelBlock.slag)}</b>
              </div>
            </div>
          )}
        </section>
      )}

      {cargoBlock && (
        <section className="target-spoiler">
          <button
            type="button"
            className="target-spoiler-head"
            aria-expanded={open.cargo}
            onClick={() => toggle('cargo')}
          >
            <span>{open.cargo ? '▾' : '▸'} ТРЮМ</span>
            <span className="target-spoiler-summary">
              {formatUInt128(cargoBlock.used)} / {formatUInt128(cargoBlock.capacity)} · {cargoBlock.items.length} поз.
            </span>
          </button>
          {open.cargo && (
            <div className="target-spoiler-body">
              {cargoBlock.items.length === 0 && <div className="hint">Трюм пуст.</div>}
              {cargoBlock.items.map((item) => (
                <div className="target-cargo-row" key={item.ledgerId} title={formatExact(item.amount)}>
                  <img className="inline-icon pixelated" src={substanceIconUrl(item.ledgerId)} width={18} height={18} alt="" />
                  <span className="mini-tag dim">T{item.tier}</span>
                  <SubstanceName ledgerId={item.ledgerId} fallbackName={item.name} className="target-cargo-name" />
                  <b className="mono">{formatUInt128(item.amount)}</b>
                </div>
              ))}
              {cargoBlock.overCapacity && <div className="overlay-error">ПЕРЕГРУЗ: масса трюма выше ёмкости</div>}
            </div>
          )}
        </section>
      )}

      {details && composition.length > 0 && (
        <section className="target-spoiler">
          <button
            type="button"
            className="target-spoiler-head"
            aria-expanded={open.composition}
            onClick={() => toggle('composition')}
          >
            <span>{open.composition ? '▾' : '▸'} СОСТАВ</span>
          </button>
          {open.composition && (
            <div className="target-spoiler-body target-composition">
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
        </section>
      )}

      {error && <div className="hint">{error}</div>}
      {!details && !error && target.entityId && (
        <div className="hint">Загрузка состава…</div>
      )}

      {!isSelf && (
        <button
          className="btn primary full"
          disabled={busy}
          onClick={() => onCourse(target.glyph)}
        >ПРОЛОЖИТЬ КУРС</button>
      )}
    </div>
  );
}
