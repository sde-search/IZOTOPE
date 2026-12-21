import { useMemo, useState } from 'react';
import { useAppStore } from '../store';
import { formatExact, formatUInt128, parseBigInt } from '../realtime/bigint';
import { substanceIconUrl } from '../api/icons';
import { SubstanceName } from './SubstanceName';

function maxBig(a: bigint, b: bigint): bigint {
  return a > b ? a : b;
}

function minBig(a: bigint, b: bigint): bigint {
  return a < b ? a : b;
}

/** Компактная перекачка Protium 101 трюм ↔ бак (без дублирования показателей топлива). */
export function ProtiumSplitter() {
  const fuel = useAppStore((s) => s.fuel);
  const cargo = useAppStore((s) => s.cargo);
  const entityDetails = useAppStore((s) => s.entityDetails);
  const entityId = useAppStore((s) => s.selectedEntityId);
  const pending = useAppStore((s) => s.pending);
  const pumpTank = useAppStore((s) => s.pumpTank);
  const [direction, setDirection] = useState<'to_tank' | 'to_cargo'>('to_tank');
  const [percent, setPercent] = useState(100);

  const installed = useMemo(() => {
    const line = entityDetails?.composition.find((row) => row.ledgerId === '101');
    return parseBigInt(line?.amount ?? '0');
  }, [entityDetails]);

  const fill = parseBigInt(fuel?.protium ?? '0');
  const cargoProtium = parseBigInt(fuel?.cargoProtium ?? '0');
  const capacity = parseBigInt(fuel?.tankCapacity ?? '0');
  const freeTank = maxBig(fill - installed, 0n);
  const cargoUsed = parseBigInt(cargo?.used ?? '0');
  const cargoCapacity = parseBigInt(cargo?.capacity ?? '0');
  const cargoFree = cargoCapacity > cargoUsed ? cargoCapacity - cargoUsed : 0n;
  const maxMove = direction === 'to_tank'
    ? minBig(cargoProtium, maxBig(capacity - fill, 0n))
    : minBig(freeTank, cargoFree);
  const amount = (maxMove * BigInt(percent)) / 100n;
  const busy = pending.some((item) => item.label.startsWith('Перекачка'));

  const submit = () => {
    if (!entityId || amount <= 0n) return;
    void pumpTank(entityId, direction, amount.toString());
  };

  return (
    <section className="dock-panel splitter-panel compact">
      <div className="panel-head">
        <img className="inline-icon pixelated" src={substanceIconUrl(101)} width={20} height={20} alt="" />
        <span>ПЕРЕКАЧКА <SubstanceName ledgerId={101} fallbackName="Protium" showId /></span>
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
    </section>
  );
}
