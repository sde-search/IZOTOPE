import { useState } from 'react';
import type { PolarScanner } from '../api/types';
import type { InteractionMode } from '../radar/radarTypes';
import { formatExact } from '../realtime/bigint';

const PRESETS = [
  { width: 15, label: '15° УЗКИЙ' },
  { width: 45, label: '45°' },
  { width: 120, label: '120°' },
  { width: 360, label: '360° КРУГ' },
];

interface Props {
  mode: InteractionMode;
  scanner: PolarScanner;
  minSectorDeg: number;
  effectiveWidth: number;
  rangeNow: number;
  busy: boolean;
  onWidthChange: (width: number) => void;
  onChat: (message: string) => void;
}

/** Компактная панель сканера: пресеты, ползунок ширины, бюджет 100% и чат в режиме прицеливания. */
export function ScannerPanel({
  mode, scanner, minSectorDeg, effectiveWidth, rangeNow, busy, onWidthChange, onChat,
}: Props) {
  const [message, setMessage] = useState('');
  const rangeText = formatExact(Math.max(0, Math.round(rangeNow)));

  return (
    <div className="scanner-panel">
      <div className="scanner-presets">
        {PRESETS.map((preset) => (
          <button
            key={preset.width}
            className={`chip ${effectiveWidth === preset.width ? 'active' : ''}`}
            onClick={() => onWidthChange(preset.width)}
          >{preset.label}</button>
        ))}
      </div>
      <div className="scanner-slider-row">
        <input
          type="range"
          min={minSectorDeg}
          max={360}
          step={1}
          value={effectiveWidth}
          onChange={(event) => onWidthChange(Number(event.target.value))}
          aria-label="Ширина сектора сканера"
        />
        <span className="mono">{effectiveWidth}°</span>
      </div>
      <div className="scanner-readout mono">
        МОЩНОСТЬ: {scanner.scannerPowerPercent}% ·{' '}
        {effectiveWidth >= 360
          ? `Круг 360° → дальность ${rangeText} ед.`
          : `Луч ${effectiveWidth}° → дальность ${rangeText} ед.`}
      </div>
      {mode === 'sector' && (
        <div className="scanner-aim">
          <div className="scanner-aim-line">
            <span>Прицел в космосе</span>
            <span>клик — импульс выбранной ширины</span>
          </div>
          <div className="chat-row">
            <input
              value={message}
              maxLength={280}
              placeholder="Сообщение в эфир…"
              onChange={(event) => setMessage(event.target.value)}
            />
            <button
              className="btn small"
              disabled={busy || !message.trim()}
              onClick={() => {
                onChat(message.trim());
                setMessage('');
              }}
            >ЧАТ</button>
          </div>
        </div>
      )}
    </div>
  );
}
