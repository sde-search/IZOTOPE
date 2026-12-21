import { useEffect, useState } from 'react';
import { loginWithKey, resolveSession, setApiKey } from '../api/client';
import type { PlayerMe } from '../api/types';
import { AssetCard } from './AssetCard';
import { MobileLogin } from './MobileLogin';
import { describeError, formatClockTime } from './monitorModel';
import { useMonitor } from './useMonitor';

export function MonitorApp() {
  const [session, setSession] = useState<PlayerMe | null>(null);
  const [checking, setChecking] = useState(true);
  const [authError, setAuthError] = useState<string | null>(null);
  const [loginLoading, setLoginLoading] = useState(false);
  const monitor = useMonitor(Boolean(session));

  useEffect(() => {
    let cancelled = false;
    setChecking(true);
    resolveSession()
      .then((me) => {
        if (cancelled) return;
        setSession(me);
        setAuthError(null);
        setChecking(false);
      })
      .catch((error) => {
        if (cancelled) return;
        setAuthError(describeError(error));
        setChecking(false);
      });
    return () => { cancelled = true; };
  }, []);

  const handleLogin = async (key: string) => {
    setLoginLoading(true);
    setAuthError(null);
    try {
      const me = await loginWithKey(key);
      monitor.reset();
      setSession(me);
    } catch (error) {
      setAuthError(describeError(error));
    } finally {
      setLoginLoading(false);
    }
  };

  const handleLogout = () => {
    setApiKey('');
    monitor.reset();
    setSession(null);
    setAuthError(null);
    setChecking(false);
  };

  if (checking) {
    return (
      <div className="mob-app">
        <div className="mob-loading">ПРОВЕРКА СЕССИИ…</div>
      </div>
    );
  }

  if (!session) {
    return (
      <div className="mob-app">
        <MobileLogin error={authError} loading={loginLoading} onLogin={handleLogin} />
      </div>
    );
  }

  const showInitialLoading = !monitor.hasLoaded && monitor.refreshing;
  const showEmpty = !showInitialLoading && monitor.objects.length === 0;

  return (
    <div className="mob-app">
      <header className="mob-header">
        <div className="mob-header-top">
          <div>
            <div className="mob-title">IZOTOPE // АКТИВЫ</div>
            <div className="mob-player">
              {session.displayName}{session.keyPrefix ? ` · ${session.keyPrefix}` : ''}
            </div>
          </div>
          <button
            className="mob-btn"
            type="button"
            onClick={handleLogout}
            title="Выйти и сменить API-ключ"
          >
            ВЫЙТИ
          </button>
        </div>
        <div className="mob-header-status">
          <span className="mob-updated">
            {monitor.refreshing
              ? 'ОБНОВЛЕНИЕ…'
              : monitor.lastUpdatedAt
                ? `Обновлено: ${formatClockTime(monitor.lastUpdatedAt)}`
                : '—'}
          </span>
          <button
            className="mob-btn mob-btn-primary"
            type="button"
            onClick={() => void monitor.refresh()}
            disabled={monitor.refreshing || monitor.authExpired}
          >
            {monitor.refreshing ? 'ОБНОВЛЕНИЕ…' : 'ОБНОВИТЬ'}
          </button>
        </div>
      </header>

      {monitor.lastError && (
        <div className="mob-banner mob-banner-error" role="alert">
          <div>{monitor.lastError}</div>
          {monitor.lastUpdatedAt != null && (
            <div className="mob-banner-sub">
              Последние успешные данные: {formatClockTime(monitor.lastUpdatedAt)}
            </div>
          )}
          {monitor.authExpired && (
            <button className="mob-btn" type="button" onClick={handleLogout}>
              ВОЙТИ ЗАНОВО
            </button>
          )}
        </div>
      )}

      {showInitialLoading && <div className="mob-loading">ЗАГРУЗКА АКТИВОВ…</div>}
      {showEmpty && <div className="mob-empty">Активов нет.</div>}

      <main className="mob-list-cards">
        {monitor.objects.map((object) => (
          <AssetCard
            key={object.id}
            object={object}
            live={monitor.live[object.id]}
            details={monitor.details[object.id]}
            expanded={monitor.expandedId === object.id}
            onToggle={monitor.toggleExpanded}
          />
        ))}
      </main>
    </div>
  );
}
