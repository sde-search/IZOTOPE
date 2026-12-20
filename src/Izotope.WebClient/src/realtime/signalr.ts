import * as signalR from '@microsoft/signalr';
import { getApiKey, request } from '../api/client';

export type ConnectionStatus = 'connecting' | 'syncing' | 'live' | 'offline';

export interface RealtimeEnvelope {
  schemaVersion: number;
  stream: string;
  seq: number;
  turn: number;
  serverUtc: string;
  causationId?: string | null;
  type: string;
  payload: Record<string, unknown>;
}

export interface TickBundleEnvelope {
  turn: number;
  serverUtc: string;
  nextTickUtc?: string | null;
  tickDurationMs: number;
  conservationBalanced?: boolean | null;
  events: RealtimeEnvelope[];
}

export interface SubscribeResult {
  subscribed: boolean;
  currentSeq: number;
  resyncRequired: boolean;
  missedEvents: RealtimeEnvelope[];
}

export interface RealtimeHandlers {
  onStatus: (status: ConnectionStatus, detail?: string) => void;
  onEnvelope: (envelope: RealtimeEnvelope, scope: 'entity' | 'player' | 'clock') => void;
  onClockTick?: (bundle: TickBundleEnvelope) => void;
  onResyncRequired?: () => void;
  onTimeSync?: (offsetMs: number, rttMs: number) => void;
}

interface TicketResponse {
  ticket: string;
  expiresInSeconds: number;
  hubUrl: string;
}

export class RealtimeManager {
  private connection: signalR.HubConnection | null = null;
  private status: ConnectionStatus = 'offline';
  private stopped = true;
  private reconnectTimer: ReturnType<typeof setTimeout> | null = null;
  private pingTimer: ReturnType<typeof setInterval> | null = null;
  private reconnectAttempt = 0;
  private entityId: string | null = null;
  private currentHubUrl = '/hubs/game';
  private readonly lastSeq = new Map<string, number>();
  private readonly handlers: RealtimeHandlers;
  private clockOffsetMs = 0;
  private rttMs = 0;
  private pingInFlight = false;

  constructor(handlers: RealtimeHandlers) {
    this.handlers = handlers;
  }

  getStatus(): ConnectionStatus {
    return this.status;
  }

  /** Server-corrected current time in milliseconds. */
  serverNow(): number {
    return Date.now() + this.clockOffsetMs;
  }

  getClockOffsetMs(): number {
    return this.clockOffsetMs;
  }

  getRttMs(): number {
    return this.rttMs;
  }

  async start(): Promise<void> {
    this.stopped = false;
    await this.connectFresh();
  }

  stop(): void {
    this.stopped = true;
    if (this.reconnectTimer) clearTimeout(this.reconnectTimer);
    if (this.pingTimer) clearInterval(this.pingTimer);
    this.reconnectTimer = null;
    this.pingTimer = null;
    const connection = this.connection;
    this.connection = null;
    if (connection) connection.stop().catch(() => undefined);
    this.setStatus('offline');
  }

  async subscribeEntity(entityId: string): Promise<SubscribeResult | null> {
    const previous = this.entityId;
    this.entityId = entityId;
    if (previous && previous !== entityId
      && this.connection && this.connection.state === signalR.HubConnectionState.Connected) {
      try {
        await this.connection.invoke('UnsubscribeEntityAsync', previous);
      } catch {
        // unsubscribe is best-effort; server access check still protects data
      }
    }
    return this.subscribeCurrent();
  }

  /** Apply missed events and resync state from REST. */
  private async subscribeCurrent(): Promise<SubscribeResult | null> {
    if (!this.entityId || !this.connection || this.connection.state !== signalR.HubConnectionState.Connected) {
      return null;
    }
    const entity = this.entityId;
    const seq = this.lastSeq.get(entity) ?? null;
    try {
      const result = await this.connection.invoke<SubscribeResult>(
        'SubscribeEntityAsync',
        entity,
        seq,
      );
      if (result.missedEvents?.length) {
        for (const envelope of result.missedEvents) {
          this.dispatchEnvelope(envelope);
        }
      }
      this.lastSeq.set(entity, result.currentSeq);
      if (result.resyncRequired) {
        this.handlers.onResyncRequired?.();
      }
      return result;
    } catch (error) {
      this.handlers.onStatus('syncing', `Подписка: ${(error as Error).message}`);
      return null;
    }
  }

  private setStatus(status: ConnectionStatus, detail?: string): void {
    if (this.status === status && !detail) return;
    this.status = status;
    this.handlers.onStatus(status, detail);
  }

