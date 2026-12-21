import { act, useState, type ReactNode } from 'react';
import { createRoot } from 'react-dom/client';
import { afterEach, beforeEach, describe, expect, it, vi } from 'vitest';
import type { AntennaStatus, CargoState, EntityDetails, FuelState, MiningStatus, OwnedObject, PolarSnapshot } from '../api/types';
import { shortGlyph } from '../utils/glyphFormat';
import type { AssetDetails, LiveAssetData } from './monitorModel';

const { copyMock } = vi.hoisted(() => ({ copyMock: vi.fn() }));
vi.mock('../utils/clipboard', () => ({
  copyTextToClipboard: (...args: unknown[]) => copyMock(...args),
}));

import { AssetCard } from './AssetCard';

const GLYPH = '⟨✸◈3Σ 1Ψ7Ω Ξ7Π✶ 519※ ΦΠ✦8 ✦7◇Ψ ◇4Ψ4 А✸6⌬ ◇ЖΩ✧ ◆2ЖΨ ✸ΩΦ9 9Ω0◇ ББ◈0 ◈Ω✶Π ◇7ΦБ ✸◈✶✧ 95◈✦ ◆◆4⟩';
const TARGET = '⟨007⟁ 77◆9 ЖЖΦ⬢ 6Σ◇Π ✧✧◆Φ ⬢2⬡⬢ ✸7Λ⬢ 42ΦΦ 7⬡◆Λ Ω✶80 ◈ΠΞΩ ⬢1✦✸ ◆✶92 ✶3◈✧ ※Ж6Б ✸АΣЖ ΩА✧Ψ ⟁3Ξ⟩';

const ship: OwnedObject = {
  id: '34062',
  name: 'SHP-26XR',
  displayName: 'Разведчик',
  templateName: 'Ship',
  blueprintId: 'bp_lab_n_193784f4',
  glyph: GLYPH,
  isShip: true,
  hasAi: false,
  hasMining: true,
  hasCargo: true,
  hasSpeed: true,
  inTransit: true,
  courseMode: 'target',
  mechanics: ['cargo', 'speed', 'mining.t1'],
};

const radar: PolarSnapshot = {
  serverUtc: '2026-12-21T10:00:00Z',
  currentTurn: 100,
  tickIntervalSeconds: 1,
  observer: {
    entityId: '34062',
    currentGlyph: GLYPH,
    inTransit: true,
    isDrifting: false,
    courseMode: 'target',
    targetGlyph: TARGET,
    headingDeg: 90,
    speed: 7,
    maxSpeed: 7,
    speedUnit: 'ед./ч',
    remainingDistance: '4200',
    estimatedArrivalUtc: '2026-12-21T11:00:00Z',
    antenna: { mode: 'receive', online: true, offlineUntilTurn: 0, listening: true, exposed: false },
  },
  passiveRadius: 15000,
  contacts: [],
  waves: [],
  echoes: [],
};

const mining: MiningStatus = {
  entityId: '34062',
  channels: [{
    key: 'mining.t1',
    tier: 1,
    enabled: true,
    covered: true,
    efficiencyPermille: 500,
    powerSubstance: 110,
    powerSharePermille: 250,
    radiusDays: 3,
    radiusUnits: 3000,
    selectedSubstance: 101,
    selectedSubstanceName: 'T1_Protium',
    allowedSubstances: [{ ledgerId: 101, name: 'T1_Protium' }, { ledgerId: 102, name: 'T1_Aqua' }],
    nominalRatePerHour: '100',
    effectiveNumeratorPerHour: '21250',
    effectiveRateMilliPerHour: '60500',
    progress: { value: '425000', scale: 1_000_000, permille: 425 },
    target: {
      id: '40',
      name: 'PL-40',
      displayName: 'Планета-40',
      templateName: 'RockyPlanet',
      glyph: TARGET,
      distanceUnits: 1200,
      inRange: true,
      distanceFactorPermille: 600,
    },
    destination: { kind: 'cargo', entityId: '34062', limited: true, capacity: '50000', used: '5400', free: '44600' },
    blockedReasons: ['cargo_full'],
  }],
};

