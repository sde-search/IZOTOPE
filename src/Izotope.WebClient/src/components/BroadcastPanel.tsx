import { useEffect, useState } from 'react';
import { useAppStore } from '../store';
import { sectorFromAim } from '../radar/radarMath';
import { formatUInt128, parseBigInt } from '../realtime/bigint';

/** Окно «СООБЩЕНИЯ В ЭФИР»: физический чат в сектор с проверкой режима антенны. */
export function BroadcastPanel() {
  const entityId = useAppStore((s) => s.selectedEntityId);
  const radar = useAppStore((s) => s.radar);
  const antenna = useAppStore((s) => s.antenna);
  const pending = useAppStore((s) => s.pending);
  const aim = useAppStore((s) => s.scannerAimDeg);
  const width = useAppStore((s) => s.scannerSectorWidthDeg);
  const setAim = useAppStore((s) => s.setScannerAimDeg);
  const setWidth = useAppStore((s) => s.setScannerSectorWidth);
  const sendChat = useAppStore((s) => s.sendChat);
  const timeOffsetMs = useAppStore((s) => s.timeOffsetMs);
  const [message, setMessage] = useState('');
  const [now, setNow] = useState(() => Date.now());

  useEffect(() => {
    const timer = window.setInterval(() => setNow(Date.now()), 1000);
    return () => window.clearInterval(timer);
  }, []);

  const serverNow = now + timeOffsetMs;
  const observerAntenna = radar?.observer.antenna;
  const mode = antenna?.mode ?? observerAntenna?.mode ?? 'silence';
  const offlineUntil = antenna?.offlineUntilUtc ? Date.parse(antenna.offlineUntilUtc) : NaN;
  const rebuilding = Boolean(
    (antenna && !antenna.online)
    || (observerAntenna && !observerAntenna.online)
    || (Number.isFinite(offlineUntil) && offlineUntil > serverNow),
  );
  const online = !rebuilding && (observerAntenna?.online ?? antenna?.online ?? false);
  const modeReady = mode === 'transmit' || mode === 'radar-active';
  const antennaReady = online && modeReady;
  const minSectorDeg = Math.max(1, Math.min(360, radar?.scanner?.minSectorDeg || 10));
  const effectiveWidth = Math.max(minSectorDeg, Math.min(360, width));
  const sector = sectorFromAim(aim, effectiveWidth);
  const busy = pending.some((item) => item.label === 'Сообщение в эфир');
  const disabled = !entityId || busy || !message.trim() || !antennaReady;
  const pulseCost = radar?.scanner?.effectivePulseFuelCost ?? radar?.scanner?.pulseFuelCost ?? null;

  return (
    <div className="broadcast-panel module-panel">
      <div className="broadcast-status mono">
        <span>Режим антенны: <b>{mode}</b></span>
        <span className={`mini-tag ${rebuilding ? 'amber' : online ? 'sonar' : 'dim'}`}>
          {rebuilding ? 'ПЕРЕСТРОЙКА' : online ? 'ONLINE' : 'OFFLINE'}
        </span>
      </div>
      {!online || rebuilding ? (
        <div className="broadcast-warning">Антенна на перестройке/выключена — передача недоступна.</div>
      ) : !modeReady ? (
        <div className="broadcast-warning">Для чата нужен режим антенны «ПЕРЕДАЧА» или «АКТИВ».</div>
      ) : null}
      <div className="broadcast-sector-grid">
        <label className="scanner-aim-field">
          <span>Направление</span>
          <input
            type="number"
            className="text-input mono small"
            aria-label="Направление сообщения в эфир"
            min={0}
            max={359}
            step={1}
            value={aim}
            onChange={(event) => {
              const value = Number(event.target.value);
              if (Number.isFinite(value)) setAim(value);
            }}
          />
          <span>°</span>
        </label>
        <label className="scanner-aim-field">
          <span>Ширина</span>
          <input
            type="number"
            className="text-input mono small"
            aria-label="Ширина сектора сообщения в эфир"
            min={minSectorDeg}
            max={360}
            step={1}
            value={effectiveWidth}
            onChange={(event) => {
              const value = Number(event.target.value);
              if (Number.isFinite(value)) setWidth(value);
            }}
          />
          <span>°</span>
        </label>
      </div>
      <div className="broadcast-sector-line mono">
        Сектор {sector.start}°–{sector.end}° · ширина {effectiveWidth}°
      </div>
      {pulseCost != null && (
        <div className="hint mono">
          Цена передачи: {formatUInt128(parseBigInt(pulseCost))} <span>Protium 101</span> из бака.
        </div>
      )}
      <textarea
        className="text-input broadcast-message"
        aria-label="Сообщение в эфир"
        placeholder="Сообщение в эфир…"
        maxLength={280}
        rows={3}
        value={message}
        onChange={(event) => setMessage(event.target.value)}
      />
      <div className="broadcast-actions">
        <span className="hint mono">{message.length} / 280</span>
        <button
          className="btn primary small"
          disabled={disabled}
          title={!antennaReady ? 'Антенна не готова к передаче' : 'Отправить сообщение волной в выбранный сектор'}
          onClick={() => {
            if (disabled) return;
            void sendChat(message.trim(), sector.start, sector.end);
            setMessage('');
          }}
        >ОТПРАВИТЬ В ЭФИР</button>
      </div>
    </div>
  );
}
