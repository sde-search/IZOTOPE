import { useCallback, useEffect, useRef, useState } from 'react';
import { api } from '../api/endpoints';
import type { OwnedObject } from '../api/types';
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
  expandedId: string | null;
  hasLoaded: boolean;
  refreshing: boolean;
  lastError: string | null;
  lastUpdatedAt: number | null;
  authExpired: boolean;
  refresh: () => Promise<void>;
  toggleExpanded: (id: string) => void;
  reset: () => void;
}

const POLL_INTERVAL_MS = 4000;

export function useMonitor(active: boolean): MonitorState {
  const [objects, setObjects] = useState<OwnedObject[]>([]);
  const [live, setLive] = useState<Record<string, LiveAssetData>>({});
  const [details, setDetails] = useState<Record<string, AssetDetails>>({});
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

      const entries = await fetchLiveEntries(list);
      if (!aliveRef.current || generationRef.current !== generation) return;
      setLive((prev) => mergeLiveEntries(prev, entries));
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
  }, [active, authExpired, loadDetails]);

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

  const reset = useCallback(() => {
    generationRef.current += 1;
    inFlightRef.current = false;
    expandedRef.current = null;
    objectsRef.current = [];
    setObjects([]);
    setLive({});
    setDetails({});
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
    expandedId,
    hasLoaded,
    refreshing,
    lastError,
    lastUpdatedAt,
    authExpired,
    refresh,
    toggleExpanded,
    reset,
  };
}
