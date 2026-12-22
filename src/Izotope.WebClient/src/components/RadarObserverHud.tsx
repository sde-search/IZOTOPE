import type { PolarObserver } from '../api/types';
import { formatUInt128 } from '../realtime/bigint';
import { observerSpeedView, planetPositionLabel } from '../radar/shipStatusMath';
import { useAppStore } from '../store';
import { GlyphTag } from './GlyphTag';

export function RadarObserverHud({ observer }: { observer: PolarObserver | null }) {
  const objects = useAppStore((s) => s.objects);
  if (!observer) return null;
  const speed = observerSpeedView(observer);
  const heading = observer.inTransit && observer.headingDeg != null
    ? ` · ${observer.headingDeg}°`
    : '';
  const object = objects.find((item) => item.id === observer.entityId) ?? null;
  const planetLabel = planetPositionLabel(observer.planetStatus, observer.planetName);
  const drifting = Boolean(observer.isDrifting);
  const badgeText = drifting
    ? 'ДРЕЙФ'
    : observer.inTransit
      ? `В ПУТИ${heading}`
      : object?.hasMining
        ? 'ДОБЫЧА'
        : object?.hasAi
          ? 'АКТИВЕН'
          : 'СТОЯНКА';
  const badgeTone = drifting ? 'danger' : observer.inTransit ? 'amber' : object?.hasMining || object?.hasAi ? 'sonar' : '';
  return (
    <div className="radar-observer">
      <span className="glyph"><GlyphTag glyph={observer.currentGlyph} /></span>
      <span className={`badge ${badgeTone}`}>
        {badgeText}
      </span>
      {planetLabel && (
        <span className="badge sonar planet-status-badge" data-planet-status={observer.planetStatus}>
          {planetLabel}
        </span>
      )}
      <span>
        {speed.current} {observer.speedUnit || 'ед./ч'}
        {!speed.inTransit && speed.max > 0 ? ` · макс. ${speed.max}` : ''}
      </span>
      {observer.inTransit && observer.remainingDistance && (
        <span>ост. {formatUInt128(observer.remainingDistance)}</span>
      )}
    </div>
  );
}
