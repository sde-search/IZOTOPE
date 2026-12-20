import type { PolarObserver } from '../api/types';
import { formatUInt128 } from '../realtime/bigint';

export function RadarObserverHud({ observer }: { observer: PolarObserver | null }) {
  if (!observer) return null;
  const speed = observer.maxSpeed ?? 0;
  return (
    <div className="radar-observer">
      <span className="glyph">{observer.currentGlyph}</span>
      <span className={`badge ${observer.inTransit ? 'amber' : ''}`}>
        {observer.inTransit ? `В ПУТИ ${observer.courseMode === 'heading' ? `${observer.headingDeg}°` : 'К ГЛИФУ'}` : 'ДРЕЙФ'}
      </span>
      <span>{speed} {observer.speedUnit || 'ед./ч'}</span>
      {observer.inTransit && observer.remainingDistance && (
        <span>ост. {formatUInt128(observer.remainingDistance)}</span>
      )}
    </div>
  );
}
