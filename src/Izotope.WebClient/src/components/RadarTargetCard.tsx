import { useEffect, useMemo, useState, type SyntheticEvent } from 'react';
import { api } from '../api/endpoints';
import type { FuelState, PolarObserver, RadarContactDetails } from '../api/types';
import { MAX_MOUNTED_MODULES } from '../api/types';
import type { RadarTarget } from '../radar/radarTypes';
import { formatExact, formatUInt128, parseBigInt } from '../realtime/bigint';
import { entityIconUrl, substanceIconUrl } from '../api/icons';
import {
  computeEtaSeconds,
  formatEta,
  formatFlowLine,
  formatShortDuration,
  planetPositionLabel,
  timeToEmptySeconds,
} from '../radar/shipStatusMath';
import {
  contactSourceLabel,
  formatBearingDistance,
  planFlightFuel,
  prepareComposition,
} from '../radar/contactMath';
import { formatOrbitSummary } from '../radar/orbitInterpolation';
import { useAppStore } from '../store';
import { SubstanceName } from './SubstanceName';
import { GlyphTag } from './GlyphTag';
import { StopShipConfirm } from './StopShipConfirm';

interface Props {
  target: RadarTarget;
  observer: PolarObserver | null;
  fuel: FuelState | null;
  busy?: boolean;
  onCourse: (glyph: string, targetEntityId?: string) => void;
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
  const [putLedgerId, setPutLedgerId] = useState<number | null>(null);
  const [putAmount, setPutAmount] = useState('');
  const [transferError, setTransferError] = useState('');
  const [transferBusy, setTransferBusy] = useState(false);
  const [reloadTick, setReloadTick] = useState(0);
  const timeOffsetMs = useAppStore((s) => s.timeOffsetMs);
  const stopCourse = useAppStore((s) => s.stopCourse);
  const land = useAppStore((s) => s.land);
  const takeoff = useAppStore((s) => s.takeoff);
  const objects = useAppStore((s) => s.objects);
  const mountModule = useAppStore((s) => s.mountModule);
  const unmountModule = useAppStore((s) => s.unmountModule);
  const pending = useAppStore((s) => s.pending);
  const cargo = useAppStore((s) => s.cargo);
  const transferContainer = useAppStore((s) => s.transferContainer);

  useEffect(() => {
    setDetails(null);
    setError('');
    setOpen({ fuel: false, cargo: false, composition: false });
    setStopConfirm(false);
    setPutLedgerId(null);
    setPutAmount('');
    setTransferError('');
  }, [target.entityId, observer?.entityId]);

  useEffect(() => {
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
  }, [target.entityId, observer?.entityId, reloadTick]);

  const putLines = useMemo(() => cargo?.lines ?? [], [cargo]);
  useEffect(() => {
    if (putLines.length > 0
      && (putLedgerId == null || !putLines.some((line) => line.ledgerId === putLedgerId))) {
      setPutLedgerId(putLines[0].ledgerId);
    } else if (putLines.length === 0 && putLedgerId != null) {
      setPutLedgerId(null);
    }
  }, [putLines, putLedgerId]);

  useEffect(() => {
    const timer = setInterval(() => setNow(Date.now()), 1000);
    return () => clearInterval(timer);
  }, []);

  const distance = details?.distance ?? target.distance;
  const bearingDeg = details?.bearingDeg ?? target.bearingDeg;
  const etaSeconds = useMemo(() => {
    const rounded = BigInt(Math.max(0, Math.round(distance)));
    return computeEtaSeconds(rounded, observer?.maxSpeed ?? 0);
  }, [distance, observer?.maxSpeed]);
  const fuelPlan = useMemo(() => planFlightFuel(fuel, etaSeconds), [fuel, etaSeconds]);
  const composition = useMemo(() => prepareComposition(details?.composition), [details]);
  const navigation = details?.navigation ?? null;
  const fuelBlock = details?.fuel ?? null;
  const cargoBlock = details?.cargo ?? null;
  const unscannedComposition = Boolean(details)
    && (details?.compositionSource === 'unscanned' || details?.totalMass == null);

