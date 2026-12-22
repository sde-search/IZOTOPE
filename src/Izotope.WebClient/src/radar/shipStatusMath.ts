import { formatExact, parseBigInt } from '../realtime/bigint';

export type BadgeTone = 'sonar' | 'amber' | 'danger' | 'violet' | 'dim';

export interface ShipBadge {
  id: string;
  label: string;
  tone: BadgeTone;
}

export interface ShipBadgeInput {
  inTransit: boolean;
  fuelEmpty: boolean;
  miningActive: boolean;
  craftActive: boolean;
  constructionActive: boolean;
  aiRunning: boolean;
}

/** Цветные бейджи активных состояний корабля/станции. */
export function shipBadges(input: ShipBadgeInput): ShipBadge[] {
  const badges: ShipBadge[] = [];
  if (input.inTransit) badges.push({ id: 'transit', label: 'В ПОЛЁТЕ', tone: 'amber' });
  if (input.fuelEmpty) badges.push({ id: 'drift', label: 'ДРЕЙФ (НЕТ ТОПЛИВА)', tone: 'danger' });
  if (input.miningActive) badges.push({ id: 'mining', label: 'ДОБЫЧА', tone: 'sonar' });
  if (input.craftActive) badges.push({ id: 'craft', label: 'КРАФТ', tone: 'violet' });
  if (input.constructionActive) badges.push({ id: 'construction', label: 'СТРОЙКА', tone: 'amber' });
  if (input.aiRunning) badges.push({ id: 'ai', label: 'ИИ АКТИВЕН', tone: 'violet' });
  if (badges.length === 0) badges.push({ id: 'idle', label: 'СТОЯНКА', tone: 'dim' });
  return badges;
}

/** Секунды полёта до цели по расстоянию и скорости (BigInt, потолок не нужен). */
export function computeEtaSeconds(
  remainingDistance: string | bigint,
  maxSpeed: number,
): bigint | null {
  const distance = typeof remainingDistance === 'bigint'
    ? remainingDistance
    : parseBigInt(remainingDistance);
  if (distance <= 0n) return 0n;
  if (!Number.isFinite(maxSpeed) || maxSpeed <= 0) return null;
  const speed = BigInt(Math.trunc(maxSpeed));
  return (distance * 3600n + speed - 1n) / speed;
}

/** ETA в формате «~1 ч 24 м 15 с», «На месте» или «Нет двигателя». */
export function formatEta(seconds: bigint | null): string {
  if (seconds === null) return 'Нет двигателя';
  if (seconds <= 0n) return 'На месте';
  const capped = seconds > 999_999_999n ? 999_999_999n : seconds;
  const n = Number(capped);
  const d = Math.floor(n / 86400);
  const h = Math.floor((n % 86400) / 3600);
  const m = Math.floor((n % 3600) / 60);
  const s = n % 60;
  const parts: string[] = [];
  if (d > 0) parts.push(`${d} д`);
  if (h > 0) parts.push(`${h} ч`);
  if (m > 0) parts.push(`${m} м`);
  if (s > 0 || parts.length === 0) parts.push(`${s} с`);
  return `~${parts.join(' ')}`;
}

/** Короткая длительность без секунд для «До дрейфа: 3 ч 42 м». */
export function formatShortDuration(seconds: bigint): string {
  if (seconds <= 0n) return '0 с';
  const capped = seconds > 999_999_999n ? 999_999_999n : seconds;
  const n = Number(capped);
  const d = Math.floor(n / 86400);
  const h = Math.floor((n % 86400) / 3600);
  const m = Math.floor((n % 3600) / 60);
  const s = n % 60;
  if (d > 0) return `${d} д ${h} ч`;
  if (h > 0) return `${h} ч ${m} м`;
  if (m > 0) return `${m} м ${s} с`;
  return `${s} с`;
}

/** Расход/сбор за 1-секундный тик в сотых кванта (целочисленно, округление к ближайшей сотой). */
export function perTickHundredths(ratePerHour: bigint): bigint {
  if (ratePerHour <= 0n) return 0n;
  return (ratePerHour * 100n + 1800n) / 3600n;
}

export function formatPerTick(ratePerHour: bigint): string {
  const hundredths = perTickHundredths(ratePerHour);
  const whole = hundredths / 100n;
  const frac = hundredths % 100n;
  return `${whole}.${frac.toString().padStart(2, '0')}`;
}

/** Секунды до опустошения бака при текущем расходе; null — расход нулевой. */
export function timeToEmptySeconds(
  fill: string | bigint,
  burnPerHour: string | bigint,
): bigint | null {
  const fillAmount = parseBigInt(fill);
  const burn = parseBigInt(burnPerHour);
  if (burn <= 0n) return null;
  if (fillAmount <= 0n) return 0n;
  return (fillAmount * 3600n) / burn;
}

/** Секунды до полного бака при текущем сборе; null — сбор нулевой или бак полон. */
export function timeToFullSeconds(
  capacity: string | bigint,
  fill: string | bigint,
  harvestPerHour: string | bigint,
): bigint | null {
  const cap = parseBigInt(capacity);
  const fillAmount = parseBigInt(fill);
  const harvest = parseBigInt(harvestPerHour);
  if (harvest <= 0n || cap <= fillAmount) return null;
  return ((cap - fillAmount) * 3600n) / harvest;
}

export function formatFlowLine(ratePerHour: string | bigint, kind: 'burn' | 'harvest'): string {
  const rate = parseBigInt(ratePerHour);
  const sign = kind === 'burn' ? '-' : '+';
  const perTick = formatPerTick(rate);
  return `${kind === 'burn' ? 'Расход' : 'Сбор'}: ${sign}${formatExact(rate)}/ч (${sign}${perTick}/тик)`;
}

export interface ObserverSpeedView {
  inTransit: boolean;
  current: number;
  max: number;
}

/** Честная текущая скорость: на стоянке всегда 0, в пути — скорость наблюдателя. */
export function observerSpeedView(
  observer: { inTransit?: boolean; speed?: number | null; maxSpeed?: number | null } | null | undefined,
): ObserverSpeedView {
  const maxRaw = Number(observer?.maxSpeed ?? 0);
  const max = Number.isFinite(maxRaw) ? Math.max(0, maxRaw) : 0;
  const inTransit = Boolean(observer?.inTransit);
  if (!inTransit) return { inTransit, current: 0, max };
  const raw = observer?.speed != null ? Number(observer.speed) : max;
  const current = Number.isFinite(raw) ? Math.max(0, raw) : 0;
  return { inTransit, current, max };
}
/** Статус положения корабля у планеты: «НА ПЛАНЕТЕ · имя» / «НА ОРБИТЕ · имя» или null. */
export function planetPositionLabel(
  status: string | null | undefined,
  name?: string | null,
): string | null {
  if (status !== 'landed' && status !== 'orbit') return null;
  const label = status === 'landed' ? 'НА ПЛАНЕТЕ' : 'НА ОРБИТЕ';
  const cleanName = name?.trim();
  return cleanName ? `${label} · ${cleanName}` : label;
}
