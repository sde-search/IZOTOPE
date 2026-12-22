import { create } from 'zustand';
import { api } from './api/endpoints';
import { AuthError, loginWithKey, resolveSession, setApiKey } from './api/client';
import { ApiError, type AiProgram, type AntennaStatus, type CargoState, type EntityDetails, type FuelState, type OwnedObject, type PlayerMe, type PolarContact, type PolarEcho, type PolarSnapshot, type PolarWave, type PulseResponse, type RadarDiscoveryItem, type StopNavigationResponse, type PlanetActionResponse, type DisintegrationStatus, type SubstanceRow, type TurnClock, type WorldOverview } from './api/types';
import { PendingTable, type PendingCommand } from './api/pending';
import { generateIdempotencyKey } from './realtime/idempotency';
import type { ConnectionStatus, RealtimeEnvelope, TickBundleEnvelope } from './realtime/signalr';
import { parseBigInt } from './realtime/bigint';
import { mergeSyncedWaves } from './realtime/radarSync';
import type { InteractionMode, RadarTarget } from './radar/radarTypes';
import { signatureKindLabel } from './radar/echoAlertMath';
import {
  clampAllWindows,
  closeWindow,
  defaultWindows,
  focusWindow,
  loadWindows,
  moveWindow,
  moveWindowSnapped,
  openWindow,
  resizeWindow,
  resizeWindowSnapped,
  resetWindowScale,
  resolveViewport,
  saveWindows,
  stepWindowScale,
  tileWindows,
  toggleWindow,
  type ModuleId,
  type Viewport,
  type WindowLayout,
} from './windows/WindowManager';
import { ZERO_PAN, clampZoom, stepZoom, type PanOffset } from './radar/panMath';

export const pendingTable = new PendingTable();
let substancesPromise: Promise<void> | null = null;

export interface LogLine {
  id: string;
  turn: number;
  kind: string;
  message: string;
  createdAt: string;
  live?: boolean;
}

export interface AudioCue {
  id: number;
  kind: 'wave' | 'echo' | 'comms' | 'alert' | 'ui' | 'danger';
  strength?: number;
}

export interface EchoAlert {
  id: string;
  echoId: number;
  entityId?: string;
  glyph: string;
  charted: boolean;
  signatureClass: string;
  kindLabel: string;
  bearingDeg: number;
  distance: number;
  detectedAtUtc: string;
  expiresAtUtc: string;
}

export type ScanDiscoveryStatus = 'new' | 'repeat' | 'transient';

export interface ScanSessionResult {
  echoId: number;
  waveId: number;
  entityId?: string;
  glyph: string;
  signatureClass: string;
  discoveryStatus: ScanDiscoveryStatus;
  charted: boolean;
  bearingDeg: number;
  distance: number;
  detectedAtUtc: string;
  expiresAtUtc?: string;
}

export interface ScanSession {
  entityId: string | null;
  waveId: number | null;
  kind?: string;
  angleStart: number | null;
  angleEnd: number | null;
  maxRadius: number | null;
  cargoProtium: string | null;
  fuelSpent: string | null;
  results: ScanSessionResult[];
  /** Снимок прогресса activeScan; обновляется в refreshRadar. */
  currentRadius?: number;
  pendingEchoes?: number;
  expiresAtUtc?: string;
  /** Волна только что запущена этим клиентом; сбрасывается после подтверждения/grace. */
  localPending: boolean;
  localPendingAt?: number;
}

function normalizeDiscoveryStatus(value: unknown): ScanDiscoveryStatus {
  return value === 'new' || value === 'repeat' || value === 'transient' ? value : 'transient';
}

function echoToScanResult(echo: PolarEcho): ScanSessionResult {
  return {
    echoId: echo.echoId,
    waveId: echo.waveId,
    entityId: echo.entityId || undefined,
    glyph: echo.glyph,
    signatureClass: echo.signatureClass,
    discoveryStatus: normalizeDiscoveryStatus(echo.discoveryStatus),
    charted: Boolean(echo.charted),
    bearingDeg: echo.bearingDeg,
    distance: echo.distance,
    detectedAtUtc: echo.detectedAtUtc,
    expiresAtUtc: echo.expiresAtUtc,
  };
}

function mergeScanResults(results: ScanSessionResult[], incoming: ScanSessionResult): ScanSessionResult[] {
  const filtered = results.filter((item) => {
    if (item.echoId === incoming.echoId) return false;
    if (incoming.entityId && item.entityId === incoming.entityId) return false;
    return true;
  });
  return [...filtered, incoming];
}

/** Эхо принадлежит сессии: по waveId, либо легаси-эхо waveId 0 для activeScan без waveId. */
function echoMatchesSession(session: ScanSession, echo: Pick<PolarEcho, 'waveId'>): boolean {
  if (session.waveId != null) return echo.waveId === session.waveId;
  return echo.waveId === 0;
}

const LOCAL_PENDING_GRACE_MS = 3000;

function sessionFromActiveScan(entityId: string, active: NonNullable<PolarSnapshot['activeScan']>): ScanSession {
  return {
    entityId,
    waveId: typeof active.waveId === 'number' ? active.waveId : null,
    kind: active.kind,
    angleStart: active.angleStart ?? null,
    angleEnd: active.angleEnd ?? null,
    maxRadius: active.maxRadius ?? null,
    cargoProtium: null,
    fuelSpent: null,
    results: [],
    currentRadius: active.currentRadius ?? 0,
    pendingEchoes: active.pendingEchoes ?? 0,
    expiresAtUtc: active.expiresAtUtc,
    localPending: false,
  };
}

export interface AppState {
  sessionMe: PlayerMe | null;
  sessionLoading: boolean;
  sessionError: string | null;
  requiresKey: boolean;
  connectionStatus: ConnectionStatus;
  connectionDetail: string;
  rttMs: number;
  timeOffsetMs: number;
  clock: TurnClock | null;
  overview: WorldOverview | null;
  objects: OwnedObject[];
  selectedEntityId: string | null;
  radar: PolarSnapshot | null;
  /** UTC-момент серверного снимка радара (мс) для 60 FPS интерполяции; null до первого снимка. */
  snapshotServerUtcMs: number | null;
  /** Локальный момент получения снимка (мс) для перепривязки интерполяции. */
  snapshotReceivedAtMs: number | null;
  fuel: FuelState | null;
  cargo: CargoState | null;
  disintegration: DisintegrationStatus | null;
  antenna: AntennaStatus | null;
  entityDetails: EntityDetails | null;
  substancesById: Record<string, SubstanceRow>;
  discoveries: RadarDiscoveryItem[];
  discoveriesLoading: boolean;
  discoveriesError: string | null;
  events: LogLine[];
  liveLines: LogLine[];
  highlightGlyph: string | null;
  glyphDraft: string;
  pending: PendingCommand[];
  overlay: 'bridge' | 'blueprints' | 'ai';
  windows: WindowLayout;
  windowsViewport: Viewport;
  scannerMode: InteractionMode;
  scannerBand: 'system' | 'interstellar';
  scannerSectorWidthDeg: number;
  scannerAimDeg: number;
  mapScope: 'system' | 'galaxy';
  echoAlerts: EchoAlert[];
  unreadEther: number;
  activeTarget: RadarTarget | null;
  scanSession: ScanSession | null;
  mechanicVersion: number;
  audioCue: AudioCue | null;
  soundMuted: boolean;
  soundVolume: number;
  soundStarted: boolean;
  lastSyncAt: number;

