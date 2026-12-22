import { useEffect, useMemo, useRef, useState } from 'react';
import type { CargoLine } from '../api/types';
import { useAppStore } from '../store';
import { formatExact, formatSignedCompact, formatUInt128, parseBigInt } from '../realtime/bigint';
import { formatShortDuration, timeToFullSeconds } from '../radar/shipStatusMath';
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

  const objects = useAppStore((s) => s.objects);
  const pending = useAppStore((s) => s.pending);
  const jettisonContainer = useAppStore((s) => s.jettisonContainer);
  const containers = useMemo(
    () => objects.filter((item) => item.templateName === 'ShipModule' && item.hasCargo),
    [objects],
  );
  const lines = useMemo(() => cargo?.lines ?? [], [cargo]);
  const fuel = useAppStore((s) => s.fuel);
  const fillBig = parseBigInt(fuel?.protium ?? '0');
  const tankCapBig = parseBigInt(fuel?.tankCapacity ?? '0');
  const harvestBig = parseBigInt(fuel?.harvestPerHour ?? '0');
  const tankPercent = tankCapBig > 0n ? Number((fillBig * 1000n) / tankCapBig) / 10 : 0;
  const fillingTank = Boolean(
    fuel && !fuel.inTransit && harvestBig > 0n && tankCapBig > 0n && fillBig < tankCapBig,
  );
  const fullTank = Boolean(fuel && tankCapBig > 0n && fillBig >= tankCapBig);
  const refillSeconds = fillingTank ? timeToFullSeconds(tankCapBig, fillBig, harvestBig) : null;
  const [containerId, setContainerId] = useState('');
  const [jettisonLedgerId, setJettisonLedgerId] = useState<number | null>(null);
  const [jettisonAmount, setJettisonAmount] = useState('');
  const [jettisonError, setJettisonError] = useState('');
  const [jettisonConfirm, setJettisonConfirm] = useState(false);
  const [jettisonSubmitting, setJettisonSubmitting] = useState(false);

  useEffect(() => {
    if (containers.length > 0 && !containers.some((item) => item.id === containerId)) {
      setContainerId(containers[0].id);
    } else if (containers.length === 0 && containerId) {
      setContainerId('');
    }
  }, [containers, containerId]);

  useEffect(() => {
    if (lines.length > 0
      && (jettisonLedgerId == null || !lines.some((line) => line.ledgerId === jettisonLedgerId))) {
      setJettisonLedgerId(lines[0].ledgerId);
    } else if (lines.length === 0 && jettisonLedgerId != null) {
      setJettisonLedgerId(null);
    }
  }, [lines, jettisonLedgerId]);

  const selectedLine = lines.find((line) => line.ledgerId === jettisonLedgerId) ?? null;
  const slagLine = lines.find((line) => line.ledgerId === 216) ?? null;
  const excess = used > capacity ? used - capacity : 0n;
  const busy = jettisonSubmitting || pending.some((item) => item.label === 'Сброс в контейнер');
  const selectedContainer = containers.find((item) => item.id === containerId) ?? null;

  const pickContainer = (value: string) => {
    setContainerId(value);
    setJettisonConfirm(false);
    setJettisonError('');
  };
  const pickSubstance = (value: string) => {
    setJettisonLedgerId(Number(value));
    setJettisonAmount('');
    setJettisonConfirm(false);
    setJettisonError('');
  };
  const pickAmount = (value: string) => {
    setJettisonAmount(value.replace(/[^\d]/g, ''));
    setJettisonConfirm(false);
    setJettisonError('');
  };
  const applyAllSlag = () => {
    if (!slagLine) {
      setJettisonError('В трюме нет шлака.');
      return;
    }
    setJettisonLedgerId(216);
    setJettisonAmount(slagLine.amount);
    setJettisonConfirm(false);
    setJettisonError('');
  };
  const applyExcess = () => {
    if (excess <= 0n) {
      setJettisonError('Перегруза нет.');
      return;
    }
    const line = selectedLine ?? slagLine ?? lines[0] ?? null;
    if (!line) {
      setJettisonError('Трюм пуст.');
      return;
    }
    const available = parseBigInt(line.amount);
    const amount = available < excess ? available : excess;
    setJettisonLedgerId(line.ledgerId);
    setJettisonAmount(amount.toString());
    setJettisonConfirm(false);
    setJettisonError('');
  };
  const applyMax = () => {
    if (!selectedLine) {
      setJettisonError('Выбери вещество.');
      return;
    }
    setJettisonAmount(selectedLine.amount);
    setJettisonConfirm(false);
    setJettisonError('');
  };
  const askJettison = () => {
    if (!selectedContainer) {
      setJettisonError('Выбери контейнер.');
      return;
    }
    if (!selectedLine) {
      setJettisonError('Выбери свободное вещество.');
      return;
    }
    const raw = jettisonAmount.trim();
    if (!/^\d+$/.test(raw) || BigInt(raw) <= 0n) {
      setJettisonError('Количество: целое число больше нуля.');
      return;
    }
    if (BigInt(raw) > parseBigInt(selectedLine.amount)) {
      setJettisonError('Количество больше свободного остатка вещества.');
      return;
    }
    setJettisonError('');
    setJettisonConfirm(true);
  };
  const confirmJettison = async () => {
    if (!selectedContainer || !selectedLine || busy) return;
    const raw = jettisonAmount.trim();
    if (!/^\d+$/.test(raw) || BigInt(raw) <= 0n) {
      setJettisonConfirm(false);
      setJettisonError('Некорректное количество.');
      return;
    }
    setJettisonSubmitting(true);
    try {
      const ok = await jettisonContainer(
        selectedContainer.id,
        [{ ledgerId: String(selectedLine.ledgerId), amount: raw }],
      );
      if (ok) {
        setJettisonAmount('');
        setJettisonConfirm(false);
        setJettisonError('');
      } else {
        setJettisonConfirm(false);
        setJettisonError('Не удалось сбросить груз.');
      }
    } finally {
      setJettisonSubmitting(false);
    }
  };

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
      {fuel && (
        <div
          className={`cargo-tank-status ${fillingTank ? 'filling' : fullTank ? 'full' : ''}`}
          data-filling={fillingTank ? 'true' : 'false'}
        >
          <div className="cargo-tank-head">
            <span>БАК · <SubstanceName ledgerId={101} fallbackName="Protium" /></span>
            <span className={`mini-tag ${fillingTank ? 'sonar' : fullTank ? 'amber' : 'dim'}`}>
              {fillingTank ? 'НАПОЛНЯЕТСЯ' : fullTank ? 'ПОЛОН' : fuel.inTransit ? 'В ПОЛЁТЕ' : 'НЕТ СБОРА'}
            </span>
          </div>
          <div className="cargo-tank-line">
            <span className="mono" title={`${formatExact(fillBig)} / ${formatExact(tankCapBig)}`}>
              {formatUInt128(fillBig)} / {formatUInt128(tankCapBig)}
            </span>
            {fillingTank && <b className="cargo-tank-rate">+{formatExact(harvestBig)}/ч</b>}
            {fillingTank && refillSeconds != null && (
              <span className="cargo-tank-eta">до полного ~{formatShortDuration(refillSeconds)}</span>
            )}
            {!fillingTank && !fuel.inTransit && (
              <span className="cargo-tank-eta">сбор {formatExact(harvestBig)}/ч</span>
            )}
          </div>
          <div className="progress cargo-tank-progress">
            <div
              className={`progress-fill ${fillingTank ? 'sonar tank-filling' : fullTank ? 'amber' : 'sonar'}`}
              style={{ width: `${Math.min(100, Math.max(0, tankPercent))}%` }}
            />
          </div>
        </div>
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
      <div className="cargo-jettison">
        <div className="cargo-jettison-head">СБРОС В КОНТЕЙНЕР</div>
        {containers.length === 0 ? (
          <div className="hint">Нет своих контейнеров (ShipModule с трюмом).</div>
        ) : lines.length === 0 ? (
          <div className="hint">Трюм пуст — нечего сбрасывать.</div>
        ) : (
          <>
            <label className="cargo-jettison-field">
              <span>Контейнер</span>
              <select
                className="text-input cargo-jettison-container"
                value={containerId}
                onChange={(event) => pickContainer(event.target.value)}
              >
                {containers.map((container) => (
                  <option key={container.id} value={container.id}>{container.name || container.id}</option>
                ))}
              </select>
            </label>
            <label className="cargo-jettison-field">
              <span>Свободное вещество</span>
              <select
                className="text-input cargo-jettison-substance"
                value={jettisonLedgerId ?? ''}
                onChange={(event) => pickSubstance(event.target.value)}
              >
                {lines.map((line) => (
                  <option key={line.ledgerId} value={line.ledgerId}>
                    {line.name || `#${line.ledgerId}`} · {formatUInt128(parseBigInt(line.amount))}
                  </option>
                ))}
              </select>
            </label>
            <div className="cargo-jettison-presets">
              <button type="button" className="btn small" disabled={busy || !slagLine} onClick={applyAllSlag}>Весь шлак</button>
              <button type="button" className="btn small" disabled={busy || excess <= 0n} onClick={applyExcess}>Снять перегруз</button>
              <button type="button" className="btn small" disabled={busy || !selectedLine} onClick={applyMax}>Макс</button>
            </div>
            <div className="cargo-jettison-amount-row">
              <input
                className="text-input cargo-jettison-amount"
                inputMode="numeric"
                placeholder="количество"
                value={jettisonAmount}
                onChange={(event) => pickAmount(event.target.value)}
              />
              <span className="cargo-jettison-available">
                доступно {selectedLine ? formatUInt128(parseBigInt(selectedLine.amount)) : '0'}
              </span>
            </div>
            {jettisonError && <div className="overlay-error">{jettisonError}</div>}
            {jettisonConfirm && selectedLine ? (
              <div className="cargo-jettison-confirm">
                <div className="confirm-label">
                  Сбросить {formatUInt128(parseBigInt(jettisonAmount || '0'))} {selectedLine.name || `#${selectedLine.ledgerId}`} в контейнер «{selectedContainer?.name ?? containerId}»?
                </div>
                <div className="hint">Контейнер станет публичным и будет доступен другим игрокам в радиусе 5000.</div>
                <div className="confirm-actions">
                  <button type="button" className="btn small primary" disabled={busy} onClick={() => void confirmJettison()}>ПОДТВЕРДИТЬ СБРОС</button>
                  <button type="button" className="btn small" disabled={busy} onClick={() => setJettisonConfirm(false)}>ОТМЕНА</button>
                </div>
              </div>
            ) : (
              <button
                type="button"
                className="btn small primary cargo-jettison-submit"
                disabled={busy || !selectedLine}
                onClick={askJettison}
              >СБРОСИТЬ В КОНТЕЙНЕР</button>
            )}
          </>
        )}
      </div>
    </section>
  );
}
