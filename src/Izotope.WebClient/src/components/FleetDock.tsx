import { useEffect, useState } from 'react';
import { api } from '../api/endpoints';
import type { OwnedObject } from '../api/types';
import { useAppStore } from '../store';
import { entityIconUrl } from '../api/icons';
import { GlyphTag } from './GlyphTag';

interface LiveBadges {
  transit?: boolean;
  mining?: boolean;
  craft?: boolean;
  construction?: boolean;
  ai?: boolean;
}

export function FleetDock() {
  const objects = useAppStore((s) => s.objects);
  const selectedEntityId = useAppStore((s) => s.selectedEntityId);
  const selectEntity = useAppStore((s) => s.selectEntity);
  const setActiveTarget = useAppStore((s) => s.setActiveTarget);
  const radar = useAppStore((s) => s.radar);
  const mechanicVersion = useAppStore((s) => s.mechanicVersion);
  const [badges, setBadges] = useState<Record<string, LiveBadges>>({});

  useEffect(() => {
    let cancelled = false;
    const load = async () => {
      const next: Record<string, LiveBadges> = {};
      await Promise.all(objects.map(async (obj: OwnedObject) => {
        const entry: LiveBadges = {};
        const jobs: Promise<void>[] = [];
        if (obj.hasAi) {
          jobs.push(api.aiStatus(obj.id).then((status) => {
            entry.ai = status.enabled && status.program != null;
          }).catch(() => undefined));
        }
        if (obj.hasMining) {
          jobs.push(api.miningStatus(obj.id).then((status) => {
            entry.mining = status.channels.some((ch) => ch.enabled && ch.selectedSubstance != null);
          }).catch(() => undefined));
        }
        if (obj.mechanics.some((key) => key.startsWith('craft.'))) {
          jobs.push(api.craftStatus(obj.id).then((status) => {
            entry.craft = status.order != null;
          }).catch(() => undefined));
        }
        if (obj.mechanics.includes('construction')) {
          jobs.push(api.constructionStatus(obj.id).then((status) => {
            entry.construction = status.orders.length > 0;
          }).catch(() => undefined));
        }
        await Promise.all(jobs);
        next[obj.id] = entry;
      }));
      if (!cancelled) setBadges(next);
    };
    void load();
    const timer = setInterval(() => void load(), 10_000);
    return () => { cancelled = true; clearInterval(timer); };
  }, [objects, mechanicVersion]);

  return (
    <section className="dock-panel fleet-panel">
      <div className="panel-head">
        <span className="panel-index">01</span>
        <span>ФЛОТ</span>
        <span className="panel-count">{objects.length}</span>
      </div>
      <div className="fleet-list">
        {objects.length === 0 && <div className="hint">Нет доступных объектов.</div>}
        {objects.map((obj) => {
          const live = badges[obj.id] ?? {};
          const selected = obj.id === selectedEntityId;
          const inTransit = selected
            ? Boolean(radar?.observer.inTransit ?? obj.inTransit)
            : Boolean(obj.inTransit ?? live.transit);
          return (
            <button
              key={obj.id}
              className={`fleet-item ${selected ? 'selected' : ''}`}
              onClick={() => {
                void selectEntity(obj.id);
                setActiveTarget({
                  kind: 'contact',
                  entityId: obj.id,
                  glyph: obj.glyph,
                  bearingDeg: 0,
                  distance: 0,
                  label: obj.displayName || obj.name || obj.templateName,
                  source: 'own',
                });
              }}
              title={`${obj.name} · ${obj.templateName} · ${obj.blueprintId ?? '—'}`}
            >
              <div className="fleet-head">
                <img className="fleet-icon pixelated" src={entityIconUrl(obj.id)} width={24} height={24} alt="" />
                <span className="fleet-name">{obj.name}</span>
                {obj.isShip && <span className="mini-tag amber">ФЛАГМАН</span>}
              </div>
              <GlyphTag glyph={obj.glyph} className="fleet-glyph mono" />
              <div className="fleet-badges">
                {inTransit && <span className="mini-tag amber">В ПУТИ</span>}
                {live.mining && <span className="mini-tag sonar">ДОБЫЧА</span>}
                {live.craft && <span className="mini-tag sonar">КРАФТ</span>}
                {live.construction && <span className="mini-tag amber">СТРОЙКА</span>}
                {live.ai && <span className="mini-tag ai">ИИ</span>}
                {!inTransit && !live.mining && !live.craft && !live.construction && !live.ai && (
                  <span className="mini-tag dim">{obj.hasSpeed ? 'ГОТОВ' : 'СТАТИЧЕН'}</span>
                )}
              </div>
            </button>
          );
        })}
      </div>
    </section>
  );
}
