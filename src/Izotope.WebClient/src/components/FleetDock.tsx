import { useEffect, useMemo, useState } from 'react';
import { api } from '../api/endpoints';
import type { OwnedObject } from '../api/types';
import { MAX_MOUNTED_MODULES } from '../api/types';
import { useAppStore } from '../store';
import { entityIconUrl } from '../api/icons';
import { GlyphTag } from './GlyphTag';
import { planetPositionLabel } from '../radar/shipStatusMath';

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
  const sessionMe = useAppStore((s) => s.sessionMe);
  const mountModule = useAppStore((s) => s.mountModule);
  const unmountModule = useAppStore((s) => s.unmountModule);
  const pending = useAppStore((s) => s.pending);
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

  const flagship = useMemo(
    () => objects.find((item) => item.id === sessionMe?.shipEntityId)
      ?? objects.find((item) => item.isShip)
      ?? null,
    [objects, sessionMe?.shipEntityId],
  );
  const moduleBusy = pending.some(
    (item) => item.label === 'Монтаж модуля' || item.label === 'Демонтаж модуля',
  );
  const byId = useMemo(() => new Map(objects.map((item) => [item.id, item])), [objects]);
  const childrenOf = buildChildrenMap(objects);
  const ordered = objects.filter((obj) => !obj.parentEntityId || !byId.has(obj.parentEntityId));

  const selectObject = (obj: OwnedObject) => {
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
  };

  const renderItem = (obj: OwnedObject, nested: boolean) => {
    const live = badges[obj.id] ?? {};
    const selected = obj.id === selectedEntityId;
    const inTransit = selected
      ? Boolean(radar?.observer.inTransit ?? obj.inTransit)
      : Boolean(obj.inTransit ?? live.transit);
    const planetStatus = selected && radar?.observer ? radar.observer.planetStatus : obj.planetStatus;
    const planetName = selected && radar?.observer ? radar.observer.planetName : obj.planetName;
    const planetLabel = planetPositionLabel(planetStatus, planetName);
    const isModule = obj.templateName === 'ShipModule';
    const mountedOnName = obj.parentEntityId
      ? obj.parentName || byId.get(obj.parentEntityId)?.name || obj.parentEntityId
      : null;
    const mountedChildren = childrenOf.get(obj.id) ?? [];
    return (
      <div
        key={obj.id}
        role="button"
        tabIndex={0}
        className={`fleet-item ${selected ? 'selected' : ''} ${nested || obj.parentEntityId ? 'fleet-module-nested' : ''}`}
        onClick={(event) => {
          event.stopPropagation();
          selectObject(obj);
        }}
        onKeyDown={(event) => {
          if (event.key === 'Enter' || event.key === ' ') {
            event.preventDefault();
            event.stopPropagation();
            selectObject(obj);
          }
        }}
        title={`${obj.name} · ${obj.templateName} · ${obj.blueprintId ?? '—'}`}
      >
        <div className="fleet-head">
          <img className="fleet-icon pixelated" src={entityIconUrl(obj.id)} width={24} height={24} alt="" />
          <span className="fleet-name">{obj.name}</span>
          {obj.isShip && <span className="mini-tag amber">ФЛАГМАН</span>}
          {isModule && !mountedOnName && <span className="mini-tag dim">МОДУЛЬ</span>}
        </div>
        <GlyphTag glyph={obj.glyph} className="fleet-glyph mono" />
        <div className="fleet-badges">
          {mountedOnName && <span className="mini-tag sonar">НА БОРТУ · {mountedOnName}</span>}
          {inTransit && <span className="mini-tag amber">В ПУТИ</span>}
          {!inTransit && planetLabel && (
            <span className="mini-tag sonar fleet-planet-badge">{planetLabel}</span>
          )}
          {live.mining && <span className="mini-tag sonar">ДОБЫЧА</span>}
          {live.craft && <span className="mini-tag sonar">КРАФТ</span>}
          {live.construction && <span className="mini-tag amber">СТРОЙКА</span>}
          {live.ai && <span className="mini-tag ai">ИИ</span>}
          {(obj.mountedModules?.length ?? 0) > 0 && (
            <span className="mini-tag dim">МОДУЛИ {obj.mountedModules!.length}/{MAX_MOUNTED_MODULES}</span>
          )}
          {!inTransit && !planetLabel && !live.mining && !live.craft && !live.construction && !live.ai && !mountedOnName && (
            <span className="mini-tag dim">{obj.hasSpeed ? 'ГОТОВ' : 'СТАТИЧЕН'}</span>
          )}
        </div>
        {isModule && (mountedOnName || flagship) && (
          <div className="fleet-actions">
            {mountedOnName ? (
              <button
                type="button"
                className="btn small"
                disabled={moduleBusy}
                onClick={(event) => {
                  event.stopPropagation();
                  void unmountModule(obj.id);
                }}
              >СНЯТЬ</button>
            ) : flagship ? (
              <button
                type="button"
                className="btn small"
                disabled={moduleBusy || flagship.id === obj.id}
                title="Установить модуль на корабль (радиус 5000 ед., лимит 6)"
                onClick={(event) => {
                  event.stopPropagation();
                  void mountModule(flagship.id, obj.id);
                }}
              >УСТАНОВИТЬ НА {flagship.name}</button>
            ) : null}
          </div>
        )}
        {mountedChildren.length > 0 && (
          <div className="fleet-children">
            {mountedChildren.map((child) => renderItem(child, true))}
          </div>
        )}
      </div>
    );
  };

  return (
    <section className="dock-panel fleet-panel">
      <div className="panel-head">
        <span className="panel-index">01</span>
        <span>ФЛОТ</span>
        <span className="panel-count">{objects.length}</span>
      </div>
      <div className="fleet-list">
        {objects.length === 0 && <div className="hint">Нет доступных объектов.</div>}
        {ordered.map((obj) => renderItem(obj, false))}
      </div>
    </section>
  );
}

function buildChildrenMap(objects: OwnedObject[]): Map<string, OwnedObject[]> {
  const map = new Map<string, OwnedObject[]>();
  for (const obj of objects) {
    if (!obj.parentEntityId) continue;
    const list = map.get(obj.parentEntityId) ?? [];
    list.push(obj);
    map.set(obj.parentEntityId, list);
  }
  return map;
}