const antenna: AntennaStatus = {
  mode: 'receive',
  offlineUntilTurn: 0,
  offlineUntilUtc: '2026-12-21T10:00:30Z',
  online: true,
  currentTurn: 100,
  range: 0,
  beam: 0,
  sketch: true,
};

const fuel: FuelState = {
  protium: '21400',
  tankCapacity: '50000',
  cargoProtium: '100',
  slag: '50',
  inTransit: true,
  antennaMode: 'receive',
  burnPerHour: '410',
  harvestPerHour: '0',
  burnSubstance: 101,
  wasteSubstance: 216,
  harvestSubstance: 302,
  harvestRadius: 1000,
  massMode: 'total',
  mass: '5000000',
  totalMass: '5000600',
  cargoMass: '600',
  modifiers: 0,
};

const cargo: CargoState = {
  capacity: '50000',
  capacitySource: 'property',
  used: '5400',
  overCapacity: false,
  lines: [
    { ledgerId: 101, name: 'T1_Protium', amount: '100' },
    { ledgerId: 107, name: 'T1_Plasmit', amount: '5000' },
  ],
};

const entity: EntityDetails = {
  id: '34062',
  name: 'SHP-26XR',
  templateName: 'Ship',
  blueprintId: 'bp_lab_n_193784f4',
  glyph: GLYPH,
  totalMass: '5000000',
  composition: [{ ledgerId: '101', name: 'T1_Protium', amount: '600' }],
  properties: ['prop_x'],
};

const details: AssetDetails = {
  radar,
  antenna,
  fuel,
  cargo,
  entity,
  mining,
  errors: {},
  loading: false,
};

let root: ReturnType<typeof createRoot> | null = null;
let container: HTMLDivElement | null = null;

beforeEach(() => {
  (globalThis as unknown as { IS_REACT_ACT_ENVIRONMENT: boolean }).IS_REACT_ACT_ENVIRONMENT = true;
  container = document.createElement('div');
  document.body.appendChild(container);
  root = createRoot(container);
  copyMock.mockReset();
});

afterEach(async () => {
  if (root) await act(async () => root!.unmount());
  root = null;
  container?.remove();
  container = null;
});

function Harness({ object, live, detail }: { object: OwnedObject; live?: LiveAssetData; detail?: AssetDetails }) {
  const [expanded, setExpanded] = useState(false);
  return (
    <AssetCard
      object={object}
      live={live}
      details={detail}
      expanded={expanded}
      onToggle={() => setExpanded((value) => !value)}
    />
  );
}

async function render(node: ReactNode) {
  await act(async () => {
    root!.render(node);
  });
}

