import { act } from 'react';
import { createRoot } from 'react-dom/client';
import { afterEach, beforeEach, describe, expect, it, vi } from 'vitest';
import type { FuelState, PolarObserver, PolarSnapshot, RadarDiscoveryItem, SubstanceRow } from '../api/types';
import { useAppStore } from '../store';
import { computeEtaSeconds, formatEta } from '../radar/shipStatusMath';
import { formatBearingDistance } from '../radar/contactMath';
import { shortGlyph } from '../utils/glyphFormat';

const { discoveriesMock } = vi.hoisted(() => ({ discoveriesMock: vi.fn() }));
vi.mock('../api/endpoints', () => ({
  api: {
    discoveries: discoveriesMock,
    substances: vi.fn().mockRejectedValue(new Error('skip')),
  },
}));

import { AtlasWindow } from './AtlasWindow';

const FULL = '⟨✸◈3Σ 1Ψ7Ω Ξ7Π✶ 519※ ΦΠ✦8 ✦7◇Ψ ◇4Ψ4 А✸6⌬ ◇ЖΩ✧ ◆2ЖΨ ✸ΩΦ9 9Ω0◇ ББ◈0 ◈Ω✶Π ◇7ΦБ ✸◈✶✧ 95◈✦ ◆◆4⟩';
const GLYPH_A = '⟨007⟁ 77◆9 ЖЖΦ⬢ 6Σ◇Π ✧✧◆Φ ⬢2⬡⬢ ✸7Λ⬢ 42ΦΦ 7⬡◆Λ Ω✶80 ◈ΠΞΩ ⬢1✦✸ ◆✶92 ✶3◈✧ ※Ж6Б ✸АΣЖ ΩА✧Ψ ⟁3Ξ⟩';
const GLYPH_B = '⟨111⟁ 22◆9 ЖЖΦ⬢ 6Σ◇Π ✧✧◆Φ ⬢2⬡⬢ ✸7Λ⬢ 42ΦΦ 7⬡◆Λ Ω✶80 ◈ΠΞΩ ⬢1✦✸ ◆✶92 ✶3◈✧ ※Ж6Б ✸АΣЖ ΩА✧Ψ ⟁3Ξ⟩';
const GLYPH_D = '⟨222⟁ 33◆9 ЖЖΦ⬢ 6Σ◇Π ✧✧◆Φ ⬢2⬡⬢ ✸7Λ⬢ 42ΦΦ 7⬡◆Λ Ω✶80 ◈ΠΞΩ ⬢1✦✸ ◆✶92 ✶3◈✧ ※Ж6Б ✸АΣЖ ΩА✧Ψ ⟁3Ξ⟩';
const GLYPH_G = '⟨333⟁ 44◆9 ЖЖΦ⬢ 6Σ◇Π ✧✧◆Φ ⬢2⬡⬢ ✸7Λ⬢ 42ΦΦ 7⬡◆Λ Ω✶80 ◈ΠΞΩ ⬢1✦✸ ◆✶92 ✶3◈✧ ※Ж6Б ✸АΣЖ ΩА✧Ψ ⟁3Ξ⟩';

let root: ReturnType<typeof createRoot> | null = null;
let container: HTMLDivElement | null = null;
const previous = useAppStore.getState();
let refreshMock: ReturnType<typeof vi.fn>;
let setCourseMock: ReturnType<typeof vi.fn>;

const observerBase: PolarObserver = {
  entityId: '33720',
  currentGlyph: 'g-self',
  inTransit: false,
  courseMode: 'idle',
  speed: 0,
  maxSpeed: 7,
  speedUnit: 'ед./ч',
  remainingDistance: '0',
  antenna: { mode: 'receive', online: true, offlineUntilTurn: 0, listening: true, exposed: false },
};

const fuelBase: FuelState = {
  protium: '21400',
  tankCapacity: '50000',
  cargoProtium: '100',
  slag: '50',
  inTransit: false,
  antennaMode: 'receive',
  burnPerHour: '410',
  harvestPerHour: '0',
  burnSubstance: 101,
  wasteSubstance: 216,
  harvestSubstance: 302,
  harvestRadius: 0,
  massMode: 'total',
  mass: '100',
  totalMass: '100',
  cargoMass: '0',
  modifiers: 0,
};

const substanceRows: Record<string, SubstanceRow> = {
  '305': { ledgerId: '305', name: 'Реголит', tier: 'tier3', created: '0', free: '0', vault: '0', entropy: '0', balanced: true },
  '101': { ledgerId: '101', name: 'T1_Protium', tier: 'tier1', created: '0', free: '0', vault: '0', entropy: '0', balanced: true },
};

