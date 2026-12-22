import { useMemo } from 'react';
import { useAppStore } from '../store';
import { MODULE_DEFS, topWindowId, type ModuleId } from '../windows/WindowManager';
import { MAX_ZOOM, MIN_ZOOM } from '../radar/panMath';
import { FloatingWindow, type EntityBadge, type WindowZoomOverride } from './FloatingWindow';
import { ShipStatusPanel } from './ShipStatusPanel';
import { AntennaSwitch } from './AntennaSwitch';
import { ScannerPanel } from './ScannerPanel';
import { BroadcastPanel } from './BroadcastPanel';
import { RadarMapModule } from './RadarMapModule';
import { AtlasWindow } from './AtlasWindow';
import { FleetDock } from './FleetDock';
import { ProtiumSplitter } from './ProtiumSplitter';
import { CargoPanel } from './CargoPanel';
import { EventConsole } from './EventConsole';
import { BlueprintMatrix } from './BlueprintMatrix';
import { ConstructionTab } from './ConstructionTab';
import { MiningCraftTab } from './MiningCraftTab';
import { AiOverlay } from './AiOverlay';
import { ScanResultsWindow } from './ScanResultsWindow';
import { DisintegrationWindow } from './DisintegrationWindow';

function ModuleBody({ id }: { id: ModuleId }) {
  const selectedEntityId = useAppStore((s) => s.selectedEntityId);
  const objects = useAppStore((s) => s.objects);
  const object = objects.find((item) => item.id === selectedEntityId);

  switch (id) {
    case 'map':
      return <RadarMapModule />;
    case 'atlas':
      return <div className="module-stack atlas-window-grid"><AtlasWindow /></div>;
    case 'navigation':
      return <div className="module-stack nav-window-grid"><ShipStatusPanel /></div>;
    case 'antenna':
      return <div className="module-stack antenna-window-grid"><AntennaSwitch /></div>;
    case 'scanner':
      return <div className="module-stack scanner-window-grid"><ScannerPanel /></div>;
    case 'fleet':
      return <div className="module-stack"><FleetDock /></div>;
    case 'cargo':
      return (
        <div className="module-stack cargo-window-grid">
          <ProtiumSplitter />
          <CargoPanel />
        </div>
      );
    case 'mining':
      return selectedEntityId
        ? <div className="mining-window-grid"><MiningCraftTab entityId={selectedEntityId} objects={objects} mode="mining" /></div>
        : <div className="hint">Объект не выбран.</div>;
    case 'craft':
      return selectedEntityId
        ? <div className="craft-window-grid"><MiningCraftTab entityId={selectedEntityId} objects={objects} mode="craft" /></div>
        : <div className="hint">Объект не выбран.</div>;
    case 'construction':
      return selectedEntityId
        ? <div className="construction-window-grid"><ConstructionTab entityId={selectedEntityId} /></div>
        : <div className="hint">Объект не выбран.</div>;
    case 'blueprints':
      return selectedEntityId
        ? <div className="blueprints-window-grid"><BlueprintMatrix entityId={selectedEntityId} isShip={Boolean(object?.isShip)} /></div>
        : <div className="hint">Объект не выбран.</div>;
    case 'ai':
      return <div className="ai-window-grid"><AiOverlay embedded /></div>;
    case 'broadcast':
      return <div className="module-stack broadcast-window-grid"><BroadcastPanel /></div>;
    case 'ether':
      return <div className="module-stack ether-window-grid"><EventConsole /></div>;
    case 'scanResults':
      return <div className="module-stack scan-results-window-grid"><ScanResultsWindow /></div>;
    case 'disintegration':
      return selectedEntityId
        ? <div className="module-stack disintegration-window-grid"><DisintegrationWindow entityId={selectedEntityId} objects={objects} /></div>
        : <div className="hint">Объект не выбран.</div>;
    default:
      return null;
  }
}

