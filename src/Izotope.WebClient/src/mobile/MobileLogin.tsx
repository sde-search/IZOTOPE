import { useState, type FormEvent } from 'react';

interface MobileLoginProps {
  error: string | null;
  loading: boolean;
  onLogin: (key: string) => Promise<void> | void;
}

export function MobileLogin({ error, loading, onLogin }: MobileLoginProps) {
  const [key, setKey] = useState('');
  const submit = (event: FormEvent) => {
    event.preventDefault();
    const trimmed = key.trim();
    if (!trimmed || loading) return;
    void onLogin(trimmed);
  };

  return (
    <div className="mob-login">
      <form className="mob-login-panel" onSubmit={submit}>
        <div className="mob-login-kicker">IZOTOPE // АКТИВЫ</div>
        <h1 className="mob-login-title">ВХОД</h1>
        <p className="mob-login-desc">
          Автовход не сработал или ключ не принят. Введите API-ключ игрока.
          Ключ хранится только в этом браузере.
        </p>
        <label className="mob-field-label" htmlFor="mob-api-key">API-КЛЮЧ</label>
        <input
          id="mob-api-key"
          className="mob-input mono"
          type="password"
          autoComplete="off"
          placeholder="izo_…"
          value={key}
          onChange={(event) => setKey(event.target.value)}
        />
        {error && <div className="mob-login-error" role="alert">{error}</div>}
        <button className="mob-btn mob-btn-primary mob-btn-full" type="submit" disabled={loading || !key.trim()}>
          {loading ? 'ВХОД…' : 'ВОЙТИ'}
        </button>
        <p className="mob-login-hint">
          Ключ сохраняется в localStorage браузера и используется для запросов к серверу.
        </p>
      </form>
    </div>
  );
}
