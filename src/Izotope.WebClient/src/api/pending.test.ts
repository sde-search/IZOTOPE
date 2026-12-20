import { describe, expect, it } from 'vitest';
import { PendingTable } from './pending';

describe('PendingTable', () => {
  it('registers and resolves optimistic command by causationId', () => {
    const table = new PendingTable();
    let rolledBack = 0;
    table.begin({
      causationId: 'key-1',
      label: 'Курс',
      rollback: () => { rolledBack++; },
    });
    expect(table.has('key-1')).toBe(true);
    expect(table.resolve('key-1')?.label).toBe('Курс');
    expect(table.has('key-1')).toBe(false);
    expect(rolledBack).toBe(0);
  });

  it('runs rollback exactly once on failure', () => {
    const table = new PendingTable();
    let rolledBack = 0;
    table.begin({
      causationId: 'key-2',
      label: 'Антенна',
      rollback: () => { rolledBack++; },
    });
    expect(table.fail('key-2', '400')).toBeTruthy();
    expect(table.fail('key-2', '400')).toBeUndefined();
    expect(rolledBack).toBe(1);
  });

  it('notifies listeners and expires stale locks', () => {
    const table = new PendingTable();
    let notifications = 0;
    const unsubscribe = table.subscribe(() => { notifications++; });
    table.begin({ causationId: 'old', label: 'old', startedAt: 1 });
    table.begin({ causationId: 'new', label: 'new', startedAt: 1000 });
    expect(table.expire(1200, 500)).toEqual(['old']);
    expect(table.list().map((item) => item.causationId)).toEqual(['new']);
    expect(notifications).toBeGreaterThanOrEqual(3);
    unsubscribe();
  });
});
