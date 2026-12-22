import { useEffect, useState } from 'react';
import { api } from '../api/endpoints';
import type { CraftPlan, CraftStatus, OwnedObject } from '../api/types';
import { useAppStore } from '../store';
import { useAnimatedBigInt } from '../hooks/useAnimatedBigInt';
import { formatExact, formatUInt128, parseBigInt } from '../realtime/bigint';
import { entityIconUrl, substanceIconUrl } from '../api/icons';
import { craftRemainingSeconds, estimatedFuelTotal, formatCompactDuration } from '../utils/craftTimeMath';
import { SubstanceName } from './SubstanceName';

function CraftOrderCard({
  order,
  fetchedAt,
  entityId,
}: {
  order: NonNullable<CraftStatus['order']>;
  fetchedAt: number;
  entityId: string;
}) {
  const animatedProgress = useAnimatedBigInt(order.progress, 900);
  const total = parseBigInt(order.totalMass);
  const percent = total > 0n ? Number((animatedProgress * 1000n) / total) / 10 : 0;
  const [, setTick] = useState(0);

  useEffect(() => {
    const timer = setInterval(() => setTick((v) => v + 1), 1000);
    return () => clearInterval(timer);
  }, []);

  const totalSeconds = craftRemainingSeconds(order.remainingMass, order.effectiveRate);
  const elapsed = BigInt(Math.max(0, Math.floor((Date.now() - fetchedAt) / 1000)));
  const left = totalSeconds == null
    ? null
    : (totalSeconds > elapsed ? totalSeconds - elapsed : 0n);
  const fuelEstimate = estimatedFuelTotal(left, order.fuelPerHour);

  return (
    <div className={`craft-active-card ${order.blocked ? 'blocked' : ''}`}>
      <div className="craft-active-head">
        <img className="craft-product-icon pixelated" src={entityIconUrl(entityId)} width={52} height={52} alt="" />
        <div className="craft-active-title">
          <b className="craft-product-name">{order.name}</b>
          <span className="craft-blueprint-code mono">{order.blueprintId}</span>
        </div>
        <span className={`status-badge ${order.blocked ? 'danger' : 'sonar'}`}>
          {order.blocked ? 'ПАУЗА · НЕТ ТОПЛИВА' : 'ПРОИЗВОДСТВО'}
        </span>
      </div>
      <div className="progress craft-active-bar">
        <div className="progress-fill violet" style={{ width: `${Math.max(0, Math.min(100, percent))}%` }} />
      </div>
      <div className="craft-active-meta mono">
        <span title={formatExact(animatedProgress.toString())}>{formatUInt128(animatedProgress)}</span>
        <span>/ {formatUInt128(order.totalMass)}</span>
        <span>· осталось {formatUInt128(order.remainingMass)}</span>
      </div>
      <div className="craft-active-timer">
        осталось: <b>~{formatCompactDuration(left)}</b>
        <span className="hint">· скорость {formatUInt128(order.effectiveRate)}/ч</span>
      </div>
      <div className="craft-active-fuel">
        <img className="inline-icon pixelated" src={substanceIconUrl(101)} width={18} height={18} alt="" />
        <SubstanceName ledgerId={101} fallbackName="Protium" showId /> · <b>{formatUInt128(order.fuelAvailable)}</b>
        {' '}· расход {order.fuelPerHour}/ч · ~{formatUInt128(fuelEstimate)} ед. на остаток
      </div>
      {order.blocked && (
        <div className="blocked-reasons">
          <span className="mini-tag danger">{order.blockReason ?? 'Нет топлива'}</span>
        </div>
      )}
    </div>
  );
}

