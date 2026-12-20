import { useEffect, useState } from 'react';
import { useAppStore } from '../store';

function formatUtc(ms: number): string {
  return new Date(ms).toISOString().slice(11, 19) + ' UTC';
}

export function TopBar() {
  const sessionMe = useAppStore((s) => s.sessionMe);
  const connectionStatus = useAppStore((s) => s.connectionStatus);
  const connectionDetail = useAppStore((s) => s.connectionDetail);
  const clock = useAppStore((s) => s.clock);
  const overview = useAppStore((s) => s.overview);
  const timeOffsetMs = useAppStore((s) => s.timeOffsetMs);
  const rttMs = useAppStore((s) => s.rttMs);
  const overlay = useAppStore((s) => s.overlay);
  const setOverlay = useAppStore((s) => s.setOverlay);
  const pending = useAppStore((s) => s.pending);
  const soundMuted = useAppStore((s) => s.soundMuted);
  const soundVolume = useAppStore((s) => s.soundVolume);
  const setSoundMuted = useAppStore((s) => s.setSoundMuted);
  const setSoundVolume = useAppStore((s) => s.setSoundVolume);
  const logout = useAppStore((s) => s.logout);
  const [now, setNow] = useState(() => Date.now());

  useEffect(() => {
    const timer = setInterval(() => setNow(Date.now()), 500);
    return () => clearInterval(timer);
  }, []);

  const serverNow = now + timeOffsetMs;
  const nextMs = clock?.nextTickUtc ? Date.parse(clock.nextTickUtc) : 0;
  const secondsLeft = nextMs ? Math.max(0, Math.ceil((nextMs - serverNow) / 1000)) : null;
  const balanced = overview?.conservationSummary?.isBalanced;
  const metrics = clock?.metrics;
  const liveLabel = connectionStatus === 'live'
    ? 'LIVE'
    : connectionStatus === 'connecting'
      ? 'CONNECT'
      : connectionStatus === 'syncing'
        ? 'SYNCING'
        : 'OFFLINE';

  return (
    <header className="topbar">
      <div className="topbar-brand">
        <span className="brand-mark">IZOTOPE</span>
        <span className="brand-sub">TACTICAL BRIDGE · /app/</span>
      </div>

      <div className="topbar-metrics">
        <div className="metric-cell">
          <span className="metric-label">ХОД</span>
          <b className="metric-value">#{clock?.currentTurn ?? '—'}</b>
        </div>
        <div className="metric-cell">
          <span className="metric-label">СЕРВЕР</span>
          <b className="metric-value mono">{formatUtc(serverNow)}</b>
        </div>
        <div className="metric-cell">
          <span className="metric-label">ДО ТИКА</span>
          <b className="metric-value mono">
            {secondsLeft == null ? '—' : `${secondsLeft} с · dt ${clock?.dtSeconds ?? 1}с`}
          </b>
        </div>
        <div className="metric-cell wide">
          <span className="metric-label">ТИК · {clock?.simulationMode ?? '—'}</span>
          <b className="metric-value mono">
            {metrics
              ? `${metrics.lastTickMs} ms · p95 ${metrics.p95TickMs.toFixed(1)} · active ${metrics.activeEntities}`
              : '—'}
          </b>
        </div>
        <div className="metric-cell">
          <span className="metric-label">RTT</span>
          <b className="metric-value mono">{rttMs ? `${rttMs.toFixed(0)} ms` : '—'}</b>
        </div>
      </div>

      <div className="topbar-status">
        <span
          className={`conn-pill ${connectionStatus}`}
          title={connectionDetail || (connectionStatus === 'live' ? 'SignalR подключён; clock.tick приходит раз в 5с' : connectionDetail)}
        >
          <i className="led" /> {liveLabel}
        </span>
        <span className={`law-pill ${balanced === true ? 'ok' : balanced === false ? 'bad' : ''}`}>
          ЗАКОН СОХРАНЕНИЯ: {balanced === true ? 'OK' : balanced === false ? 'ДИСБАЛАНС' : '—'}
        </span>
        {pending.length > 0 && (
          <span className="pending-pill" title={pending.map((p) => p.label).join(', ')}>
            PENDING ×{pending.length}
          </span>
        )}
      </div>

      <nav className="topbar-overlays">
        <button className={`tab-btn ${overlay === 'bridge' ? 'active' : ''}`} onClick={() => setOverlay('bridge')}>[МОСТИК]</button>
        <button className={`tab-btn ${overlay === 'blueprints' ? 'active' : ''}`} onClick={() => setOverlay('blueprints')}>[ЧЕРТЕЖИ / ЦЕХ]</button>
        <button className={`tab-btn ${overlay === 'ai' ? 'active' : ''}`} onClick={() => setOverlay('ai')}>[ИИ-СЕКВЕНСОР]</button>
      </nav>

      <div className="topbar-user">
        <div className="sound-box">
          <button
            className="icon-btn"
            title={soundMuted ? 'Включить звук' : 'Заглушить'}
            onClick={() => setSoundMuted(!soundMuted)}
          >{soundMuted ? '🔇' : '🔊'}</button>
          <input
            type="range"
            min={0}
            max={1}
            step={0.01}
            value={soundVolume}
            aria-label="Громкость"
            onChange={(event) => setSoundVolume(Number(event.target.value))}
          />
        </div>
        <span className="pilot-name" title={`${sessionMe?.displayName ?? ''} · ${sessionMe?.keyPrefix ?? ''}`}>
          {sessionMe?.displayName ?? '—'}
        </span>
        <a className="legacy-link" href="/" title="Старый dev-UI">LEGACY</a>
        <button className="icon-btn" title="Выйти" onClick={logout}>⎋</button>
      </div>
    </header>
  );
}
