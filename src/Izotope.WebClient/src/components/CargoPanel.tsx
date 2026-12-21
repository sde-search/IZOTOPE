import { useEffect, useMemo, useRef, useState } from 'react';
import type { CargoLine } from '../api/types';
import { useAppStore } from '../store';
import { formatExact, formatSignedCompact, formatUInt128, parseBigInt } from '../realtime/bigint';
import { substanceIconUrl } from '../api/icons';
import { SubstanceName } from './SubstanceName';

interface FlashDelta {
  delta: bigint;
  at: number;
}

function tierOf(ledgerId: number): number {
  if (ledgerId >= 1 && ledgerId <= 8) return 0;
  if (ledgerId >= 101 && ledgerId <= 112) return 1;
  if (ledgerId >= 201 && ledgerId <= 216) return 2;
  if (ledgerId >= 301 && ledgerId <= 322) return 3;
  return -1;
}

const TIERS = [
  { tier: 0, label: 'T0 · ПРЕКУРСОРЫ' },
  { tier: 1, label: 'T1 · СОЕДИНЕНИЯ' },
  { tier: 2, label: 'T2 · МАТЕРИАЛЫ' },
  { tier: 3, label: 'T3 · КОНГЛОМЕРАТЫ' },
];

export function CargoPanel() {
  const cargo = useAppStore((s) => s.cargo);
  const previousRef = useRef<Map<number, bigint> | null>(null);
  const [deltas, setDeltas] = useState<Record<number, FlashDelta>>({});

  useEffect(() => {
    if (!cargo) return;
    const next = new Map<number, bigint>();
    for (const line of cargo.lines) next.set(line.ledgerId, parseBigInt(line.amount));
    const previous = previousRef.current;
    if (previous) {
      const changes: Record<number, FlashDelta> = {};
      let any = false;
      for (const [ledgerId, amount] of next) {
        const before = previous.get(ledgerId);
        if (before !== undefined && before !== amount) {
          changes[ledgerId] = { delta: amount - before, at: Date.now() };
          any = true;
        } else if (before === undefined && amount > 0n) {
          changes[ledgerId] = { delta: amount, at: Date.now() };
          any = true;
        }
      }
      for (const [ledgerId, amount] of previous) {
        if (!next.has(ledgerId) && amount > 0n) {
          changes[ledgerId] = { delta: -amount, at: Date.now() };
          any = true;
        }
      }
      if (any) {
        setDeltas(changes);
        const timer = setTimeout(() => setDeltas({}), 2600);
        previousRef.current = next;
        return () => clearTimeout(timer);
      }
    }
    previousRef.current = next;
  }, [cargo]);

  const grouped = useMemo(() => {
    const map: Record<number, CargoLine[]> = { 0: [], 1: [], 2: [], 3: [] };
    for (const line of cargo?.lines ?? []) {
      const tier = tierOf(line.ledgerId);
      if (tier >= 0) map[tier].push(line);
    }
    return map;
  }, [cargo]);

  const used = parseBigInt(cargo?.used ?? '0');
  const capacity = parseBigInt(cargo?.capacity ?? '0');
  const percent = capacity > 0n ? Number((used * 1000n) / capacity) / 10 : 0;
  const now = Date.now();

  return (
    <section className="dock-panel cargo-panel">
      <div className="panel-head">
        <span className="panel-index">05</span>
        <span>КВАНТОВЫЙ ТРЮМ</span>
        <span className={`mini-tag ${cargo?.overCapacity ? 'danger' : 'sonar'}`}>
          {cargo?.overCapacity ? 'ПЕРЕПОЛНЕН' : 'НОРМА'}
        </span>
      </div>
      <div className="cargo-total">
        <b className="big-number" title={formatExact(used)}>{formatUInt128(used)}</b>
        <span className="mono" title={formatExact(capacity)}>/ {formatUInt128(capacity)}</span>
        <small className="hint">{cargo?.capacitySource ?? '—'}</small>
      </div>
      <div className="progress">
        <div
          className={`progress-fill ${cargo?.overCapacity ? 'danger' : percent > 85 ? 'amber' : 'sonar'}`}
          style={{ width: `${Math.min(100, percent)}%` }}
        />
      </div>
      {cargo?.overCapacity && (
        <div className="cargo-warning">ПЕРЕГРУЗ: масса трюма выше расчётной ёмкости</div>
      )}
      <div className="cargo-groups">
        {TIERS.map(({ tier, label }) => {
          const lines = grouped[tier] ?? [];
          return (
            <div className="cargo-group" key={tier}>
              <div className="cargo-group-head">
                <span>{label}</span>
                <span>{lines.length}</span>
              </div>
              {lines.length === 0 && <div className="cargo-empty">—</div>}
              {lines.map((line) => {
                const flash = deltas[line.ledgerId];
                return (
                  <div className="cargo-line" key={line.ledgerId}>
                    <img className="cargo-icon pixelated" src={substanceIconUrl(line.ledgerId)} width={18} height={18} alt="" />
                    <SubstanceName ledgerId={line.ledgerId} fallbackName={line.name} className="cargo-name" />
                    <span className="cargo-id">{line.ledgerId}</span>
                    <span className="cargo-amount-group">
                      {flash && now - flash.at < 2600 && (
                        <span className={`delta-flash ${flash.delta > 0n ? 'plus' : 'minus'}`}>
                          {formatSignedCompact(flash.delta)}
                        </span>
                      )}
                      <span className="cargo-amount mono">{formatUInt128(line.amount)}</span>
                    </span>
                  </div>
                );
              })}
            </div>
          );
        })}
      </div>
    </section>
  );
}
