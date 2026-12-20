/** Optimistic command locks keyed by causationId (Idempotency-Key in REST). */
export interface PendingCommand {
  causationId: string;
  label: string;
  startedAt: number;
  rollback?: () => void;
}

export class PendingTable {
  private readonly items = new Map<string, PendingCommand>();
  private readonly listeners = new Set<() => void>();

  begin(command: Omit<PendingCommand, 'startedAt'> & { startedAt?: number }): PendingCommand {
    const entry: PendingCommand = { ...command, startedAt: command.startedAt ?? Date.now() };
    this.items.set(entry.causationId, entry);
    this.emit();
    return entry;
  }

  has(causationId: string): boolean {
    return this.items.has(causationId);
  }

  get(causationId: string): PendingCommand | undefined {
    return this.items.get(causationId);
  }

  /** Resolve on matching SignalR causationId; rollback is NOT invoked on success. */
  resolve(causationId: string): PendingCommand | undefined {
    const entry = this.items.get(causationId);
    if (!entry) return undefined;
    this.items.delete(causationId);
    this.emit();
    return entry;
  }

  /** HTTP error: invoke optimistic rollback once and remove the lock. */
  fail(causationId: string, _error?: unknown): PendingCommand | undefined {
    const entry = this.items.get(causationId);
    if (!entry) return undefined;
    this.items.delete(causationId);
    try {
      entry.rollback?.();
    } catch {
      // rollback callback must never break command flow
    }
    this.emit();
    return entry;
  }

  /** Drop stale locks without rolling back (event may have been dropped while offline). */
  expire(now: number = Date.now(), ttlMs: number = 15_000): string[] {
    const removed: string[] = [];
    for (const [key, entry] of this.items) {
      if (now - entry.startedAt >= ttlMs) {
        this.items.delete(key);
        removed.push(key);
      }
    }
    if (removed.length > 0) this.emit();
    return removed;
  }

  list(): PendingCommand[] {
    return Array.from(this.items.values());
  }

  subscribe(listener: () => void): () => void {
    this.listeners.add(listener);
    return () => this.listeners.delete(listener);
  }

  private emit(): void {
    for (const listener of this.listeners) listener();
  }
}