function snapshot(observer: PolarObserver = observerBase): PolarSnapshot {
  return {
    serverUtc: '2026-01-01T00:00:00Z',
    currentTurn: 1,
    tickIntervalSeconds: 1,
    passiveRadius: 300,
    observer,
    contacts: [],
    waves: [],
    echoes: [],
  };
}

function makeItem(
  base: { entityId: string; name: string; kind: string; glyph: string },
  overrides: Partial<RadarDiscoveryItem> = {},
): RadarDiscoveryItem {
  return {
    distance: 100,
    bearingDeg: 45,
    primaryColor: null,
    accentColor: null,
    hasRings: false,
    discoveredAtUtc: '2026-01-01T00:00:00Z',
    lastScannedAtUtc: '2026-01-01T00:00:00Z',
    totalMass: '1000',
    tiers: [1],
    composition: [],
    compositionSource: 'snapshot',
    systemEntityId: null,
    systemName: null,
    ...base,
    ...overrides,
  };
}

const fourComposition: RadarDiscoveryItem['composition'] = [
  { substanceId: '305', name: 'T3_conglomerate04', tier: 3, amount: '100', sharePermille: 450 },
  { substanceId: '306', name: 'T3_conglomerate05', tier: 3, amount: '50', sharePermille: 200 },
  { substanceId: '307', name: 'T3_conglomerate06', tier: 3, amount: '25', sharePermille: 150 },
  { substanceId: '308', name: 'T3_conglomerate07', tier: 3, amount: '10', sharePermille: 100 },
];

function rowNames(): string[] {
  return Array.from(container!.querySelectorAll<HTMLButtonElement>('.atlas-name-btn'))
    .map((node) => node.textContent ?? '');
}

function rowByName(name: string): HTMLTableRowElement {
  const rows = Array.from(container!.querySelectorAll<HTMLTableRowElement>('.atlas-table tbody tr'));
  const row = rows.find((node) => node.querySelector('.atlas-name-btn')?.textContent === name);
  if (!row) throw new Error(`Row ${name} not found`);
  return row;
}

function setInputValue(input: HTMLInputElement, value: string) {
  const setter = Object.getOwnPropertyDescriptor(HTMLInputElement.prototype, 'value')!.set!;
  setter.call(input, value);
  input.dispatchEvent(new Event('input', { bubbles: true }));
}

function setSelectValue(select: HTMLSelectElement, value: string) {
  const setter = Object.getOwnPropertyDescriptor(HTMLSelectElement.prototype, 'value')!.set!;
  setter.call(select, value);
  select.dispatchEvent(new Event('change', { bubbles: true }));
}

beforeEach(() => {
  (globalThis as unknown as { IS_REACT_ACT_ENVIRONMENT: boolean }).IS_REACT_ACT_ENVIRONMENT = true;
  container = document.createElement('div');
  document.body.appendChild(container);
  root = createRoot(container);
  refreshMock = vi.fn(async () => {});
  setCourseMock = vi.fn(async () => {});
  discoveriesMock.mockResolvedValue({ discoveries: [] });
  useAppStore.setState({
    selectedEntityId: '33720',
    radar: snapshot(),
    fuel: fuelBase,
    pending: [],
    substancesById: substanceRows,
    discoveries: [],
    discoveriesLoading: false,
    discoveriesError: null,
    timeOffsetMs: 0,
    activeTarget: null,
    highlightGlyph: null,
    refreshDiscoveries: refreshMock as unknown as () => Promise<void>,
    setCourse: setCourseMock as unknown as (glyph: string, entityId?: string, targetEntityId?: string) => Promise<void>,
  });
});

afterEach(async () => {
  if (root) await act(async () => root!.unmount());
  root = null;
  container?.remove();
  container = null;
  useAppStore.setState(previous);
});

