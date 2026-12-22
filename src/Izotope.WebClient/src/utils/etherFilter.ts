import type { LogLine } from '../store';

const MECHANIC_TICK_KINDS = /^(craft\.|mining\.|construction$|disintegration$|ai$|mechanic$|aging$|fuel$|fuel\.|speed$|tank$|cargo$)/i;

/**
 * Защитный фильтр ЭФИРА: служебные 1 Гц строки механик («Механика craft.t3: tick»
 * и т.п.) не должны попадать в журнал, даже если пришли из liveLines или player_events.
 */
export function isServiceTickLine(line: Pick<LogLine, 'kind' | 'message'>): boolean {
  const kind = (line.kind ?? '').trim();
  const message = (line.message ?? '').trim();
  if (!message) return false;
  const lowerKind = kind.toLowerCase();
  if (lowerKind === 'tick' || lowerKind === 'mechanic_tick' || lowerKind === 'mechanic.error') return false;
  const hasTickToken = /(^|[^a-zа-я0-9_])tick([^a-zа-я0-9_]|$)/i.test(message);
  if (!hasTickToken) return false;
  if (/^механика\s+\S+:\s*tick\b/i.test(message)) return true;
  return MECHANIC_TICK_KINDS.test(lowerKind);
}
