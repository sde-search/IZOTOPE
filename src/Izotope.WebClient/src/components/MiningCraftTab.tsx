import { useEffect, useRef, useState } from 'react';
import { api } from '../api/endpoints';
import type {
  CraftPlan, CraftStatus, MiningChannel, MiningStatus, OwnedObject,
} from '../api/types';
import { useAppStore } from '../store';
import { useAnimatedBigInt } from '../hooks/useAnimatedBigInt';
import { formatExact, formatUInt128, parseBigInt } from '../realtime/bigint';
import { craftRemainingSeconds, estimatedFuelTotal, formatCompactDuration } from '../utils/craftTimeMath';
import { entityIconUrl, substanceIconUrl } from '../api/icons';
import { SubstanceName } from './SubstanceName';
import { GlyphTag } from './GlyphTag';

function formatMilliRate(value: string): string {
  const milli = parseBigInt(value);
  const whole = milli / 1000n;
  const frac = milli % 1000n;
  return `${formatUInt128(whole)}.${frac.toString().padStart(3, '0')}`;
}

function MiningChannelCard({
  channel,
  entityId,
  onChanged,
}: {
  channel: MiningChannel;
  entityId: string;
  onChanged: () => void;
}) {
  const saveMiningSettings = useAppStore((s) => s.saveMiningSettings);
  const pending = useAppStore((s) => s.pending);
  const [busy, setBusy] = useState(false);
  const progressAnim = useAnimatedBigInt(channel.progress.permille, 900);

  const apply = async (body: { enabled?: boolean; substance?: number | null }) => {
    setBusy(true);
    const ok = await saveMiningSettings({
      entityId,
      ...body,
      ...(body.substance === null ? { key: channel.key } : {}),
    });
    setBusy(false);
    if (ok) onChanged();
  };

  const blocked = channel.blockedReasons;
  return (
    <div className={`mining-card ${channel.enabled ? '' : 'disabled'}`}>
      <div className="mining-head">
        <div>
          <b>{channel.key}</b>
          <img
            className="inline-icon pixelated"
            src={substanceIconUrl(channel.selectedSubstance ?? channel.powerSubstance)}
            width={18}
            height={18}
            alt=""
          />
          <span className="mini-tag sonar">T{channel.tier}</span>
          <span className={`mini-tag ${channel.enabled ? 'sonar' : 'dim'}`}>{channel.enabled ? 'ВКЛ' : 'ВЫКЛ'}</span>
          {!channel.covered && <span className="mini-tag danger">НЕ ПОКРЫТ</span>}
        </div>
        <button
          className={`btn small ${channel.enabled ? '' : 'primary'}`}
          disabled={busy || pending.some((p) => p.label === 'Настройки добычи')}
          onClick={() => void apply({ enabled: !channel.enabled })}
        >{channel.enabled ? 'ВЫКЛЮЧИТЬ' : 'ВКЛЮЧИТЬ'}</button>
      </div>

      <div className="mining-grid">
        <label className="mining-field">
          <span className="field-label">ДОБЫВАЕМОЕ ВЕЩЕСТВО (1 МАЙНЕР = 1 ВЕЩЕСТВО ТИРА)</span>
          <select
            value={channel.selectedSubstance ?? ''}
            disabled={busy}
            onChange={(event) => {
              const raw = event.target.value;
              void apply({ substance: raw ? Number(raw) : null });
            }}
          >
            <option value="">— не выбрано —</option>
            {channel.allowedSubstances.map((option) => (
              <option key={option.ledgerId} value={option.ledgerId}>
                {option.name} · {option.ledgerId}
              </option>
            ))}
          </select>
          <div className="mining-selected-substance">
            <span className="hint">Выбрано: </span>
            {channel.selectedSubstance != null
              ? <SubstanceName ledgerId={channel.selectedSubstance} fallbackName={channel.selectedSubstanceName ?? undefined} showId />
              : <span className="hint">—</span>}
          </div>
        </label>
        <div className="mining-field">
          <span className="field-label">ЭФФЕКТИВНАЯ СКОРОСТЬ</span>
          <b className="mono">{formatMilliRate(channel.effectiveRateMilliPerHour)} квант/ч</b>
          <small className="hint">номинал {formatUInt128(channel.nominalRatePerHour)} · КПД {channel.efficiencyPermille / 10}% · радиус {channel.radiusDays} дн. ({formatUInt128(channel.radiusUnits)})</small>
        </div>
        <div className="mining-field">
          <span className="field-label">ЦЕЛЬ</span>
          {channel.target ? (
            <>
              <div className="mining-target-line">
                <img className="inline-icon pixelated" src={entityIconUrl(channel.target.id)} width={24} height={24} alt="" />
                <GlyphTag glyph={channel.target.glyph} />
              </div>
              <small className="hint">{channel.target.displayName || channel.target.name} · {channel.target.templateName} · d={formatUInt128(channel.target.distanceUnits)} · {channel.target.inRange ? 'в радиусе' : 'вне радиуса'} · фактор {channel.target.distanceFactorPermille / 10}%</small>
            </>
          ) : <span className="hint">нет разрешённой цели</span>}
        </div>
        <div className="mining-field">
          <span className="field-label">НАЗНАЧЕНИЕ</span>
          <span className="mono">{channel.destination.kind}</span>
          <small className="hint">
            {channel.destination.limited
              ? `лимит ${formatUInt128(channel.destination.used ?? '0')} / ${formatUInt128(channel.destination.capacity ?? '0')}`
              : 'без лимита ёмкости'}
          </small>
        </div>
      </div>

      <div className="mining-progress">
        <div className="tank-meter-head">
          <span>ПРОГРЕСС ДО КВАНТА</span>
          <b className="mono">{(Number(progressAnim) / 10).toFixed(1)}%</b>
        </div>
        <div className="progress">
          <div className="progress-fill sonar" style={{ width: `${Math.max(0, Math.min(100, Number(progressAnim) / 10))}%` }} />
        </div>
      </div>

      {blocked.length > 0 && (
        <div className="blocked-reasons">
          {blocked.map((reason) => <span className="mini-tag amber" key={reason}>{reason}</span>)}
        </div>
      )}
    </div>
  );
}

