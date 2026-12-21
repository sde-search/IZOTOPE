import { useEffect, useMemo, useState } from 'react';
import { api } from '../api/endpoints';
import type {
  BlueprintMaterialRow, EntityDetails, PropertyCatalogItem, ShipBlueprintNode,
} from '../api/types';
import { formatExact, formatUInt128, parseBigInt } from '../realtime/bigint';
import { substanceIconUrl } from '../api/icons';
import { useAppStore } from '../store';
import { SubstanceName } from './SubstanceName';

interface Cell {
  id: string;
  label: string;
  ledgerId: number;
  mass: string;
}

function flattenBlueprint(node: ShipBlueprintNode, prefix = '', out: Cell[] = []): Cell[] {
  for (const [slotId, material] of Object.entries(node.materials ?? {})) {
    out.push({
      id: `${prefix}${slotId}`,
      label: `${prefix}${slotId}`,
      ledgerId: material.ledgerId,
      mass: material.mass,
    });
  }
  for (const [slotId, child] of Object.entries(node.children ?? {})) {
    flattenBlueprint(child, `${prefix}${slotId}/`, out);
  }
  return out;
}

function tierClass(tier: string): string {
  if (tier === 'tier0') return 't0';
  if (tier === 'tier1') return 't1';
  if (tier === 'tier2') return 't2';
  return 't3';
}

