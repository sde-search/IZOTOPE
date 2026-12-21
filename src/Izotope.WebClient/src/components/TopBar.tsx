import { useEffect, useState } from 'react';
import { useAppStore } from '../store';
import { MODULE_DEFS, topWindowId } from '../windows/WindowManager';
import { playerPortraitUrl } from '../api/icons';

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
  const windows = useAppStore((s) => s.windows);
  const toggleModule = useAppStore((s) => s.toggleModule);
  const pending = useAppStore((s) => s.pending);
  const unreadEther = useAppStore((s) => s.unreadEther);
  const soundMuted = useAppStore((s) => s.soundMuted);
  const soundVolume = useAppStore((s) => s.soundVolume);
  const setSoundMuted = useAppStore((s) => s.setSoundMuted);
  const setSoundVolume = useAppStore((s) => s.setSoundVolume);
  const resetModules = useAppStore((s) => s.resetModules);
  const tileModules = useAppStore((s) => s.tileModules);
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
  const topId = topWindowId(windows);
  const telemetryTitle = [
    `Соединение: ${liveLabel}${connectionDetail ? ` (${connectionDetail})` : ''}`,
    `Ход #${clock?.currentTurn ?? '—'} · сервер ${formatUtc(serverNow)}`,
    secondsLeft == null ? 'До тика: —' : `До тика: ${secondsLeft} с · dt ${clock?.dtSeconds ?? 1}с · режим ${clock?.simulationMode ?? '—'}`,
    metrics
      ? `Тик: ${metrics.lastTickMs} ms · p95 ${metrics.p95TickMs.toFixed(1)} ms · active ${metrics.activeEntities}`
      : 'Тик: нет метрик',
    `RTT: ${rttMs ? `${rttMs.toFixed(0)} ms` : '—'}`,
    `Закон сохранения: ${balanced === true ? 'OK' : balanced === false ? 'ДИСБАЛАНС' : '—'}`,
  ].join('\n');

  return (
    <header className="topbar">
      <nav className="topbar-modules" aria-label="Модули">
        {MODULE_DEFS.map((mod) => {
          const win = windows[mod.id];
          return (
            <button
              key={mod.id}
              className={`module-btn ${win.open ? 'open' : ''} ${topId === mod.id ? 'focused' : ''} ${mod.id === 'ether' && unreadEther > 0 ? 'unread' : ''}`}
              title={mod.id === 'ether' && unreadEther > 0
                ? `${mod.title} · Непрочитанных событий эфира: ${unreadEther}`
                : `${mod.title} · ${win.open && topId === mod.id ? 'Свернуть окно' : 'Открыть / фокус окна'}`}
              aria-label={mod.title}
              onClick={() => toggleModule(mod.id)}
            >
              {mod.buttonTitle}
              {mod.id === 'ether' && unreadEther > 0 && <i className="module-unread">{unreadEther}</i>}
            </button>
          );
        })}
      </nav>

      <div className="topbar-right">
        <div className="topbar-telemetry" title={telemetryTitle}>
          <span className={`conn-pill ${connectionStatus}`}>
            <i className="led" /> {liveLabel}
          </span>
          <span className="topbar-clock mono">#{clock?.currentTurn ?? '—'} · {formatUtc(serverNow)}</span>
          <span className={`law-dot ${balanced === true ? 'ok' : balanced === false ? 'bad' : ''}`} aria-hidden="true" />
          {pending.length > 0 && (
            <span className="pending-pill" title={pending.map((p) => p.label).join(', ')}>×{pending.length}</span>
          )}
        </div>

        <div className="sound-box compact">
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

        <img
          className="pilot-portrait pixelated"
          src={playerPortraitUrl(sessionMe?.playerId)}
          width={24}
          height={24}
          alt="Портрет пилота"
          title={`${sessionMe?.displayName ?? '—'} · ${sessionMe?.keyPrefix ?? ''}`}
        />
        <button
          className="icon-btn window-tile-btn"
          title="Выровнять открытые окна по сетке"
          aria-label="Выровнять окна по сетке"
          onClick={tileModules}
        >▦</button>
        <button
          className="icon-btn window-reset-btn"
          title="Сбросить раскладку окон"
          aria-label="Сбросить раскладку окон"
          onClick={resetModules}
        >↺</button>
        <a className="legacy-link" href="/" title="Старый dev-UI">LEGACY</a>
        <button className="icon-btn" title="Выйти" onClick={logout}>⎋</button>
      </div>
    </header>
  );
}
