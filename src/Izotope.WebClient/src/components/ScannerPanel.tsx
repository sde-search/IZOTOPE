import { useEffect, useState } from 'react';
import type { PolarScanner } from '../api/types';
import { useAppStore } from '../store';
import { beamRange, sectorFromAim } from '../radar/radarMath';
import { formatExact, formatUInt128, parseBigInt } from '../realtime/bigint';
import { SubstanceName } from './SubstanceName';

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
  cargoProtium: '0',
  hasCargo: false,
  hasTank: false,
  effectivePulseFuelCost: '0',
};

/** Настройки луча сканера, прицел/импульс и физический чат в окне «Сканер». */
export function ScannerPanel() {
  const scanner = useAppStore((s) => s.radar?.scanner ?? DEFAULT_SCANNER);
  const observer = useAppStore((s) => s.radar?.observer ?? null);
  const activeScan = useAppStore((s) => s.radar?.activeScan ?? null);
  const scanSession = useAppStore((s) => s.scanSession);
  const timeOffsetMs = useAppStore((s) => s.timeOffsetMs);
  const openModule = useAppStore((s) => s.openModule);
  const width = useAppStore((s) => s.scannerSectorWidthDeg);
  const setWidth = useAppStore((s) => s.setScannerSectorWidth);
  const aim = useAppStore((s) => s.scannerAimDeg);
  const setAim = useAppStore((s) => s.setScannerAimDeg);
  const entityId = useAppStore((s) => s.selectedEntityId);
  const pending = useAppStore((s) => s.pending);
  const sendPulse = useAppStore((s) => s.sendPulse);
  const sendChat = useAppStore((s) => s.sendChat);
  const [message, setMessage] = useState('');
  const [now, setNow] = useState(() => Date.now());
  const [aimDraft, setAimDraft] = useState(() => String(aim));

  useEffect(() => {
    const timer = window.setInterval(() => setNow(Date.now()), 1000);
    return () => window.clearInterval(timer);
  }, []);

  useEffect(() => {
    setAimDraft(String(aim));
  }, [aim]);

  const minSectorDeg = Math.max(1, Math.min(360, scanner.minSectorDeg || 10));
  const effectiveWidth = Math.max(minSectorDeg, Math.min(360, width));
  const rangeNow = beamRange(scanner.baseRange360, effectiveWidth, scanner.scannerPowerPercent, scanner.maxBeamRange);
  const sector = sectorFromAim(aim, effectiveWidth);
  const rangeText = formatExact(Math.max(0, Math.round(rangeNow)));
  const cargoProtium = scanner.cargoProtium ?? '0';
  const pulseCost = scanner.effectivePulseFuelCost ?? String(scanner.pulseFuelCost ?? 0);
  const hasCargo = scanner.hasCargo ?? false;
  const insufficientCargo = parseBigInt(cargoProtium) < parseBigInt(pulseCost);
  const busy = pending.some((item) => item.label === 'Импульс сканера' || item.label === 'Сообщение в эфир');
  const antennaOnline = observer?.antenna?.online ?? false;
  const activeWave = activeScan?.active ? activeScan : null;
  const sessionForEntity = scanSession && scanSession.entityId === entityId ? scanSession : null;
  const scanning = Boolean(activeWave) || Boolean(sessionForEntity?.localPending);
  const expiresMs = activeWave?.expiresAtUtc ? Date.parse(activeWave.expiresAtUtc) : NaN;
  const remainingSec = Number.isFinite(expiresMs)
    ? Math.max(0, Math.ceil((expiresMs - (now + timeOffsetMs)) / 1000))
    : null;
  const scanningLabel = remainingSec != null
    ? `СКАНИРОВАНИЕ… (ост. ${remainingSec} с)`
    : 'СКАНИРОВАНИЕ…';
  const fireDisabled = !entityId || busy || scanning || !hasCargo || insufficientCargo;
  const fireTitle = !antennaOnline
    ? 'Антенна на перестройке/выключена'
    : !hasCargo
      ? 'У объекта нет трюма'
      : insufficientCargo
        ? 'Недостаточно Protium 101 в трюме'
        : scanning
          ? 'Сканирование уже выполняется'
          : 'Запустить импульс в выбранном направлении';

  return (
    <div className="scanner-panel module-panel">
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
      <div className="scanner-fuel-line mono">
        <span title={formatExact(cargoProtium)}>
          <SubstanceName ledgerId={101} fallbackName="Protium" showId /> в трюме: {formatUInt128(cargoProtium)}
        </span>
        <span title={formatExact(pulseCost)}>Расход импульса: {formatUInt128(pulseCost)}</span>
      </div>
      <div className="scanner-aim">
        <div className="scanner-aim-controls">
          <label className="scanner-aim-field">
            <span>Угол прицела</span>
            <input
              type="number"
              className="text-input mono small"
              aria-label="Угол прицела сканера"
              min={0}
              max={359}
              step={1}
              value={aimDraft}
              onChange={(event) => {
                const raw = event.target.value;
                setAimDraft(raw);
                if (raw.trim() === '') return;
                const value = Number(raw);
                if (!Number.isFinite(value)) return;
                if (value < 0 || value > 359) return;
                setAim(value);
              }}
            />
            <span>°</span>
          </label>
          <input
            type="range"
            className="scanner-aim-range"
            aria-label="Ползунок угла прицела сканера"
            min={0}
            max={359}
            step={1}
            value={aim}
            onChange={(event) => setAim(Number(event.target.value))}
          />
        </div>
        <div className="scanner-aim-line">
          <span>Прицел {aim}° · сектор {sector.start}°–{sector.end}°</span>
        </div>
        {!hasCargo && (
          <div className="scanner-warning">У объекта нет трюма</div>
        )}
        {hasCargo && insufficientCargo && (
          <div className="scanner-warning">Недостаточно Protium 101 в трюме (перекачайте из бака в трюм)</div>
        )}
        <button
          className="btn primary full scanner-fire-btn"
          disabled={fireDisabled}
          title={fireTitle}
          onClick={() => void sendPulse(sector.start, sector.end)}
        >
          {scanning
            ? scanningLabel
            : busy
              ? 'СКАНИРОВАНИЕ…'
              : effectiveWidth >= 360
                ? 'СКАНИРОВАТЬ 360°'
                : `СКАНИРОВАТЬ ${aim}° · ±${Math.round(effectiveWidth / 2)}°`}
        </button>
        {(scanning || sessionForEntity) && (
          <button
            type="button"
            className="btn small scanner-open-results"
            onClick={() => openModule('scanResults')}
          >ОТКРЫТЬ РЕЗУЛЬТАТЫ</button>
        )}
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
          Направление луча: ввод угла, ползунок или ЛКМ/drag по пустому космосу при открытом окне (без автозапуска). Запуск — кнопкой «СКАНИРОВАТЬ». Shift+drag по космосу — курс по азимуту; ПКМ — панорамирование, колесо — зум до ×64.
        </div>
      </div>
    </div>
  );
}
