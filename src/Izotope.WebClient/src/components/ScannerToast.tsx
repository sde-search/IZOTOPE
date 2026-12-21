import { useEffect } from 'react';
import { useAppStore, type EchoAlert } from '../store';
import { entityIconUrl } from '../api/icons';
import { echoAlertSummary } from '../radar/echoAlertMath';
import { GlyphTag } from './GlyphTag';

function ToastCard({ alert }: { alert: EchoAlert }) {
  const dismiss = useAppStore((s) => s.dismissEchoAlert);
  const setActiveTarget = useAppStore((s) => s.setActiveTarget);

  useEffect(() => {
    const timer = setTimeout(() => dismiss(alert.id), 7000);
    return () => clearTimeout(timer);
  }, [alert.id, dismiss]);

  const openTarget = () => {
    setActiveTarget({
      kind: alert.charted && alert.entityId ? 'contact' : 'echo',
      echoId: alert.echoId,
      entityId: alert.entityId,
      glyph: alert.glyph,
      bearingDeg: alert.bearingDeg,
      distance: alert.distance,
      label: alert.signatureClass,
      source: alert.charted ? 'charted' : 'echo',
    });
  };

  return (
    <div className="scanner-toast-card" role="status">
      {alert.entityId && (
        <img className="scanner-toast-icon pixelated" src={entityIconUrl(alert.entityId)} width={36} height={36} alt="" />
      )}
      <div className="scanner-toast-text">
        <b>{echoAlertSummary(alert)}</b>
        <span className="mono"><GlyphTag glyph={alert.glyph} onSetCourse={(glyph) => setActiveTarget({
          kind: alert.charted && alert.entityId ? 'contact' : 'echo',
          echoId: alert.echoId,
          entityId: alert.entityId,
          glyph,
          bearingDeg: alert.bearingDeg,
          distance: alert.distance,
          label: alert.signatureClass,
          source: alert.charted ? 'charted' : 'echo',
        })} /></span>
        <small>дистанция {Math.round(alert.distance)} ед. · {alert.charted ? 'закреплено' : 'временное эхо'}</small>
        <button className="btn small primary" onClick={openTarget}>ОТКРЫТЬ ЦЕЛЬ</button>
      </div>
      <button className="icon-btn" title="Закрыть уведомление" onClick={() => dismiss(alert.id)}>×</button>
    </div>
  );
}

/** Всплывающие уведомления о фиксации тел сканером (7 секунд, стек до 4). */
export function ScannerToast() {
  const alerts = useAppStore((s) => s.echoAlerts);
  if (alerts.length === 0) return null;
  return (
    <div className="scanner-toast-stack" aria-live="polite">
      {alerts.map((alert) => <ToastCard key={alert.id} alert={alert} />)}
    </div>
  );
}
