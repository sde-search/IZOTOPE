import { useMemo, useState, type ReactNode } from 'react';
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

function nonNegative(value: bigint): bigint {
  return value < 0n ? 0n : value;
}

interface PumpReason {
  node: ReactNode;
  text: string;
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
    if (typeof fuel?.installedCell101 === 'string') {
      return nonNegative(parseBigInt(fuel.installedCell101));
    }
    const line = entityDetails?.composition.find((row) => row.ledgerId === '101');
    return nonNegative(parseBigInt(line?.amount ?? '0'));
  }, [fuel?.installedCell101, entityDetails]);

  const fill = nonNegative(parseBigInt(fuel?.protium ?? '0'));
  const cargoProtium = nonNegative(parseBigInt(fuel?.cargoProtium ?? '0'));
  const capacity = nonNegative(parseBigInt(fuel?.tankCapacity ?? '0'));
  const freeTank = typeof fuel?.freeTankReserve === 'string'
    ? nonNegative(parseBigInt(fuel.freeTankReserve))
    : maxBig(fill - installed, 0n);
  const cargoUsed = nonNegative(parseBigInt(cargo?.used ?? '0'));
  const cargoCapacity = nonNegative(parseBigInt(cargo?.capacity ?? '0'));
  const cargoFree = cargoCapacity > cargoUsed ? cargoCapacity - cargoUsed : 0n;
  const maxMove = direction === 'to_tank'
    ? minBig(cargoProtium, maxBig(capacity - fill, 0n))
    : minBig(freeTank, cargoFree);
  const amount = nonNegative((maxMove * BigInt(percent)) / 100n);
  const busy = pending.some((item) => item.label.startsWith('Перекачка'));

  const summaryExact = `Бак: ${formatExact(fill)} / ${formatExact(capacity)} · В трюме: ${formatExact(cargoProtium)}`;
  const detailsExact = `${summaryExact} · излишек сверх запаса чертежа: ${formatExact(freeTank)}`
    + ` · запас топлива в чертеже (ячейка 101): ${formatExact(installed)}`
    + ` · трюм ${formatExact(cargoUsed)} / ${formatExact(cargoCapacity)}`;

  const reason = useMemo<PumpReason | null>(() => {
    if (maxMove > 0n) return null;
    if (direction === 'to_tank') {
      if (cargoProtium === 0n) {
        return {
          node: <>В трюме нет <SubstanceName ledgerId={101} fallbackName="Protium" /></>,
          text: 'В трюме нет Protium',
        };
      }
      if (fill >= capacity) {
        const text = `Бак заполнен (${formatUInt128(fill)} / ${formatUInt128(capacity)})`;
        return { node: text, text };
      }
      return { node: 'Перекачка недоступна', text: 'Перекачка недоступна' };
    }
    if (fill === 0n) {
      const text = `Бак пуст (0 / ${formatUInt128(capacity)})`;
      return { node: text, text };
    }
    if (installed > 0n && freeTank === 0n) {
      const text = `В баке ${formatUInt128(fill)}. Запас топлива, заложенный в чертеже корабля (ячейка 101), — ${formatUInt128(installed)}: в трюм можно перекачать только излишек сверх него. Сейчас излишка нет`;
      return { node: text, text };
    }
    if (cargoFree === 0n) {
      const text = `Трюм переполнен (${formatUInt128(cargoUsed)} / ${formatUInt128(cargoCapacity)})`;
      return { node: text, text };
    }
    return { node: 'Перекачка недоступна', text: 'Перекачка недоступна' };
  }, [direction, maxMove, fill, capacity, cargoProtium, installed, freeTank, cargoUsed, cargoCapacity, cargoFree]);

  const submit = () => {
    if (!entityId || amount <= 0n) return;
    void pumpTank(entityId, direction, amount.toString());
  };

  const disabled = !entityId || busy || amount <= 0n;
  const buttonTitle = reason?.text ?? (maxMove > 0n && amount <= 0n ? 'Выберите долю > 0%' : undefined);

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
        <div className="pump-summary" title={detailsExact}>
          Бак: {formatUInt128(fill)} / {formatUInt128(capacity)} · В трюме: {formatUInt128(cargoProtium)}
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
        {reason && (
          <div className="pump-reason" title={detailsExact}>{reason.node}</div>
        )}
        {!reason && maxMove > 0n && amount <= 0n && (
          <div className="pump-hint">Выберите долю &gt; 0%.</div>
        )}
        <div className="pump-actions">
          <button
            className="btn primary full"
            disabled={disabled}
            title={buttonTitle}
            onClick={submit}
          >
            {busy ? 'ПЕРЕКАЧКА…' : direction === 'to_tank' ? 'В БАК' : 'В ТРЮМ'}
          </button>
        </div>
      </div>
    </section>
  );
}
