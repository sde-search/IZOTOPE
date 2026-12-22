import { useEffect, useMemo, useRef, useState } from 'react';
import { api } from '../api/endpoints';
import type {
  BlueprintCatalogItem, ConstructionPlan, ConstructionStatus, ConstructionStatusOrder,
} from '../api/types';
import { useAppStore } from '../store';
import { useAnimatedBigInt } from '../hooks/useAnimatedBigInt';
import { formatExact, formatUInt128, parseBigInt } from '../realtime/bigint';
import { constructionRemainingSeconds, formatCompactDuration } from '../utils/craftTimeMath';
import { entityIconUrl, substanceIconUrl } from '../api/icons';
import { SubstanceName } from './SubstanceName';

const MAX_CELLS = 48;

function tickSeconds(unit: string): number {
  return unit === 'day' ? 86_400 : 3600;
}

function countdown(order: ConstructionStatusOrder, unit: string, fetchedAt: number): string {
  const rawSeconds = order.remainingSeconds;
  const total = rawSeconds != null && rawSeconds !== ''
    ? parseBigInt(rawSeconds)
    : (order.remainingTicks ? parseBigInt(order.remainingTicks) * BigInt(tickSeconds(unit)) : null);
  if (total == null) return '—';
  if (total <= 0n) return '0 с';
  const elapsed = BigInt(Math.max(0, Math.floor((Date.now() - fetchedAt) / 1000)));
  const left = total > elapsed ? total - elapsed : 0n;
  return formatCompactDuration(left);
}

function ProgressBar({ progress, total }: { progress: string; total: string }) {
  const animated = useAnimatedBigInt(progress, 800);
  const totalBig = parseBigInt(total);
  const percent = totalBig > 0n
    ? Number((animated * 1000n) / totalBig) / 10
    : 0;
  return (
    <div className="progress">
      <div className="progress-fill sonar" style={{ width: `${Math.min(100, percent)}%` }} />
    </div>
  );
}

