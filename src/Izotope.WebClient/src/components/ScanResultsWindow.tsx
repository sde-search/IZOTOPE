import { useEffect, useState } from 'react';
import { useAppStore, type ScanDiscoveryStatus } from '../store';
import { entityIconUrl } from '../api/icons';
import { signatureKindLabel } from '../radar/echoAlertMath';
import { formatExact, formatUInt128 } from '../realtime/bigint';
import { GlyphTag } from './GlyphTag';

const STATUS_LABELS: Record<ScanDiscoveryStatus, string> = {
  new: 'НОВЫЙ',
  repeat: 'ПОВТОР',
  transient: 'ЭХО',
};

function detectedTime(utc: string | undefined): string {
  if (!utc || utc.length < 19) return '—';
  return `${utc.slice(11, 19)} UTC`;
}

/** Окно результатов сканирования: прогресс активной волны и список эха с классификацией. */
export function ScanResultsWindow() {
  const session = useAppStore((s) => s.scanSession);
  const selectedEntityId = useAppStore((s) => s.selectedEntityId);
  const radar = useAppStore((s) => s.radar);
  const timeOffsetMs = useAppStore((s) => s.timeOffsetMs);
  const setActiveTarget = useAppStore((s) => s.setActiveTarget);
  const [now, setNow] = useState(() => Date.now());

  useEffect(() => {
    const timer = window.setInterval(() => setNow(Date.now()), 1000);
    return () => window.clearInterval(timer);
  }, []);

  const scopedSession = session && session.entityId === selectedEntityId ? session : null;
  const activeWave = radar?.activeScan?.active ? radar.activeScan : null;
  const wave = activeWave && (!scopedSession || scopedSession.waveId == null || activeWave.waveId == null
    || activeWave.waveId === scopedSession.waveId)
    ? activeWave
    : (activeWave && scopedSession?.localPending ? activeWave : null);
  const active = Boolean(scopedSession?.localPending) || Boolean(radar?.activeScan?.active);

  const results = scopedSession?.results ?? [];
  const currentRadius = Number(wave?.currentRadius ?? scopedSession?.currentRadius ?? 0);
  const maxRadius = wave ? Number(wave.maxRadius ?? 0) : Number(scopedSession?.maxRadius ?? 0);
  const showProgress = Boolean(wave) && Number.isFinite(maxRadius) && maxRadius > 0;
  const percent = showProgress
    ? Math.max(0, Math.min(100, Math.round((currentRadius / maxRadius) * 100)))
    : 0;
  const activeExpires = wave?.expiresAtUtc ?? scopedSession?.expiresAtUtc;
  const expiresMs = activeExpires ? Date.parse(activeExpires) : NaN;
  const remainingSec = Number.isFinite(expiresMs)
    ? Math.max(0, Math.ceil((expiresMs - (now + timeOffsetMs)) / 1000))
    : null;
  const pendingEchoes = Number(wave?.pendingEchoes ?? scopedSession?.pendingEchoes ?? 0);
  const sectorStart = scopedSession?.angleStart ?? wave?.angleStart ?? null;
  const sectorEnd = scopedSession?.angleEnd ?? wave?.angleEnd ?? null;
  const waveKind = scopedSession?.kind ?? wave?.kind ?? radar?.activeScan?.kind ?? null;
  const interstellarMode = waveKind === 'interstellar_scan';
  const modeBadge = (
    <span className={`scan-result-mode ${interstellarMode ? 'interstellar' : ''}`}>
      {interstellarMode ? 'МЕЖЗВЁЗДНЫЙ' : 'СИСТЕМНЫЙ'}
    </span>
  );

  return (
    <div className="scan-results">
      <div className={`scan-results-status ${active ? 'active' : scopedSession ? 'done' : 'idle'}`}>
        {active ? (
          <>
            <div className="scan-results-title">Идёт сканирование {modeBadge}</div>
            {showProgress && (
              <>
                <div className="scan-results-bar" role="progressbar" aria-valuenow={percent} aria-valuemin={0} aria-valuemax={100}>
                  <div className="scan-results-bar-fill" style={{ width: `${percent}%` }} />
                </div>
                <div className="scan-results-meta">
                  <span>радиус {Math.round(currentRadius)} / {Math.round(maxRadius)}</span>
                  <span>{percent}%</span>
                </div>
              </>
            )}
            <div className="scan-results-meta">
              {!showProgress && <span>ожидание эха</span>}
              <span>осталось: {remainingSec != null ? `${remainingSec} с` : '—'}</span>
              <span>ожидает эхо: {pendingEchoes}</span>
            </div>
          </>
        ) : scopedSession ? (
          <>
            <div className="scan-results-title">Сканирование завершено · найдено {results.length} объектов {modeBadge}</div>
            <div className="scan-results-meta">
              <span>волна #{scopedSession.waveId ?? '—'}</span>
              {scopedSession.fuelSpent != null && (
                <span title={formatExact(scopedSession.fuelSpent)}>
                  израсходовано: {formatUInt128(scopedSession.fuelSpent)}
                </span>
              )}
              {scopedSession.cargoProtium != null && (
                <span title={formatExact(scopedSession.cargoProtium)}>
                  Protium в трюме: {formatUInt128(scopedSession.cargoProtium)}
                </span>
              )}
            </div>
          </>
        ) : (
          <div className="scan-results-title">Сейчас нет активного сканирования</div>
        )}
        {(sectorStart != null && sectorEnd != null) && (
          <div className="scan-results-meta">
            <span>сектор {sectorStart}°–{sectorEnd}°</span>
          </div>
        )}
      </div>

      {results.length > 0 ? (
        <div className="scan-results-list">
          {results.map((result) => {
            const status = result.discoveryStatus;
            const openTarget = () => setActiveTarget({
              kind: result.charted && result.entityId ? 'contact' : 'echo',
              echoId: result.echoId,
              entityId: result.entityId,
              glyph: result.glyph,
              bearingDeg: result.bearingDeg,
              distance: result.distance,
              label: result.signatureClass,
              source: result.charted ? 'charted' : 'echo',
            });
            return (
              <div
                key={`${result.echoId}-${result.entityId ?? ''}`}
                className={`scan-result-row ${status}`}
                role="button"
                tabIndex={0}
                onClick={openTarget}
                onKeyDown={(event) => {
                  if (event.key === 'Enter' || event.key === ' ') {
                    event.preventDefault();
                    openTarget();
                  }
                }}
              >
                {result.entityId && (
                  <img
                    className="scan-result-icon pixelated"
                    src={entityIconUrl(result.entityId)}
                    width={28}
                    height={28}
                    alt=""
                  />
                )}
                <div className="scan-result-body">
                  <div className="scan-result-head">
                    <span className="scan-result-kind">{signatureKindLabel(result.signatureClass)}</span>
                    <span className={`scan-result-badge ${status}`}>{STATUS_LABELS[status]}</span>
                    <span className="scan-result-class mono">{result.signatureClass}</span>
                  </div>
                  <div className="scan-result-meta">
                    <GlyphTag glyph={result.glyph} />
                    <span>пеленг {Math.round(result.bearingDeg)}°</span>
                    <span>дистанция {Math.round(result.distance)} ед.</span>
                    <span>{detectedTime(result.detectedAtUtc)}</span>
                  </div>
                  {interstellarMode && result.signatureClass === 'Star' && (
                    <div className="scan-result-unscanned">
                      Звезда · состав не разведан (unscanned) · нужен системный скан
                    </div>
                  )}
                </div>
              </div>
            );
          })}
        </div>
      ) : (
        <div className="scan-results-empty">
          {active
            ? 'Ожидание отражённых эхо…'
            : scopedSession
              ? 'В этой волне пока нет зафиксированных объектов.'
              : 'Запустите импульс в окне «СКАНЕР», результаты появятся здесь.'}
        </div>
      )}
    </div>
  );
}
