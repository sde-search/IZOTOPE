import { useState, type FormEvent } from 'react';
import { useAppStore } from '../store';

export function LoginScreen() {
  const login = useAppStore((s) => s.login);
  const loading = useAppStore((s) => s.sessionLoading);
  const error = useAppStore((s) => s.sessionError);
  const [key, setKey] = useState('');

  const submit = (event: FormEvent) => {
    event.preventDefault();
    void login(key);
  };

  return (
    <div className="login-screen">
      <div className="login-scanlines" aria-hidden="true" />
      <form className="login-panel" onSubmit={submit}>
        <div className="login-kicker">IZOTOPE // TACTICAL BRIDGE</div>
        <h1>ВХОД В МОСТИК</h1>
        <p className="login-desc">
          Автовход через <code>/api/auth/dev-key</code> не сработал или ключ не принят.
          Введите API-ключ игрока. Ключ хранится только в этом браузере
          (<code>localStorage[&apos;izo_api_key&apos;]</code>).
        </p>
        <label className="field-label" htmlFor="api-key">API-КЛЮЧ</label>
        <input
          id="api-key"
          className="text-input mono"
          type="password"
          autoFocus
          autoComplete="off"
          placeholder="izo_…"
          value={key}
          onChange={(event) => setKey(event.target.value)}
        />
        {error && <div className="login-error">{error}</div>}
        <button className="btn primary full" type="submit" disabled={loading || !key.trim()}>
          {loading ? 'СОЕДИНЕНИЕ…' : 'ВОЙТИ НА МОСТИК'}
        </button>
        <button
          className="btn ghost full"
          type="button"
          onClick={() => void useAppStore.getState().initSession()}
          disabled={loading}
        >ПОВТОРИТЬ АВТОВХОД</button>
        <a className="login-legacy" href="/">← legacy dev-UI</a>
      </form>
    </div>
  );
}
