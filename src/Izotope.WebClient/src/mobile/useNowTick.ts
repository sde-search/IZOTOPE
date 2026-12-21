import { useEffect, useState } from 'react';

const NOW_TICK_INTERVAL_MS = 1000;

/** Тикающие текущие миллисекунды раз в секунду; пауза при скрытой вкладке. */
export function useNowTick(enabled: boolean): number {
  const [nowMs, setNowMs] = useState(() => Date.now());

  useEffect(() => {
    if (!enabled) return;
    let timer: number | null = null;
    const tick = () => setNowMs(Date.now());
    const stop = () => {
      if (timer !== null) {
        window.clearInterval(timer);
        timer = null;
      }
    };
    const start = () => {
      if (timer === null) {
        tick();
        timer = window.setInterval(tick, NOW_TICK_INTERVAL_MS);
      }
    };
    const onVisibility = () => {
      if (document.hidden) {
        stop();
      } else {
        tick();
        start();
      }
    };
    tick();
    if (!document.hidden) start();
    document.addEventListener('visibilitychange', onVisibility);
    return () => {
      stop();
      document.removeEventListener('visibilitychange', onVisibility);
    };
  }, [enabled]);

  return nowMs;
}