function CraftOrderCard({
  order,
  fetchedAt,
  tickUnit,
}: {
  order: NonNullable<CraftStatus['order']>;
  fetchedAt: number;
  tickUnit?: string;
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
  void tickUnit;

  return (
    <div className={`order-card ${order.blocked ? 'blocked' : ''}`}>
      <div className="order-head">
        <b>{order.name}</b>
        <span className="glyph">{order.blueprintId}</span>
      </div>
      <div className="progress">
        <div className="progress-fill amber" style={{ width: `${Math.min(100, percent)}%` }} />
      </div>
      <div className="order-meta mono">
        <span title={formatExact(animatedProgress.toString())}>{formatUInt128(animatedProgress)}</span>
        <span>/ {formatUInt128(order.totalMass)}</span>
        <span>осталось {formatUInt128(order.remainingMass)}</span>
      </div>
      <div className="order-timer">
        до окончания: <b>{formatCompactDuration(left)}</b>
        <span className="hint">({order.effectiveRate} /ч · осталось {formatUInt128(order.remainingMass)}</span>
        <span className="hint"> · ~{formatUInt128(fuelEstimate)} ед. топлива)</span>
      </div>
      <div className="craft-fuel-row">
        <span>
          <img className="inline-icon pixelated" src={substanceIconUrl(101)} width={18} height={18} alt="" />
          Топливо: <SubstanceName ledgerId={101} fallbackName="Protium" showId /> <b>{formatUInt128(order.fuelAvailable)}</b> · расход {order.fuelPerHour}/ч
        </span>
        {order.blocked && <span className="mini-tag danger">СТОИТ: {order.blockReason}</span>}
      </div>
    </div>
  );
}

export function MiningCraftTab({ entityId, objects, mode = 'both' }: { entityId: string; objects: OwnedObject[]; mode?: 'both' | 'mining' | 'craft' }) {
  const mechanicVersion = useAppStore((s) => s.mechanicVersion);
  const craftOrder = useAppStore((s) => s.craftOrder);
  const [subTab, setSubTab] = useState<'mining' | 'craft'>(mode === 'craft' ? 'craft' : 'mining');
  const [mining, setMining] = useState<MiningStatus | null>(null);
  const [craftStatus, setCraftStatus] = useState<CraftStatus | null>(null);
  const [craftStatusAt, setCraftStatusAt] = useState(Date.now());
  const [craftBlueprints, setCraftBlueprints] = useState<Array<{ blueprintId: string; name: string; category: string }>>([]);
  const [craftBlueprintId, setCraftBlueprintId] = useState('');
  const [craftPlan, setCraftPlan] = useState<CraftPlan | null>(null);
  const [planError, setPlanError] = useState('');
  const [launching, setLaunching] = useState(false);
  const miningTimer = useRef<number | null>(null);

  const object = objects.find((item) => item.id === entityId);
  const craftKey = object?.mechanics.find((key) => key.startsWith('craft.')) ?? null;

  const loadMining = async () => {
    try {
      const result = await api.miningStatus(entityId);
      setMining(result);
    } catch {
      setMining(null);
    }
  };

  const loadCraftStatus = async () => {
    try {
      const result = await api.craftStatus(entityId);
      setCraftStatus(result);
      setCraftStatusAt(Date.now());
    } catch {
      setCraftStatus(null);
    }
  };

  useEffect(() => {
    void loadMining();
    if (miningTimer.current) clearInterval(miningTimer.current);
    miningTimer.current = window.setInterval(() => void loadMining(), 3000);
    return () => { if (miningTimer.current) clearInterval(miningTimer.current); };
    // eslint-disable-next-line react-hooks/exhaustive-deps
  }, [entityId, mechanicVersion]);

  useEffect(() => {
    if (!craftKey) return;
    void api.craftBlueprints().then((data) => {
      setCraftBlueprints(data.blueprints);
      setCraftBlueprintId((prev) => prev || data.blueprints[0]?.blueprintId || '');
    }).catch(() => setCraftBlueprints([]));
    void loadCraftStatus();
    const timer = setInterval(() => void loadCraftStatus(), 3000);
    return () => clearInterval(timer);
    // eslint-disable-next-line react-hooks/exhaustive-deps
  }, [entityId, craftKey, mechanicVersion]);

  useEffect(() => {
    if (!craftKey || !craftBlueprintId) { setCraftPlan(null); return; }
    let cancelled = false;
    const loadPlan = async () => {
      try {
        const result = await api.craftPlan(entityId, craftBlueprintId);
        if (!cancelled) { setCraftPlan(result); setPlanError(''); }
      } catch (error) {
        if (!cancelled) { setCraftPlan(null); setPlanError((error as Error).message); }
      }
    };
    void loadPlan();
    return () => { cancelled = true; };
  }, [entityId, craftKey, craftBlueprintId, mechanicVersion]);

  const launch = async () => {
    if (!craftKey || !craftBlueprintId) return;
    setLaunching(true);
    const ok = await craftOrder(entityId, craftKey, craftBlueprintId);
    setLaunching(false);
    if (ok) {
      await loadCraftStatus();
      try {
        setCraftPlan(await api.craftPlan(entityId, craftBlueprintId));
      } catch { /* ignore */ }
    }
  };

  const showMining = mode === 'mining' || (mode === 'both' && subTab === 'mining');
  const showCraft = mode === 'craft' || (mode === 'both' && subTab === 'craft');

  return (
    <div className="mining-craft-tab">
      {mode === 'both' && (
        <div className="sub-tabs">
          <button className={`tab-btn ${subTab === 'mining' ? 'active' : ''}`} onClick={() => setSubTab('mining')}>ДОБЫЧА · MINING.T1–T3</button>
          <button className={`tab-btn ${subTab === 'craft' ? 'active' : ''}`} onClick={() => setSubTab('craft')}>КРАФТ · CRAFT.T1–T3</button>
        </div>
      )}

      {showMining && (
        <div className="mining-list">
          {!mining && <div className="hint">У объекта нет каналов добычи или статус недоступен.</div>}
          {mining && mining.channels.length === 0 && <div className="hint">У объекта нет свойств mining.t1/t2/t3.</div>}
          {mining?.channels.map((channel) => (
            <MiningChannelCard
              key={channel.key}
              channel={channel}
              entityId={entityId}
              onChanged={() => void loadMining()}
            />
          ))}
        </div>
      )}

      {showCraft && (
        <div className="craft-panel">
          {!craftKey && <div className="hint">У выбранного объекта нет свойства craft.t1/t2/t3 — производство недоступно.</div>}
          {craftKey && (
            <>
              <div className="workshop-controls">
                <label className="field-label">СТАНОК {craftKey} · ЧЕРТЁЖ ПРОИЗВОДСТВА</label>
                <div className="select-icon-row">
                  <img className="inline-icon pixelated" src={entityIconUrl(entityId)} width={22} height={22} alt="" />
                  <select value={craftBlueprintId} onChange={(event) => setCraftBlueprintId(event.target.value)}>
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
              {craftStatus?.order && (
                <div className="workshop-card">
                  <div className="workshop-card-head">АКТИВНОЕ ПРОИЗВОДСТВО</div>
                  <CraftOrderCard order={craftStatus.order} fetchedAt={craftStatusAt} />
                </div>
              )}
              {craftPlan && (
                <div className="construction-grid">
                  <div className="workshop-card">
                    <div className="workshop-card-head">ПЛАН · {craftPlan.blueprintName}</div>
                    <table className="data-table">
                      <thead><tr><th>Вещество</th><th>Нужно</th><th>В трюме</th><th>Статус</th></tr></thead>
                      <tbody>
                        {craftPlan.required.map((item) => (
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
                      </tbody>
                    </table>
                    <div className="plan-meta">
                      <span className={`mini-tag ${craftPlan.canCraft ? 'sonar' : 'amber'}`}>
                        {craftPlan.canCraft ? 'ГОТОВО К ЗАПУСКУ' : 'НЕЛЬЗЯ ЗАПУСТИТЬ'}
                      </span>
                      <span>Масса: {formatUInt128(craftPlan.totalMass)}</span>
                      <span>Скорость: {formatUInt128(craftPlan.effectiveRate)}/ч</span>
                      <span>
                        Время: ~{formatCompactDuration(craftRemainingSeconds(craftPlan.totalMass, craftPlan.effectiveRate))}
                      </span>
                      <span>
                        <img className="inline-icon pixelated" src={substanceIconUrl(craftPlan.fuel.substance)} width={18} height={18} alt="" />
                        Топливо: <SubstanceName ledgerId={craftPlan.fuel.substance} fallbackName={craftPlan.fuel.name} /> {formatUInt128(craftPlan.fuel.available)} · ~{formatUInt128(estimatedFuelTotal(craftRemainingSeconds(craftPlan.totalMass, craftPlan.effectiveRate), craftPlan.fuel.perHour))} ед. (ставка {craftPlan.fuel.perHour}/ч)
                      </span>
                    </div>
                    {craftPlan.reasons.length > 0 && (
                      <div className="reasons">
                        {craftPlan.reasons.map((reason) => <div key={reason}>⚠ {reason}</div>)}
                      </div>
                    )}
                    <button
                      className="btn primary full"
                      disabled={!craftPlan.canCraft || launching}
                      onClick={() => void launch()}
                    >
                      {launching ? 'ЗАПУСК…' : `ЗАПУСТИТЬ ${craftKey.toUpperCase()}`}
                    </button>
                  </div>
                  <div className="workshop-card">
                    <div className="workshop-card-head">ТОПЛИВО И ПРОГРЕСС</div>
                    <div className="hint">
                      Производство жжёт <SubstanceName ledgerId={101} fallbackName="Protium" showId /> → <SubstanceName ledgerId={216} fallbackName="шлак" showId /> 1:1. При отсутствии топлива станок стоит
                      и не списывает прогресс. Прогресс обновляется на каждом тике 1 Гц и интерполируется BigInt.
                    </div>
                    <div className="entropy-sink">
                      <span className="metric-label">ТЕКУЩИЙ СТАТУС</span>
                      <b className="mono">{craftStatus?.order ? (craftStatus.order.blocked ? 'СТОИТ' : 'РАБОТАЕТ') : 'СВОБОДЕН'}</b>
                    </div>
                  </div>
                </div>
              )}
            </>
          )}
        </div>
      )}
    </div>
  );
}
