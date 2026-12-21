import { useAppStore } from '../store';
import { MODULE_DEFS, type ModuleId } from '../windows/WindowManager';
import { FloatingWindow } from './FloatingWindow';
import { ShipStatusPanel } from './ShipStatusPanel';
import { AntennaSwitch } from './AntennaSwitch';
import { ScannerPanel } from './ScannerPanel';
import { FleetDock } from './FleetDock';
import { ProtiumSplitter } from './ProtiumSplitter';
import { CargoPanel } from './CargoPanel';
import { EventConsole } from './EventConsole';
import { BlueprintMatrix } from './BlueprintMatrix';
import { ConstructionTab } from './ConstructionTab';
import { MiningCraftTab } from './MiningCraftTab';
import { AiOverlay } from './AiOverlay';

function ModuleBody({ id }: { id: ModuleId }) {
  const selectedEntityId = useAppStore((s) => s.selectedEntityId);
  const objects = useAppStore((s) => s.objects);
  const object = objects.find((item) => item.id === selectedEntityId);

  switch (id) {
    case 'navigation':
      return <div className="module-stack"><ShipStatusPanel /></div>;
    case 'scanner':
      return <div className="module-stack"><AntennaSwitch /><ScannerPanel /></div>;
    case 'fleet':
      return <div className="module-stack"><FleetDock /></div>;
    case 'cargo':
      return (
        <div className="module-stack">
          <ProtiumSplitter />
          <CargoPanel />
        </div>
      );
    case 'mining':
      return selectedEntityId
        ? <MiningCraftTab entityId={selectedEntityId} objects={objects} mode="mining" />
        : <div className="hint">Объект не выбран.</div>;
    case 'craft':
      return selectedEntityId
        ? <MiningCraftTab entityId={selectedEntityId} objects={objects} mode="craft" />
        : <div className="hint">Объект не выбран.</div>;
    case 'construction':
      return selectedEntityId
        ? <ConstructionTab entityId={selectedEntityId} />
        : <div className="hint">Объект не выбран.</div>;
    case 'blueprints':
      return selectedEntityId
        ? <BlueprintMatrix entityId={selectedEntityId} isShip={Boolean(object?.isShip)} />
        : <div className="hint">Объект не выбран.</div>;
    case 'ai':
      return <AiOverlay embedded />;
    case 'ether':
      return <div className="module-stack"><EventConsole /></div>;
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
            onFocus={() => focusModule(id)}
            onClose={() => closeModule(id)}
            onMove={(x, y) => moveModule(id, x, y)}
          >
            <ModuleBody id={id} />
          </FloatingWindow>
        );
      })}
    </div>
  );
}
