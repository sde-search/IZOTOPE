import { useEffect, useMemo, useRef, useState } from 'react';
import { useAppStore } from '../store';
import { useAnimatedBigInt } from '../hooks/useAnimatedBigInt';
import { formatDuration, formatExact, formatUInt128, parseBigInt } from '../realtime/bigint';

function maxBig(a: bigint, b: bigint): bigint {
  return a > b ? a : b;
}

function minBig(a: bigint, b: bigint): bigint {
  return a < b ? a : b;
}

function durationFromSeconds(seconds: bigint): string {
  const capped = seconds > 999_999_999n ? 999_999_999n : seconds < 0n ? 0n : seconds;
  return formatDuration(Number(capped));
}

export function ProtiumSplitter() {
  const fuel = useAppStore((s) => s.fuel);
  const cargo = useAppStore((s) => s.cargo);
  const entityDetails = useAppStore((s) => s.entityDetails);
  const entityId = useAppStore((s) => s.selectedEntityId);
  const pending = useAppStore((s) => s.pending);
  const pumpTank = useAppStore((s) => s.pumpTank);
  const refreshFuel = useAppStore((s) => s.refreshFuel);
  const setAudioCue = useAppStore((s) => s.setAudioCue);
  const lastDangerCueRef = useRef(0);
  const [direction, setDirection] = useState<'to_tank' | 'to_cargo'>('to_tank');
  const [percent, setPercent] = useState(100);
  const [now, setNow] = useState(() => Date.now());

  useEffect(() => {
    const timer = setInterval(() => setNow(Date.now()), 500);
    return () => clearInterval(timer);
  }, []);

  useEffect(() => {
    if (!fuel) return;
    if (fuel.protium === '0' && fuel.inTransit) void refreshFuel();
  }, [fuel, refreshFuel]);

  const installed = useMemo(() => {
    const line = entityDetails?.composition.find((row) => row.ledgerId === '101');
    return parseBigInt(line?.amount ?? '0');
  }, [entityDetails]);

  const fillReal = parseBigInt(fuel?.protium ?? '0');
  const cargoProtiumReal = parseBigInt(fuel?.cargoProtium ?? '0');
  const capacity = parseBigInt(fuel?.tankCapacity ?? '0');
  const burn = parseBigInt(fuel?.burnPerHour ?? '0');
  const harvest = parseBigInt(fuel?.harvestPerHour ?? '0');
  const freeTankReal = maxBig(fillReal - installed, 0n);
  const accountReal = fillReal + cargoProtiumReal;

  const fillAnim = useAnimatedBigInt(fillReal);
  const cargoAnim = useAnimatedBigInt(cargoProtiumReal);
  const installedSegment = installed < fillAnim ? installed : fillAnim;
  const freeTankAnim = fillAnim > installedSegment ? fillAnim - installedSegment : 0n;
  const accountAnim = fillAnim + cargoAnim;
  const barTotal = maxBig(accountAnim, 1n);

  const cargoUsed = parseBigInt(cargo?.used ?? '0');
  const cargoCapacity = parseBigInt(cargo?.capacity ?? '0');
  const cargoFree = cargoCapacity > cargoUsed ? cargoCapacity - cargoUsed : 0n;
  const maxMove = direction === 'to_tank'
    ? minBig(cargoProtiumReal, maxBig(capacity - fillReal, 0n))
    : minBig(freeTankReal, cargoFree);
  const amount = (maxMove * BigInt(percent)) / 100n;
  const busy = pending.some((item) => item.label.startsWith('Перекачка'));

  const fillPercent = capacity > 0n
    ? Number((fillAnim * 1000n) / capacity) / 10
    : 0;
  const installedPercent = Number((installedSegment * 1000n) / barTotal) / 10;
  const freeTankPercent = Number((freeTankAnim * 1000n) / barTotal) / 10;
  const cargoPercent = Number((cargoAnim * 1000n) / barTotal) / 10;

  const driftSeconds = fuel?.inTransit && burn > 0n
    ? (fillReal * 3600n) / burn
    : null;
  const fullTankSeconds = !fuel?.inTransit && harvest > 0n && capacity > fillReal
    ? ((capacity - fillReal) * 3600n) / harvest
    : null;
  const totalMass = fuel?.totalMass ?? entityDetails?.totalMass ?? '0';

  useEffect(() => {
    if (!fuel?.inTransit || burn <= 0n || fillReal <= 0n) return;
    const driftSeconds = (fillReal * 3600n) / burn;
    if (driftSeconds <= 7200n && Date.now() - lastDangerCueRef.current > 3500) {
      lastDangerCueRef.current = Date.now();
      setAudioCue('danger', 0.6);
    }
  }, [fuel?.inTransit, burn, fillReal, setAudioCue]);

  const submit = () => {
    if (!entityId || amount <= 0n) return;
    void pumpTank(entityId, direction, amount.toString());
  };

  return (
    <section className="dock-panel splitter-panel">
      <div className="panel-head">
        <span className="panel-index">03</span>
        <span>СПЛИТТЕР PROTIUM 101</span>
        <span className="mini-tag sonar">СЧЁТ 101</span>
      </div>
      <div className="splitter-body">
        <div className="splitter-total-row">
          <div>
            <span className="metric-label">ВСЕГО PROTium 101</span>
            <b className="big-number" title={formatExact(accountAnim)}>{formatUInt128(accountAnim)}</b>
          </div>
          <div className="right">
            <span className="metric-label">МАССА КОРАБЛЯ</span>
            <b className="mono" title={formatExact(totalMass)}>{formatUInt128(totalMass)}</b>
            <small className="hint">const</small>
          </div>
        </div>

        <div className="splitter-bar" role="img" aria-label="Счёт Protium 101: ячейка, свободный бак, трюм">
          <div className="seg installed" style={{ width: `${installedPercent}%` }} title={`Ячейка 101: ${formatExact(installed)}`} />
          <div className="seg tank" style={{ width: `${freeTankPercent}%` }} title={`Свободный бак: ${formatExact(freeTankAnim)}`} />
          <div className="seg cargo" style={{ width: `${cargoPercent}%` }} title={`Трюм 101: ${formatExact(cargoAnim)}`} />
        </div>
        <div className="splitter-legend">
          <span><i className="swatch installed" />ячейка 101 <b title={`в баке ${formatExact(installedSegment)} · по чертежу ${formatExact(installed)}`}>{formatUInt128(installedSegment)}</b></span>
          <span><i className="swatch tank" />бак <b title={formatExact(fillAnim)}>{formatUInt128(fillAnim)}</b></span>
          <span><i className="swatch cargo" />трюм <b>{formatUInt128(cargoAnim)}</b></span>
        </div>

        <div className="tank-meter">
          <div className="tank-meter-head">
            <span>БАК</span>
            <b className="mono">{formatUInt128(fillAnim)} / {formatUInt128(capacity)}</b>
          </div>
          <div className="progress">
            <div className={`progress-fill ${fillPercent < 15 ? 'danger' : 'sonar'}`} style={{ width: `${Math.min(100, fillPercent)}%` }} />
          </div>
          <div className="flow-row">
            <span>РАСХОД <b>{formatUInt128(fuel?.burnPerHour ?? '0')}</b>/ч</span>
            <span>СБОР <b>{formatUInt128(fuel?.harvestPerHour ?? '0')}</b>/ч</span>
            <span>ШЛАК <b>{formatUInt128(fuel?.slag ?? '0')}</b></span>
          </div>
        </div>

        <div className={`drift-timer ${fuel?.inTransit ? 'amber' : 'sonar'}`}>
          {fuel?.inTransit ? (
            <>
              <span className="metric-label">ДО ДРЕЙФА</span>
              <b className="mono">{driftSeconds == null ? '—' : durationFromSeconds(driftSeconds)}</b>
            </>
          ) : (
            <>
              <span className="metric-label">ДО ПОЛНОГО БАКА</span>
              <b className="mono">{fullTankSeconds == null ? '—' : durationFromSeconds(fullTankSeconds)}</b>
            </>
          )}
          <span className="hint">{fuel?.inTransit ? 'полёт' : 'дрейф / сбор'}</span>
        </div>

        <div className="pump-controls">
          <div className="pump-direction">
            <button
              className={`chip ${direction === 'to_tank' ? 'active' : ''}`}
              onClick={() => setDirection('to_tank')}
            >ТРЮМ → БАК</button>
            <button
              className={`chip ${direction === 'to_cargo' ? 'active' : ''}`}
              onClick={() => setDirection('to_cargo')}
            >БАК → ТРЮМ</button>
          </div>
          <div className="pump-slider-row">
            <input
              type="range"
              min={0}
              max={100}
              step={1}
              value={percent}
              onChange={(event) => setPercent(Number(event.target.value))}
              aria-label="Доля перекачки"
            />
            <span className="mono">{percent}%</span>
          </div>
          <div className="pump-amount-row">
            <span className="hint">Доступно: <b title={formatExact(maxMove)}>{formatUInt128(maxMove)}</b></span>
            <span className="amount" title={formatExact(amount)}>{formatUInt128(amount)}</span>
          </div>
          <div className="pump-actions">
            <button className="btn primary full" disabled={!entityId || busy || amount <= 0n} onClick={submit}>
              {busy ? 'ПЕРЕКАЧКА…' : direction === 'to_tank' ? 'В БАК' : 'В ТРЮМ'}
            </button>
          </div>
        </div>
      </div>
    </section>
  );
}