  initSession: () => Promise<void>;
  login: (key: string) => Promise<void>;
  logout: () => void;
  setConnection: (status: ConnectionStatus, detail?: string) => void;
  setTimeSync: (offsetMs: number, rttMs: number) => void;
  refreshAll: () => Promise<void>;
  refreshClock: () => Promise<void>;
  refreshOverview: () => Promise<void>;
  refreshObjects: () => Promise<void>;
  refreshRadar: () => Promise<void>;
  refreshFuel: () => Promise<void>;
  refreshCargo: () => Promise<void>;
  refreshDisintegration: (entityId?: string) => Promise<void>;
  refreshAntenna: () => Promise<void>;
  refreshEntityDetails: () => Promise<void>;
  refreshDiscoveries: () => Promise<void>;
  loadSubstances: () => Promise<void>;
  loadEvents: () => Promise<void>;
  selectEntity: (id: string) => Promise<void>;
  pushLive: (kind: string, message: string, live?: boolean) => void;
  setHighlightGlyph: (glyph: string | null) => void;
  setGlyphDraft: (glyph: string) => void;
  setOverlay: (overlay: 'bridge' | 'blueprints' | 'ai') => void;
  toggleModule: (id: ModuleId) => void;
  openModule: (id: ModuleId) => void;
  closeModule: (id: ModuleId) => void;
  focusModule: (id: ModuleId) => void;
  moveModule: (id: ModuleId, x: number, y: number, snap?: boolean) => void;
  resizeModule: (id: ModuleId, width: number, height: number, snap?: boolean) => void;
  tileModules: () => void;
  mapZoom: number;
  mapPan: PanOffset;
  setMapZoom: (zoom: number) => void;
  setMapPan: (pan: PanOffset) => void;
  stepMapZoom: (direction: 1 | -1) => void;
  stepModuleScale: (id: ModuleId, delta: number) => void;
  resetModuleScale: (id: ModuleId) => void;
  setScannerMode: (mode: InteractionMode) => void;
  setScannerBand: (band: 'system' | 'interstellar') => void;
  setMapScope: (scope: 'system' | 'galaxy') => void;
  setScannerSectorWidth: (deg: number) => void;
  setScannerAimDeg: (deg: number) => void;
  dismissEchoAlert: (id: string) => void;
  markEtherRead: () => void;
  setActiveTarget: (target: RadarTarget | null) => void;
  closeActiveTarget: () => void;
  openRadarTarget: (target: RadarTarget) => void;
  syncWindowsViewport: () => void;
  resetModules: () => void;
  syncPending: () => void;
  setAudioCue: (kind: AudioCue['kind'], strength?: number) => void;
  setSoundMuted: (muted: boolean) => void;
  setSoundVolume: (volume: number) => void;
  markSoundStarted: () => void;
  executeCommand: <T>(label: string, fn: (key: string) => Promise<T>, rollback?: () => void) => Promise<T | null>;
  setAntennaMode: (entityId: string, mode: string) => Promise<void>;
  pumpTank: (entityId: string, direction: 'to_tank' | 'to_cargo', amount: string) => Promise<void>;
  setCourse: (glyph: string, entityId?: string, targetEntityId?: string) => Promise<void>;
  setPointCourse: (bearingMillideg: number, distance: number, entityId?: string) => Promise<void>;
  setHeading: (headingDeg: number, hours: number, entityId?: string) => Promise<void>;
  stopCourse: (entityId?: string) => Promise<StopNavigationResponse | null>;
  land: (entityId?: string) => Promise<PlanetActionResponse | null>;
  takeoff: (entityId?: string) => Promise<PlanetActionResponse | null>;
  mountModule: (shipEntityId: string, moduleEntityId: string) => Promise<boolean>;
  unmountModule: (moduleEntityId: string) => Promise<boolean>;
  jettisonContainer: (
    containerEntityId: string,
    items: Array<{ ledgerId: string; amount: string }>,
    shipEntityId?: string,
  ) => Promise<boolean>;
  transferContainer: (
    containerEntityId: string,
    action: 'take' | 'put',
    ledgerId: string,
    amount: string,
    observerEntityId?: string,
  ) => Promise<boolean>;
  startDisintegration: (entityId: string, amount?: string, sourceEntityId?: string) => Promise<boolean>;
  stopDisintegration: (entityId: string) => Promise<boolean>;
  sendPulse: (angleStart: number, angleEnd: number, entityId?: string) => Promise<PulseResponse | null>;
  sendChat: (message: string, angleStart: number, angleEnd: number, entityId?: string) => Promise<void>;
  saveMiningSettings: (
    body: { entityId: string; enabled?: boolean; substance?: number | null; key?: string },
  ) => Promise<boolean>;
  buildOrder: (entityId: string, blueprintId: string, components: Record<string, string>) => Promise<boolean>;
  craftOrder: (entityId: string, mechanicKey: string, blueprintId: string) => Promise<boolean>;
  saveAiProgram: (entityId: string, program: AiProgram, enabled?: boolean) => Promise<boolean>;
  aiControl: (entityId: string, action: 'pause' | 'resume' | 'restart') => Promise<boolean>;
  aiDelete: (entityId: string) => Promise<boolean>;
  handleEnvelope: (envelope: RealtimeEnvelope) => void;
  handleTickBundle: (bundle: TickBundleEnvelope) => void;
}

function errorText(error: unknown): string {
  if (error instanceof ApiError) return error.displayMessage;
  if (error instanceof AuthError) return error.message;
  return error instanceof Error ? error.message : String(error);
}

function payloadString(payload: Record<string, unknown>, key: string): string | null {
  const value = payload[key];
  return typeof value === 'string' ? value : value == null ? null : String(value);
}

let liveCounter = 0;
let radarRequestSeq = 0;
let discoveriesRequestSeq = 0;
const recentComms = new Map<string, number>();

function isDuplicateComms(payload: Record<string, unknown>): boolean {
  const key = [
    payloadString(payload, 'entityId') ?? '',
    payloadString(payload, 'senderGlyph') ?? payloadString(payload, 'originGlyph') ?? '',
    payloadString(payload, 'receivedAtUtc') ?? '',
    payloadString(payload, 'message') ?? '',
  ].join('|');
  const now = Date.now();
  const seen = recentComms.get(key);
  if (seen != null && now - seen < 3000) return true;
  recentComms.set(key, now);
  if (recentComms.size > 100) {
    for (const [entry, at] of recentComms) {
      if (now - at > 3000) recentComms.delete(entry);
    }
  }
  return false;
}

/** Служебный 1 Гц тик механики: повод обновить UI, но не строка для ЭФИРА. */
export function isServiceTickPayload(
  payload: Record<string, unknown> | null | undefined,
  status = '',
): boolean {
  const source = payload ?? {};
  const fields = [
    status,
    payloadString(source, 'status') ?? '',
    payloadString(source, 'action') ?? '',
    payloadString(source, 'reason') ?? '',
  ];
  return fields.some((value) => value.trim().toLowerCase() === 'tick');
}

