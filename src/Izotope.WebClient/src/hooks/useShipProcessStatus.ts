import { useEffect, useState } from 'react';
import { api } from '../api/endpoints';
import type { AiStatus, ConstructionStatus, CraftStatus, MiningStatus } from '../api/types';

export interface ShipProcessStatus {
  mining: MiningStatus | null;
  construction: ConstructionStatus | null;
  craft: CraftStatus | null;
  ai: AiStatus | null;
  fetchedAt: number;
}

/** Опрашивает активные процессы выбранного своего объекта (без запросов для чужих сущностей). */
export function useShipProcessStatus(
  entityId: string | null,
  enabled: boolean,
  mechanicVersion: number,
): ShipProcessStatus {
  const [mining, setMining] = useState<MiningStatus | null>(null);
  const [construction, setConstruction] = useState<ConstructionStatus | null>(null);
  const [craft, setCraft] = useState<CraftStatus | null>(null);
  const [ai, setAi] = useState<AiStatus | null>(null);
  const [fetchedAt, setFetchedAt] = useState(0);

  useEffect(() => {
    if (!entityId || !enabled) {
      setMining(null);
      setConstruction(null);
      setCraft(null);
      setAi(null);
      setFetchedAt(0);
      return;
    }
    let cancelled = false;
    const load = async () => {
      const [miningResult, constructionResult, craftResult, aiResult] = await Promise.allSettled([
        api.miningStatus(entityId),
        api.constructionStatus(entityId),
        api.craftStatus(entityId),
        api.aiStatus(entityId),
      ]);
      if (cancelled) return;
      setMining(miningResult.status === 'fulfilled' ? miningResult.value : null);
      setConstruction(constructionResult.status === 'fulfilled' ? constructionResult.value : null);
      setCraft(craftResult.status === 'fulfilled' ? craftResult.value : null);
      setAi(aiResult.status === 'fulfilled' ? aiResult.value : null);
      setFetchedAt(Date.now());
    };
    void load();
    const timer = setInterval(() => void load(), 4000);
    return () => { cancelled = true; clearInterval(timer); };
  }, [entityId, enabled, mechanicVersion]);

  return { mining, construction, craft, ai, fetchedAt };
}
