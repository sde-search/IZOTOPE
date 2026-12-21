export interface AndroidBridge {
  notifyEvent?: (title: string, body: string) => void;
}

declare global {
  interface Window {
    IZOTOPE_ANDROID?: AndroidBridge;
  }
}

const MAX_TITLE_LENGTH = 120;
const MAX_BODY_LENGTH = 500;

function clampText(value: string, maxLength: number): string {
  if (typeof value !== 'string') return '';
  const normalized = value.replace(/\s+/g, ' ').trim();
  return normalized.length > maxLength ? `${normalized.slice(0, maxLength - 1)}…` : normalized;
}

/** Нативные Android-уведомления через JS-мост; безопасно, если моста нет. */
export function notifyAndroid(title: string, body: string): void {
  try {
    const bridge = typeof window !== 'undefined' ? window.IZOTOPE_ANDROID : undefined;
    if (!bridge || typeof bridge.notifyEvent !== 'function') return;
    bridge.notifyEvent(clampText(title, MAX_TITLE_LENGTH), clampText(body, MAX_BODY_LENGTH));
  } catch {
    // Мост недоступен (браузер, тесты, старый APK) — не ломаем монитор.
  }
}
