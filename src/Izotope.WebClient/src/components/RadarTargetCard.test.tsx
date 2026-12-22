import { act } from 'react';
import { createRoot } from 'react-dom/client';
import { afterEach, beforeEach, describe, expect, it, vi } from 'vitest';
import type { PolarObserver, RadarContactDetails } from '../api/types';
import type { RadarTarget } from '../radar/radarTypes';
import { useAppStore } from '../store';
import { shortGlyph } from '../utils/glyphFormat';

const { radarContactMock } = vi.hoisted(() => ({ radarContactMock: vi.fn() }));
vi.mock('../api/endpoints', () => ({
  api: { radarContact: (...args: unknown[]) => radarContactMock(...args) },
}));

import { RadarTargetCard } from './RadarTargetCard';

const FULL = '⟨✸◈3Σ 1Ψ7Ω Ξ7Π✶ 519※ ΦΠ✦8 ✦7◇Ψ ◇4Ψ4 А✸6⌬ ◇ЖΩ✧ ◆2ЖΨ ✸ΩΦ9 9Ω0◇ ББ◈0 ◈Ω✶Π ◇7ΦБ ✸◈✶✧ 95◈✦ ◆◆4⟩';
const TARGET_GLYPH = '⟨007⟁ 77◆9 ЖЖΦ⬢ 6Σ◇Π ✧✧◆Φ ⬢2⬡⬢ ✸7Λ⬢ 42ΦΦ 7⬡◆Λ Ω✶80 ◈ΠΞΩ ⬢1✦✸ ◆✶92 ✶3◈✧ ※Ж6Б ✸АΣЖ ΩА✧Ψ ⟁3Ξ⟩';

const observer: PolarObserver = {
  entityId: '34062', currentGlyph: FULL, inTransit: false, isDrifting: false, courseMode: 'idle',
  speed: 0, maxSpeed: 7, speedUnit: 'ед./ч', remainingDistance: '0',
  antenna: { mode: 'receive', online: true, offlineUntilTurn: 0, listening: true, exposed: false },
};

const target: RadarTarget = {
  kind: 'contact', entityId: '33720', glyph: FULL, bearingDeg: 90, distance: 1200, label: 'Ship', source: 'own',
};

const ownDetails: RadarContactDetails = {
  entityId: '33720', glyph: FULL, kind: 'Ship', name: 'SHP-26XR', source: 'own',
  bearingDeg: 90, distance: 1200, totalMass: '5000000', blueprintCode: 'bp_lab_n_193784f4',
  extractable: false, tiers: [1, 2], properties: ['prop_x'],
  composition: [{ substanceId: '101', name: 'T1_Protium', tier: 1, amount: '600', sharePermille: 1000 }],
  navigation: {
    inTransit: true, courseMode: 'target', targetGlyph: TARGET_GLYPH, headingDeg: 90,
    speed: 7, maxSpeed: 7, speedUnit: 'ед./ч', remainingDistance: '4200',
    estimatedArrivalUtc: new Date(Date.now() + 3600_000).toISOString(), isDrifting: false,
  },
  fuel: {
    protium: '21400', tankCapacity: '50000', cargoProtium: '100', slag: '50',
    burnPerHour: '410', harvestPerHour: '0', inTransit: true,
  },
  cargo: {
    used: '600', capacity: '500', overCapacity: true,
    items: [{ ledgerId: '101', name: 'T1_Protium', tier: 1, amount: '600' }],
  },
};

let root: ReturnType<typeof createRoot> | null = null;
let container: HTMLDivElement | null = null;
const prev = useAppStore.getState();

beforeEach(() => {
  (globalThis as unknown as { IS_REACT_ACT_ENVIRONMENT: boolean }).IS_REACT_ACT_ENVIRONMENT = true;
  container = document.createElement('div');
  document.body.appendChild(container);
  root = createRoot(container);
  radarContactMock.mockReset();
  useAppStore.setState({ timeOffsetMs: 0, substancesById: {} });
});

afterEach(async () => {
  if (root) await act(async () => root!.unmount());
  root = null;
  container?.remove();
  container = null;
  document.querySelectorAll('.glyph-menu').forEach((node) => node.remove());
  useAppStore.setState(prev);
});

