import { useEffect, useState } from 'react';
import { useAppStore } from '../store';

const MODES = [
  { key: 'silence', label: 'МОЛЧАНИЕ', hint: 'Полная скрытность, 0% доп. расхода' },
  { key: 'receive', label: 'ПРИЁМ', hint: 'Слушать эфир, +3% к расходу' },
  { key: 'transmit', label: 'ПЕРЕДАЧА', hint: 'Запуск импульса и чата' },
  { key: 'radar-passive', label: 'ПАССИВ', hint: 'Пассивный радар, слушает космос' },
  { key: 'radar-active', label: 'АКТИВ', hint: 'Дуплекс: импульс + приём (только на стоянке), +3%' },
];

export function AntennaSwitch() {
  const antenna = useAppStore((s) => s.antenna);
  const radarAntenna = useAppStore((s) => s.radar?.observer.antenna);
  const entityId = useAppStore((s) => s.selectedEntityId);
  const pending = useAppStore((s) => s.pending);
  const setAntennaMode = useAppStore((s) => s.setAntennaMode);
  const refreshAntenna = useAppStore((s) => s.refreshAntenna);
  const timeOffsetMs = useAppStore((s) => s.timeOffsetMs);
  const [now, setNow] = useState(() => Date.now());

  useEffect(() => {
    const timer = setInterval(() => setNow(Date.now()), 250);
    return () => clearInterval(timer);
  }, []);

  const offlineUntil = antenna?.offlineUntilUtc ? Date.parse(antenna.offlineUntilUtc) : 0;
  const remainingMs = offlineUntil ? Math.max(0, offlineUntil - (now + timeOffsetMs)) : 0;
  const rebuilding = Boolean(antenna && (!antenna.online || remainingMs > 0));
  const busy = pending.some((item) => item.label.startsWith('Антенна'));

  useEffect(() => {
    if (rebuilding && remainingMs === 0 && antenna?.offlineUntilUtc) {
      void refreshAntenna();
    }
  }, [rebuilding, remainingMs, antenna?.offlineUntilUtc, refreshAntenna]);

  const modeIndex = Math.max(0, MODES.findIndex((m) => m.key === antenna?.mode));
  const current = MODES[modeIndex] ?? MODES[0];

  return (
    <section className="dock-panel antenna-panel">
      <div className="panel-head">
        <span className="panel-index">03</span>
        <span>АНТЕННА</span>
        <span className={`mini-tag ${rebuilding ? 'amber' : antenna?.online ? 'sonar' : 'dim'}`}>
          {rebuilding ? 'ПЕРЕСТРОЙКА' : antenna?.online ? 'ONLINE' : 'OFFLINE'}
        </span>
      </div>
      <div className="antenna-body">
        <div className="antenna-mode-label">
          <b>{current.label}</b>
          <span className="hint">{current.hint}</span>
        </div>
        <div className="antenna-track" role="tablist" aria-label="Режим антенны">
          <div className="antenna-track-rail">
            <div className="antenna-track-fill" style={{ width: `${(modeIndex / (MODES.length - 1)) * 100}%` }} />
          </div>
          {MODES.map((mode, index) => (
            <button
              key={mode.key}
              role="tab"
              aria-selected={antenna?.mode === mode.key}
              className={`antenna-stop ${antenna?.mode === mode.key ? 'active' : ''} ${index <= modeIndex ? 'passed' : ''}`}
              title={mode.hint}
              disabled={!entityId || busy}
              onClick={() => entityId && void setAntennaMode(entityId, mode.key)}
            >
              <i className="antenna-dot" />
              <span>{index + 1}</span>
            </button>
          ))}
        </div>
        <div className="antenna-readout">
          <span className="glyph">{antenna?.mode ?? '—'}</span>
          {rebuilding ? (
            <span className="countdown amber mono">
              ПЕРЕСТРОЙКА {Math.ceil(remainingMs / 1000)} с
            </span>
          ) : (
            <span className="hint">канал готов</span>
          )}
          {radarAntenna?.exposed && <span className="mini-tag danger">РАДИОЗАМЕТЕН</span>}
          {radarAntenna?.listening && <span className="mini-tag sonar">СЛУШАЕТ</span>}
        </div>
        <div className="progress thin">
          <div
            className="progress-fill amber"
            style={{ width: `${rebuilding ? Math.min(100, (remainingMs / 30_000) * 100) : 100}%` }}
          />
        </div>
      </div>
    </section>
  );
}
