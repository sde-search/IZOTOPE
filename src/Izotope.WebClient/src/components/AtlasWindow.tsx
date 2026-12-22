import { useEffect, useMemo, useState } from 'react';
import { formatAtlasOrbit } from '../radar/orbitInterpolation';
import { useAppStore } from '../store';
import type { RadarDiscoveryItem } from '../api/types';
import { entityIconUrl, substanceIconUrl } from '../api/icons';
import { computeEtaSeconds, formatEta } from '../radar/shipStatusMath';
import { formatBearingDistance, formatSharePercent, planFlightFuel } from '../radar/contactMath';
import { formatExact } from '../realtime/bigint';
import { GlyphTag } from './GlyphTag';
import { SubstanceName } from './SubstanceName';

type TypeFilter = 'all' | 'stars' | 'planets' | 'other';
type SortKey = 'distance' | 'name' | 'date';

const TYPE_FILTERS: Array<{ id: TypeFilter; label: string }> = [
  { id: 'all', label: 'ВСЕ' },
  { id: 'stars', label: 'ЗВЁЗДЫ' },
  { id: 'planets', label: 'ПЛАНЕТЫ' },
  { id: 'other', label: 'ПРОЧИЕ' },
];

const SORT_OPTIONS: Array<{ value: SortKey; label: string }> = [
  { value: 'distance', label: 'Расстояние ↑' },
  { value: 'name', label: 'Имя А–Я' },
  { value: 'date', label: 'Дата скана ↓' },
];

const BUSY_LABELS = new Set([
  'Курс по глифу',
  'Курс по азимуту',
  'Импульс сканера',
  'Сообщение в эфир',
  'Остановка корабля',
]);

function kindCategory(kind: string): Exclude<TypeFilter, 'all'> {
  const value = String(kind ?? '').toLowerCase();
  if (value.includes('star')) return 'stars';
  if (value.includes('planet') || value.includes('gas') || value.includes('rocky')) return 'planets';
  return 'other';
}

function typeLabel(kind: string): string {
  const value = String(kind ?? '').trim().toLowerCase();
  if (value === 'star') return 'Звезда';
  if (value === 'gasplanet' || value === 'gasgiant' || value === 'gas_giant' || value === 'gas giant') return 'Газ. гигант';
  if (value === 'planet' || value === 'rockyplanet' || value === 'rocky_planet') return 'Планета';
  if (value === 'base' || value === 'station') return 'База';
  if (value === 'shipmodule' || value === 'ship_module') return 'Модуль';
  if (value === 'playership' || value === 'ship') return 'Корабль';
  return String(kind ?? '').trim() || '—';
}

function scanTime(item: RadarDiscoveryItem): number {
  const raw = item.lastScannedAtUtc ?? item.discoveredAtUtc;
  if (!raw) return -Infinity;
  const ms = Date.parse(raw);
  return Number.isFinite(ms) ? ms : -Infinity;
}

function compareByName(a: RadarDiscoveryItem, b: RadarDiscoveryItem): number {
  const byName = String(a.name ?? '').localeCompare(String(b.name ?? ''), 'ru');
  if (byName !== 0) return byName;
  return String(a.entityId ?? '').localeCompare(String(b.entityId ?? ''));
}