export const useAppStore = create<AppState>()((set, get) => {
  const pushLive = (kind: string, message: string, live = true) => {
    const line: LogLine = {
      id: `live-${Date.now()}-${++liveCounter}`,
      turn: get().clock?.currentTurn ?? 0,
      kind,
      message,
      createdAt: new Date().toISOString(),
      live,
    };
    set((state) => ({ liveLines: [line, ...state.liveLines].slice(0, 200) }));
  };

  const runCommand = async <T,>(
    label: string,
    fn: (key: string) => Promise<T>,
    rollback?: () => void,
  ): Promise<T | null> => {
    const key = generateIdempotencyKey();
    pendingTable.begin({ causationId: key, label, rollback });
    set({ pending: pendingTable.list() });
    try {
      return await fn(key);
    } catch (error) {
      pendingTable.fail(key, error);
      set({ pending: pendingTable.list() });
      pushLive('error', `${label}: ${errorText(error)}`);
      return null;
    }
  };

  const triggerOsc = (kind: AudioCue['kind'], strength = 1) => {
    set({
      audioCue: { id: Date.now() + Math.random(), kind, strength },
    });
  };

  const state: AppState = {
    sessionMe: null,
    sessionLoading: true,
    sessionError: null,
    requiresKey: false,
    connectionStatus: 'offline',
    connectionDetail: '',
    rttMs: 0,
    timeOffsetMs: 0,
    clock: null,
    overview: null,
    objects: [],
    selectedEntityId: null,
    radar: null,
    snapshotServerUtcMs: null,
    snapshotReceivedAtMs: null,
    fuel: null,
    cargo: null,
    disintegration: null,
    antenna: null,
    entityDetails: null,
    substancesById: {},
    discoveries: [],
    discoveriesLoading: false,
    discoveriesError: null,
    events: [],
    liveLines: [],
    highlightGlyph: null,
    glyphDraft: '',
    pending: [],
    overlay: 'bridge',
    windows: loadWindows(resolveViewport()),
    windowsViewport: resolveViewport(),
    mapZoom: 1,
    mapPan: ZERO_PAN,
    scannerMode: 'course',
    scannerBand: 'system',
    scannerSectorWidthDeg: 45,
    scannerAimDeg: 0,
    mapScope: 'system',
    echoAlerts: [],
    unreadEther: 0,
    activeTarget: null,
    scanSession: null,
    mechanicVersion: 0,
    audioCue: null,
    soundMuted: (() => {
      try { return localStorage.getItem('izo_sound_muted') === '1'; } catch { return false; }
    })(),
    soundVolume: (() => {
      try {
        const raw = Number(localStorage.getItem('izo_sound_volume'));
        return Number.isFinite(raw) && raw >= 0 && raw <= 1 ? raw : 0.45;
      } catch { return 0.45; }
    })(),
    soundStarted: false,
    lastSyncAt: 0,

    initSession: async () => {
      set({ sessionLoading: true, sessionError: null });
      try {
        const me = await resolveSession();
        set({ sessionMe: me, sessionLoading: false, requiresKey: false, sessionError: null });
      } catch (error) {
        if (error instanceof AuthError) {
          set({ sessionMe: null, sessionLoading: false, requiresKey: true, sessionError: error.message });
        } else {
          set({
            sessionMe: null,
            sessionLoading: false,
            requiresKey: true,
            sessionError: `Не удалось подключиться: ${errorText(error)}`,
          });
        }
      }
    },

    login: async (key: string) => {
      set({ sessionLoading: true, sessionError: null });
      try {
        const me = await loginWithKey(key);
        set({ sessionMe: me, sessionLoading: false, requiresKey: false, sessionError: null });
      } catch (error) {
        set({ sessionLoading: false, requiresKey: true, sessionError: errorText(error) });
      }
    },

    logout: () => {
      setApiKey('');
      set({
        sessionMe: null,
        requiresKey: true,
        sessionError: 'Введите API-ключ игрока.',
        connectionStatus: 'offline',
        radar: null, snapshotServerUtcMs: null, snapshotReceivedAtMs: null,
        fuel: null, cargo: null, disintegration: null, antenna: null, objects: [], events: [], liveLines: [],
        scanSession: null, discoveries: [], discoveriesLoading: false, discoveriesError: null,
      });
    },

    setConnection: (status, detail = '') => set({ connectionStatus: status, connectionDetail: detail }),
    setTimeSync: (offsetMs, rttMs) => set({ timeOffsetMs: offsetMs, rttMs }),

    refreshAll: async () => {
      await Promise.allSettled([
        get().refreshClock(),
        get().refreshOverview(),
        get().refreshObjects(),
        get().loadEvents(),
        get().loadSubstances(),
      ]);
      const id = get().selectedEntityId;
      if (id) {
        await Promise.allSettled([
          get().refreshRadar(),
          get().refreshFuel(),
          get().refreshCargo(),
          get().refreshDisintegration(),
          get().refreshAntenna(),
          get().refreshEntityDetails(),
          get().refreshDiscoveries(),
        ]);
      }
      set({ lastSyncAt: Date.now() });
    },

    refreshClock: async () => {
      try {
        const clock = await api.clock();
        set({ clock });
      } catch {
        // clock polling must not spam log
      }
    },

    refreshOverview: async () => {
      try {
        set({ overview: await api.overview() });
      } catch {
        // ignore background failure
      }
    },

    refreshObjects: async () => {
      try {
        const { objects } = await api.objects();
        const selected = get().selectedEntityId;
        let nextSelected = selected;
        if (!nextSelected || !objects.some((item) => item.id === nextSelected)) {
          const me = get().sessionMe;
          nextSelected = objects.find((item) => item.id === me?.shipEntityId)?.id
            ?? objects.find((item) => item.isShip)?.id
            ?? objects[0]?.id
            ?? null;
        }
        set({ objects, selectedEntityId: nextSelected });
        if (nextSelected && nextSelected !== selected) {
          await get().selectEntity(nextSelected);
        }
      } catch {
        // ignore
      }
    },

    refreshRadar: async () => {
      const id = get().selectedEntityId;
      if (!id) return;
      const seq = ++radarRequestSeq;
      try {
        const radar = await api.radar(id, get().mapScope);
        if (get().selectedEntityId !== id || seq !== radarRequestSeq) return;
        const serverMs = Date.parse(radar.serverUtc);
        set({
          radar,
          snapshotServerUtcMs: Number.isFinite(serverMs) ? serverMs : Date.now() + get().timeOffsetMs,
          snapshotReceivedAtMs: Date.now(),
        });
        const currentSession = get().scanSession;
        let session = currentSession && currentSession.entityId === id ? { ...currentSession } : null;
        const active = radar.activeScan;
        const activeWaveId = typeof active?.waveId === 'number' ? active.waveId : null;
        if (active?.active && (!session
          || (activeWaveId != null ? session.waveId !== activeWaveId : session.waveId !== null))) {
          session = sessionFromActiveScan(id, active);
        }
        if (!session && (radar.echoes?.length ?? 0) > 0) {
          let latestWaveId: number | null = null;
          for (const echo of radar.echoes) {
            if (typeof echo.waveId === 'number' && (latestWaveId == null || echo.waveId > latestWaveId)) {
              latestWaveId = echo.waveId;
            }
          }
          session = {
            entityId: id,
            waveId: latestWaveId ?? 0,
            angleStart: null,
            angleEnd: null,
            maxRadius: null,
            cargoProtium: null,
            fuelSpent: null,
            results: [],
            localPending: false,
          };
        }
        if (!session) return;
        const activeConfirmed = Boolean(active?.active) && (activeWaveId == null
          ? session.waveId == null
          : session.waveId === activeWaveId);
        if (activeConfirmed || (active && (activeWaveId == null
          ? session.waveId == null
          : session.waveId === activeWaveId))) {
          if (active?.angleStart != null) session.angleStart = active.angleStart;
          if (active?.angleEnd != null) session.angleEnd = active.angleEnd;
          if (active?.maxRadius != null) session.maxRadius = active.maxRadius;
          if (typeof active?.currentRadius === 'number') session.currentRadius = active.currentRadius;
          if (typeof active?.pendingEchoes === 'number') session.pendingEchoes = active.pendingEchoes;
          if (active?.expiresAtUtc) session.expiresAtUtc = active.expiresAtUtc;
        }
        let results = session.results;
        let matchedEcho = false;
        for (const echo of radar.echoes ?? []) {
          if (echoMatchesSession(session, echo)) {
            results = mergeScanResults(results, echoToScanResult(echo));
            matchedEcho = true;
          }
        }
        session.results = results;
        if (activeConfirmed || matchedEcho) {
          session.localPending = false;
        } else if (session.localPending) {
          const started = session.localPendingAt;
          if (started == null || Date.now() - started > LOCAL_PENDING_GRACE_MS) {
            session.localPending = false;
          }
        }
        set({ scanSession: session });
      } catch {
        // ignore
      }
    },

    refreshFuel: async () => {
      const id = get().selectedEntityId;
      if (!id) return;
      try {
        const fuel = await api.fuel(id);
        if (get().selectedEntityId === id) set({ fuel });
      } catch {
        // ignore
      }
    },

    refreshCargo: async () => {
      const id = get().selectedEntityId;
      if (!id) return;
      try {
        const cargo = await api.cargo(id);
        if (get().selectedEntityId === id) set({ cargo });
      } catch {
        // ignore
      }
    },

    refreshDisintegration: async (entityId) => {
      const id = entityId ?? get().selectedEntityId;
      if (!id) {
        set({ disintegration: null });
        return;
      }
      try {
        const status = await api.disintegrationStatus(id);
        if ((get().selectedEntityId ?? id) === id) set({ disintegration: status });
      } catch {
        if ((get().selectedEntityId ?? id) === id) set({ disintegration: null });
      }
    },

    refreshAntenna: async () => {
      const id = get().selectedEntityId;
      if (!id) return;
      try {
        const antenna = await api.antenna(id);
        if (get().selectedEntityId === id) set({ antenna });
      } catch {
        // ignore
      }
    },

    refreshEntityDetails: async () => {
      const id = get().selectedEntityId;
      if (!id) return;
      try {
        const entityDetails = await api.entity(id);
        if (get().selectedEntityId === id) set({ entityDetails });
      } catch {
        // ignore
      }
    },

    refreshDiscoveries: async () => {
      const id = get().selectedEntityId;
      if (!id) {
        discoveriesRequestSeq += 1;
        set({ discoveries: [], discoveriesLoading: false, discoveriesError: null });
        return;
      }
      const seq = ++discoveriesRequestSeq;
      set({ discoveriesLoading: true, discoveriesError: null });
      try {
        const data = await api.discoveries(id);
        if (get().selectedEntityId !== id || seq !== discoveriesRequestSeq) return;
        set({
          discoveries: Array.isArray(data?.discoveries) ? data.discoveries : [],
          discoveriesLoading: false,
          discoveriesError: null,
        });
      } catch {
        if (get().selectedEntityId !== id || seq !== discoveriesRequestSeq) return;
        set({ discoveriesLoading: false, discoveriesError: 'Не удалось загрузить атлас' });
      }
    },

    loadEvents: async () => {
      try {
        const rows = await api.events(200);
        set({
          events: rows.map((row) => ({
            id: `srv-${row.id}`,
            turn: row.turn,
            kind: row.kind,
            message: row.message,
            createdAt: row.createdAt,
          })),
        });
      } catch {
        // ignore
      }
    },

    loadSubstances: async () => {
      if (Object.keys(get().substancesById).length > 0) return;
      if (substancesPromise) return substancesPromise;
      substancesPromise = (async () => {
        try {
          const data = await api.substances();
          const map: Record<string, SubstanceRow> = {};
          for (const row of data.substances) map[String(row.ledgerId)] = row;
          set({ substancesById: map });
        } catch {
          // ignore: fallback names остаются в компонентах
        } finally {
          substancesPromise = null;
        }
      })();
      return substancesPromise;
    },

    selectEntity: async (id) => {
      radarRequestSeq += 1;
      discoveriesRequestSeq += 1;
      set({
        selectedEntityId: id,
        radar: null, snapshotServerUtcMs: null, snapshotReceivedAtMs: null,
        fuel: null, cargo: null, disintegration: null, antenna: null, entityDetails: null,
        highlightGlyph: null,
        activeTarget: null,
        scanSession: null,
        discoveries: [], discoveriesLoading: false, discoveriesError: null,
      });
      await Promise.allSettled([
        get().refreshRadar(),
        get().refreshFuel(),
        get().refreshCargo(),
        get().refreshDisintegration(),
        get().refreshAntenna(),
        get().refreshEntityDetails(),
        get().refreshDiscoveries(),
      ]);
    },

    pushLive,
    setHighlightGlyph: (glyph) => set({ highlightGlyph: glyph }),
    setGlyphDraft: (glyph) => set({ glyphDraft: glyph }),
    setOverlay: (overlay) => set({ overlay }),

    toggleModule: (id) => {
      set((state) => {
        const windows = toggleWindow(state.windows, id, state.windowsViewport);
        saveWindows(windows);
        return id === 'ether' && windows.ether.open ? { windows, unreadEther: 0 } : { windows };
      });
      if (id === 'atlas' && get().windows.atlas.open) void get().refreshDiscoveries();
    },
    openModule: (id) => {
      set((state) => {
        const windows = openWindow(state.windows, id, state.windowsViewport);
        saveWindows(windows);
        return id === 'ether' && windows.ether.open ? { windows, unreadEther: 0 } : { windows };
      });
      if (id === 'atlas') void get().refreshDiscoveries();
    },
    closeModule: (id) => set((state) => {
      const windows = closeWindow(state.windows, id);
      saveWindows(windows);
      return { windows };
    }),
    focusModule: (id) => set((state) => {
      const windows = focusWindow(state.windows, id, state.windowsViewport);
      if (windows === state.windows) return state;
      saveWindows(windows);
      return { windows };
    }),
    moveModule: (id, x, y, snap = true) => set((state) => {
      const windows = snap
        ? moveWindowSnapped(state.windows, id, x, y, state.windowsViewport)
        : moveWindow(state.windows, id, x, y, state.windowsViewport);
      saveWindows(windows);
      return { windows };
    }),
    resizeModule: (id, width, height, snap = true) => set((state) => {
      const windows = snap
        ? resizeWindowSnapped(state.windows, id, width, height, state.windowsViewport)
        : resizeWindow(state.windows, id, width, height, state.windowsViewport);
      saveWindows(windows);
      return { windows };
    }),
    tileModules: () => set((state) => {
      const windows = tileWindows(state.windows, state.windowsViewport);
      saveWindows(windows);
      return { windows };
    }),
    setMapZoom: (zoom) => set({ mapZoom: clampZoom(zoom) }),
    setMapPan: (pan) => set({
      mapPan: {
        x: Number.isFinite(pan?.x) ? pan.x : 0,
        y: Number.isFinite(pan?.y) ? pan.y : 0,
      },
    }),
    stepMapZoom: (direction) => set((state) => ({ mapZoom: stepZoom(state.mapZoom, direction) })),
    stepModuleScale: (id, delta) => set((state) => {
      const windows = stepWindowScale(state.windows, id, delta, state.windowsViewport);
      if (windows === state.windows) return state;
      saveWindows(windows);
      return { windows };
    }),
    resetModuleScale: (id) => set((state) => {
      const windows = resetWindowScale(state.windows, id);
      if (windows === state.windows) return state;
      saveWindows(windows);
      return { windows };
    }),
    setScannerMode: (mode) => set({ scannerMode: mode }),
    setScannerBand: (band) => {
      const next = band === 'interstellar' ? 'interstellar' : 'system';
      const prev = get();
      // МЕЖЗВЁЗДНЫЙ всегда включает галактический масштаб (без рассинхрона band/scope).
      const nextScope = next === 'interstellar' ? 'galaxy' : prev.mapScope;
      const changed = prev.scannerBand !== next || prev.mapScope !== nextScope;
      set({ scannerBand: next, mapScope: nextScope, mapPan: ZERO_PAN, mapZoom: 1 });
      if (changed && prev.selectedEntityId) void get().refreshRadar();
    },
    setMapScope: (scope) => {
      const next = scope === 'galaxy' ? 'galaxy' : 'system';
      const prev = get();
      // СИСТЕМА несовместима с межзвёздным лучом: возвращаем системный сканер.
      const nextBand = next === 'system' && prev.scannerBand === 'interstellar'
        ? 'system'
        : prev.scannerBand;
      const changed = prev.mapScope !== next || prev.scannerBand !== nextBand;
      // Всегда сбрасываем камеру: после ГАЛАКТИКА/МЕЖЗВЁЗДНЫЙ зум и pan не должны залипать.
      set({ mapScope: next, scannerBand: nextBand, mapPan: ZERO_PAN, mapZoom: 1 });
      if (changed && prev.selectedEntityId) void get().refreshRadar();
    },
    setScannerSectorWidth: (deg) => set({
      scannerSectorWidthDeg: Math.max(1, Math.min(360, Math.round(Number.isFinite(deg) ? deg : 45))),
    }),
    setScannerAimDeg: (deg) => set({
      scannerAimDeg: ((Math.round(Number.isFinite(deg) ? deg : 0) % 360) + 360) % 360,
    }),
    dismissEchoAlert: (id) => set((state) => ({
      echoAlerts: state.echoAlerts.filter((item) => item.id !== id),
    })),
    markEtherRead: () => set({ unreadEther: 0 }),
    setActiveTarget: (target) => set(
      target ? { activeTarget: target, highlightGlyph: target.glyph } : { activeTarget: null },
    ),
    closeActiveTarget: () => set((state) => ({
      activeTarget: null,
      highlightGlyph: state.activeTarget && state.highlightGlyph === state.activeTarget.glyph
        ? null
        : state.highlightGlyph,
    })),
    openRadarTarget: (target) => set({ activeTarget: target, highlightGlyph: target.glyph }),
    syncWindowsViewport: () => set((state) => {
      const viewport = resolveViewport();
      const windows = clampAllWindows(state.windows, viewport);
      saveWindows(windows);
      return { windowsViewport: viewport, windows };
    }),
    resetModules: () => set((state) => {
      const viewport = resolveViewport();
      const windows = defaultWindows(viewport);
      saveWindows(windows);
      return { windowsViewport: viewport, windows, mapZoom: 1, mapPan: ZERO_PAN };
    }),
    syncPending: () => set({ pending: pendingTable.list() }),
    setAudioCue: (kind, strength) => triggerOsc(kind, strength),

    setSoundMuted: (muted) => {
      try { localStorage.setItem('izo_sound_muted', muted ? '1' : '0'); } catch { /* ignore */ }
      set({ soundMuted: muted });
    },
    setSoundVolume: (volume) => {
      const clamped = Math.max(0, Math.min(1, volume));
      try { localStorage.setItem('izo_sound_volume', String(clamped)); } catch { /* ignore */ }
      set({ soundVolume: clamped });
    },
    markSoundStarted: () => set({ soundStarted: true }),

    executeCommand: runCommand,

    setAntennaMode: async (entityId, mode) => {
      const previous = get().antenna;
      const rollback = () => set({ antenna: previous });
      set({
        antenna: previous
          ? {
              ...previous,
              mode,
              online: false,
              offlineUntilUtc: new Date(Date.now() + get().timeOffsetMs + 30_000).toISOString(),
            }
          : previous,
      });
      await runCommand(`Антенна → ${mode}`, async (key) => {
        const status = await api.setAntenna(entityId, mode, key);
        if (get().selectedEntityId === entityId) set({ antenna: status });
        pushLive('antenna', `Антенна переключена в режим «${mode}»`);
        triggerOsc('ui');
        void get().refreshRadar();
        return status;
      }, rollback);
    },

    pumpTank: async (entityId, direction, amount) => {
      let quantity: bigint;
      try {
        quantity = parseBigInt(amount);
      } catch {
        quantity = 0n;
      }
      if (quantity <= 0n) {
        pushLive('error', 'Перекачка: количество должно быть больше нуля.');
        return;
      }
      const previous = get().fuel;
      const rollback = () => set({ fuel: previous });
      if (previous) {
        const fill = parseBigInt(previous.protium);
        const cargoProtium = parseBigInt(previous.cargoProtium);
        const cap = parseBigInt(previous.tankCapacity);
        let nextFill = fill;
        let nextCargo = cargoProtium;
        if (direction === 'to_tank') {
          const moved = quantity < cargoProtium ? quantity : cargoProtium;
          const room = cap > fill ? cap - fill : 0n;
          const actual = moved < room ? moved : room;
          nextFill = fill + actual;
          nextCargo = cargoProtium - actual;
        } else {
          const actual = quantity < fill ? quantity : fill;
          nextFill = fill - actual;
          nextCargo = cargoProtium + actual;
        }
        set({
          fuel: {
            ...previous,
            protium: nextFill.toString(),
            cargoProtium: nextCargo.toString(),
          },
        });
      }
      await runCommand(
        direction === 'to_tank' ? 'Перекачка в бак' : 'Перекачка в трюм',
        async (key) => {
          const result = await api.tank(entityId, direction, quantity.toString(), key);
          pushLive('tank', `Protium ${direction === 'to_tank' ? '→ бак' : '→ трюм'}: ${quantity}`);
          triggerOsc('ui');
          void get().refreshFuel();
          return result;
        },
        rollback,
      );
    },

    setCourse: async (glyph, entityId, targetEntityId) => {
      const id = entityId ?? get().selectedEntityId;
      if (!id) return;
      await runCommand('Курс по глифу', async (key) => {
        const result = await api.course(id, glyph, key, targetEntityId);
        set({ highlightGlyph: glyph, glyphDraft: glyph });
        pushLive('course', `Курс проложен к ${glyph}`);
        triggerOsc('ui');
        void get().refreshRadar();
        void get().refreshFuel();
        return result;
      });
    },

    setPointCourse: async (bearingMillideg, distance, entityId) => {
      const id = entityId ?? get().selectedEntityId;
      if (!id) return;
      const safeBearing = ((Math.round(bearingMillideg) % 360_000) + 360_000) % 360_000;
      const safeDistance = Math.max(1, Math.min(10_000_000, Math.round(distance)));
      await runCommand('Курс в точку', async (key) => {
        const result = await api.pointCourse(id, safeBearing, safeDistance, key);
        set({ highlightGlyph: result.targetGlyph, glyphDraft: result.targetGlyph });
        pushLive(
          'course',
          `Курс в точку ${result.targetGlyph}: ${safeBearing / 1000}° · ${safeDistance} ед.`,
        );
        triggerOsc('ui');
        void get().refreshRadar();
        void get().refreshFuel();
        return result;
      });
    },

    setHeading: async (headingDeg, hours, entityId) => {
      const id = entityId ?? get().selectedEntityId;
      if (!id) return;
      await runCommand('Курс по азимуту', async (key) => {
        const result = await api.heading(id, headingDeg, hours, key);
        pushLive('course', `Азимут ${headingDeg}° на ${hours} ч принят`);
        triggerOsc('ui');
        void get().refreshRadar();
        void get().refreshFuel();
        return result;
      });
    },

    land: async (entityId) => {
      const id = entityId ?? get().selectedEntityId;
      if (!id) return null;
      const result = await runCommand('Посадка на планету', (key) => api.land(id, key));
      if (result) {
        pushLive(
          'land',
          `Корабль совершил посадку на планету «${result.planetName || result.planetId || '—'}»`,
        );
        triggerOsc('ui');
        void get().refreshRadar();
        void get().refreshObjects();
        void get().refreshFuel();
        void get().refreshCargo();
        void get().refreshEntityDetails();
        return result;
      }
      return null;
    },

    takeoff: async (entityId) => {
      const id = entityId ?? get().selectedEntityId;
      if (!id) return null;
      const result = await runCommand('Взлёт с планеты', (key) => api.takeoff(id, key));
      if (result) {
        pushLive(
          'takeoff',
          `Корабль совершил взлёт с планеты «${result.planetName || result.planetId || '—'}» на орбиту`,
        );
        triggerOsc('ui');
        void get().refreshRadar();
        void get().refreshObjects();
        void get().refreshFuel();
        void get().refreshCargo();
        void get().refreshEntityDetails();
        return result;
      }
      return null;
    },

    stopCourse: async (entityId) => {
      const id = entityId ?? get().selectedEntityId;
      if (!id) return null;
      const result = await runCommand('Остановка корабля', (key) => api.stopNavigation(id, key));
      if (result) {
        pushLive('stop', `Корабль остановлен: сожжено ${result.fuelBurned} топлива, шлак ${result.slagProduced}`);
        triggerOsc('danger');
        void get().refreshRadar();
        void get().refreshFuel();
        void get().refreshCargo();
        void get().refreshObjects();
        return result;
      }
      return null;
    },

    mountModule: async (shipEntityId, moduleEntityId) => {
      const result = await runCommand('Монтаж модуля', (key) =>
        api.mountModule(shipEntityId, moduleEntityId, key),
      );
      if (result) {
        pushLive(
          'module_mount',
          `Модуль «${result.moduleName}» установлен на «${result.shipName}» (${result.mountedCount}/${result.maxSlots})`,
        );
        triggerOsc('ui');
        set((s) => ({ mechanicVersion: s.mechanicVersion + 1 }));
        void get().refreshObjects();
        void get().refreshRadar();
        void get().refreshFuel();
        void get().refreshCargo();
        void get().refreshEntityDetails();
        return true;
      }
      return false;
    },

    unmountModule: async (moduleEntityId) => {
      const result = await runCommand('Демонтаж модуля', (key) =>
        api.unmountModule(moduleEntityId, key),
      );
      if (result) {
        pushLive('module_unmount', `Модуль «${result.moduleName}» снят с корабля`);
        triggerOsc('ui');
        set((s) => ({ mechanicVersion: s.mechanicVersion + 1 }));
        void get().refreshObjects();
        void get().refreshRadar();
        void get().refreshFuel();
        void get().refreshCargo();
        void get().refreshEntityDetails();
        return true;
      }
      return false;
    },

    jettisonContainer: async (containerEntityId, items, shipEntityId) => {
      const shipId = shipEntityId ?? get().selectedEntityId;
      if (!shipId) return false;
      const result = await runCommand('Сброс в контейнер', (key) =>
        api.jettisonContainer(containerEntityId, items, key, shipId),
      );
      if (result) {
        pushLive(
          'container_jettison',
          `Груз сброшен в контейнер «${result.containerName}» · ${result.containerUsed}/${result.containerCapacity}`,
        );
        triggerOsc('ui');
        set((s) => ({ mechanicVersion: s.mechanicVersion + 1 }));
        void get().refreshCargo();
        void get().refreshObjects();
        void get().refreshRadar();
        return true;
      }
      return false;
    },

    transferContainer: async (containerEntityId, action, ledgerId, amount, observerEntityId) => {
      const observerId = observerEntityId ?? get().selectedEntityId;
      if (!observerId) return false;
      const result = await runCommand(
        action === 'take' ? 'Забрать из контейнера' : 'Положить в контейнер',
        (key) => api.transferContainer(containerEntityId, action, ledgerId, amount, key, observerId),
      );
      if (result) {
        pushLive(
          'container_transfer',
          action === 'take'
            ? `Из контейнера получено ${result.amount} (трюм ${result.shipUsed}/${result.shipCapacity})`
            : `В контейнер положено ${result.amount} (${result.containerUsed}/${result.containerCapacity})`,
        );
        triggerOsc('ui');
        set((s) => ({ mechanicVersion: s.mechanicVersion + 1 }));
        void get().refreshCargo();
        void get().refreshObjects();
        void get().refreshRadar();
        return true;
      }
      return false;
    },

    startDisintegration: async (entityId, amount, sourceEntityId) => {
      const result = await runCommand('Запуск расщепления', (key) =>
        api.disintegrationStart(entityId, amount, sourceEntityId, key),
      );
      if (result) {
        pushLive('disintegration', `Расщепление запущено (${entityId})`);
        triggerOsc('ui');
        set((s) => ({
          mechanicVersion: s.mechanicVersion + 1,
          disintegration: (s.selectedEntityId ?? entityId) === entityId ? result : s.disintegration,
        }));
        void get().refreshCargo();
        void get().refreshFuel();
        void get().refreshObjects();
        void get().refreshRadar();
        return true;
      }
      return false;
    },

    stopDisintegration: async (entityId) => {
      const result = await runCommand('Остановка расщепления', (key) =>
        api.disintegrationStop(entityId, key),
      );
      if (result) {
        pushLive('disintegration', `Расщепление остановлено (${entityId})`);
        triggerOsc('ui');
        set((s) => ({
          mechanicVersion: s.mechanicVersion + 1,
          disintegration: (s.selectedEntityId ?? entityId) === entityId ? result : s.disintegration,
        }));
        void get().refreshCargo();
        void get().refreshFuel();
        void get().refreshObjects();
        void get().refreshRadar();
        return true;
      }
      return false;
    },

    sendPulse: async (angleStart, angleEnd, entityId) => {
      const id = entityId ?? get().selectedEntityId;
      if (!id) return null;
      return runCommand('Импульс сканера', async (key) => {
        const band = get().scannerBand;
        const result = await api.pulse(id, angleStart, angleEnd, key, band);
        pushLive(
          result.kind || 'scan_pulse',
          `${band === 'interstellar' ? 'Межзвёздный импульс' : 'Импульс'} ${angleStart}°–${angleEnd}° (дальность ${result.maxRadius})`,
        );
        triggerOsc('wave');
        if (get().selectedEntityId !== id) return result;
        const existingEchoes = get().radar?.echoes ?? [];
        let results: ScanSessionResult[] = [];
        for (const echo of existingEchoes) {
          if (echo.waveId === result.waveId) {
            results = mergeScanResults(results, echoToScanResult(echo));
          }
        }
        set({
          scanSession: {
            entityId: id,
            waveId: result.waveId,
            kind: result.kind,
            angleStart,
            angleEnd,
            maxRadius: typeof result.maxRadius === 'number' ? result.maxRadius : null,
            cargoProtium: result.cargoProtium ?? null,
            fuelSpent: result.fuelSpent ?? null,
            results,
            currentRadius: 0,
            pendingEchoes: 0,
            localPending: true,
            localPendingAt: Date.now(),
          },
        });
        get().openModule('scanResults');
        void get().refreshRadar();
        void get().refreshFuel();
        void get().refreshCargo();
        return result;
      });
    },

    sendChat: async (message, angleStart, angleEnd, entityId) => {
      const id = entityId ?? get().selectedEntityId;
      if (!id) return;
      await runCommand('Сообщение в эфир', async (key) => {
        const result = await api.chat(id, angleStart, angleEnd, message, key);
        pushLive('chat_message', `Передано в эфир ${angleStart}°–${angleEnd}°: «${message}»`);
        triggerOsc('comms');
        void get().refreshRadar();
        return result;
      });
    },

    saveMiningSettings: async (body) => {
      const result = await runCommand('Настройки добычи', (key) =>
        api.miningSettings(body, key),
      );
      if (result) {
        pushLive('mining', `Добыча обновлена: ${result.enabled ? 'вкл' : 'выкл'}`);
        triggerOsc('ui');
        set((s) => ({ mechanicVersion: s.mechanicVersion + 1 }));
        return true;
      }
      return false;
    },

    buildOrder: async (entityId, blueprintId, components) => {
      const result = await runCommand('Заказ постройки', (key) =>
        api.executeMechanic('construction', entityId, { blueprintId, components }, key),
      );
      if (result) {
        pushLive('construction', `Заказ постройки ${blueprintId} принят`);
        triggerOsc('ui');
        set((s) => ({ mechanicVersion: s.mechanicVersion + 1 }));
        return true;
      }
      return false;
    },

    craftOrder: async (entityId, mechanicKey, blueprintId) => {
      const result = await runCommand('Запуск производства', (key) =>
        api.executeMechanic(mechanicKey, entityId, { blueprintId }, key),
      );
      if (result) {
        pushLive('craft', `Производство ${blueprintId} запущено (${mechanicKey})`);
        triggerOsc('ui');
        set((s) => ({ mechanicVersion: s.mechanicVersion + 1 }));
        return true;
      }
      return false;
    },

    saveAiProgram: async (entityId, program, enabled) => {
      const result = await runCommand('Сохранение программы ИИ', (key) =>
        api.aiSetProgram(entityId, program, enabled, key),
      );
      if (result) {
        pushLive('ai', `Программа ИИ сохранена (${result.status})`);
        triggerOsc('ui');
        return true;
      }
      return false;
    },

    aiControl: async (entityId, action) => {
      const result = await runCommand(`ИИ: ${action}`, (key) =>
        api.aiControl(entityId, action, key),
      );
      if (result) {
        pushLive('ai', `ИИ: ${action} → ${result.status}`);
        triggerOsc('ui');
        set((s) => ({ mechanicVersion: s.mechanicVersion + 1 }));
        return true;
      }
      return false;
    },

    aiDelete: async (entityId) => {
      const result = await runCommand('Очистка программы ИИ', (key) =>
        api.aiDeleteProgram(entityId, key),
      );
      if (result) {
        pushLive('ai', 'Программа ИИ удалена');
        triggerOsc('ui');
        set((s) => ({ mechanicVersion: s.mechanicVersion + 1 }));
        return true;
      }
      return false;
    },

    handleEnvelope: (envelope) => {
      if (envelope.causationId) {
        pendingTable.resolve(envelope.causationId);
        set({ pending: pendingTable.list() });
      }
      const payload = envelope.payload ?? {};
      const selected = get().selectedEntityId;
      const entityId = payloadString(payload, 'entityId');
      const streamEntityId = envelope.stream?.startsWith('entity:')
        ? envelope.stream.slice('entity:'.length)
        : null;
      const contextEntityId = streamEntityId ?? entityId;
      const forSelected = !contextEntityId || contextEntityId === selected;

      switch (envelope.type) {
        case 'clock.tick': {
          const currentTurn = Number(payload.turn ?? envelope.turn);
          const nextTickUtc = (payload.nextTickUtc as string | null | undefined) ?? get().clock?.nextTickUtc ?? null;
          const tickDurationMs = Number(payload.tickDurationMs ?? 0);
          const clock = get().clock;
          const conservation = payload.conservationBalanced;
          if (clock) {
            set({
              clock: {
                ...clock,
                currentTurn,
                nextTickUtc,
                secondsUntilNextTick: nextTickUtc
                  ? Math.max(0, Math.round((Date.parse(nextTickUtc) - (Date.now() + get().timeOffsetMs)) / 1000))
                  : clock.secondsUntilNextTick,
                metrics: clock.metrics
                  ? { ...clock.metrics, lastTickMs: tickDurationMs }
                  : clock.metrics,
              },
            });
          }
          if (typeof conservation === 'boolean' && get().overview?.conservationSummary) {
            const overview = get().overview!;
            set({ overview: { ...overview, conservationSummary: { ...overview.conservationSummary, isBalanced: conservation } } });
          }
          break;
        }
        case 'entity.fuel.updated':
          if (forSelected) {
            void get().refreshFuel();
            void get().refreshCargo();
          }
          break;
        case 'entity.cargo.delta':
          if (forSelected) {
            void get().refreshCargo();
            void get().refreshFuel();
            pushLive('cargo', 'Трюм обновлён');
          }
          break;
        case 'entity.nav.updated': {
          if (forSelected) {
            const wasInTransit = get().radar?.observer.inTransit ?? false;
            const nowInTransit = Boolean(payload.inTransit);
            set({ snapshotReceivedAtMs: Date.now() });
            void get().refreshRadar();
            // 1 Гц обновления координат идут молча; в ЭФИР пишем только прибытие/остановку.
            if (wasInTransit && !nowInTransit) {
              pushLive('nav', 'Корабль прибыл или остановился');
              triggerOsc('ui');
            }
          }
          break;
        }
        case 'entity.antenna.updated':
          if (forSelected) {
            const mode = payloadString(payload, 'mode');
            const online = Boolean(payload.online);
            const offlineUntilTurn = Number(payload.offlineUntilTurn ?? 0);
            const current = get().antenna;
            if (mode) {
              set({
                antenna: {
                  mode,
                  online,
                  offlineUntilTurn,
                  offlineUntilUtc: online
                    ? null
                    : current?.offlineUntilUtc ?? new Date(Date.now() + get().timeOffsetMs + 30_000).toISOString(),
                  currentTurn: Number(payload.currentTurn ?? get().clock?.currentTurn ?? 0),
                  range: current?.range ?? 0,
                  beam: current?.beam ?? 0,
                  sketch: current?.sketch ?? true,
                },
              });
            }
            void get().refreshRadar();
          }
          break;
        case 'entity.mechanic.updated': {
          const key = payloadString(payload, 'mechanicKey') ?? 'mechanic';
          const status = payloadString(payload, 'status') ?? '';
          if (forSelected) {
            const technicalTick = isServiceTickPayload(payload, status);
            if (!technicalTick) pushLive(key, `Механика ${key}: ${status || 'обновлено'}`);
            set((s) => ({ mechanicVersion: s.mechanicVersion + 1 }));
          }
          break;
        }
        case 'entity.lifecycle': {
          const action = payloadString(payload, 'action') ?? '';
          const name = payloadString(payload, 'displayName') ?? entityId ?? '';
          pushLive('lifecycle', `Сущность ${name}: ${action === 'created' ? 'создана' : action === 'deleted' ? 'удалена' : action}`);
          void get().refreshObjects();
          void get().refreshRadar();
          break;
        }
        case 'radar.wave.emitted': {
          if (!forSelected) break;
          const kind = payloadString(payload, 'kind') ?? 'pulse';
          const waveId = payload.waveId ?? '';
          const wave = payload as unknown as PolarWave;
          if (typeof wave.waveId === 'number' && typeof wave.angleStart === 'number'
            && typeof wave.angleEnd === 'number' && typeof wave.anchorUtc === 'string') {
            const current = get().radar;
            if (current) {
              set({
                radar: {
                  ...current,
                  waves: [...current.waves.filter((item) => item.waveId !== wave.waveId), wave],
                },
              });
            }
          }
          pushLive('wave', `Волна #${waveId} (${kind}) запущена`);
          triggerOsc('wave', 1);
          void get().refreshRadar();
          break;
        }
        case 'radar.echo.received': {
          if (!forSelected) break;
          const glyph = payloadString(payload, 'glyph') ?? '';
          pushLive('echo', `Эхо: контакт ${glyph}${payload.charted ? ' · закреплено на карте' : ''}`);
          triggerOsc('echo', 1);
          const current = get().radar;
          if (typeof payload.echoId === 'number'
            && typeof payload.bearingDeg === 'number' && typeof payload.distance === 'number') {
            const echo = payload as unknown as PolarEcho;
            const kindLabel = signatureKindLabel(echo.signatureClass);
            const alert: EchoAlert = {
              id: `echo-${echo.echoId}-${Date.now()}`,
              echoId: echo.echoId,
              entityId: echo.entityId,
              glyph: echo.glyph,
              charted: Boolean(echo.charted),
              signatureClass: echo.signatureClass,
              kindLabel,
              bearingDeg: echo.bearingDeg,
              distance: echo.distance,
              detectedAtUtc: echo.detectedAtUtc,
              expiresAtUtc: echo.expiresAtUtc,
            };
            set((state) => ({
              echoAlerts: [alert, ...state.echoAlerts.filter((item) => item.echoId !== alert.echoId)].slice(0, 4),
              unreadEther: state.windows.ether.open ? 0 : state.unreadEther + 1,
            }));
            if (current) {
              const echoes = [...current.echoes.filter((item) => item.echoId !== echo.echoId), echo];
              let contacts = current.contacts;
              if (echo.charted && echo.entityId && !contacts.some((item) => item.entityId === echo.entityId)) {
                const chartedContact: PolarContact = {
                  entityId: echo.entityId,
                  glyph: echo.glyph,
                  bearingDeg: echo.bearingDeg,
                  distance: echo.distance,
                  explored: true,
                  kind: echo.signatureClass && echo.signatureClass !== 'unknown_mass'
                    ? echo.signatureClass
                    : 'unknown',
                  source: 'charted',
                };
                contacts = [...contacts, chartedContact];
              }
              set({ radar: { ...current, echoes, contacts } });
            }
            const selectedNow = get().selectedEntityId;
            const storeSession = get().scanSession;
            let session = storeSession && storeSession.entityId === selectedNow ? storeSession : null;
            if (!session) {
              const active = current?.activeScan ?? get().radar?.activeScan ?? null;
              if (active?.active) {
                const candidate = sessionFromActiveScan(selectedNow ?? '', active);
                if (echoMatchesSession(candidate, echo)) session = candidate;
              }
            }
            if (session && echoMatchesSession(session, echo)) {
              set({
                scanSession: {
                  ...session,
                  results: mergeScanResults(session.results, echoToScanResult(echo)),
                },
              });
            }
          }
          if (payload.charted) void get().refreshDiscoveries();
          void get().refreshRadar();
          break;
        }
        case 'radar.alert.received': {
          if (!forSelected) break;
          const origin = payloadString(payload, 'originGlyph') ?? '';
          const bearing = payload.bearingDeg ?? '?';
          if (origin) set({ highlightGlyph: origin });
          pushLive('alert', `Чужой импульс с пеленга ${bearing}° ${origin}`);
          triggerOsc('alert', 1);
          break;
        }
        case 'radar.waves.synced': {
          if (!forSelected) break;
          const waves = Array.isArray(payload.waves) ? payload.waves : [];
          const current = get().radar;
          if (current && current.observer.entityId === (entityId ?? current.observer.entityId)) {
            set({ radar: { ...current, waves: mergeSyncedWaves(current.waves, waves as PolarSnapshot['waves']) } });
          }
          break;
        }
        case 'comms.message.received': {
          if (!forSelected) break;
          if (isDuplicateComms(payload)) break;
          const message = payloadString(payload, 'message') ?? '';
          const glyph = payloadString(payload, 'senderGlyph') ?? payloadString(payload, 'originGlyph') ?? '';
          if (glyph) set({ highlightGlyph: glyph });
          pushLive('comms', `Эфир ${glyph}: «${message}»`);
          triggerOsc('comms', 1);
          break;
        }
        case 'world.orbits.updated': {
          // Тихий фоновый сдвиг орбит: обновляем радар и (если открыт) атлас без строк в ЭФИР.
          void get().refreshRadar();
          if (get().windows.atlas.open) void get().refreshDiscoveries();
          break;
        }
        default:
          break;
      }
    },

    handleTickBundle: (bundle) => {
      const clock = get().clock;
      if (clock) {
        set({
          clock: {
            ...clock,
            currentTurn: bundle.turn,
            nextTickUtc: bundle.nextTickUtc ?? clock.nextTickUtc,
            metrics: clock.metrics
              ? { ...clock.metrics, lastTickMs: bundle.tickDurationMs }
              : clock.metrics,
          },
        });
      }
      if (typeof bundle.conservationBalanced === 'boolean' && get().overview?.conservationSummary) {
        const overview = get().overview!;
        set({
          overview: {
            ...overview,
            conservationSummary: { ...overview.conservationSummary, isBalanced: bundle.conservationBalanced },
          },
        });
      }
    },
  };

  return state;
});