export function BlueprintMatrix({ entityId, isShip }: { entityId: string; isShip: boolean }) {
  const [cells, setCells] = useState<Cell[]>([]);
  const [entity, setEntity] = useState<EntityDetails | null>(null);
  const [properties, setProperties] = useState<PropertyCatalogItem[]>([]);
  const [materials, setMaterials] = useState<BlueprintMaterialRow[]>([]);
  const substancesById = useAppStore((s) => s.substancesById);
  const loadSubstances = useAppStore((s) => s.loadSubstances);
  const [hover, setHover] = useState<string | null>(null);
  const [pinned, setPinned] = useState<string | null>(null);
  const [loading, setLoading] = useState(true);
  const [error, setError] = useState('');

  useEffect(() => {
    let cancelled = false;
    const load = async () => {
      setLoading(true);
      setError('');
      const [entityRes, propsRes, matsRes, shipRes] = await Promise.allSettled([
        api.entity(entityId),
        api.properties(),
        api.blueprintMaterials(),
        isShip ? api.shipBlueprint() : Promise.resolve(null),
      ]);
      void loadSubstances();
      if (cancelled) return;
      const details = entityRes.status === 'fulfilled' ? entityRes.value : null;
      setEntity(details);
      setProperties(propsRes.status === 'fulfilled' ? propsRes.value.properties : []);
      setMaterials(matsRes.status === 'fulfilled' ? matsRes.value : []);
      const shipCells = shipRes.status === 'fulfilled' && shipRes.value
        ? flattenBlueprint(shipRes.value)
        : [];
      if (shipCells.length > 0) {
        setCells(shipCells);
      } else if (details) {
        setCells(details.composition.map((line, index) => ({
          id: `${line.ledgerId}-${index}`,
          label: `n${index + 1}`,
          ledgerId: Number(line.ledgerId),
          mass: line.amount,
        })));
      } else {
        setCells([]);
      }
      if (entityRes.status === 'rejected' && propsRes.status === 'rejected') {
        setError('Не удалось загрузить данные чертежа.');
      }
      setLoading(false);
    };
    void load();
    return () => { cancelled = true; };
  }, [entityId, isShip, loadSubstances]);

  const nameByLedger = useMemo(() => {
    const map = new Map<number, string>();
    for (const row of Object.values(substancesById)) map.set(Number(row.ledgerId), row.name);
    for (const row of materials) map.set(row.ledgerId, row.name);
    return map;
  }, [substancesById, materials]);

  const materialByLedger = useMemo(() => {
    const map = new Map<number, BlueprintMaterialRow>();
    for (const row of materials) map.set(row.ledgerId, row);
    return map;
  }, [materials]);

  const attachedProperties = useMemo(() => {
    const ids = entity?.properties ?? [];
    const map = new Map(properties.map((item) => [item.id, item]));
    return ids.map((id) => map.get(id)).filter((item): item is PropertyCatalogItem => Boolean(item));
  }, [entity, properties]);

  const shareFor = (cell: Cell, property: PropertyCatalogItem): number => {
    const row = materialByLedger.get(cell.ledgerId);
    if (!row) return 0;
    let best = 0;
    for (const target of property.substances) {
      const share = row.shares[String(target)] ?? 0;
      if (share > best) best = share;
    }
    return best;
  };

  const activeProperty = attachedProperties.find((p) => p.id === (hover ?? pinned)) ?? null;
  const activeShareCells = activeProperty
    ? cells.map((cell) => ({ cell, share: shareFor(cell, activeProperty) })).filter((x) => x.share >= 10)
    : [];

  return (
    <div className="matrix-tab">
      <div className="matrix-note">
        <span>Ячейка кормит свойство при доле вещества ≥ 1% (<code>sharePermille ≥ 10</code>).</span>
        <span className="mini-tag danger">ШЛАК 216 · ИНЕРТНЫЙ БАЛЛАСТ</span>
        <span className="hint">Наведите на свойство — подсветятся кормящие ячейки.</span>
      </div>
      {loading && <div className="hint">Загрузка матрицы…</div>}
      {error && <div className="overlay-error">{error}</div>}
      {!loading && cells.length === 0 && <div className="hint">У сущности нет ячеек состава.</div>}
      {!loading && cells.length > 0 && (
        <div className="matrix-wrap">
          <table className="matrix-table">
            <thead>
              <tr>
                <th className="cell-col">ЯЧЕЙКА</th>
                <th>ВЕЩЕСТВО</th>
                <th className="mass-col">МАССА</th>
                {attachedProperties.map((property) => (
                  <th
                    key={property.id}
                    className={`prop-col ${(hover ?? pinned) === property.id ? 'active' : ''}`}
                    onMouseEnter={() => setHover(property.id)}
                    onMouseLeave={() => setHover(null)}
                    onClick={() => setPinned(pinned === property.id ? null : property.id)}
                    title={`${property.title} · reader=${property.reader || '—'}`}
                  >
                    <span>{property.title}</span>
                    <small>{property.reader || 'draft'}</small>
                  </th>
                ))}
              </tr>
            </thead>
            <tbody>
              {cells.map((cell) => {
                const slag = cell.ledgerId === 216;
                const linked = activeProperty && shareFor(cell, activeProperty) >= 10;
                const muted = activeProperty && !linked;
                return (
                  <tr
                    key={cell.id}
                    className={`${slag ? 'inert' : ''} ${linked ? 'linked' : ''} ${muted ? 'muted' : ''}`}
                  >
                    <td className="cell-col mono">{cell.label}</td>
                    <td>
                      <img className="inline-icon pixelated" src={substanceIconUrl(cell.ledgerId)} width={18} height={18} alt="" />
                      <SubstanceName ledgerId={cell.ledgerId} fallbackName={nameByLedger.get(cell.ledgerId)} />
                      <span className="ledger-id">{cell.ledgerId}</span>
                      {slag && <span className="mini-tag danger">БАЛЛАСТ</span>}
                    </td>
                    <td className="mass-col mono" title={formatExact(cell.mass)}>{formatUInt128(cell.mass)}</td>
                    {attachedProperties.map((property) => {
                      const share = shareFor(cell, property);
                      const good = share >= 10;
                      const colActive = (hover ?? pinned) === property.id;
                      return (
                        <td
                          key={property.id}
                          className={`share-cell ${good ? 'good' : 'bad'} ${colActive ? 'col-active' : ''} ${colActive && good ? 'feed' : ''}`}
                          onMouseEnter={() => setHover(property.id)}
                          onMouseLeave={() => setHover(null)}
                          onClick={() => setPinned(pinned === property.id ? null : property.id)}
                        >
                          {share > 0 ? `${(share / 10).toFixed(1)}%` : '—'}
                        </td>
                      );
                    })}
                  </tr>
                );
              })}
            </tbody>
          </table>
        </div>
      )}

      {activeProperty && (
        <div className="matrix-detail">
          <div className="matrix-detail-head">
            <b>{activeProperty.title}</b>
            <span className="mono">{activeProperty.reader || 'draft'}</span>
            <span className="hint">
              {activeProperty.substances.map((id, index) => (
                <span key={`${id}-${index}`}>
                  {index > 0 ? ' · ' : ''}
                  <SubstanceName ledgerId={id} fallbackName={nameByLedger.get(Number(id))} />
                </span>
              ))}
            </span>
            <button className="icon-btn" onClick={() => setPinned(null)}>×</button>
          </div>
          {activeProperty.description && <p className="hint">{activeProperty.description}</p>}
          <div className="feed-cells">
            {activeShareCells.length === 0 && <span className="hint">Ни одна ячейка не кормит свойство (≥ 1%).</span>}
            {activeShareCells.map(({ cell, share }) => (
              <span className="feed-chip" key={cell.id}>
                {cell.label} · <SubstanceName ledgerId={cell.ledgerId} fallbackName={nameByLedger.get(cell.ledgerId)} />
                <b>{share / 10}%</b>
                <small title={formatExact(cell.mass)}>{formatUInt128(cell.mass)}</small>
              </span>
            ))}
          </div>
        </div>
      )}

      <div className="matrix-summary">
        <span>Ячеек: <b>{cells.length}</b></span>
        <span>Свойств: <b>{attachedProperties.length}</b></span>
        <span>Масса: <b>{formatUInt128(cells.reduce((sum, cell) => sum + parseBigInt(cell.mass), 0n))}</b></span>
      </div>
    </div>
  );
}