function CraftPlanBlock({
  plan,
  activeKey,
  launching,
  confirming,
  onConfirm,
  onCancel,
  onLaunch,
}: {
  plan: CraftPlan;
  activeKey: string;
  launching: boolean;
  confirming: boolean;
  onConfirm: () => void;
  onCancel: () => void;
  onLaunch: () => void;
}) {
  const planSeconds = craftRemainingSeconds(plan.totalMass, plan.effectiveRate);
  const planFuelTotal = estimatedFuelTotal(planSeconds, plan.fuel.perHour);
  const fuelAvailable = parseBigInt(plan.fuel.available || '0');
  const fuelEnoughTotal = planFuelTotal <= 0n || fuelAvailable >= planFuelTotal;

  return (
    <div className="workshop-card craft-plan-card">
      <div className="workshop-card-head">ПЛАН · {plan.blueprintName}</div>
      <table className="data-table">
        <thead><tr><th>Вещество</th><th>Нужно</th><th>В трюме</th><th>Статус</th></tr></thead>
        <tbody>
          {plan.required.map((item) => (
            <tr key={item.ledgerId}>
              <td>
                <img className="inline-icon pixelated" src={substanceIconUrl(item.ledgerId)} width={18} height={18} alt="" />
                <SubstanceName ledgerId={item.ledgerId} fallbackName={item.name} showId />
              </td>
              <td className="mono" title={formatExact(item.need)}>{formatUInt128(item.need)}</td>
              <td className="mono" title={formatExact(item.available)}>{formatUInt128(item.available)}</td>
              <td>
                <span className={`mini-tag ${item.enough ? 'sonar' : 'danger'}`}>
                  {item.enough ? 'ХВАТАЕТ' : 'НЕ ХВАТАЕТ'}
                </span>
              </td>
            </tr>
          ))}
          <tr className="craft-fuel-row-table">
            <td>
              <span className="mini-tag amber">ТОПЛИВО</span>
              <img className="inline-icon pixelated" src={substanceIconUrl(plan.fuel.substance)} width={18} height={18} alt="" />
              <SubstanceName ledgerId={plan.fuel.substance} fallbackName={plan.fuel.name} showId />
            </td>
            <td className="mono" title={formatExact(planFuelTotal.toString())}>
              ~{formatUInt128(planFuelTotal)} ед. <span className="hint">· {plan.fuel.perHour}/ч</span>
            </td>
            <td className="mono" title={formatExact(plan.fuel.available)}>{formatUInt128(plan.fuel.available)}</td>
            <td>
              <span className={`mini-tag ${fuelEnoughTotal ? 'sonar' : 'danger'}`}>
                {fuelEnoughTotal ? 'ХВАТАЕТ' : 'НЕ ХВАТАЕТ'}
              </span>
            </td>
          </tr>
        </tbody>
      </table>
      <div className="plan-meta">
        <span className={`mini-tag ${plan.canCraft ? 'sonar' : 'amber'}`}>
          {plan.canCraft ? 'ГОТОВО К ЗАПУСКУ' : 'НЕЛЬЗЯ ЗАПУСТИТЬ'}
        </span>
        <span>Масса: {formatUInt128(plan.totalMass)}</span>
        <span>Скорость: {formatUInt128(plan.effectiveRate)}/ч</span>
        <span>Время: ~{formatCompactDuration(planSeconds)}</span>
      </div>
      {plan.reasons.length > 0 && (
        <div className="reasons">
          {plan.reasons.map((reason) => <div key={reason}>⚠ {reason}</div>)}
        </div>
      )}
      {!confirming ? (
        <button
          className="btn primary full"
          disabled={!plan.canCraft || launching}
          onClick={onConfirm}
        >
          {launching ? 'ЗАПУСК…' : `ЗАПУСТИТЬ ${activeKey.toUpperCase()}`}
        </button>
      ) : (
        <div className="confirm-box craft-confirm" role="region" aria-label="Подтверждение производства">
          <div className="confirm-head">Подтверждение производства: {plan.blueprintName}</div>
          <div className="confirm-list">
            {plan.required.map((item) => (
              <div className="confirm-row" key={item.ledgerId}>
                <img className="inline-icon pixelated" src={substanceIconUrl(item.ledgerId)} width={18} height={18} alt="" />
                <span className="confirm-label"><SubstanceName ledgerId={item.ledgerId} fallbackName={item.name} showId /></span>
                <b className="mono">× {formatUInt128(item.need)}</b>
              </div>
            ))}
            <div className="confirm-row confirm-fuel-row">
              <span className="mini-tag amber">ТОПЛИВО</span>
              <span className="confirm-label"><SubstanceName ledgerId={plan.fuel.substance} fallbackName={plan.fuel.name} showId /></span>
              <b className="mono">~{formatUInt128(planFuelTotal)} ед. · {plan.fuel.perHour}/ч</b>
            </div>
          </div>
          <div className="confirm-meta">Время производства: ~{formatCompactDuration(planSeconds)}</div>
          <div className="confirm-actions">
            <button
              className="btn primary"
              disabled={launching || !plan.canCraft}
              onClick={onLaunch}
            >ПОДТВЕРДИТЬ ЗАПУСК</button>
            <button
              className="btn ghost"
              disabled={launching}
              onClick={onCancel}
            >ОТМЕНА</button>
          </div>
        </div>
      )}
    </div>
  );
}