async function renderCard(details: RadarContactDetails, cardTarget: RadarTarget = target) {
  radarContactMock.mockResolvedValue(details);
  await act(async () => {
    root!.render(
      <RadarTargetCard
        target={cardTarget} observer={observer} fuel={null}
        onCourse={() => undefined} onClose={() => undefined}
      />,
    );
  });
  await act(async () => { await Promise.resolve(); });
}

describe('RadarTargetCard', () => {
  it('shows name beside icon, short glyph below, and flight status/speed for own ship', async () => {
    await renderCard(ownDetails);
    expect(container!.querySelector('.target-name')?.textContent).toBe('SHP-26XR');
    expect(container!.querySelector('.target-entity-icon')).not.toBeNull();
    const glyphTag = container!.querySelector('.target-glyph-line .glyph-tag');
    expect(glyphTag?.textContent).toBe(shortGlyph(FULL));
    const flight = container!.querySelector('.target-flight-block');
    expect(flight).not.toBeNull();
    expect(flight!.textContent).toContain('В ПУТИ');
    expect(flight!.textContent).toContain('7 / 7 ед./ч');
    expect(flight!.textContent).toContain(shortGlyph(TARGET_GLYPH));
    expect(flight!.textContent).toContain('90°');
    expect(container!.querySelector('.btn.primary.full')?.textContent).toContain('ПРОЛОЖИТЬ КУРС');
    expect(container!.querySelector('.target-primary')).not.toBeNull();
  });

  it('keeps ТОПЛИВО, ТРЮМ and СОСТАВ collapsed by default and opens by click', async () => {
    await renderCard(ownDetails);
    const heads = Array.from(container!.querySelectorAll<HTMLButtonElement>('.target-spoiler-head'));
    expect(heads.map((h) => h.textContent)).toEqual([
      expect.stringContaining('ТОПЛИВО'),
      expect.stringContaining('ТРЮМ'),
      expect.stringContaining('СОСТАВ'),
    ]);
    expect(container!.querySelectorAll('.target-spoiler-body')).toHaveLength(0);
    expect(heads[0].textContent).toContain('21.4K / 50K');
    expect(heads[1].textContent).toContain('600 / 500');
    expect(container!.textContent).not.toContain('разведан');
    expect(heads[2].textContent).toContain('СОСТАВ');

    await act(async () => { heads[0].click(); });
    expect(container!.querySelectorAll('.target-spoiler-body')).toHaveLength(1);
    expect(container!.querySelector('.target-spoiler-body')!.textContent).toContain('Protium');

    await act(async () => { heads[1].click(); });
    expect(container!.querySelectorAll('.target-spoiler-body')).toHaveLength(2);
    expect(container!.querySelectorAll('.target-spoiler-body')[1].textContent).toContain('600');

    await act(async () => { heads[2].click(); });
    expect(container!.querySelectorAll('.target-spoiler-body')).toHaveLength(3);
    expect(container!.querySelectorAll('.target-spoiler-body')[2].textContent).toContain('100.0%');
  });

  it('shows self target without course action or 0 distance and with plain СОСТАВ header', async () => {
    const onCourse = vi.fn();
    radarContactMock.mockResolvedValue(ownDetails);
    await act(async () => {
      root!.render(
        <RadarTargetCard
          target={target} observer={{ ...observer, entityId: '33720' }} fuel={null}
          onCourse={onCourse} onClose={() => undefined}
        />,
      );
    });
    await act(async () => { await Promise.resolve(); });

    expect(container!.textContent).toContain('Активный объект');
    expect(container!.textContent).not.toContain('0 ед.');
    expect(container!.textContent).not.toContain('разведан');
    expect(container!.querySelector('.target-primary')).toBeNull();
    expect(container!.querySelector('.btn.primary.full')).toBeNull();
    const heads = Array.from(container!.querySelectorAll<HTMLButtonElement>('.target-spoiler-head'));
    expect(heads[heads.length - 1].textContent?.trim()).toBe('▸ СОСТАВ');

    const glyphTag = container!.querySelector<HTMLElement>('.target-glyph-line .glyph-tag')!;
    await act(async () => { glyphTag.click(); });
    const menu = document.body.querySelector('.glyph-menu');
    expect(menu).not.toBeNull();
    const labels = Array.from(menu!.querySelectorAll('button')).map((button) => button.textContent);
    expect(labels).not.toContain('ПРОЛОЖИТЬ КУРС');
    expect(onCourse).not.toHaveBeenCalled();
  });

  it('treats own-source target as self while observer is not loaded yet', async () => {
    const onCourse = vi.fn();
    radarContactMock.mockResolvedValue(ownDetails);
    await act(async () => {
      root!.render(
        <RadarTargetCard
          target={target} observer={null} fuel={null}
          onCourse={onCourse} onClose={() => undefined}
        />,
      );
    });
    await act(async () => { await Promise.resolve(); });

    expect(container!.textContent).toContain('Активный объект');
    expect(container!.textContent).not.toContain('0 ед.');
    expect(container!.querySelector('.btn.primary.full')).toBeNull();
    expect(container!.querySelector('.target-primary')).toBeNull();
    const glyphTag = container!.querySelector<HTMLElement>('.target-glyph-line .glyph-tag')!;
    await act(async () => { glyphTag.click(); });
    const menu = document.body.querySelector('.glyph-menu');
    expect(menu).not.toBeNull();
    const labels = Array.from(menu!.querySelectorAll('button')).map((button) => button.textContent);
    expect(labels).not.toContain('ПРОЛОЖИТЬ КУРС');
    expect(onCourse).not.toHaveBeenCalled();
  });

  it('shows unscanned star composition until a system scan reveals it', async () => {
    await renderCard({
      entityId: '41', glyph: FULL, kind: 'Star', name: 'Звезда-41', source: 'charted',
      bearingDeg: 0, distance: 50000, totalMass: null, compositionSource: 'unscanned',
      extractable: false, tiers: [], composition: [], properties: [],
      navigation: null, fuel: null, cargo: null,
    });
    const meta = container!.querySelector('.target-meta')?.textContent ?? '';
    expect(meta).toContain('Масса');
    expect(meta).toContain('не разведан');
    const heads = Array.from(container!.querySelectorAll<HTMLButtonElement>('.target-spoiler-head'));
    const compositionHead = heads[heads.length - 1];
    expect(compositionHead.textContent).toContain('СОСТАВ');
    expect(compositionHead.textContent).toContain('Звезда · не разведан');
    await act(async () => { compositionHead.click(); });
    const body = container!.querySelector('.target-spoiler-body.target-composition')?.textContent ?? '';
    expect(body).toContain('Звезда · состав не разведан (unscanned)');
    expect(body).toContain('Нужен системный скан');
  });

  it('does not show flight block for a charted planet', async () => {
    await renderCard({
      entityId: '40', glyph: FULL, kind: 'RockyPlanet', name: 'Планета-40', source: 'charted',
      bearingDeg: 0, distance: 5000, totalMass: '1000', extractable: true, tiers: [1],
      composition: [{ substanceId: '101', name: 'T1_Protium', tier: 1, amount: '1000', sharePermille: 1000 }],
      properties: [], navigation: null, fuel: null, cargo: null,
    });
    expect(container!.querySelector('.target-flight-block')).toBeNull();
    expect(container!.querySelector('.target-name')?.textContent).toBe('Планета-40');
  });
});

