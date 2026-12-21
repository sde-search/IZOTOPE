import { useState } from 'react';
import type { PolarScanner } from '../api/types';
import { useAppStore } from '../store';
import { beamRange, sectorFromAim } from '../radar/radarMath';
import { formatExact } from '../realtime/bigint';

const PRESETS = [
  { width: 15, label: '15° УЗКИЙ' },
  { width: 45, label: '45°' },
  { width: 120, label: '120°' },
  { width: 360, label: '360° КРУГ' },
];

const DEFAULT_SCANNER: PolarScanner = {
  nearPassiveRadius: 300,
  baseRange360: 1000,
  maxBeamRange: 36000,
  minSectorDeg: 10,
  scannerPowerPercent: 100,
  pulseFuelCost: 100,
};

/** Настройки луча сканера, прицел/импульс и физический чат в окне «Сканер». */
export function ScannerPanel() {
  const scanner = useAppStore((s) => s.radar?.scanner ?? DEFAULT_SCANNER);
  const observer = useAppStore((s) => s.radar?.observer ?? null);
  const mode = useAppStore((s) => s.scannerMode);
  const setMode = useAppStore((s) => s.setScannerMode);
  const width = useAppStore((s) => s.scannerSectorWidthDeg);
  const setWidth = useAppStore((s) => s.setScannerSectorWidth);
  const aim = useAppStore((s) => s.scannerAimDeg);
  const entityId = useAppStore((s) => s.selectedEntityId);
  const pending = useAppStore((s) => s.pending);
  const sendPulse = useAppStore((s) => s.sendPulse);
  const sendChat = useAppStore((s) => s.sendChat);
  const [message, setMessage] = useState('');

  const minSectorDeg = Math.max(1, Math.min(360, scanner.minSectorDeg || 10));
  const effectiveWidth = Math.max(minSectorDeg, Math.min(360, width));
  const rangeNow = beamRange(scanner.baseRange360, effectiveWidth, scanner.scannerPowerPercent, scanner.maxBeamRange);
  const sector = sectorFromAim(aim, effectiveWidth);
  const rangeText = formatExact(Math.max(0, Math.round(rangeNow)));
  const busy = pending.some((item) => item.label === 'Импульс сканера' || item.label === 'Сообщение в эфир');
  const antennaOnline = observer?.antenna?.online ?? false;

  return (
    <div className="scanner-panel module-panel">
      <div className="radar-modes">
        {(['course', 'sector', 'inspect'] as const).map((item) => (
          <button
            key={item}
            className={`chip ${mode === item ? 'active' : ''}`}
            onClick={() => setMode(item)}
          >{item === 'course' ? 'КУРС' : item === 'sector' ? 'СКАНЕР' : 'ОСМОТР'}</button>
        ))}
      </div>

      <div className="scanner-presets">
        {PRESETS.map((preset) => (
          <button
            key={preset.width}
            className={`chip ${effectiveWidth === preset.width ? 'active' : ''}`}
            onClick={() => setWidth(Math.max(minSectorDeg, preset.width))}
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
          onChange={(event) => setWidth(Number(event.target.value))}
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
      <div className="scanner-aim">
        <div className="scanner-aim-line">
          <span>Прицел {aim}° · сектор {sector.start}°–{sector.end}°</span>
          <span>импульс {(scanner.pulseFuelCost ?? 0)} топл.</span>
        </div>
        <button
          className="btn primary full scanner-fire-btn"
          disabled={!entityId || busy}
          title={antennaOnline ? 'Запустить импульс в выбранном направлении' : 'Антенна на перестройке/выключена'}
          onClick={() => void sendPulse(sector.start, sector.end)}
        >
          {busy
            ? 'СКАНИРОВАНИЕ…'
            : effectiveWidth >= 360
              ? 'СКАНИРОВАТЬ 360°'
              : `СКАНИРОВАТЬ ${aim}° · ±${Math.round(effectiveWidth / 2)}°`}
        </button>
        <div className="chat-row">
          <input
            value={message}
            maxLength={280}
            placeholder="Сообщение в эфир…"
            onChange={(event) => setMessage(event.target.value)}
          />
          <button
            className="btn small"
            disabled={!entityId || busy || !message.trim()}
            onClick={() => {
              void sendChat(message.trim(), sector.start, sector.end);
              setMessage('');
            }}
          >ЧАТ</button>
        </div>
        <div className="hint">
          Выберите направление ЛКМ по космосу (без автозапуска), затем нажмите «СКАНИРОВАТЬ». ПКМ по космосу — панорамирование, колесо — зум до ×64.
        </div>
      </div>
    </div>
  );
}