/** Окно-таблица «АТЛАС»: все просканированные космические тела выбранного корабля. */
export function AtlasWindow() {
  const selectedEntityId = useAppStore((s) => s.selectedEntityId);
  const discoveries = useAppStore((s) => s.discoveries);
  const discoveriesLoading = useAppStore((s) => s.discoveriesLoading);
  const discoveriesError = useAppStore((s) => s.discoveriesError);
  const observer = useAppStore((s) => s.radar?.observer ?? null);
  const fuel = useAppStore((s) => s.fuel);
  const pending = useAppStore((s) => s.pending);
  const setCourse = useAppStore((s) => s.setCourse);
  const setActiveTarget = useAppStore((s) => s.setActiveTarget);
  const refreshDiscoveries = useAppStore((s) => s.refreshDiscoveries);

  const [search, setSearch] = useState('');
  const [typeFilter, setTypeFilter] = useState<TypeFilter>('all');
  const [sortKey, setSortKey] = useState<SortKey>('distance');
  const [expanded, setExpanded] = useState<Record<string, boolean>>({});

  useEffect(() => {
    void refreshDiscoveries();
  }, [selectedEntityId, refreshDiscoveries]);

  const busy = pending.some((item) => BUSY_LABELS.has(item.label));

  const filtered = useMemo(() => {
    const query = search.trim().toLowerCase();
    const list = (Array.isArray(discoveries) ? discoveries : []).filter((item) => {
      if (!item) return false;
      if (typeFilter !== 'all' && kindCategory(item.kind) !== typeFilter) return false;
      if (!query) return true;
      const composition = Array.isArray(item.composition) ? item.composition : [];
      const haystack = [
        item.name ?? '',
        item.systemName ?? '',
        ...composition.map((row) => row?.name ?? ''),
      ].join('\n').toLowerCase();
      return haystack.includes(query);
    });
    const sorted = [...list];
    sorted.sort((a, b) => {
      if (sortKey === 'name') return compareByName(a, b);
      if (sortKey === 'distance') {
        const da = Number.isFinite(a.distance) ? a.distance : Infinity;
        const db = Number.isFinite(b.distance) ? b.distance : Infinity;
        if (da !== db) return da - db;
        return compareByName(a, b);
      }
      const ta = scanTime(a);
      const tb = scanTime(b);
      if (ta !== tb) {
        if (ta === -Infinity) return 1;
        if (tb === -Infinity) return -1;
        return tb - ta;
      }
      return compareByName(a, b);
    });
    return sorted;
  }, [discoveries, search, typeFilter, sortKey]);

  const toggleExpanded = (key: string) => {
    setExpanded((prev) => ({ ...prev, [key]: !prev[key] }));
  };

  const openTarget = (item: RadarDiscoveryItem) => {
    setActiveTarget({
      kind: 'contact',
      entityId: item.entityId,
      glyph: item.glyph,
      bearingDeg: Number.isFinite(item.bearingDeg) ? item.bearingDeg : 0,
      distance: Number.isFinite(item.distance) ? item.distance : 0,
      label: item.kind,
      source: observer?.entityId === item.entityId ? 'own' : 'charted',
      name: item.name,
      primaryColor: item.primaryColor,
      accentColor: item.accentColor,
      hasRings: item.hasRings,
    });
  };

  const showInitialLoading = discoveriesLoading && discoveries.length === 0 && !discoveriesError;

  return (
    <div className="atlas-window">
      <div className="atlas-toolbar">
        <input
          type="text"
          className="text-input small atlas-search"
          placeholder="Поиск по имени, системе или веществу…"
          aria-label="Поиск по атласу"
          value={search}
          onChange={(event) => setSearch(event.target.value)}
        />
        <div className="atlas-chips" role="group" aria-label="Тип объекта">
          {TYPE_FILTERS.map((entry) => (
            <button
              key={entry.id}
              type="button"
              className={`chip ${typeFilter === entry.id ? 'active' : ''}`}
              onClick={() => setTypeFilter(entry.id)}
            >{entry.label}</button>
          ))}
        </div>
        <select
          className="text-input small atlas-sort"
          aria-label="Сортировка атласа"
          value={sortKey}
          onChange={(event) => setSortKey(event.target.value as SortKey)}
        >
          {SORT_OPTIONS.map((option) => (
            <option key={option.value} value={option.value}>{option.label}</option>
          ))}
        </select>
        <span className="atlas-count" title="Показано / всего просканировано">{filtered.length} / {discoveries.length}</span>
        <button
          type="button"
          className="icon-btn atlas-refresh"
          title="Обновить атлас"
          aria-label="Обновить атлас"
          disabled={discoveriesLoading}
          onClick={() => void refreshDiscoveries()}
        >↻</button>
      </div>

      {discoveriesError && (
        <div className="atlas-error" role="alert">
          <span>{discoveriesError}</span>
          <button
            type="button"
            className="btn small"
            disabled={discoveriesLoading}
            onClick={() => void refreshDiscoveries()}
          >ПОВТОРИТЬ</button>
        </div>
      )}

      {showInitialLoading ? (
        <div className="atlas-empty">Загрузка атласа…</div>
      ) : discoveries.length === 0 ? (
        discoveriesError ? null : <div className="atlas-empty">Нет просканированных тел</div>
      ) : filtered.length === 0 ? (
        <div className="atlas-empty">Ничего не найдено</div>
      ) : (
        <div className="atlas-table-wrap">
          <table className="atlas-table">
            <thead>
              <tr>
                <th>ОБЪЕКТ</th>
                <th>РАССТОЯНИЕ / ПОЛЁТ</th>
                <th>СОСТАВ (НА МОМЕНТ СКАНА)</th>
                <th>КООРДИНАТЫ</th>
                <th>ДЕЙСТВИЯ</th>
              </tr>
            </thead>
            <tbody>
              {filtered.map((item, index) => {
                const key = item.entityId || item.glyph || item.name || String(index);
                const distance = Number.isFinite(item.distance) ? Math.max(0, item.distance) : 0;
                const etaSeconds = computeEtaSeconds(BigInt(Math.max(0, Math.round(distance))), observer?.maxSpeed ?? 0);
                const fuelPlan = planFlightFuel(fuel, etaSeconds);
                const composition = Array.isArray(item.composition) ? item.composition : [];
                const unscanned = item.compositionSource === 'unscanned';
                const expandedRow = Boolean(expanded[key]);
                const visibleComposition = expandedRow ? composition : composition.slice(0, 3);
                const hiddenCount = Math.max(0, composition.length - 3);
                const inTransit = Boolean(observer?.inTransit);
                const maxSpeed = Number(observer?.maxSpeed ?? 0);
                const hasEngine = observer != null && Number.isFinite(maxSpeed) && maxSpeed > 0;
                const inCurrentSector = Boolean(observer?.currentGlyph && item.glyph === observer.currentGlyph);
                const goDisabled = !selectedEntityId || inTransit || !hasEngine || inCurrentSector || busy;
                const goTitle = !selectedEntityId
                  ? 'Объект не выбран'
                  : inTransit
                    ? 'Сначала остановите корабль'
                    : !hasEngine
                      ? 'Нет двигателя'
                      : inCurrentSector
                        ? 'Вы уже в этом секторе'
                        : busy
                          ? 'Дождитесь завершения команды'
                          : `Проложить курс к ${item.name || item.glyph}`;
                return (
                  <tr key={key}>
                    <td>
                      <div className="atlas-object-cell">
                        {item.entityId && (
                          <img
                            className="atlas-object-icon pixelated"
                            src={entityIconUrl(item.entityId)}
                            width={28}
                            height={28}
                            alt=""
                          />
                        )}
                        <div className="atlas-object-body">
                          <button
                            type="button"
                            className="atlas-name-btn"
                            onClick={() => openTarget(item)}
                          >{item.name || item.kind || 'Объект'}</button>
                          <div className="atlas-object-meta">
                            <span className="atlas-type-badge">{typeLabel(item.kind)}</span>
                            <span className="atlas-system">{item.systemName ? `· ${item.systemName}` : '—'}</span>
                            {item.orbit && (
                              <span className="atlas-orbit">{formatAtlasOrbit(item.orbit)}</span>
                            )}
                          </div>
                        </div>
                      </div>
                    </td>
                    <td>
                      <div className="atlas-flight">
                        <span className="atlas-distance">{formatBearingDistance(distance, item.bearingDeg, observer?.speedUnit)}</span>
                        <span className="atlas-eta">ETA {formatEta(etaSeconds)}</span>
                        <b className={`atlas-fuel-status ${fuelPlan.status}`}>{fuelPlan.text}</b>
                      </div>
                    </td>
                    <td>
                      <div className="atlas-comp">
                        {unscanned ? (
                          <div className="atlas-composition-unscanned">
                            <span className="atlas-unscanned-title">
                              {typeLabel(item.kind)} · состав не разведан (unscanned)
                            </span>
                            <span className="atlas-unscanned-note">нужен системный скан</span>
                          </div>
                        ) : (
                          <>
                            <div className="atlas-comp-chips">
                              {composition.length === 0 ? (
                                <span className="atlas-comp-empty">—</span>
                              ) : visibleComposition.map((row, rowIndex) => {
                                const sid = row?.substanceId ?? '';
                                return (
                                  <span
                                    className="atlas-comp-chip"
                                    key={`${sid}-${rowIndex}`}
                                    title={row?.amount ? formatExact(row.amount) : undefined}
                                  >
                                    <img className="inline-icon pixelated" src={substanceIconUrl(sid)} width={16} height={16} alt="" />
                                    <SubstanceName ledgerId={sid} fallbackName={row?.name ?? ''} />
                                    <b className="mono">{formatSharePercent(row?.sharePermille ?? 0)}</b>
                                  </span>
                                );
                              })}
                              {hiddenCount > 0 && (
                                <button
                                  type="button"
                                  className="atlas-comp-more"
                                  onClick={() => toggleExpanded(key)}
                                >{expandedRow ? 'Свернуть' : `+${hiddenCount}`}</button>
                              )}
                            </div>
                            {item.compositionSource === 'currentFallback' && (
                              <span
                                className="atlas-composition-fallback"
                                title="состав из текущих слотов, снимок скана отсутствует"
                              >текущий</span>
                            )}
                          </>
                        )}
                      </div>
                    </td>
                    <td className="atlas-glyph-cell">
                      <GlyphTag glyph={item.glyph} />
                    </td>
                    <td>
                      <div className="atlas-actions">
                        <button
                          type="button"
                          className="atlas-btn-go"
                          disabled={goDisabled}
                          title={goTitle}
                          onClick={() => { if (!goDisabled) void setCourse(item.glyph, undefined, item.entityId); }}
                        >В ПУТЬ</button>
                        <button
                          type="button"
                          className="atlas-btn-target"
                          onClick={() => openTarget(item)}
                        >ЦЕЛЬ</button>
                      </div>
                    </td>
                  </tr>
                );
              })}
            </tbody>
          </table>
        </div>
      )}
    </div>
  );
}