describe('RadarTargetCard ShipModule mounting', () => {
  const moduleTarget: RadarTarget = {
    ...target, entityId: '34099', label: 'Межзвездный сканер',
  };
  const moduleDetails: RadarContactDetails = {
    entityId: '34099', glyph: FULL, kind: 'ShipModule', name: 'Межзвездный сканер', source: 'own',
    bearingDeg: 0, distance: 0, totalMass: '100', blueprintCode: 'bp_lab_n_16e638bb',
    extractable: false, tiers: [2],
    composition: [{ substanceId: '212', name: 'T2_Radiowave', tier: 2, amount: '10', sharePermille: 1000 }],
    properties: ['p_scan'],
    navigation: {
      inTransit: false, courseMode: 'idle', speed: 0, maxSpeed: 0, speedUnit: 'ед./ч',
      remainingDistance: '0', isDrifting: false,
    },
    fuel: null, cargo: null,
    mountedOnEntityId: '33720', mountedOnName: 'SHP-26XR', mountedModules: null,
  };
  const shipObject = {
    id: '33720', name: 'SHP-26XR', displayName: 'SHP-26XR', templateName: 'Ship', blueprintId: null,
    glyph: FULL, isShip: true, hasAi: false, hasMining: false, hasCargo: true, hasSpeed: true,
    mechanics: ['cargo'],
  };
  const moduleObject = {
    id: '34099', name: 'Межзвездный сканер', displayName: 'Межзвездный сканер', templateName: 'ShipModule',
    blueprintId: 'bp_lab_n_16e638bb', glyph: FULL, isShip: false, hasAi: false, hasMining: false,
    hasCargo: false, hasSpeed: false, mechanics: ['scan'],
  };

  it('renders clean module card with onboard status and unmount action, no fuel/cargo spoilers', async () => {
    const before = useAppStore.getState();
    const unmount = vi.fn().mockResolvedValue(true);
    useAppStore.setState({
      objects: [shipObject, { ...moduleObject, parentEntityId: '33720', parentName: 'SHP-26XR' }] as never,
      unmountModule: unmount,
    });
    radarContactMock.mockResolvedValue(moduleDetails);
    await act(async () => {
      root!.render(
        <RadarTargetCard
          target={moduleTarget} observer={observer} fuel={null}
          onCourse={() => undefined} onClose={() => undefined}
        />,
      );
    });
    await act(async () => { await Promise.resolve(); });
    const block = container!.querySelector('.target-module-block')!;
    expect(block.textContent).toContain('НА БОРТУ · SHP-26XR');
    expect(block.textContent).toContain('СНЯТЬ С КОРАБЛЯ');
    expect(container!.querySelectorAll('.target-spoiler')).toHaveLength(1);
    expect(container!.querySelector('.target-spoiler-head')?.textContent).toContain('СОСТАВ');
    expect(container!.querySelector('.btn.primary.full')).toBeNull();
    const button = Array.from(block.querySelectorAll<HTMLButtonElement>('button'))
      .find((item) => item.textContent?.includes('СНЯТЬ С КОРАБЛЯ'))!;
    await act(async () => { button.click(); });
    expect(unmount).toHaveBeenCalledWith('34099');
    await act(async () => { useAppStore.setState(before); });
  });

  it('mounts a loose own module onto flagship from its card', async () => {
    const before = useAppStore.getState();
    const mount = vi.fn().mockResolvedValue(true);
    useAppStore.setState({
      objects: [shipObject, moduleObject] as never,
      mountModule: mount,
    });
    radarContactMock.mockResolvedValue({ ...moduleDetails, mountedOnEntityId: null, mountedOnName: null });
    await act(async () => {
      root!.render(
        <RadarTargetCard
          target={moduleTarget} observer={observer} fuel={null}
          onCourse={() => undefined} onClose={() => undefined}
        />,
      );
    });
    await act(async () => { await Promise.resolve(); });
    const block = container!.querySelector('.target-module-block')!;
    expect(block.textContent).toContain('НЕ СМОНТИРОВАН');
    const button = Array.from(block.querySelectorAll<HTMLButtonElement>('button'))
      .find((item) => item.textContent?.includes('УСТАНОВИТЬ НА SHP-26XR'))!;
    expect(button).toBeTruthy();
    await act(async () => { button.click(); });
    expect(mount).toHaveBeenCalledWith('33720', '34099');
    await act(async () => { useAppStore.setState(before); });
  });

  it('lists mounted modules on own ship card and unmounts them', async () => {
    const before = useAppStore.getState();
    const unmount = vi.fn().mockResolvedValue(true);
    useAppStore.setState({
      objects: [
        {
          ...shipObject,
          mountedModules: [{
            id: '34099', name: 'Межзвездный сканер', blueprintId: 'bp_lab_n_16e638bb', mass: '100', mechanics: ['scan'],
          }],
        },
        { ...moduleObject, parentEntityId: '33720', parentName: 'SHP-26XR' },
      ] as never,
      unmountModule: unmount,
    });
    await renderCard({
      ...ownDetails,
      mountedModules: [{
        id: '34099', name: 'Межзвездный сканер', blueprintId: 'bp_lab_n_16e638bb', mass: '100', mechanics: ['scan'],
      }],
    });
    const block = container!.querySelector('.target-mounted-block')!;
    expect(block.textContent).toContain('МОДУЛИ НА БОРТУ (1 / 6)');
    expect(block.textContent).toContain('Межзвездный сканер');
    const button = Array.from(block.querySelectorAll<HTMLButtonElement>('button'))
      .find((item) => item.textContent === 'СНЯТЬ')!;
    await act(async () => { button.click(); });
    expect(unmount).toHaveBeenCalledWith('34099');
    await act(async () => { useAppStore.setState(before); });
  });
});

