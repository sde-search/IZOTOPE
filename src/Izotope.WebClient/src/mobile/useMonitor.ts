import { useCallback, useEffect, useRef, useState } from 'react';
import { api } from '../api/endpoints';
import type { EventRow, OwnedObject } from '../api/types';
import { notifyAndroid } from './androidBridge';
import { fetchAssetDetails, fetchLiveEntries, mergeLiveEntries } from './monitorFetch';
import {
  describeError,
  isUnauthorizedError,
  type AssetDetails,
  type LiveAssetData,
} from './monitorModel';

export interface MonitorState {
  objects: OwnedObject[];
  live: Record<string, LiveAssetData>;
  details: Record<string, AssetDetails>;
  events: EventRow[];
  unreadEvents: number;
  eventsError: string | null;
  expandedId: string | null;
  hasLoaded: boolean;
  refreshing: boolean;
  lastError: string | null;
  lastUpdatedAt: number | null;
  authExpired: boolean;
  refresh: () => Promise<void>;
  toggleExpanded: (id: string) => void;
  markEventsRead: () => void;
  reset: () => void;
}

const POLL_INTERVAL_MS = 4000;
const LAST_EVENT_ID_KEY = 'izo_mobile_last_event_id';

function readLastEventId(): number | null {
  try {
    const raw = window.localStorage.getItem(LAST_EVENT_ID_KEY);
    if (raw === null) return null;
    const parsed = Number(raw);
    return Number.isFinite(parsed) && parsed >= 0 ? Math.floor(parsed) : null;
  } catch {
    return null;
  }
}

function writeLastEventId(id: number): void {
  try {
    window.localStorage.setItem(LAST_EVENT_ID_KEY, String(id));
  } catch {
    // localStorage недоступен — уведомления работают в рамках сессии.
  }
}

function clearLastEventId(): void {
  try {
    window.localStorage.removeItem(LAST_EVENT_ID_KEY);
  } catch {
    // ignore
  }
}

