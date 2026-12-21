import { formatExact, formatUInt128 } from '../realtime/bigint';
import { miningChannels, type AssetDetails, type LiveAssetData } from './monitorModel';

interface MiningDetailsProps {
  details?: AssetDetails;
  live?: LiveAssetData;
}

export function MiningDetails({ details, live }: MiningDetailsProps) {
  const status = details?.mining ?? live?.mining;
  const error = details?.errors?.mining ?? live?.miningError;
  const loading = details?.loading ?? true;
  const channels = miningChannels(status);
  return (
    <section className="mob-detail-section">
      <div className="mob-section-label">ДОБЫЧА</div>
      {!status && error && <div className="mob-error-inline">{error}</div>}
      {status && error && <div className="mob-error-inline">{error}</div>}
      {!status && !error && <div className="mob-muted">{loading ? 'загрузка…' : 'нет данных'}</div>}
      {status && channels.length === 0 && <div className="mob-muted">каналы не найдены</div>}
      {channels.map((summary) => {
        const channel = summary.channel;
        const target = channel.target ?? null;
        const destination = channel.destination;
        return (
          <div className="mob-mining-detail" key={summary.key}>
            <div className="mob-mining-head">
              <b className="mono">{summary.key} · T{summary.tier}</b>
              <span className={`mob-mini ${summary.enabled ? 'mob-mini-on' : 'mob-mini-off'}`}>
                {summary.enabled ? 'ВКЛ' : 'ВЫКЛ'}
              </span>
            </div>
            <div>Покрытие: {summary.covered ? 'да' : 'нет'} · КПД: <span className="mono">{summary.efficiencyText}</span></div>
            <div>Вещество: <b>{summary.selectedSubstanceName || 'не выбрано'}</b></div>
            <div>Допустимые: {summary.allowedSubstanceNames.length > 0 ? summary.allowedSubstanceNames.join(', ') : '—'}</div>
            {target ? (
              <div className="mob-target-block">
                <div>Цель: <b>{summary.targetName}</b> ({summary.targetTemplateName}) · id <span className="mono">{target.id}</span></div>
                <div className="mono mob-wrap">{target.glyph}</div>
                <div>
                  Дистанция: <span className="mono">{formatExact(target.distanceUnits)}</span> ед. · {target.inRange ? 'в радиусе' : 'вне радиуса'}
                  {' · '}коэффициент <span className="mono">{summary.distanceFactorPermille ?? 0}‰</span>
                </div>
              </div>
            ) : (
              <div className="mob-muted">Цель: нет цели</div>
            )}
            <div>Прогресс: <span className="mono">{summary.progressText}</span></div>
            <div>
              Ставка: эффективная <span className="mono">{summary.effectiveRateText}</span> квант/ч
              {' · '}номинал <span className="mono">{formatUInt128(summary.nominalRatePerHour)}</span> квант/ч
            </div>
            <div>
              Назначение: <span className="mono">{destination.kind}</span>
              {destination.limited
                ? ` · лимит ${formatUInt128(destination.used ?? '0')} / ${formatUInt128(destination.capacity ?? '0')} (свободно ${formatUInt128(destination.free ?? '0')})`
                : ' · без лимита'}
            </div>
            <div>
              Причины: <span className={summary.blockedLabels.length > 0 ? 'mob-warning' : 'mob-ok'}>{summary.statusText}</span>
            </div>
          </div>
        );
      })}
    </section>
  );
}
