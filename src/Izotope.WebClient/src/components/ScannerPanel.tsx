import { useEffect, useState } from 'react';
import type { PolarScanner } from '../api/types';
import { useAppStore } from '../store';
import { beamRange, interstellarBeamRange, sectorFromAim } from '../radar/radarMath';
import {
  DEFAULT_INTERSTELLAR_SCANNER,
  fuelSourceLabel,
  interstellarReasonLabel,
} from '../radar/scannerBandMath';
import { formatExact, formatUInt128, parseBigInt } from '../realtime/bigint';
import { SubstanceName } from './SubstanceName';
import { entityIconUrl } from '../api/icons';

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

/** Настройки луча сканера, прицел и импульс в окне «СКАНЕР». */
export function ScannerPanel() {
  const scanner = useAppStore((s) => s.radar?.scanner ?? DEFAULT_SCANNER);
  const observer = useAppStore((s) => s.radar?.observer ?? null);
  const activeScan = useAppStore((s) => s.radar?.activeScan ?? null);
  const scanSession = useAppStore((s) => s.scanSession);
  const timeOffsetMs = useAppStore((s) => s.timeOffsetMs);
  const openModule = useAppStore((s) => s.openModule);
  const band = useAppStore((s) => s.scannerBand);
  const setBand = useAppStore((s) => s.setScannerBand);
  const width = useAppStore((s) => s.scannerSectorWidthDeg);
  const setWidth = useAppStore((s) => s.setScannerSectorWidth);
  const aim = useAppStore((s) => s.scannerAimDeg);
  const setAim = useAppStore((s) => s.setScannerAimDeg);
  const entityId = useAppStore((s) => s.selectedEntityId);
  const objects = useAppStore((s) => s.objects);
  const sessionMe = useAppStore((s) => s.sessionMe);
  const pending = useAppStore((s) => s.pending);
  const sendPulse = useAppStore((s) => s.sendPulse);
  const [now, setNow] = useState(() => Date.now());
  const [aimDraft, setAimDraft] = useState(() => String(aim));

  useEffect(() => {
    const timer = window.setInterval(() => setNow(Date.now()), 1000);
    return () => window.clearInterval(timer);
  }, []);

  useEffect(() => {
    setAimDraft(String(aim));
  }, [aim]);

  const isInterstellar = band === 'interstellar';
  const inter = scanner.interstellar ?? DEFAULT_INTERSTELLAR_SCANNER;
  const flagship = objects.find((item) => item.id === sessionMe?.shipEntityId)
    ?? objects.find((item) => item.isShip)
    ?? null;
  const flagshipId = flagship?.id ?? sessionMe?.shipEntityId ?? '';
  const flagshipName = flagship?.displayName || flagship?.name || 'Флагман';
  const minSectorDeg = Math.max(1, Math.min(360, scanner.minSectorDeg || 10));
  const effectiveWidth = Math.max(minSectorDeg, Math.min(360, width));
  const rangeNow = isInterstellar
    ? interstellarBeamRange(inter.baseRange360, effectiveWidth, inter.maxBeamRange)
    : beamRange(scanner.baseRange360, effectiveWidth, scanner.scannerPowerPercent, scanner.maxBeamRange);
  const sector = sectorFromAim(aim, effectiveWidth);
  const rangeText = formatExact(Math.max(0, Math.round(rangeNow)));
  const cargoProtium = scanner.cargoProtium ?? '0';
  const pulseCost = scanner.effectivePulseFuelCost ?? String(scanner.pulseFuelCost ?? 0);
  const hasCargo = scanner.hasCargo ?? false;
  const insufficientCargo = parseBigInt(cargoProtium) < parseBigInt(pulseCost);
  const inTransit = observer?.inTransit ?? false;
  const interAvailable = Boolean(inter.available);
  const mountedModuleNames = inter.mountedModuleNames ?? [];
  const interReason = interstellarReasonLabel(inter.reason);
  const interInsufficient = parseBigInt(inter.availableProtium) < parseBigInt(inter.pulseCost);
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
  const bandBlocked = isInterstellar
    ? !interAvailable || inTransit || interInsufficient
    : !hasCargo || insufficientCargo;
  const fireDisabled = !entityId || busy || scanning || bandBlocked;
  const fireTitle = !antennaOnline
    ? 'Антенна на перестройке/выключена'
    : isInterstellar
      ? !interAvailable
        ? `Межзвёздный сканер недоступен: ${interReason}`
        : inTransit
          ? 'Межзвёздный импульс возможен только на стоянке'
          : interInsufficient
            ? 'Недостаточно Protium 101 в трюме для межзвёздного импульса'
            : scanning
              ? 'Сканирование уже выполняется'
              : 'Запустить межзвёздный импульс (цена ×2, топливо из трюма)'
      : !hasCargo
        ? 'У объекта нет трюма'
        : insufficientCargo
          ? 'Недостаточно Protium 101 в трюме'
          : scanning
            ? 'Сканирование уже выполняется'
            : 'Запустить импульс в выбранном направлении';
  const readout = isInterstellar
    ? `МЕЖЗВЁЗДНЫЙ · ${effectiveWidth >= 360 ? 'Круг 360°' : `Луч ${effectiveWidth}°`} → дальность ${rangeText} ед. · `
      + `скорость ${formatExact(Math.max(0, Math.round(inter.waveSpeedUnitsPerSec)))} ед./с · ×${inter.pulseCostMultiplier}`
    : `МОЩНОСТЬ: ${scanner.scannerPowerPercent}% · ${
      effectiveWidth >= 360
        ? `Круг 360° → дальность ${rangeText} ед.`
        : `Луч ${effectiveWidth}° → дальность ${rangeText} ед.`
    }`;

  return (
    <div className={`scanner-panel module-panel ${isInterstellar ? 'interstellar' : ''}`}>
      <div className="scanner-band-toggle" role="tablist" aria-label="Режим сканера">
        <button
          type="button"
          role="tab"
          aria-selected={!isInterstellar}
          className={`chip ${!isInterstellar ? 'active' : ''}`}
          onClick={() => setBand('system')}
        >СИСТЕМНЫЙ</button>
        <button
          type="button"
          role="tab"
          aria-selected={isInterstellar}
          className={`chip interstellar ${isInterstellar ? 'active' : ''}`}
          onClick={() => setBand('interstellar')}
        >МЕЖЗВЁЗДНЫЙ</button>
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
      <div className={`scanner-readout mono ${isInterstellar ? 'interstellar' : ''}`}>
        {readout}
      </div>
      {isInterstellar && mountedModuleNames.length > 0 && (
        <div className="scanner-mounted-line mono">
          Модуль на борту: {mountedModuleNames.join(', ')}
        </div>
      )}
      <div className="scanner-fuel-line mono">
        {isInterstellar ? (
          inter.resourceSource === 'flagship_cargo' ? (
            <>
              <span className="scanner-flagship-source">
                Топливо списывается из трюма флагмана:{' '}
                {flagshipId && (
                  <img
                    className="inline-icon pixelated"
                    src={entityIconUrl(flagshipId)}
                    width={18}
                    height={18}
                    alt=""
                  />
                )}
                {flagshipName}
              </span>
              <span title={`нужно ${formatExact(inter.pulseCost)} / доступно ${formatExact(inter.availableProtium)}`}>
                нужно {formatUInt128(inter.pulseCost)} / доступно {formatUInt128(inter.availableProtium)}
              </span>
            </>
          ) : (
            <>
              <span title={formatExact(inter.availableProtium)}>
                <SubstanceName ledgerId={101} fallbackName="Protium" showId /> в {fuelSourceLabel(inter.resourceSource)}:{' '}
                {formatUInt128(inter.availableProtium)}
              </span>
              <span title={formatExact(inter.pulseCost)}>
                Цена межзвёздного импульса (×{inter.pulseCostMultiplier}): {formatUInt128(inter.pulseCost)}
              </span>
            </>
          )
        ) : (
          <>
            <span title={formatExact(cargoProtium)}>
              <SubstanceName ledgerId={101} fallbackName="Protium" showId /> в трюме: {formatUInt128(cargoProtium)}
            </span>
            <span title={formatExact(pulseCost)}>Расход импульса: {formatUInt128(pulseCost)}</span>
          </>
        )}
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
        {isInterstellar ? (
          <>
            {!interAvailable && (
              <div className="scanner-warning interstellar">
                Межзвёздный сканер недоступен: {interReason}
              </div>
            )}
            {interAvailable && inTransit && (
              <div className="scanner-warning interstellar">
                Межзвёздный импульс только на стоянке (корабль в пути)
              </div>
            )}
            {interAvailable && !inTransit && interInsufficient && (
              <div className="scanner-warning interstellar">
                Недостаточно Protium 101 в {fuelSourceLabel(inter.resourceSource)}: нужно{' '}
                {formatUInt128(inter.pulseCost)}, доступно {formatUInt128(inter.availableProtium)}
              </div>
            )}
          </>
        ) : (
          <>
            {!hasCargo && (
              <div className="scanner-warning">У объекта нет трюма</div>
            )}
            {hasCargo && insufficientCargo && (
              <div className="scanner-warning">Недостаточно Protium 101 в трюме (перекачайте из бака в трюм)</div>
            )}
          </>
        )}
        <button
          className={`btn primary full scanner-fire-btn ${isInterstellar ? 'interstellar' : ''}`}
          disabled={fireDisabled}
          title={fireTitle}
          onClick={() => void sendPulse(sector.start, sector.end)}
        >
          {scanning
            ? scanningLabel
            : busy
              ? 'СКАНИРОВАНИЕ…'
              : isInterstellar
                ? effectiveWidth >= 360
                  ? 'МЕЖЗВЁЗДНЫЙ 360°'
                  : `МЕЖЗВЁЗДНЫЙ ${aim}° · ±${Math.round(effectiveWidth / 2)}°`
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
        <button
          type="button"
          className="btn small scanner-results-btn"
          onClick={() => openModule('scanResults')}
        >РЕЗ. СКАНА</button>
        <div className="hint">
          Направление луча: ввод угла, ползунок или ЛКМ/drag по пустому космосу при открытом окне (без автозапуска). Запуск — кнопкой «СКАНИРОВАТЬ». Shift+клик/drag по космосу — курс в точку (азимут и дистанция); ПКМ — панорамирование, колесо — зум до ×64.
        </div>
      </div>
    </div>
  );
}
