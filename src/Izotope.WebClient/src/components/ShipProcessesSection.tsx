import type { AiStatus, ConstructionStatus, CraftStatus, MiningStatus } from '../api/types';
import { useAppStore } from '../store';
import { parseBigInt } from '../realtime/bigint';
import { craftRemainingSeconds, formatCompactDuration } from '../utils/craftTimeMath';
import { formatShortDuration } from '../radar/shipStatusMath';
import { SubstanceName } from './SubstanceName';

function formatMilliRate(value: string): string {
  const milli = parseBigInt(value);
  const whole = milli / 1000n;
  const frac = milli % 1000n;
  return `${whole.toString()}.${frac.toString().padStart(3, '0')}`;
}

function tickSeconds(unit: string): bigint {
  return unit === 'day' ? 86_400n : 3_600n;
}

function percentOf(progress: string, totalMass: string): number {
  const total = parseBigInt(totalMass);
  if (total <= 0n) return 0;
  const done = parseBigInt(progress);
  return Math.max(0, Math.min(100, Number((done * 1000n) / total) / 10));
}

interface Props {
  mining: MiningStatus | null;
  construction: ConstructionStatus | null;
  craft: CraftStatus | null;
  ai: AiStatus | null;
  fetchedAt: number;
  now: number;
  miningBusy: boolean;
  aiBusy: boolean;
  onToggleMining: () => void;
  onToggleAi: () => void;
}

export function ShipProcessesSection({
  mining,
  construction,
  craft,
  ai,
  fetchedAt,
  now,
  miningBusy,
  aiBusy,
  onToggleMining,
  onToggleAi,
}: Props) {
  const openModule = useAppStore((s) => s.openModule);
  const channels = mining?.channels ?? [];
  const activeMining = channels.filter((channel) => channel.enabled);
  const focusMining = activeMining[0] ?? channels[0] ?? null;
  const craftOrder = craft?.order ?? null;
  const constructionOrder = construction?.orders[0] ?? null;
  const aiProgram = Boolean(ai?.program);
  const aiRunning = Boolean(aiProgram && ai?.enabled && ai?.status !== 'paused');

  const craftLeft = craftOrder && fetchedAt > 0
    ? (() => {
        const total = craftRemainingSeconds(craftOrder.remainingMass, craftOrder.effectiveRate);
        if (total == null) return null;
        const elapsed = BigInt(Math.max(0, Math.floor((now - fetchedAt) / 1000)));
        return total > elapsed ? total - elapsed : 0n;
      })()
    : null;

  const constructionLeft = constructionOrder
    && constructionOrder.remainingTicks.trim() !== ''
    && fetchedAt > 0
    ? (() => {
        const remaining = parseBigInt(constructionOrder.remainingTicks);
        const total = remaining * tickSeconds(construction?.tickUnit ?? 'hour');
        const elapsed = BigInt(Math.max(0, Math.floor((now - fetchedAt) / 1000)));
        return total > elapsed ? total - elapsed : 0n;
      })()
    : null;

  return (
    <div className="ship-section ship-processes-section">
      <div className="ship-section-head">АКТИВНЫЕ ПРОЦЕССЫ</div>

      <div className="ship-process">
        <div className="ship-process-head">
          <button className="process-link" onClick={() => openModule('mining')}>ДОБЫЧА →</button>
          <button className="btn small" disabled={!focusMining || miningBusy} onClick={onToggleMining}>
            {focusMining?.enabled ? 'ВЫКЛ' : 'ВКЛ'}
          </button>
        </div>
        {focusMining ? (
          <>
            <div className="ship-kv">
              <span>{focusMining.key}</span>
              <b>
                {focusMining.selectedSubstance != null
                  ? <SubstanceName ledgerId={focusMining.selectedSubstance} fallbackName={focusMining.selectedSubstanceName ?? undefined} />
                  : (focusMining.selectedSubstanceName ?? 'вещество не выбрано')}
              </b>
            </div>
            <div className="ship-kv">
              <span>Темп</span>
              <b>{formatMilliRate(focusMining.effectiveRateMilliPerHour)}/ч</b>
            </div>
            <div className="progress thin">
              <div
                className="progress-fill sonar"
                style={{ width: `${Math.max(0, Math.min(100, focusMining.progress.permille / 10))}%` }}
              />
            </div>
            {focusMining.blockedReasons.length > 0 && (
              <div className="ship-reasons">{focusMining.blockedReasons.join(' · ')}</div>
            )}
          </>
        ) : <div className="hint">Нет данных добычи.</div>}
      </div>

      <div className="ship-process">
        <div className="ship-process-head">
          <button className="process-link" onClick={() => openModule('craft')}>КРАФТ →</button>
        </div>
        {craftOrder ? (
          <>
            <div className="ship-kv"><span>{craftOrder.blueprintId}</span><b>{craftOrder.name}</b></div>
            <div className="progress thin">
              <div className="progress-fill violet" style={{ width: `${percentOf(craftOrder.progress, craftOrder.totalMass)}%` }} />
            </div>
            <div className="ship-kv">
              <span>Осталось</span>
              <b>{formatCompactDuration(craftLeft)}{craftOrder.blocked ? ' · СТОП' : ''}</b>
            </div>
          </>
        ) : <div className="hint">Станок не производит.</div>}
      </div>

      <div className="ship-process">
        <div className="ship-process-head">
          <button className="process-link" onClick={() => openModule('construction')}>СТРОЙКА →</button>
        </div>
        {constructionOrder ? (
          <>
            <div className="ship-kv"><span>{constructionOrder.blueprintId}</span><b>{constructionOrder.name}</b></div>
            <div className="progress thin">
              <div
                className="progress-fill amber"
                style={{ width: `${percentOf(constructionOrder.progress, constructionOrder.totalMass)}%` }}
              />
            </div>
            <div className="ship-kv">
              <span>До окончания</span>
              <b>{constructionLeft == null ? '—' : formatShortDuration(constructionLeft)}</b>
            </div>
          </>
        ) : <div className="hint">Очередь пуста.</div>}
      </div>

      <div className="ship-process">
        <div className="ship-process-head">
          <button className="process-link" onClick={() => openModule('ai')}>ИИ →</button>
          <button className="btn small" disabled={!aiProgram || aiBusy} onClick={onToggleAi}>
            {aiRunning ? 'ПАУЗА' : 'ПУСК'}
          </button>
        </div>
        {ai?.program ? (
          <>
            <div className="ship-kv">
              <span>Статус</span>
              <b className={aiRunning ? 'sonar-text' : 'amber-text'}>{aiRunning ? 'RUNNING' : 'PAUSED'}</b>
            </div>
            <div className="ship-kv">
              <span>Шаг</span>
              <b>{Math.min(ai.stepsTotal, ai.stepIndex + 1)}/{ai.stepsTotal}: {(ai.currentStep?.type ?? '—').toUpperCase()}</b>
            </div>
            <div className="ship-hint-line">{ai.status}{ai.message ? ` · ${ai.message}` : ''}</div>
          </>
        ) : <div className="hint">Программа ИИ не задана.</div>}
      </div>
    </div>
  );
}