export function useMonitor(active: boolean): MonitorState {
  const [objects, setObjects] = useState<OwnedObject[]>([]);
  const [live, setLive] = useState<Record<string, LiveAssetData>>({});
  const [details, setDetails] = useState<Record<string, AssetDetails>>({});
  const [events, setEvents] = useState<EventRow[]>([]);
  const [unreadEvents, setUnreadEvents] = useState(0);
  const [eventsError, setEventsError] = useState<string | null>(null);
  const [expandedId, setExpandedId] = useState<string | null>(null);
  const [hasLoaded, setHasLoaded] = useState(false);
  const [refreshing, setRefreshing] = useState(false);
  const [lastError, setLastError] = useState<string | null>(null);
  const [lastUpdatedAt, setLastUpdatedAt] = useState<number | null>(null);
  const [authExpired, setAuthExpired] = useState(false);
  const inFlightRef = useRef(false);
  const expandedRef = useRef<string | null>(null);
  const objectsRef = useRef<OwnedObject[]>([]);
  const aliveRef = useRef(true);
  const generationRef = useRef(0);
  const lastEventIdRef = useRef<number | null>(null);

  useEffect(() => {
    aliveRef.current = true;
    return () => { aliveRef.current = false; };
  }, []);

  useEffect(() => {
    objectsRef.current = objects;
  }, [objects]);

  const loadDetails = useCallback(async (object: OwnedObject, generation: number) => {
    const id = object.id;
    if (!aliveRef.current || generationRef.current !== generation) return;
    setDetails((prev) => ({
      ...prev,
      [id]: {
        ...(prev[id] ?? { errors: {}, loading: true }),
        errors: prev[id]?.errors ?? {},
        loading: true,
      },
    }));

    const result = await fetchAssetDetails(object);
    if (!aliveRef.current || generationRef.current !== generation) return;
    if (result.unauthorized) {
      setAuthExpired(true);
      setLastError('Сессия истекла (401). Войдите заново.');
    }

    setDetails((prev) => {
      const old = prev[id];
      return {
        ...prev,
        [id]: {
          radar: result.patch.radar ?? old?.radar,
          antenna: result.patch.antenna ?? old?.antenna,
          fuel: result.patch.fuel ?? old?.fuel,
          cargo: result.patch.cargo ?? old?.cargo,
          entity: result.patch.entity ?? old?.entity,
          mining: object.hasMining ? (result.patch.mining ?? old?.mining) : undefined,
          errors: result.errors,
          loading: false,
        },
      };
    });

    setLive((prev) => {
      const entry: LiveAssetData = { ...(prev[id] ?? {}) };
      if (result.patch.radar) {
        entry.radar = result.patch.radar;
        delete entry.radarError;
      } else if (result.errors.radar) {
        entry.radarError = result.errors.radar;
      }
      if (!object.hasMining) {
        delete entry.mining;
        delete entry.miningError;
      } else if (result.patch.mining) {
        entry.mining = result.patch.mining;
        delete entry.miningError;
      } else if (result.errors.mining) {
        entry.miningError = result.errors.mining;
      }
      return { ...prev, [id]: entry };
    });
  }, []);

  const applyEvents = useCallback((rows: unknown) => {
    const list = Array.isArray(rows)
      ? (rows as EventRow[]).filter((item) => item && typeof item.id === 'number' && Number.isFinite(item.id))
      : [];
    setEvents(list);
    setEventsError(null);
    let maxId = 0;
    for (const item of list) {
      if (item.id > maxId) maxId = item.id;
    }
    let lastSeen = lastEventIdRef.current;
    if (lastSeen === null) lastSeen = readLastEventId();
    if (lastSeen === null) {
      lastEventIdRef.current = maxId;
      writeLastEventId(maxId);
      return;
    }
    lastEventIdRef.current = lastSeen;
    const fresh = list.filter((item) => item.id > lastSeen).sort((a, b) => a.id - b.id);
    if (fresh.length === 0) return;
    for (const item of fresh) {
      notifyAndroid(`IZOTOPE · ${item.kind}`, item.message ?? '');
    }
    const nextSeen = Math.max(lastSeen, maxId);
    lastEventIdRef.current = nextSeen;
    writeLastEventId(nextSeen);
    setUnreadEvents((prev) => prev + fresh.length);
  }, []);

  const refresh = useCallback(async () => {
    if (!active || authExpired || inFlightRef.current) return;
    inFlightRef.current = true;
    const generation = generationRef.current;
    setRefreshing(true);
    try {
      let list: OwnedObject[];
      try {
        const response = await api.objects();
        list = Array.isArray(response?.objects) ? response.objects : [];
      } catch (error) {
        if (!aliveRef.current || generationRef.current !== generation) return;
        if (isUnauthorizedError(error)) {
          setAuthExpired(true);
          setLastError('Сессия истекла (401). Войдите заново.');
        } else {
          setLastError(describeError(error));
        }
        return;
      }
      if (!aliveRef.current || generationRef.current !== generation) return;
      setObjects(list);
      objectsRef.current = list;
      setLastUpdatedAt(Date.now());
      setLastError(null);
      setHasLoaded(true);

      const eventsTask = api.events(50).then(
        (rows) => ({ rows }),
        (error: unknown) => ({ error }),
      );
      const entries = await fetchLiveEntries(list);
      const eventsOutcome = await eventsTask;
      if (!aliveRef.current || generationRef.current !== generation) return;
      setLive((prev) => mergeLiveEntries(prev, entries));
      if ('rows' in eventsOutcome) {
        applyEvents(eventsOutcome.rows);
      } else {
        if (isUnauthorizedError(eventsOutcome.error)) {
          setAuthExpired(true);
          setLastError('Сессия истекла (401). Войдите заново.');
        }
        setEventsError(describeError(eventsOutcome.error));
      }
      if (entries.some((entry) => entry.unauthorized)) {
        setAuthExpired(true);
        setLastError('Сессия истекла (401). Войдите заново.');
        return;
      }

      const expanded = expandedRef.current;
      if (expanded) {
        const object = list.find((item) => item.id === expanded);
        if (object) {
          await loadDetails(object, generation);
        } else {
          expandedRef.current = null;
          setExpandedId(null);
        }
      }
    } finally {
      if (generationRef.current === generation) {
        inFlightRef.current = false;
        if (aliveRef.current) setRefreshing(false);
      }
    }
  }, [active, authExpired, loadDetails, applyEvents]);

  useEffect(() => {
    if (!active || authExpired) return;
    let timer: number | null = null;
    const stop = () => {
      if (timer !== null) {
        window.clearInterval(timer);
        timer = null;
      }
    };
    const start = () => {
      if (timer === null) {
        timer = window.setInterval(() => {
          if (!document.hidden) void refresh();
        }, POLL_INTERVAL_MS);
      }
    };
    const onVisibility = () => {
      if (document.hidden) {
        stop();
      } else {
        void refresh();
        start();
      }
    };
    void refresh();
    if (!document.hidden) start();
    document.addEventListener('visibilitychange', onVisibility);
    return () => {
      stop();
      document.removeEventListener('visibilitychange', onVisibility);
    };
  }, [active, authExpired, refresh]);

  const toggleExpanded = useCallback((id: string) => {
    const next = expandedRef.current === id ? null : id;
    expandedRef.current = next;
    setExpandedId(next);
    if (next) {
      const object = objectsRef.current.find((item) => item.id === next);
      if (object) void loadDetails(object, generationRef.current);
    }
  }, [loadDetails]);

  const markEventsRead = useCallback(() => {
    setUnreadEvents(0);
  }, []);

  const reset = useCallback(() => {
    generationRef.current += 1;
    inFlightRef.current = false;
    expandedRef.current = null;
    objectsRef.current = [];
    lastEventIdRef.current = null;
    clearLastEventId();
    setObjects([]);
    setLive({});
    setDetails({});
    setEvents([]);
    setUnreadEvents(0);
    setEventsError(null);
    setExpandedId(null);
    setHasLoaded(false);
    setRefreshing(false);
    setLastError(null);
    setLastUpdatedAt(null);
    setAuthExpired(false);
  }, []);

  return {
    objects,
    live,
    details,
    events,
    unreadEvents,
    eventsError,
    expandedId,
    hasLoaded,
    refreshing,
    lastError,
    lastUpdatedAt,
    authExpired,
    refresh,
    toggleExpanded,
    markEventsRead,
    reset,
  };
}
