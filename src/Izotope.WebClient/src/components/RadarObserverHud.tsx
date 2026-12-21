import type { PolarObserver } from '../api/types';
import { formatUInt128 } from '../realtime/bigint';
import { observerSpeedView } from '../radar/shipStatusMath';

export function RadarObserverHud({ observer }: { observer: PolarObserver | null }) {
  if (!observer) return null;
  const speed = observerSpeedView(observer);
  const heading = observer.inTransit && observer.headingDeg != null
    ? ` · ${observer.headingDeg}°`
    : '';
  return (
    <div className="radar-observer">
      <span className="glyph">{observer.currentGlyph}</span>
      <span className={`badge ${observer.inTransit ? 'amber' : ''}`}>
        {observer.inTransit ? `В ПУТИ${heading}` : 'ДРЕЙФ'}
      </span>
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