  const targetObject = objects.find((item) => item.id === target.entityId) ?? null;
  const isModule = targetObject?.templateName === 'ShipModule' || details?.kind === 'ShipModule';
  const flagship = objects.find((item) => item.isShip) ?? null;
  const moduleBusy = pending.some(
    (item) => item.label === 'Монтаж модуля' || item.label === 'Демонтаж модуля',
  );
  const mountedOn = details?.mountedOnEntityId
    ? {
        id: details.mountedOnEntityId,
        name: details.mountedOnName
          || objects.find((item) => item.id === details.mountedOnEntityId)?.name
          || details.mountedOnEntityId,
      }
    : targetObject?.parentEntityId
      ? {
          id: targetObject.parentEntityId,
          name: targetObject.parentName || targetObject.parentEntityId,
        }
      : null;
  const mountedModules = details?.mountedModules ?? [];
  const containerBlock = details?.container ?? null;
  const isPublicContainer = Boolean(containerBlock?.isPublic);
  const containerInteract = Boolean(containerBlock?.isPublic && containerBlock.canInteract);
  const transferPending = transferBusy || pending.some(
    (item) => item.label === 'Забрать из контейнера' || item.label === 'Положить в контейнер',
  );
  const putLine = putLines.find((line) => line.ledgerId === putLedgerId) ?? putLines[0] ?? null;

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
  const planetBusy = pending.some(
    (item) => item.label === 'Посадка на планету' || item.label === 'Взлёт с планеты',
  );
  const isObserverPlanet = Boolean(
    observer?.planetId && target.entityId && observer.planetId === target.entityId,
  );
  const planetStatus = isSelf
    ? observer?.planetStatus
    : (targetObject?.planetStatus ?? (isObserverPlanet ? observer?.planetStatus : undefined));
  const planetName = isSelf
    ? observer?.planetName
    : (targetObject?.planetName ?? (isObserverPlanet ? observer?.planetName : undefined));
  const planetLabel = planetPositionLabel(planetStatus, planetName);
  const planetActionEntityId = observer?.entityId ?? (isSelf ? target.entityId : undefined);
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
  const doContainerTransfer = async (action: 'take' | 'put', ledgerId: string, amount: string) => {
    if (!target.entityId || transferPending) return;
    setTransferBusy(true);
    setTransferError('');
    try {
      const ok = await transferContainer(target.entityId, action, ledgerId, amount);
      if (ok) {
        if (action === 'put') setPutAmount('');
        setReloadTick((value) => value + 1);
      } else {
        setTransferError('Передача не выполнена (см. журнал).');
      }
    } finally {
      setTransferBusy(false);
    }
  };
  const submitPut = () => {
    if (!putLine) {
      setTransferError('Трюм корабля пуст.');
      return;
    }
    const raw = putAmount.trim() || putLine.amount;
    if (!/^\d+$/.test(raw) || BigInt(raw) <= 0n) {
      setTransferError('Некорректное количество.');
      return;
    }
    if (BigInt(raw) > parseBigInt(putLine.amount)) {
      setTransferError('Больше свободного остатка в трюме.');
      return;
    }
    void doContainerTransfer('put', String(putLine.ledgerId), raw);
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
            <GlyphTag glyph={target.glyph} onSetCourse={isSelf ? undefined : (glyph) => onCourse(glyph, target.entityId)} />
          </div>
        </div>
      </div>

      {details && isModule && !isPublicContainer && (
        <div className="target-module-block">
          <div className="ship-kv">
            <span>Статус модуля</span>
            <b>{mountedOn ? `НА БОРТУ · ${mountedOn.name}` : 'НЕ СМОНТИРОВАН'}</b>
          </div>
          {mountedOn ? (
            <button
              type="button"
              className="btn small full"
              disabled={moduleBusy}
              onClick={() => void unmountModule(details.entityId)}
            >СНЯТЬ С КОРАБЛЯ</button>
          ) : flagship && flagship.id !== details.entityId ? (
            <button
              type="button"
              className="btn small full"
              disabled={moduleBusy}
              onClick={() => void mountModule(flagship.id, details.entityId)}
            >УСТАНОВИТЬ НА {flagship.name}</button>
          ) : null}
        </div>
      )}

      {containerBlock?.isPublic && (
        <div className="target-container-block">
          <div className="target-container-head">
            <span>ПУБЛИЧНЫЙ КОНТЕЙНЕР</span>
            <span className={`mini-tag ${containerBlock.canInteract ? 'sonar' : 'dim'}`}>
              {containerBlock.canInteract
                ? `В ЗОНЕ · ${containerBlock.interactRadius}`
                : `ВНЕ ЗОНЫ · ${containerBlock.interactRadius}`}
            </span>
          </div>
          {containerInteract ? (
            <>
              {details?.cargo ? (
                <>
                  <div className="ship-kv">
                    <span>Трюм контейнера</span>
                    <b>
                      {formatUInt128(parseBigInt(details.cargo.used))} / {formatUInt128(parseBigInt(details.cargo.capacity))}
                    </b>
                  </div>
                  {details.cargo.items.length === 0 && <div className="hint">Трюм контейнера пуст.</div>}
                  {details.cargo.items.map((item) => (
                    <div className="container-item-row" key={item.ledgerId} title={formatExact(item.amount)}>
                      <img className="inline-icon pixelated" src={substanceIconUrl(item.ledgerId)} width={18} height={18} alt="" />
                      <span className="mini-tag dim">T{item.tier}</span>
                      <SubstanceName ledgerId={item.ledgerId} fallbackName={item.name} className="container-item-name" />
                      <b className="mono">{formatUInt128(parseBigInt(item.amount))}</b>
                      <button
                        type="button"
                        className="btn small"
                        disabled={transferPending}
                        onClick={() => void doContainerTransfer('take', item.ledgerId, item.amount)}
                      >ЗАБРАТЬ</button>
                    </div>
                  ))}
                </>
              ) : (
                <div className="hint">Нет данных о грузе контейнера.</div>
              )}
              <div className="container-put-block">
                <div className="ship-kv">
                  <span>Положить из трюма</span>
                  <b>{putLines.length} поз.</b>
                </div>
                {putLines.length === 0 ? (
                  <div className="hint">Трюм корабля пуст.</div>
                ) : (
                  <>
                    <select
                      className="text-input container-put-select"
                      value={putLedgerId ?? ''}
                      onChange={(event) => { setPutLedgerId(Number(event.target.value)); setTransferError(''); }}
                    >
                      {putLines.map((line) => (
                        <option key={line.ledgerId} value={line.ledgerId}>
                          {line.name || `#${line.ledgerId}`} · {formatUInt128(parseBigInt(line.amount))}
                        </option>
                      ))}
                    </select>
                    <div className="container-put-row">
                      <input
                        className="text-input container-put-amount"
                        inputMode="numeric"
                        placeholder="кол-во (пусто = всё)"
                        value={putAmount}
                        onChange={(event) => { setPutAmount(event.target.value.replace(/[^\d]/g, '')); setTransferError(''); }}
                      />
                      <button
                        type="button"
                        className="btn small primary"
                        disabled={transferPending}
                        onClick={submitPut}
                      >ПОЛОЖИТЬ</button>
                    </div>
                  </>
                )}
              </div>
            </>
          ) : (
            <div className="hint">
              Подойди к контейнеру ближе радиуса {containerBlock.interactRadius}, чтобы видеть и перемещать груз.
            </div>
          )}
          {transferError && <div className="overlay-error">{transferError}</div>}
        </div>
      )}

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

      {planetLabel && (
        <div className="target-planet-block">
          <div className="ship-kv">
            <span>Положение</span>
            <b>{planetLabel}</b>
          </div>
          {!observer?.inTransit && planetActionEntityId && planetStatus === 'orbit' && (
            <button
              type="button"
              className="btn small full target-planet-btn"
              disabled={busy || planetBusy}
              onClick={() => void land(planetActionEntityId)}
            >ПОСАДКА НА {(planetName || '').trim() || 'ПЛАНЕТУ'}</button>
          )}
          {!observer?.inTransit && planetActionEntityId && planetStatus === 'landed' && (
            <button
              type="button"
              className="btn small full target-planet-btn"
              disabled={busy || planetBusy}
              onClick={() => void takeoff(planetActionEntityId)}
            >ВЗЛЁТ НА ОРБИТУ</button>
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
        </div>
      )}

      <div className="target-meta">
        <div className="kv-row"><span>Тип</span><b>{kindLabel}</b></div>
        <div className="kv-row"><span>Статус</span><b>{contactSourceLabel(source)}</b></div>
        {details?.orbit && (
          <div className="kv-row target-orbit-row">
            <span>Орбита: <b>{formatOrbitSummary(details.orbit)}</b></span>
          </div>
        )}
        {observer?.targetEntityId && (
          <div className="kv-row target-follow-row">
            <span>Сопровождение цели: <b>{observer.targetName || observer.targetEntityId}</b></span>
          </div>
        )}
        {details && (
          <>
            <div className="kv-row">
              <span>Масса</span>
              {details.totalMass == null ? (
                <b title="состав не разведан — нужен системный скан">не разведан</b>
              ) : (
                <b title={formatExact(details.totalMass)}>{formatUInt128(details.totalMass)}</b>
              )}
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

      {mountedModules.length > 0 && (
        <div className="target-mounted-block">
          <div className="target-mount-head">
            МОДУЛИ НА БОРТУ ({mountedModules.length} / {MAX_MOUNTED_MODULES})
          </div>
          {mountedModules.map((mod) => (
            <div className="target-mounted-row" key={mod.id}>
              <img className="inline-icon pixelated" src={entityIconUrl(mod.id)} width={18} height={18} alt="" />
              <span className="target-mounted-name">{mod.name}</span>
              <span className="mini-tag dim">{formatUInt128(mod.mass)}</span>
              {source === 'own' && (
                <button
                  type="button"
                  className="btn small"
                  disabled={moduleBusy}
                  onClick={() => void unmountModule(mod.id)}
                >СНЯТЬ</button>
              )}
            </div>
          ))}
        </div>
      )}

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

      {cargoBlock && !isPublicContainer && (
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

      {details && (composition.length > 0 || unscannedComposition) && (
        <section className="target-spoiler">
          <button
            type="button"
            className="target-spoiler-head"
            aria-expanded={open.composition}
            onClick={() => toggle('composition')}
          >
            <span>{open.composition ? '▾' : '▸'} {isPublicContainer ? 'СОСТАВ ОБОЛОЧКИ' : 'СОСТАВ'}</span>
            {isPublicContainer && (
              <span className="target-spoiler-summary">оболочка · не груз контейнера</span>
            )}
            {unscannedComposition && (
              <span className="target-spoiler-summary">
                {kindLabel === 'Star' ? 'Звезда' : kindLabel} · не разведан
              </span>
            )}
          </button>
          {open.composition && (
            <div className="target-spoiler-body target-composition">
              {unscannedComposition && composition.length === 0 ? (
                <div className="target-unscanned">
                  <b>{kindLabel === 'Star' ? 'Звезда' : kindLabel} · состав не разведан (unscanned)</b>
                  <span className="hint">Нужен системный скан (обычный импульс сканера)</span>
                </div>
              ) : composition.map((row) => (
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

      {!isSelf && !isModule && (
        <button
          className="btn primary full"
          disabled={busy}
          onClick={() => onCourse(target.glyph, target.entityId)}
        >ПРОЛОЖИТЬ КУРС</button>
      )}
    </div>
  );
}
