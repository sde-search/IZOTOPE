import type { EventRow } from '../api/types';
import { formatDateTime } from './monitorFormat';

interface EventsPanelProps {
  events: EventRow[];
  error: string | null;
}

export function EventsPanel({ events, error }: EventsPanelProps) {
  return (
    <section className="mob-events" aria-label="События">
      {error && (
        <div className="mob-events-error mob-error-inline" role="alert">
          {error}
        </div>
      )}
      {events.length === 0 ? (
        <div className="mob-empty">Событий нет.</div>
      ) : (
        <ul className="mob-event-list">
          {events.map((event) => (
            <li key={event.id} className="mob-event">
              <div className="mob-event-head">
                <span className="mob-event-kind">{event.kind}</span>
                <span className="mob-event-time mono">{formatDateTime(event.createdAt)}</span>
              </div>
              <div className="mob-event-message mob-wrap">{event.message}</div>
              <div className="mob-event-turn mono">Ход #{event.turn}</div>
            </li>
          ))}
        </ul>
      )}
    </section>
  );
}