/** Слой независимых мини-окон: z-index/позиции из store, события не проваливаются в канвас. */
export function WindowLayer() {
  const windows = useAppStore((s) => s.windows);
  const viewport = useAppStore((s) => s.windowsViewport);
  const focusModule = useAppStore((s) => s.focusModule);
  const closeModule = useAppStore((s) => s.closeModule);
  const moveModule = useAppStore((s) => s.moveModule);
  const resizeModule = useAppStore((s) => s.resizeModule);
  const stepModuleScale = useAppStore((s) => s.stepModuleScale);
  const resetModuleScale = useAppStore((s) => s.resetModuleScale);
  const antenna = useAppStore((s) => s.antenna);
  const radarAntenna = useAppStore((s) => s.radar?.observer.antenna);
  const timeOffsetMs = useAppStore((s) => s.timeOffsetMs);
  const mapZoom = useAppStore((s) => s.mapZoom);
  const stepMapZoom = useAppStore((s) => s.stepMapZoom);
  const setMapZoom = useAppStore((s) => s.setMapZoom);
  const selectedEntityId = useAppStore((s) => s.selectedEntityId);
  const objects = useAppStore((s) => s.objects);
  const sessionMe = useAppStore((s) => s.sessionMe);
  const observerDisplayName = useAppStore((s) => s.radar?.observer.displayName ?? null);

  const entityBadge = useMemo<EntityBadge | undefined>(() => {
    if (!selectedEntityId) return undefined;
    const object = objects.find((item) => item.id === selectedEntityId);
    const name = object?.displayName || object?.name || observerDisplayName || selectedEntityId;
    let tag: string | undefined;
    if (selectedEntityId === sessionMe?.shipEntityId) tag = 'ФЛАГМАН';
    else if (object?.templateName === 'ShipModule') {
      tag = object.parentEntityId
        ? `НА БОРТУ · ${object.parentName || object.parentEntityId}`
        : object.hasSpeed ? 'МОДУЛЬ' : 'МОДУЛЬ · СТАТИЧЕН';
    }
    else if (object?.templateName === 'Base') tag = 'БАЗА';
    else if (object?.isShip) tag = 'КОРАБЛЬ';
    return { entityId: selectedEntityId, name, tag };
  }, [selectedEntityId, objects, sessionMe?.shipEntityId, observerDisplayName]);
  const BOUND_HEADER_MODULES = new Set<ModuleId>([
    'map', 'navigation', 'antenna', 'scanner', 'broadcast', 'scanResults',
    'cargo', 'mining', 'craft', 'construction', 'ai', 'atlas', 'disintegration',
  ]);

  const antennaMode = antenna?.mode ?? radarAntenna?.mode ?? 'silence';
  const offlineUntil = antenna?.offlineUntilUtc ? Date.parse(antenna.offlineUntilUtc) : NaN;
  const antennaOnline = Boolean(
    (radarAntenna?.online ?? antenna?.online ?? false)
    && !(Number.isFinite(offlineUntil) && offlineUntil > Date.now() + timeOffsetMs),
  );
  const antennaRebuilding = !antennaOnline;
  const antennaAttrs = useMemo(() => ({
    'data-antenna-mode': antennaMode,
    'data-antenna-online': antennaOnline ? 'true' : 'false',
    'data-antenna-rebuilding': antennaRebuilding ? 'true' : 'false',
  }), [antennaMode, antennaOnline, antennaRebuilding]);
  const mapZoomOverride = useMemo<WindowZoomOverride>(() => ({
    value: mapZoom,
    min: MIN_ZOOM,
    max: MAX_ZOOM,
    onStep: (direction) => stepMapZoom(direction),
    onReset: () => setMapZoom(1),
    format: (value) => `×${value.toFixed(2)}`,
  }), [mapZoom, stepMapZoom, setMapZoom]);
  const topId = topWindowId(windows);

  return (
    <div className="window-layer" aria-label="Модульные мини-окна">
      {MODULE_DEFS.map(({ id, title }) => {
        const win = windows[id];
        if (!win?.open) return null;
        return (
          <FloatingWindow
            key={id}
            id={id}
            title={title}
            win={win}
            viewport={viewport}
            focused={topId === id}
            attrs={id === 'antenna' ? antennaAttrs : undefined}
            disableContentZoom={id === 'map'}
            zoomOverride={id === 'map' ? mapZoomOverride : undefined}
            entityBadge={BOUND_HEADER_MODULES.has(id) ? entityBadge : undefined}
            onFocus={() => focusModule(id)}
            onClose={() => closeModule(id)}
            onMove={(x, y, snap) => moveModule(id, x, y, snap)}
            onResize={(width, height, snap) => resizeModule(id, width, height, snap)}
            onStepScale={(delta) => stepModuleScale(id, delta)}
            onResetScale={() => resetModuleScale(id)}
          >
            <ModuleBody id={id} />
          </FloatingWindow>
        );
      })}
    </div>
  );
}
