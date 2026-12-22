import { useEffect, useRef, useState } from 'react';
import { api } from '../api/endpoints';
import type { MiningChannel, MiningStatus, OwnedObject } from '../api/types';
import { useAppStore } from '../store';
import { useAnimatedBigInt } from '../hooks/useAnimatedBigInt';
import { formatUInt128, parseBigInt } from '../realtime/bigint';
import { entityIconUrl, substanceIconUrl } from '../api/icons';
import { SubstanceName } from './SubstanceName';
import { GlyphTag } from './GlyphTag';
import { CraftPanel } from './CraftPanel';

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

export function MiningCraftTab({ entityId, objects, mode = 'both' }: { entityId: string; objects: OwnedObject[]; mode?: 'both' | 'mining' | 'craft' }) {
  const mechanicVersion = useAppStore((s) => s.mechanicVersion);
  const [subTab, setSubTab] = useState<'mining' | 'craft'>(mode === 'craft' ? 'craft' : 'mining');
  const [mining, setMining] = useState<MiningStatus | null>(null);
  const miningTimer = useRef<number | null>(null);

  const loadMining = async () => {
    try {
      const result = await api.miningStatus(entityId);
      setMining(result);
    } catch {
      setMining(null);
    }
  };

  useEffect(() => {
    void loadMining();
    if (miningTimer.current) clearInterval(miningTimer.current);
    miningTimer.current = window.setInterval(() => void loadMining(), 3000);
    return () => { if (miningTimer.current) clearInterval(miningTimer.current); };
    // eslint-disable-next-line react-hooks/exhaustive-deps
  }, [entityId, mechanicVersion]);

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
      {showCraft && <CraftPanel entityId={entityId} objects={objects} />}
    </div>
  );
}
