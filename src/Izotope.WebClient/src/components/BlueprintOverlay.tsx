import { useState } from 'react';
import { useAppStore } from '../store';
import { BlueprintMatrix } from './BlueprintMatrix';
import { ConstructionTab } from './ConstructionTab';
import { MiningCraftTab } from './MiningCraftTab';

type Tab = 'matrix' | 'construction' | 'mining';

export function BlueprintOverlay() {
  const entityId = useAppStore((s) => s.selectedEntityId);
  const objects = useAppStore((s) => s.objects);
  const setOverlay = useAppStore((s) => s.setOverlay);
  const [tab, setTab] = useState<Tab>('matrix');

  const object = objects.find((item) => item.id === entityId);
  if (!entityId) {
    return (
      <div className="overlay-shell blueprint-overlay">
        <div className="overlay-placeholder">Объект не выбран.</div>
      </div>
    );
  }

  return (
    <div className="overlay-shell blueprint-overlay">
      <div className="overlay-head">
        <div>
          <div className="overlay-kicker">ИНЖЕНЕРНЫЙ ОВЕРЛЕЙ · {object?.name ?? `#${entityId}`}</div>
          <h2>ЧЕРТЕЖИ И ЦЕХ</h2>
        </div>
        <div className="overlay-tabs">
          <button className={`tab-btn ${tab === 'matrix' ? 'active' : ''}`} onClick={() => setTab('matrix')}>МАТРИЦА</button>
          <button className={`tab-btn ${tab === 'construction' ? 'active' : ''}`} onClick={() => setTab('construction')}>СТРОЙКА</button>
          <button className={`tab-btn ${tab === 'mining' ? 'active' : ''}`} onClick={() => setTab('mining')}>ДОБЫЧА И КРАФТ</button>
        </div>
        <button className="btn" onClick={() => setOverlay('bridge')}>× НА МОСТИК</button>
      </div>
      <div className="overlay-body">
        {tab === 'matrix' && (
          <BlueprintMatrix
            entityId={entityId}
            isShip={Boolean(object?.isShip)}
          />
        )}
        {tab === 'construction' && <ConstructionTab entityId={entityId} />}
        {tab === 'mining' && <MiningCraftTab entityId={entityId} objects={objects} />}
      </div>
    </div>
  );
}
