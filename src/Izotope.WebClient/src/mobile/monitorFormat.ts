import { AuthError } from '../api/client';
import { ApiError } from '../api/types';
import { parseBigInt } from '../realtime/bigint';

export function describeError(error: unknown): string {
  if (error instanceof AuthError) return error.message;
  if (error instanceof ApiError) {
    if (error.status === 0) return error.body.error || 'Сервер недоступен (сетевая ошибка).';
    if (error.status === 401) return 'Сессия истекла или ключ не принят (401).';
    if (error.status === 403) return 'Доступ запрещён (403).';
    if (error.status === 503) return 'Сервер недоступен (503).';
    return error.displayMessage || `Ошибка ${error.status}`;
  }
  if (error instanceof Error) return error.message || 'Неизвестная ошибка.';
  return String(error);
}

export function isUnauthorizedError(error: unknown): boolean {
  return error instanceof ApiError && error.status === 401;
}

/** Милли-кванты/ч → кванты/ч с точностью до тысячных, без Number() на больших значениях. */
export function formatMilliRate(milli: string | bigint): string {
  const value = parseBigInt(milli);
  const negative = value < 0n;
  const abs = negative ? -value : value;
  const whole = abs / 1000n;
  const frac = (abs % 1000n).toString().padStart(3, '0').replace(/0+$/, '');
  return `${negative ? '-' : ''}${whole.toString()}${frac ? `.${frac}` : ''}`;
}

/** Промилле (0..1000) → проценты с одним знаком. */
export function formatPermillePercent(permille: number): string {
  const safe = Number.isFinite(permille) ? permille : 0;
  return `${(safe / 10).toFixed(1)}%`;
}

export function formatProgressPercent(permille: number): string {
  return formatPermillePercent(permille);
}

const BLOCKED_REASON_LABELS: Record<string, string> = {
  disabled: 'выключено',
  not_covered: 'канал не покрыт',
  zero_rate: 'ставка 0',
  no_substance: 'вещество не выбрано',
  no_target: 'нет цели',
  out_of_range: 'цель вне радиуса',
  zero_distance_factor: 'нулевой коэффициент дистанции',
  target_no_substance: 'у цели нет выбранного вещества',
  no_destination: 'нет назначения',
  cargo_full: 'трюм полон',
};

export function blockedReasonLabel(reason: string): string {
  return BLOCKED_REASON_LABELS[reason] ?? reason;
}

export function blockedReasonLabels(reasons: readonly string[] | null | undefined): string[] {
  return (reasons ?? []).map(blockedReasonLabel);
}

export function formatClockTime(ms: number | null | undefined): string {
  if (ms == null || !Number.isFinite(ms)) return '—';
  const d = new Date(ms);
  const pad = (n: number) => String(n).padStart(2, '0');
  return `${pad(d.getHours())}:${pad(d.getMinutes())}:${pad(d.getSeconds())}`;
}

export function formatDateTime(iso: string | null | undefined): string {
  if (!iso) return '—';
  const ms = Date.parse(iso);
  if (!Number.isFinite(ms)) return '—';
  const d = new Date(ms);
  const pad = (n: number) => String(n).padStart(2, '0');
  return `${pad(d.getDate())}.${pad(d.getMonth() + 1)} ${pad(d.getHours())}:${pad(d.getMinutes())}:${pad(d.getSeconds())}`;
}
