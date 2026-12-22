import { formatExact, formatUInt128 } from '../realtime/bigint';
import type { MiningChannelSummary } from './monitorModel';

interface MiningSummaryCompactProps {
  channels: MiningChannelSummary[];
  hasData: boolean;
  error?: string;
}

export function MiningSummaryCompact({ channels, hasData, error }: MiningSummaryCompactProps) {
  return (
    <div className="mob-mining">
      <div className="mob-section-label">ДОБЫЧА</div>
      {!hasData && error && <div className="mob-error-inline">{error}</div>}
      {!hasData && !error && <div className="mob-muted">нет данных</div>}
      {hasData && channels.length === 0 && <div className="mob-muted">каналы не найдены</div>}
      {channels.map((channel) => (
        <div className="mob-mining-row" key={channel.key}>
          <div className="mob-mining-head">
            <span className="mono">{channel.key} · T{channel.tier}</span>
            <span className={`mob-mini ${channel.enabled ? 'mob-mini-on' : 'mob-mini-off'}`}>
              {channel.enabled ? 'ВКЛ' : 'ВЫКЛ'}
            </span>
          </div>
          <div>Вещество: <b>{channel.selectedSubstanceName || 'не выбрано'}</b></div>
          <div>
            Цель: {channel.targetGlyph
              ? `${channel.targetShortGlyph} · ${formatExact(channel.distanceUnits ?? 0)} ед. · ${channel.inRange ? 'в радиусе' : 'вне радиуса'}`
              : 'нет цели'}
          </div>
          <div>
            Прогресс: <span className="mono">{channel.progressText}</span>
            {' · '}Ставка: <span className="mono">{channel.effectiveRateText}</span> квант/ч
            {' '}(номинал {formatUInt128(channel.nominalRatePerHour)})
          </div>
          <div>
            Причины: <span className={channel.blockedLabels.length > 0 ? 'mob-warning' : 'mob-ok'}>{channel.statusText}</span>
          </div>
        </div>
      ))}
    </div>
  );
}