describe('AtlasWindow', () => {
  it('renders scanned bodies with icon, system, flight estimate, fuel verdict, composition and glyph', async () => {
    const planet = makeItem(
      { entityId: '40001', name: 'Beta', kind: 'RockyPlanet', glyph: FULL },
      {
        distance: 100,
        bearingDeg: 42,
        systemName: 'Tikudrat',
        composition: fourComposition,
        compositionSource: 'snapshot',
        orbit: { starEntityId: '40002', radius: 100, periodHours: 720, phasePermille: 0, epochTurn: 0 },
      },
    );
    const star = makeItem(
      { entityId: '40002', name: 'Alpha', kind: 'Star', glyph: GLYPH_A },
      {
        distance: 60000,
        bearingDeg: 270,
        composition: [{ substanceId: '101', name: 'T1_Protium', tier: 1, amount: '1000', sharePermille: 1000 }],
        compositionSource: 'currentFallback',
      },
    );
    useAppStore.setState({ discoveries: [star, planet] });
    await act(async () => { root!.render(<AtlasWindow />); });
    await act(async () => { await Promise.resolve(); });

    expect(refreshMock).toHaveBeenCalled();
    expect(container!.querySelector('.atlas-count')?.textContent).toBe('2 / 2');
    expect(rowNames()).toEqual(['Beta', 'Alpha']);

    const planetRow = rowByName('Beta');
    const icon = planetRow.querySelector<HTMLImageElement>('.atlas-object-icon');
    expect(icon?.getAttribute('src')).toContain('/api/icon/40001');
    expect(icon?.width).toBe(28);
    expect(planetRow.querySelector('.atlas-type-badge')?.textContent).toBe('Планета');
    expect(planetRow.querySelector('.atlas-system')?.textContent).toBe('· Tikudrat');
    expect(planetRow.querySelector('.atlas-orbit')?.textContent).toBe('R 100 · 30д');
    expect(planetRow.querySelector('.atlas-distance')?.textContent)
      .toBe(formatBearingDistance(100, 42, 'ед./ч'));
    expect(planetRow.querySelector('.atlas-eta')?.textContent)
      .toBe(`ETA ${formatEta(computeEtaSeconds(100n, 7))}`);
    expect(planetRow.querySelector('.atlas-fuel-status.tank')?.textContent).toBe('Хватит из бака');
    const chips = planetRow.querySelectorAll('.atlas-comp-chip');
    expect(chips).toHaveLength(3);
    expect(planetRow.textContent).toContain('Реголит');
    expect(planetRow.textContent).toContain('T3_conglomerate05');
    expect(planetRow.textContent).toContain('45.0%');
    expect(planetRow.querySelector('.atlas-comp-more')?.textContent).toBe('+1');
    expect(planetRow.querySelector('.glyph-tag')?.textContent).toBe(shortGlyph(FULL));

    const starRow = rowByName('Alpha');
    expect(starRow.querySelector('.atlas-type-badge')?.textContent).toBe('Звезда');
    expect(starRow.querySelector('.atlas-system')?.textContent).toBe('—');
    expect(starRow.querySelector('.atlas-fuel-status.shortage')?.textContent).toBe('НЕ ХВАТИТ — ДРЕЙФ');
    expect(starRow.querySelector('.atlas-composition-fallback')?.textContent).toBe('текущий');
    expect(starRow.textContent).toContain('T1_Protium');
    expect(starRow.querySelector('.glyph-tag')?.textContent).toBe(shortGlyph(GLYPH_A));
  });

  it('shows unscanned composition for an interstellar-discovered star until system scan', async () => {
    const star = makeItem(
      { entityId: '40003', name: 'Unscanned-3', kind: 'Star', glyph: GLYPH_B },
      { totalMass: null, tiers: [], composition: [], compositionSource: 'unscanned' },
    );
    useAppStore.setState({ discoveries: [star] });
    await act(async () => { root!.render(<AtlasWindow />); });
    await act(async () => { await Promise.resolve(); });
    const row = rowByName('Unscanned-3');
    expect(row.querySelector('.atlas-unscanned-title')?.textContent)
      .toBe('Звезда · состав не разведан (unscanned)');
    expect(row.querySelector('.atlas-unscanned-note')?.textContent).toBe('нужен системный скан');
    expect(row.querySelector('.atlas-composition-fallback')).toBeNull();
    expect(row.querySelectorAll('.atlas-comp-chip')).toHaveLength(0);
  });

  it('filters by search and type, counts results and sorts by distance, name and date', async () => {
    const items = [
      makeItem(
        { entityId: '1', name: 'Alpha', kind: 'Star', glyph: GLYPH_A },
        {
          distance: 900,
          systemName: 'Tikudrat',
          composition: [{ substanceId: '101', name: 'T1_Protium', tier: 1, amount: '100', sharePermille: 1000 }],
          lastScannedAtUtc: '2026-01-03T00:00:00Z',
        },
      ),
      makeItem(
        { entityId: '2', name: 'Beta', kind: 'RockyPlanet', glyph: GLYPH_B },
        { distance: 500, systemName: 'Tikudrat', lastScannedAtUtc: '2026-01-01T00:00:00Z' },
      ),
      makeItem(
        { entityId: '4', name: 'Delta', kind: 'GasPlanet', glyph: GLYPH_D },
        { distance: 1500, lastScannedAtUtc: '2026-01-05T00:00:00Z' },
      ),
      makeItem(
        { entityId: '3', name: 'Gamma', kind: 'Station', glyph: GLYPH_G },
        { distance: 200, discoveredAtUtc: 'not-a-date', lastScannedAtUtc: null },
      ),
    ];
    useAppStore.setState({ discoveries: items });
    await act(async () => { root!.render(<AtlasWindow />); });
    await act(async () => { await Promise.resolve(); });

    expect(rowNames()).toEqual(['Gamma', 'Beta', 'Alpha', 'Delta']);
    expect(container!.querySelector('.atlas-count')?.textContent).toBe('4 / 4');

    const search = container!.querySelector<HTMLInputElement>('.atlas-search')!;
    await act(async () => { setInputValue(search, 'beta'); });
    expect(rowNames()).toEqual(['Beta']);
    expect(container!.querySelector('.atlas-count')?.textContent).toBe('1 / 4');

    await act(async () => { setInputValue(search, 'tikudrat'); });
    expect(rowNames()).toEqual(['Beta', 'Alpha']);
    expect(container!.querySelector('.atlas-count')?.textContent).toBe('2 / 4');

    await act(async () => { setInputValue(search, 'T1_Protium'); });
    expect(rowNames()).toEqual(['Alpha']);
    await act(async () => { setInputValue(search, ''); });

    const chipByLabel = (label: string) => Array.from(container!.querySelectorAll<HTMLButtonElement>('.atlas-chips .chip'))
      .find((node) => node.textContent === label)!;
    await act(async () => { chipByLabel('ЗВЁЗДЫ').click(); });
    expect(rowNames()).toEqual(['Alpha']);
    expect(container!.querySelector('.atlas-count')?.textContent).toBe('1 / 4');
    await act(async () => { chipByLabel('ПЛАНЕТЫ').click(); });
    expect(rowNames()).toEqual(['Beta', 'Delta']);
    expect(container!.querySelector('.atlas-count')?.textContent).toBe('2 / 4');
    await act(async () => { chipByLabel('ПРОЧИЕ').click(); });
    expect(rowNames()).toEqual(['Gamma']);
    await act(async () => { chipByLabel('ВСЕ').click(); });
    expect(rowNames()).toEqual(['Gamma', 'Beta', 'Alpha', 'Delta']);

    const sort = container!.querySelector<HTMLSelectElement>('.atlas-sort')!;
    await act(async () => { setSelectValue(sort, 'name'); });
    expect(rowNames()).toEqual(['Alpha', 'Beta', 'Delta', 'Gamma']);
    await act(async () => { setSelectValue(sort, 'date'); });
    expect(rowNames()).toEqual(['Delta', 'Alpha', 'Beta', 'Gamma']);
    await act(async () => { setSelectValue(sort, 'distance'); });
    expect(rowNames()).toEqual(['Gamma', 'Beta', 'Alpha', 'Delta']);

    await act(async () => { setInputValue(search, 'no-such-body'); });
    expect(container!.querySelector('.atlas-empty')?.textContent).toBe('Ничего не найдено');
    expect(container!.querySelector('.atlas-count')?.textContent).toBe('0 / 4');
  });

  it('opens target, expands composition and disables course when in transit, no engine or same sector', async () => {
    const planet = makeItem(
      { entityId: '40001', name: 'Beta', kind: 'RockyPlanet', glyph: FULL },
      { distance: 100, composition: fourComposition },
    );
    useAppStore.setState({ discoveries: [planet] });
    await act(async () => { root!.render(<AtlasWindow />); });
    await act(async () => { await Promise.resolve(); });

    const row = rowByName('Beta');
    const more = row.querySelector<HTMLButtonElement>('.atlas-comp-more')!;
    expect(row.querySelectorAll('.atlas-comp-chip')).toHaveLength(3);
    await act(async () => { more.click(); });
    expect(row.querySelectorAll('.atlas-comp-chip')).toHaveLength(4);
    expect(row.querySelector('.atlas-comp-more')?.textContent).toBe('Свернуть');
    await act(async () => { row.querySelector<HTMLButtonElement>('.atlas-comp-more')!.click(); });
    expect(row.querySelectorAll('.atlas-comp-chip')).toHaveLength(3);
    expect(row.querySelector('.atlas-comp-more')?.textContent).toBe('+1');

    const goButton = row.querySelector<HTMLButtonElement>('.atlas-btn-go')!;
    expect(goButton.disabled).toBe(false);
    await act(async () => { goButton.click(); });
    expect(setCourseMock).toHaveBeenCalledTimes(1);
    expect(setCourseMock).toHaveBeenCalledWith(FULL, undefined, '40001');

    await act(async () => { row.querySelector<HTMLButtonElement>('.atlas-btn-target')!.click(); });
    expect(useAppStore.getState().activeTarget).toMatchObject({
      kind: 'contact', entityId: '40001', glyph: FULL, source: 'charted', name: 'Beta', label: 'RockyPlanet',
    });
    expect(useAppStore.getState().highlightGlyph).toBe(FULL);

    await act(async () => {
      useAppStore.setState({ activeTarget: null, highlightGlyph: null });
    });
    await act(async () => { rowByName('Beta').querySelector<HTMLButtonElement>('.atlas-name-btn')!.click(); });
    expect(useAppStore.getState().activeTarget).toMatchObject({ entityId: '40001', glyph: FULL });
    expect(useAppStore.getState().highlightGlyph).toBe(FULL);

    setCourseMock.mockClear();
    await act(async () => {
      useAppStore.setState({ radar: snapshot({ ...observerBase, inTransit: true }) });
    });
    let disabledGo = rowByName('Beta').querySelector<HTMLButtonElement>('.atlas-btn-go')!;
    expect(disabledGo.disabled).toBe(true);
    expect(disabledGo.title).toBe('Сначала остановите корабль');
    await act(async () => { disabledGo.click(); });
    expect(setCourseMock).not.toHaveBeenCalled();

    await act(async () => {
      useAppStore.setState({ radar: snapshot({ ...observerBase, inTransit: false, maxSpeed: 0 }) });
    });
    disabledGo = rowByName('Beta').querySelector<HTMLButtonElement>('.atlas-btn-go')!;
    expect(disabledGo.disabled).toBe(true);
    expect(disabledGo.title).toBe('Нет двигателя');
    await act(async () => { disabledGo.click(); });
    expect(setCourseMock).not.toHaveBeenCalled();

    await act(async () => {
      useAppStore.setState({ radar: snapshot({ ...observerBase, currentGlyph: FULL }) });
    });
    disabledGo = rowByName('Beta').querySelector<HTMLButtonElement>('.atlas-btn-go')!;
    expect(disabledGo.disabled).toBe(true);
    expect(disabledGo.title).toBe('Вы уже в этом секторе');
    await act(async () => { disabledGo.click(); });
    expect(setCourseMock).not.toHaveBeenCalled();

    await act(async () => {
      useAppStore.setState({
        radar: snapshot(observerBase),
        pending: [{ causationId: 'c1', label: 'Курс по глифу', startedAt: Date.now() }],
      });
    });
    disabledGo = rowByName('Beta').querySelector<HTMLButtonElement>('.atlas-btn-go')!;
    expect(disabledGo.disabled).toBe(true);
    expect(disabledGo.title).toBe('Дождитесь завершения команды');
  });

  it('shows loading, error with retry and empty states, and calls refresh on mount', async () => {
    useAppStore.setState({ discoveries: [], discoveriesLoading: true, discoveriesError: null });
    await act(async () => { root!.render(<AtlasWindow />); });
    await act(async () => { await Promise.resolve(); });
    expect(container!.querySelector('.atlas-empty')?.textContent).toBe('Загрузка атласа…');
    expect(refreshMock).toHaveBeenCalledTimes(1);

    useAppStore.setState({ discoveries: [], discoveriesLoading: false, discoveriesError: null });
    await act(async () => { await Promise.resolve(); });
    expect(container!.querySelector('.atlas-empty')?.textContent).toBe('Нет просканированных тел');

    refreshMock.mockClear();
    await act(async () => {
      useAppStore.setState({
        discoveries: [], discoveriesLoading: false, discoveriesError: 'Не удалось загрузить атлас',
      });
    });
    expect(container!.querySelector('.atlas-error')?.textContent).toContain('Не удалось загрузить атлас');
    const retry = Array.from(container!.querySelectorAll<HTMLButtonElement>('.atlas-error button'))[0];
    await act(async () => { retry.click(); });
    expect(refreshMock).toHaveBeenCalledTimes(1);

    await act(async () => {
      useAppStore.setState({
        discoveries: [makeItem({ entityId: '40001', name: 'Beta', kind: 'RockyPlanet', glyph: FULL })],
        discoveriesLoading: false,
        discoveriesError: null,
      });
    });
    expect(container!.querySelector('.atlas-table')).not.toBeNull();
    const toolbarRefresh = container!.querySelector<HTMLButtonElement>('.atlas-refresh')!;
    expect(toolbarRefresh.disabled).toBe(false);
    refreshMock.mockClear();
    await act(async () => { toolbarRefresh.click(); });
    expect(refreshMock).toHaveBeenCalledTimes(1);
  });
});