describe('AssetCard', () => {
  it('renders ship in transit with glyph, status, speed, remaining and ETA', async () => {
    await render(<AssetCard object={ship} live={{ radar }} expanded={false} onToggle={() => undefined} />);
    expect(container!.querySelector('.mob-card-name')?.textContent).toBe('Разведчик');
    expect(container!.querySelector('.mob-icon')?.getAttribute('src')).toBe('/api/icon/34062');
    expect(container!.querySelector('.mob-glyph-short')?.textContent).toBe(shortGlyph(GLYPH));
    expect(container!.querySelector('.mob-status')?.textContent).toBe('В ПУТИ');
    expect(container!.textContent).toContain('КОРАБЛЬ');
    expect(container!.textContent).toContain('Ship');
    expect(container!.textContent).toContain(shortGlyph(TARGET));
    expect(container!.textContent).toContain('7 / 7 ед./ч');
    expect(container!.textContent).toContain('4.2K ед.');
    expect(container!.textContent).toContain('~1 ч');
  });

  it('renders mining summary with substance, target, progress and blocked reason', async () => {
    await render(<AssetCard object={ship} live={{ radar, mining }} expanded={false} onToggle={() => undefined} />);
    const card = container!.querySelector('.mob-mining')!;
    expect(card.textContent).toContain('ДОБЫЧА');
    expect(card.textContent).toContain('T1_Protium');
    expect(card.textContent).toContain(shortGlyph(TARGET));
    expect(card.textContent).toContain('1 200 ед.');
    expect(card.textContent).toContain('в радиусе');
    expect(card.textContent).toContain('42.5%');
    expect(card.textContent).toContain('60.5');
    expect(card.textContent).toContain('трюм полон');
  });

  it('shows "каналы не найдены" when mining has no channels', async () => {
    await render(
      <AssetCard
        object={ship}
        live={{ radar, mining: { entityId: '34062', channels: [] } }}
        expanded={false}
        onToggle={() => undefined}
      />,
    );
    expect(container!.querySelector('.mob-mining')?.textContent).toContain('каналы не найдены');
  });

  it('expands details with antenna, fuel, cargo, composition and mining', async () => {
    await render(<Harness object={ship} live={{ radar }} detail={details} />);
    const toggle = container!.querySelector<HTMLButtonElement>('.mob-expand-btn')!;
    expect(toggle.getAttribute('aria-expanded')).toBe('false');
    expect(container!.querySelector('.mob-details')).toBeNull();

    await act(async () => { toggle.click(); });
    expect(container!.querySelector<HTMLButtonElement>('.mob-expand-btn')?.getAttribute('aria-expanded')).toBe('true');
    const text = container!.querySelector('.mob-details')!.textContent ?? '';
    expect(text).toContain('ГЛИФ');
    expect(text).toContain(GLYPH);
    expect(text).toContain('АНТЕННА');
    expect(text).toContain('receive');
    expect(text).toContain('Засветка: нет');
    expect(text).toContain('ТОПЛИВО');
    expect(text).toContain('21.4K');
    expect(text).toContain('50K');
    expect(text).toContain('До дрейфа');
    expect(text).toContain('ТРЮМ');
    expect(text).toContain('T1_Plasmit');
    expect(text).toContain('5K');
    expect(text).toContain('СОСТАВ (ПРОЕКТНЫЙ)');
    expect(text).toContain('Общая масса');
    expect(text).toContain('ДОБЫЧА');
    expect(text).toContain('T1_Aqua');
    expect(text).toContain('Планета-40');
    expect(text).toContain('5.4K / 50K');
    expect(text).toContain('свободно 44.6K');
    expect(text).toContain('трюм полон');
  });

  it('shows drift warning and per-section error without breaking the card', async () => {
    await render(
      <Harness
        object={ship}
        live={{ radar }}
        detail={{
          radar,
          antenna,
          fuel: { ...fuel, protium: '0' },
          errors: { cargo: 'Трюм недоступен', entity: 'Состав недоступен' },
          loading: false,
        }}
      />,
    );
    await act(async () => { container!.querySelector<HTMLButtonElement>('.mob-expand-btn')!.click(); });
    const text = container!.querySelector('.mob-details')!.textContent ?? '';
    expect(text).toContain('бак пуст');
    expect(text).toContain('Трюм недоступен');
    expect(text).toContain('Состав недоступен');
    expect(container!.querySelector('.mob-card-name')?.textContent).toBe('Разведчик');
  });

  it('copies the full glyph and shows confirmation', async () => {
    copyMock.mockResolvedValue(true);
    await render(<AssetCard object={ship} live={{ radar }} expanded={false} onToggle={() => undefined} />);
    const button = container!.querySelector<HTMLButtonElement>('.mob-copy-btn')!;
    await act(async () => {
      button.click();
      await Promise.resolve();
    });
    expect(copyMock).toHaveBeenCalledWith(GLYPH);
    expect(container!.querySelector('.mob-copy-btn')?.textContent).toBe('СКОПИРОВАНО');
  });
});
