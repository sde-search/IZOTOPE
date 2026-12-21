import { entityIconUrl } from '../api/icons';
import type { OwnedObject } from '../api/types';
import { formatExact, formatUInt128 } from '../realtime/bigint';
import { shortGlyph } from '../utils/glyphFormat';
import { AssetDetailsPanel } from './AssetDetailsPanel';
import { GlyphCopyButton } from './GlyphCopyButton';
import { MiningSummaryCompact } from './MiningSummary';
import {
  flightSummary,
  miningChannels,
  type AssetDetails,
  type LiveAssetData,
} from './monitorModel';

interface AssetCardProps {
  object: OwnedObject;
  live?: LiveAssetData;
  details?: AssetDetails;
  expanded: boolean;
  onToggle: (id: string) => void;
  nowMs?: number | null;
}

export function AssetCard({
  object,
  live,
  details,
  expanded,
  onToggle,
  nowMs,
}: AssetCardProps) {
  const flight = flightSummary(object, live?.radar, live?.radarFetchedAt, nowMs ?? null);
  const miningStatus = live?.mining ?? details?.mining;
  const miningError = live?.miningError ?? details?.errors?.mining;
  const channels = miningChannels(miningStatus);
  const title = object.displayName || object.name;

  return (
    <article className={`mob-card ${expanded ? 'mob-card-expanded' : ''}`}>
      <div className="mob-card-head">
        <img className="mob-icon" src={entityIconUrl(object.id)} width={40} height={40} alt="" />
        <div className="mob-card-titles">
          <div className="mob-card-name">{title}</div>
          <div className="mob-card-meta">
            <span>{object.templateName}</span>
            <span className="mob-badge">{object.isShip ? 'КОРАБЛЬ' : 'ОБЪЕКТ'}</span>
          </div>
        </div>
        <span className={`mob-status mob-status-${flight.kind}`}>{flight.label}</span>
      </div>

      <div className="mob-glyph-line">
        <span className="mob-glyph-short mono" title={object.glyph}>{shortGlyph(object.glyph)}</span>
        <GlyphCopyButton glyph={object.glyph} />
      </div>

      <div className="mob-flight">
        {flight.inTransit && flight.courseMode && (
          <div>Режим: <span className="mono">{flight.courseMode}</span></div>
        )}
        {flight.inTransit && (flight.targetGlyph || flight.headingDeg != null) && (
          <div>
            {flight.targetGlyph ? (
              <>Цель: <span className="mono" title={flight.targetGlyph}>{shortGlyph(flight.targetGlyph)}</span></>
            ) : (
              <>Азимут: <span className="mono">{flight.headingDeg}°</span></>
            )}
          </div>
        )}
        {flight.speedKnown && (
          <div>Скорость: <span className="mono">{flight.speed} / {flight.maxSpeed} {flight.speedUnit}</span></div>
        )}
        {flight.inTransit && flight.remainingDistance != null && (
          <div title={formatExact(flight.remainingDistance)}>
            Остаток: <span className="mono">{formatUInt128(flight.remainingDistance)} ед.</span>
          </div>
        )}
        {flight.inTransit && !flight.isDrifting && flight.etaText && (
          <div>ETA: <span className="mono">{flight.etaText}</span></div>
        )}
        {flight.isDrifting && <div className="mob-warning">Дрейф: нет топлива</div>}
      </div>

      {object.hasMining && (
        <MiningSummaryCompact channels={channels} hasData={Boolean(miningStatus)} error={miningError} />
      )}

      <button
        className="mob-btn mob-expand-btn"
        type="button"
        aria-expanded={expanded}
        onClick={() => onToggle(object.id)}
      >
        {expanded ? 'СВЕРНУТЬ' : 'ПОДРОБНЕЕ'}
      </button>

      {expanded && <AssetDetailsPanel object={object} live={live} details={details} />}
    </article>
  );
}