  private async connectFresh(): Promise<void> {
    if (this.stopped) return;
    this.setStatus('connecting');
    try {
      const key = getApiKey();
      const ticket = await request<TicketResponse>('/api/auth/realtime-ticket', {
        method: 'POST',
      });
      this.currentHubUrl = ticket.hubUrl || '/hubs/game';
      const url = `${this.currentHubUrl}?ticket=${encodeURIComponent(ticket.ticket)}`;
      const connection = new signalR.HubConnectionBuilder()
        .withUrl(url)
        .configureLogging(signalR.LogLevel.None)
        .build();

      connection.on('ReceiveEvent', (envelope: RealtimeEnvelope) => this.dispatchEnvelope(envelope));
      connection.on('ReceiveTickBundle', (bundle: TickBundleEnvelope) => this.handleBundle(bundle));
      connection.onclose((error) => this.handleClose(error));
      connection.onreconnecting(() => this.setStatus('syncing'));
      connection.onreconnected(async () => {
        await this.subscribeCurrent();
        this.setStatus('live');
      });

      this.connection = connection;
      await connection.start();
      if (this.stopped) {
        await connection.stop();
        return;
      }
      this.reconnectAttempt = 0;
      this.setStatus('syncing');
      await this.syncTime();
      await this.subscribeCurrent();
      this.setStatus('live');
      this.startPingLoop();
      // Ensure key still used (suppresses unused warning if auth flows change).
      void key;
    } catch (error) {
      this.setStatus('offline', (error as Error).message);
      this.scheduleReconnect();
    }
  }

  private startPingLoop(): void {
    if (this.pingTimer) clearInterval(this.pingTimer);
    this.pingTimer = setInterval(() => {
      this.syncTime().catch(() => undefined);
    }, 10_000);
  }

  private handleClose(error?: Error): void {
    this.connection = null;
    if (this.stopped) return;
    this.setStatus('offline', error?.message);
    if (this.pingTimer) clearInterval(this.pingTimer);
    this.pingTimer = null;
    this.scheduleReconnect();
  }

  private scheduleReconnect(): void {
    if (this.stopped || this.reconnectTimer) return;
    const delay = Math.min(10_000, 500 * Math.pow(2, Math.min(5, this.reconnectAttempt++)));
    this.setStatus('syncing', 'Переподключение…');
    this.reconnectTimer = setTimeout(() => {
      this.reconnectTimer = null;
      this.connectFresh().catch(() => this.scheduleReconnect());
    }, delay);
  }

  private dispatchEnvelope(envelope: RealtimeEnvelope): void {
    const scope = envelope.stream === 'world:clock'
      ? 'clock'
      : envelope.stream.startsWith('entity:')
        ? 'entity'
        : 'player';
    if (envelope.stream.startsWith('entity:')) {
      const id = envelope.stream.slice('entity:'.length);
      const prev = this.lastSeq.get(id) ?? 0;
      if (envelope.seq > prev) this.lastSeq.set(id, envelope.seq);
    }
    this.handlers.onEnvelope(envelope, scope);
  }

  private handleBundle(bundle: TickBundleEnvelope): void {
    for (const envelope of bundle.events) this.dispatchEnvelope(envelope);
    this.handlers.onClockTick?.(bundle);
  }

  /** NTP-lite: 5 sequential RPC pings, median offset and RTT. */
  async syncTime(samples = 5): Promise<void> {
    if (!this.connection || this.connection.state !== signalR.HubConnectionState.Connected) return;
    const offsets: number[] = [];
    const rtts: number[] = [];
    for (let i = 0; i < samples; i++) {
      const sentLocal = Date.now();
      const t0 = performance.now();
      const pong = await this.connection.invoke<{ clientSentUnixMs: number; serverUtcMs: number }>(
        'PingClockAsync',
        sentLocal,
      );
      const t1 = performance.now();
      const received = Date.now();
      const rtt = Math.max(0, t1 - t0);
      const midpoint = sentLocal + (received - sentLocal) / 2;
      offsets.push(pong.serverUtcMs - midpoint);
      rtts.push(rtt);
      if (i < samples - 1) await new Promise((resolve) => setTimeout(resolve, 40));
    }
    offsets.sort((a, b) => a - b);
    rtts.sort((a, b) => a - b);
    this.clockOffsetMs = offsets[Math.floor(offsets.length / 2)] ?? 0;
    this.rttMs = rtts[Math.floor(rtts.length / 2)] ?? 0;
    this.handlers.onTimeSync?.(this.clockOffsetMs, this.rttMs);
  }
}

export function median(values: number[]): number {
  if (values.length === 0) return 0;
  const sorted = [...values].sort((a, b) => a - b);
  return sorted[Math.floor(sorted.length / 2)];
}