export function CraftPanel({ entityId, objects }: { entityId: string; objects: OwnedObject[] }) {
  const mechanicVersion = useAppStore((s) => s.mechanicVersion);
  const craftOrder = useAppStore((s) => s.craftOrder);
  const [craftBlueprints, setCraftBlueprints] = useState<Array<{ blueprintId: string; name: string; category: string }>>([]);
  const [craftBlueprintId, setCraftBlueprintId] = useState('');
  const [craftPlan, setCraftPlan] = useState<CraftPlan | null>(null);
  const [planError, setPlanError] = useState('');
  const [craftStatus, setCraftStatus] = useState<CraftStatus | null>(null);
  const [craftStatusAt, setCraftStatusAt] = useState(Date.now());
  const [selectedKey, setSelectedKey] = useState('');
  const [confirming, setConfirming] = useState(false);
  const [launching, setLaunching] = useState(false);

  const object = objects.find((item) => item.id === entityId);
  const craftKeys = (object?.mechanics ?? []).filter((key) => key.startsWith('craft.'));
  const activeKey = craftKeys.includes(selectedKey) ? selectedKey : (craftKeys[0] ?? null);

  useEffect(() => {
    setSelectedKey('');
    setCraftBlueprintId('');
    setConfirming(false);
    setCraftStatus(null);
    setCraftPlan(null);
  }, [entityId]);

  const loadCraftStatus = async (key: string | null) => {
    try {
      const result = await api.craftStatus(entityId, key ?? undefined);
      setCraftStatus(result);
      setCraftStatusAt(Date.now());
    } catch {
      setCraftStatus(null);
    }
  };

  useEffect(() => {
    if (!activeKey) return;
    void api.craftBlueprints().then((data) => {
      setCraftBlueprints(data.blueprints);
      setCraftBlueprintId((prev) => prev || data.blueprints[0]?.blueprintId || '');
    }).catch(() => setCraftBlueprints([]));
    void loadCraftStatus(activeKey);
    const timer = setInterval(() => void loadCraftStatus(activeKey), 3000);
    return () => clearInterval(timer);
    // eslint-disable-next-line react-hooks/exhaustive-deps
  }, [entityId, activeKey, mechanicVersion]);

  useEffect(() => {
    if (!activeKey || !craftBlueprintId) { setCraftPlan(null); return; }
    let cancelled = false;
    const loadPlan = async () => {
      try {
        const result = await api.craftPlan(entityId, craftBlueprintId, activeKey);
        if (!cancelled) { setCraftPlan(result); setPlanError(''); }
      } catch (error) {
        if (!cancelled) { setCraftPlan(null); setPlanError((error as Error).message); }
      }
    };
    void loadPlan();
    return () => { cancelled = true; };
  }, [entityId, activeKey, craftBlueprintId, mechanicVersion]);

  const launch = async () => {
    if (!activeKey || !craftBlueprintId) return;
    setLaunching(true);
    const ok = await craftOrder(entityId, activeKey, craftBlueprintId);
    setLaunching(false);
    if (ok) {
      setConfirming(false);
      await loadCraftStatus(activeKey);
      try {
        setCraftPlan(await api.craftPlan(entityId, craftBlueprintId, activeKey));
      } catch { /* ignore */ }
    }
  };

  const order = craftStatus?.order ?? null;
  const statusLabel = order
    ? (order.blocked ? 'ПАУЗА · НЕТ ТОПЛИВА' : 'ПРОИЗВОДСТВО')
    : 'ГОТОВ';
  const statusClass = order ? (order.blocked ? 'paused' : 'running') : 'ready';

  return (
    <div className="craft-panel">
      <div className="craft-topbar">
        {craftKeys.length > 0 && (
          <div className="craft-station-switch" role="group" aria-label="Станки">
            {craftKeys.map((key) => (
              <button
                key={key}
                type="button"
                className={`chip ${key === activeKey ? 'active' : ''}`}
                onClick={() => { setSelectedKey(key); setConfirming(false); }}
              >{key.replace('craft.', 'СТАНОК ').toUpperCase()}</button>
            ))}
          </div>
        )}
        {activeKey && <span className={`craft-status-pill ${statusClass}`}>{statusLabel}</span>}
      </div>

      {!activeKey && (
        <div className="hint">У выбранного объекта нет свойства craft.t1/t2/t3 — производство недоступно.</div>
      )}

      {activeKey && order && (
        <CraftOrderCard order={order} fetchedAt={craftStatusAt} entityId={entityId} />
      )}

      {activeKey && !order && (
        <>
          <div className="workshop-controls">
            <label className="field-label">ЧЕРТЁЖ ПРОИЗВОДСТВА</label>
            <div className="select-icon-row">
              <img className="inline-icon pixelated" src={entityIconUrl(entityId)} width={22} height={22} alt="" />
              <select
                value={craftBlueprintId}
                onChange={(event) => { setCraftBlueprintId(event.target.value); setConfirming(false); }}
              >
                <option value="">— выберите чертёж —</option>
                {craftBlueprints.map((bp) => (
                  <option key={bp.blueprintId} value={bp.blueprintId}>
                    {bp.name} · {bp.category} · {bp.blueprintId}
                  </option>
                ))}
              </select>
            </div>
          </div>
          {planError && <div className="overlay-error">{planError}</div>}
          {craftPlan && (
            <CraftPlanBlock
              plan={craftPlan}
              activeKey={activeKey}
              launching={launching}
              confirming={confirming}
              onConfirm={() => setConfirming(true)}
              onCancel={() => setConfirming(false)}
              onLaunch={() => void launch()}
            />
          )}
        </>
      )}
    </div>
  );
}