describe('RadarTargetCard public container', () => {
  const containerTarget: RadarTarget = {
    kind: 'contact', entityId: '33600', glyph: FULL, bearingDeg: 45, distance: 1000,
    label: 'ShipModule', source: 'charted',
  };
  const publicContainerDetails: RadarContactDetails = {
    entityId: '33600', glyph: FULL, kind: 'ShipModule', name: 'Контейнер', source: 'charted',
    bearingDeg: 45, distance: 1000, totalMass: '316', blueprintCode: 'bp_lab_n_651cac66',
    extractable: false, tiers: [], properties: ['prop_cargo'],
    composition: [{ substanceId: '315', name: 'T3_Chondrite', tier: 3, amount: '1', sharePermille: 1000 }],
    navigation: null, fuel: null,
    cargo: {
      used: '49990', capacity: '50000', overCapacity: false,
      items: [{ ledgerId: '216', name: 'T2_Slag', tier: 2, amount: '49990' }],
    },
    container: { isPublic: true, canInteract: true, interactRadius: 5000 },
  };

  it('shows public container block, takes and puts cargo, and marks hull composition', async () => {
    const before = useAppStore.getState();
    const transfer = vi.fn().mockResolvedValue(true);
    useAppStore.setState({
      cargo: {
        capacity: '50000', capacitySource: 'property', used: '1000', overCapacity: false,
        lines: [{ ledgerId: 315, name: 'T3_Chondrite', amount: '1000' }],
      },
      transferContainer: transfer,
      pending: [],
    });
    await renderCard(publicContainerDetails, containerTarget);

    const block = container!.querySelector('.target-container-block')!;
    expect(block.textContent).toContain('ПУБЛИЧНЫЙ КОНТЕЙНЕР');
    expect(block.textContent).toContain('В ЗОНЕ · 5000');
    expect(block.textContent).toContain('49.9K / 50K');
    expect(block.textContent).toContain('T2_Slag');
    const take = Array.from(block.querySelectorAll<HTMLButtonElement>('button'))
      .find((button) => button.textContent === 'ЗАБРАТЬ')!;
    expect(take).toBeTruthy();
    expect(container!.querySelector('.target-module-block')).toBeNull();
    expect(container!.querySelectorAll('.target-spoiler')).toHaveLength(1);
    const compositionHead = container!.querySelector<HTMLButtonElement>('.target-spoiler-head')!;
    expect(compositionHead.textContent).toContain('СОСТАВ ОБОЛОЧКИ');
    expect(compositionHead.textContent).toContain('оболочка · не груз контейнера');
    expect(container!.textContent).not.toContain('ТРЮМ');

    await act(async () => { take.click(); });
    await act(async () => { await Promise.resolve(); });
    expect(transfer).toHaveBeenCalledWith('33600', 'take', '216', '49990');

    await act(async () => {
      const put = Array.from(block.querySelectorAll<HTMLButtonElement>('button'))
        .find((button) => button.textContent === 'ПОЛОЖИТЬ')!;
      put.click();
    });
    await act(async () => { await Promise.resolve(); });
    expect(transfer).toHaveBeenCalledWith('33600', 'put', '315', '1000');

    await act(async () => { compositionHead.click(); });
    expect(container!.querySelector('.target-composition')?.textContent).toContain('T3_Chondrite');
    await act(async () => { useAppStore.setState(before); });
  });

  it('hides cargo and disables transfer when public container is outside radius', async () => {
    const before = useAppStore.getState();
    useAppStore.setState({ cargo: null, pending: [] });
    await renderCard({
      ...publicContainerDetails,
      cargo: null,
      container: { isPublic: true, canInteract: false, interactRadius: 5000 },
    }, containerTarget);
    const block = container!.querySelector('.target-container-block')!;
    expect(block.textContent).toContain('ВНЕ ЗОНЫ · 5000');
    expect(block.textContent).toContain('радиуса 5000');
    expect(block.querySelectorAll('button')).toHaveLength(0);
    expect(block.textContent).not.toContain('T2_Slag');
    await act(async () => { useAppStore.setState(before); });
  });
  it('shows orbit summary, companion target and passes target entityId on course click', async () => {
    const orbitDetails: RadarContactDetails = {
      entityId: '40001', glyph: FULL, kind: 'RockyPlanet', name: 'Планета-101', source: 'charted',
      bearingDeg: 0, distance: 1000, totalMass: '100', extractable: false, tiers: [], composition: [], properties: [],
      orbit: { starEntityId: '100', radius: 100, periodHours: 720, phasePermille: 0, epochTurn: 0 },
    };
    const onCourse = vi.fn();
    const followObserver: PolarObserver = {
      ...observer,
      targetEntityId: '40001',
      targetName: 'Планета-101',
    };
    radarContactMock.mockResolvedValue(orbitDetails);
    await act(async () => {
      root!.render(
        <RadarTargetCard
          target={{
            kind: 'contact', entityId: '40001', glyph: FULL, bearingDeg: 0, distance: 1000,
            label: 'RockyPlanet', source: 'charted', name: 'Планета-101', orbit: orbitDetails.orbit,
          }}
          observer={followObserver}
          fuel={null}
          onCourse={onCourse}
          onClose={() => undefined}
        />,
      );
    });
    await act(async () => { await Promise.resolve(); });
    expect(container!.textContent).toContain('Орбита: R 100 ед. · период 30д');
    expect(container!.textContent).toContain('Сопровождение цели: Планета-101');
    const button = container!.querySelector<HTMLButtonElement>('.btn.primary.full')!;
    await act(async () => { button.click(); });
    expect(onCourse).toHaveBeenCalledWith(FULL, '40001');
  });
});
describe('RadarTargetCard planet status and landing controls', () => {
  it('shows orbit status and ПОСАДКА НА <name>, calling land for observer ship', async () => {
    const before = useAppStore.getState();
    const land = vi.fn().mockResolvedValue(null);
    const takeoff = vi.fn().mockResolvedValue(null);
    radarContactMock.mockResolvedValue(ownDetails);
    useAppStore.setState({ land, takeoff, pending: [] });
    const orbitObserver: PolarObserver = {
      ...observer,
      entityId: '33720',
      planetStatus: 'orbit', planetId: '20', planetName: 'Луна-7',
    };
    await act(async () => {
      root!.render(
        <RadarTargetCard
          target={target} observer={orbitObserver} fuel={null}
          onCourse={() => undefined} onClose={() => undefined}
        />,
      );
    });
    await act(async () => { await Promise.resolve(); });
    const block = container!.querySelector('.target-planet-block');
    expect(block).not.toBeNull();
    expect(block!.textContent).toContain('НА ОРБИТЕ · Луна-7');
    const button = Array.from(block!.querySelectorAll<HTMLButtonElement>('button'))
      .find((item) => item.textContent === 'ПОСАДКА НА Луна-7')!;
    expect(button).toBeTruthy();
    await act(async () => { button.click(); });
    expect(land).toHaveBeenCalledWith('33720');
    await act(async () => { useAppStore.setState(before); });
  });

  it('shows landed status and ВЗЛЁТ НА ОРБИТУ, calling takeoff', async () => {
    const before = useAppStore.getState();
    const land = vi.fn().mockResolvedValue(null);
    const takeoff = vi.fn().mockResolvedValue(null);
    radarContactMock.mockResolvedValue(ownDetails);
    useAppStore.setState({ land, takeoff, pending: [] });
    const landedObserver: PolarObserver = {
      ...observer,
      entityId: '33720',
      planetStatus: 'landed', planetId: '20', planetName: 'Луна-7',
    };
    await act(async () => {
      root!.render(
        <RadarTargetCard
          target={target} observer={landedObserver} fuel={null}
          onCourse={() => undefined} onClose={() => undefined}
        />,
      );
    });
    await act(async () => { await Promise.resolve(); });
    const block = container!.querySelector('.target-planet-block');
    expect(block).not.toBeNull();
    expect(block!.textContent).toContain('НА ПЛАНЕТЕ · Луна-7');
    const button = Array.from(block!.querySelectorAll<HTMLButtonElement>('button'))
      .find((item) => item.textContent === 'ВЗЛЁТ НА ОРБИТУ')!;
    expect(button).toBeTruthy();
    await act(async () => { button.click(); });
    expect(takeoff).toHaveBeenCalledWith('33720');
    await act(async () => { useAppStore.setState(before); });
  });
});