export function ConstructionTab({ entityId }: { entityId: string }) {
  const mechanicVersion = useAppStore((s) => s.mechanicVersion);
  const buildOrder = useAppStore((s) => s.buildOrder);
  const substancesById = useAppStore((s) => s.substancesById);
  const loadSubstances = useAppStore((s) => s.loadSubstances);
  const [blueprints, setBlueprints] = useState<BlueprintCatalogItem[]>([]);
  const [blueprintId, setBlueprintId] = useState('');
  const [plan, setPlan] = useState<ConstructionPlan | null>(null);
  const [status, setStatus] = useState<ConstructionStatus | null>(null);
  const [statusAt, setStatusAt] = useState(Date.now());
  const [extraLedger, setExtraLedger] = useState<number | null>(null);
  const [extraPercent, setExtraPercent] = useState(0);
  const [loading, setLoading] = useState(false);
  const [planError, setPlanError] = useState('');
  const [confirming, setConfirming] = useState(false);
  const [, setTick] = useState(0);

  useEffect(() => {
    const timer = setInterval(() => setTick((value) => value + 1), 1000);
    return () => clearInterval(timer);
  }, []);

  useEffect(() => {
    void Promise.allSettled([
      api.blueprintCatalog().then((rows) => setBlueprints(rows)),
      loadSubstances(),
    ]);
  }, [loadSubstances]);

  useEffect(() => {
    let cancelled = false;
    const loadStatus = async () => {
      try {
        const result = await api.constructionStatus(entityId);
        if (!cancelled) {
          setStatus(result);
          setStatusAt(Date.now());
        }
      } catch {
        if (!cancelled) setStatus(null);
      }
    };
    void loadStatus();
    const timer = setInterval(() => void loadStatus(), 3000);
    return () => { cancelled = true; clearInterval(timer); };
  }, [entityId, mechanicVersion]);

  useEffect(() => {
    setConfirming(false);
    if (!blueprintId) { setPlan(null); return; }
    let cancelled = false;
    const loadPlan = async () => {
      setLoading(true);
      setPlanError('');
      try {
        const result = await api.constructionPlan(entityId, blueprintId);
        if (!cancelled) {
          setPlan(result);
          const first = result.required[0];
          setExtraLedger((prev) => (
            prev != null && result.required.some((item) => item.ledgerId === prev)
              ? prev
              : first?.ledgerId ?? null
          ));
          setExtraPercent(0);
        }
      } catch (error) {
        if (!cancelled) {
          setPlan(null);
          setPlanError((error as Error).message);
        }
      } finally {
        if (!cancelled) setLoading(false);
      }
    };
    void loadPlan();
    return () => { cancelled = true; };
  }, [entityId, blueprintId, mechanicVersion]);

  const entropySum = useMemo(
    () => Object.values(substancesById).reduce((sum, row) => sum + parseBigInt(row.entropy), 0n),
    [substancesById],
  );
  const extraItem = plan?.required.find((item) => item.ledgerId === extraLedger) ?? null;

  const components = useMemo(() => {
    const result: Record<string, string> = {};
    for (const item of plan?.required ?? []) {
      let amount = parseBigInt(item.minMass);
      if (item.ledgerId === extraLedger && extraPercent > 0) {
        amount += (parseBigInt(item.minMass) * BigInt(extraPercent)) / 100n;
      }
      result[String(item.ledgerId)] = amount.toString();
    }
    return result;
  }, [plan, extraLedger, extraPercent]);

  const extraMass = useMemo(() => {
    const item = plan?.required.find((row) => row.ledgerId === extraLedger);
    if (!item || extraPercent <= 0) return 0n;
    return (parseBigInt(item.minMass) * BigInt(extraPercent)) / 100n;
  }, [plan, extraLedger, extraPercent]);

  const submit = async (): Promise<boolean> => {
    if (!plan || !blueprintId) return false;
    const ok = await buildOrder(entityId, blueprintId, components);
    if (ok) {
      try {
        const result = await api.constructionStatus(entityId);
        setStatus(result);
        setStatusAt(Date.now());
      } catch {
        // ignore
      }
    }
    return ok;
  };

  const confirmSubmit = async () => {
    if (await submit()) setConfirming(false);
  };

  const totalMass = parseBigInt(plan?.totalMinMass ?? '0') + extraMass;
  const confirmSeconds = plan
    ? constructionRemainingSeconds(totalMass, plan.rate, plan.tickUnit)
    : null;

  return (
    <div className="construction-tab">
      <div className="workshop-controls">
        <label className="field-label">ЧЕРТЁЖ ДЛЯ СТРОЙКИ</label>
        <div className="select-icon-row">
          <img className="inline-icon pixelated" src={entityIconUrl(entityId)} width={22} height={22} alt="" />
          <select value={blueprintId} onChange={(event) => { setBlueprintId(event.target.value); setConfirming(false); }}>
            <option value="">— выберите чертёж —</option>
            {blueprints.map((bp) => (
              <option key={bp.blueprintId} value={bp.blueprintId}>
                {bp.displayName || bp.name || bp.blueprintId} · {bp.category}
              </option>
            ))}
          </select>
        </div>
        {plan && (
          <div className="plan-meta">
            <span className={`mini-tag ${plan.canBuild ? 'sonar' : 'amber'}`}>
              {plan.canBuild ? 'ГОТОВО К ЗАКАЗУ' : 'НЕ ХВАТАЕТ РЕСУРСОВ'}
            </span>
            <span>Домен: {plan.domain}</span>
            <span>Категория: {plan.category}</span>
            <span>Тик: {plan.tickUnit}</span>
            <span>Скорость: {plan.rate}/тик</span>
            <span>Очередь: {plan.queue.used}/{plan.queue.max}</span>
            <span>
              Время: ~{formatCompactDuration(constructionRemainingSeconds(plan.totalMinMass, plan.rate, plan.tickUnit))}
            </span>
          </div>
        )}
      </div>

      {planError && <div className="overlay-error">{planError}</div>}
      {loading && <div className="hint">Расчёт плана…</div>}

      {plan && (
        <div className="construction-grid">
          <div className="workshop-card">
            <div className="workshop-card-head">ПЛАН СТРОЙКИ · {plan.blueprintName}</div>
            <table className="data-table">
              <thead><tr><th>Вещество</th><th>Нужно</th><th>Есть</th><th>Статус</th></tr></thead>
              <tbody>
                {plan.required.map((item) => (
                  <tr key={item.ledgerId}>
                    <td>
                      <img className="inline-icon pixelated" src={substanceIconUrl(item.ledgerId)} width={18} height={18} alt="" />
                      <SubstanceName ledgerId={item.ledgerId} fallbackName={item.name} showId />
                    </td>
                    <td className="mono" title={formatExact(item.minMass)}>{formatUInt128(item.minMass)}</td>
                    <td className="mono" title={formatExact(item.available)}>{formatUInt128(item.available)}</td>
                    <td>
                      <span className={`mini-tag ${item.enough ? 'sonar' : 'danger'}`}>
                        {item.enough ? 'ХВАТАЕТ' : 'НЕ ХВАТАЕТ'}
                      </span>
                    </td>
                  </tr>
                ))}
              </tbody>
            </table>
            {plan.reasons.length > 0 && (
              <div className="reasons">
                {plan.reasons.map((reason) => <div key={reason}>⚠ {reason}</div>)}
              </div>
            )}

            <div className="extra-mass-box">
              <div className="extra-head">
                <span>ЛИШНЯЯ МАССА ТОГО ЖЕ ВЕЩЕСТВА</span>
                <span className="hint">MAX_CELLS = {MAX_CELLS}</span>
              </div>
              <div className="extra-row">
                <select
                  value={extraLedger ?? ''}
                  onChange={(event) => { setExtraLedger(Number(event.target.value)); setExtraPercent(0); setConfirming(false); }}
                >
                  {(plan.required ?? []).map((item) => (
                    <option key={item.ledgerId} value={item.ledgerId}>{item.name}</option>
                  ))}
                </select>
                <input
                  type="range" min={0} max={MAX_CELLS} value={extraPercent}
                  onChange={(event) => { setExtraPercent(Number(event.target.value)); setConfirming(false); }}
                />
                <span className="mono">+{extraPercent}%</span>
              </div>
              <div className="extra-selected">
                <span className="hint">Выбрано: </span>
                {extraLedger != null
                  ? <SubstanceName ledgerId={extraLedger} fallbackName={extraItem?.name} showId />
                  : <span className="hint">—</span>}
              </div>
              <div className="extra-summary">
                <span>Лишняя масса: <b title={formatExact(extraMass)}>+{formatUInt128(extraMass)}</b> квантов</span>
                <span className="hint">Тот же состав, больше массы — ТТХ и цена растут.</span>
              </div>
            </div>

            {!confirming ? (
              <button
                className="btn primary full"
                disabled={!plan.canBuild || Object.keys(components).length === 0}
                onClick={() => setConfirming(true)}
              >
                ПОСТРОИТЬ · {formatUInt128(plan.totalMinMass + extraMass)} квант
              </button>
            ) : (
              <div className="confirm-box construction-confirm" role="region" aria-label="Подтверждение строительства">
                <div className="confirm-head">Подтверждение строительства: {plan.blueprintName}</div>
                <div className="confirm-summary">
                  Объект: {plan.blueprintName} · {plan.category} · домен {plan.domain}
                </div>
                <div className="confirm-list">
                  {plan.required.map((item) => (
                    <div className="confirm-row" key={item.ledgerId}>
                      <img className="inline-icon pixelated" src={substanceIconUrl(item.ledgerId)} width={18} height={18} alt="" />
                      <span className="confirm-label"><SubstanceName ledgerId={item.ledgerId} fallbackName={item.name} showId /></span>
                      <b className="mono">× {formatUInt128(item.minMass)}</b>
                    </div>
                  ))}
                  {extraPercent > 0 && extraLedger != null && (
                    <div className="confirm-row confirm-extra-row">
                      <span className="mini-tag amber">ЛИШНЯЯ МАССА</span>
                      <span className="confirm-label"><SubstanceName ledgerId={extraLedger} fallbackName={extraItem?.name} showId /></span>
                      <b className="mono">+{formatUInt128(extraMass)}</b>
                    </div>
                  )}
                </div>
                <div className="confirm-meta">Время строительства: ~{formatCompactDuration(confirmSeconds)}</div>
                <div className="confirm-actions">
                  <button
                    className="btn primary"
                    disabled={loading || !plan.canBuild}
                    onClick={() => void confirmSubmit()}
                  >ПОДТВЕРДИТЬ СТРОИТЕЛЬСТВО</button>
                  <button
                    className="btn ghost"
                    disabled={loading}
                    onClick={() => setConfirming(false)}
                  >ОТМЕНА</button>
                </div>
              </div>
            )}
          </div>

          <div className="workshop-card">
            <div className="workshop-card-head">ОЧЕРЕДЬ СТРОИТЕЛЬСТВА · {status?.queue.used ?? 0}/{status?.queue.max ?? '—'}</div>
            {status?.orders.length === 0 && <div className="hint">Очередь пуста.</div>}
            <div className="orders-list">
              {status?.orders.map((order) => (
                <div className="order-card" key={order.id}>
                  <div className="order-head">
                    <img className="inline-icon pixelated" src={entityIconUrl(order.targetEntityId ?? entityId)} width={20} height={20} alt="" />
                    <b>{order.name}</b>
                    <span className="glyph">{order.blueprintId}</span>
                  </div>
                  <ProgressBar progress={order.progress} total={order.totalMass} />
                  <div className="order-meta mono">
                    <span title={formatExact(order.progress)}>{formatUInt128(order.progress)}</span>
                    <span>/ {formatUInt128(order.totalMass)}</span>
                    <span>осталось {formatUInt128(order.remainingMass)}</span>
                  </div>
                  <div className="order-timer">
                    до окончания: <b>{countdown(order, status.tickUnit, statusAt)}</b>
                    <span className="hint">(осталось {formatUInt128(order.remainingMass)} массы)</span>
                  </div>
                </div>
              ))}
            </div>
            <div className="entropy-sink">
              <span className="metric-label">ENTROPY_SINK · КОСМИЧЕСКАЯ ПЫЛЬ</span>
              <b className="mono" title={formatExact(entropySum)}>{formatUInt128(entropySum)}</b>
              <small className="hint">остатки деления и потери уходят в энтропию, вещество не исчезает</small>
            </div>
          </div>
        </div>
      )}
    </div>
  );
}
