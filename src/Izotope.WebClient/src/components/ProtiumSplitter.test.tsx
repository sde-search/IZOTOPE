import { act } from 'react';
import { createRoot } from 'react-dom/client';
import { afterEach, beforeEach, describe, expect, it, vi } from 'vitest';
import type { CargoState, EntityDetails, FuelState } from '../api/types';
import { useAppStore } from '../store';
import { ProtiumSplitter } from './ProtiumSplitter';

const baseFuel: FuelState = {
  protium: '15628',
  tankCapacity: '50000',
  cargoProtium: '0',
  balanceProtium: '15628',
  installedCell101: '40650',
  freeTankReserve: '0',
  slag: '0',
  inTransit: true,
  antennaMode: 'receive',
  burnPerHour: '0',
  harvestPerHour: '0',
  burnSubstance: 101,
  wasteSubstance: 216,
  harvestSubstance: 302,
  harvestRadius: 0,
  massMode: 'total',
  mass: '0',
  totalMass: '0',
  cargoMass: '0',
  modifiers: 0,
};

const baseCargo: CargoState = {
  capacity: '50000',
  capacitySource: 'property',
  used: '30422',
  overCapacity: false,
  lines: [],
};

let root: ReturnType<typeof createRoot> | null = null;
let container: HTMLDivElement | null = null;
const prev = useAppStore.getState();

beforeEach(() => {
  (globalThis as unknown as { IS_REACT_ACT_ENVIRONMENT: boolean }).IS_REACT_ACT_ENVIRONMENT = true;
  container = document.createElement('div');
  document.body.appendChild(container);
  root = createRoot(container);
  useAppStore.setState({
    substancesById: {},
    fuel: baseFuel,
    cargo: baseCargo,
    entityDetails: null,
    selectedEntityId: '33720',
    pending: [],
    pumpTank: vi.fn(async () => undefined),
  });
});

afterEach(async () => {
  if (root) await act(async () => root!.unmount());
  root = null;
  container?.remove();
  container = null;
  useAppStore.setState(prev);
});

async function renderSplitter() {
  await act(async () => {
    root!.render(<ProtiumSplitter />);
  });
  await act(async () => { await Promise.resolve(); });
}

async function clickDirection(label: string) {
  const button = Array.from(container!.querySelectorAll<HTMLButtonElement>('.pump-direction .chip'))
    .find((item) => item.textContent === label);
  expect(button).toBeTruthy();
  await act(async () => { button!.click(); });
}

function submitButton(): HTMLButtonElement {
  return container!.querySelector<HTMLButtonElement>('.pump-actions .btn')!;
}

describe('ProtiumSplitter', () => {
  it('explains no excess above blueprint fuel reserve for to_cargo and renders compact summary', async () => {
    await renderSplitter();
    expect(container!.querySelector('.pump-summary')?.textContent)
      .toBe('Бак: 15.6K / 50K · В трюме: 0');
    expect(container!.querySelector('.pump-summary')?.getAttribute('title')).toContain('40 650');

    await clickDirection('БАК → ТРЮМ');
    const reason = container!.querySelector('.pump-reason');
    expect(reason).not.toBeNull();
    expect(reason!.textContent).toContain('Запас топлива, заложенный в чертеже корабля (ячейка 101)');
    expect(reason!.textContent).toContain('Сейчас излишка нет');
    expect(reason!.textContent).toContain('15.6K');
    expect(reason!.textContent).toContain('40.6K');
    expect(reason!.textContent).not.toContain('зарезервирован установленной ячейкой');
    expect(reason!.getAttribute('title')).toContain('40 650');
    expect(container!.querySelector('.pump-amount-row')?.textContent).toContain('Доступно: 0');
    expect(submitButton().disabled).toBe(true);
    expect(submitButton().getAttribute('title')).toContain('чертеже корабля (ячейка 101)');
    expect(container!.textContent).not.toContain('T1_Protium');
  });

  it('explains missing Protium in cargo for to_tank with SubstanceName', async () => {
    await renderSplitter();
    const reason = container!.querySelector('.pump-reason');
    expect(reason).not.toBeNull();
    expect(reason!.textContent).toContain('В трюме нет');
    expect(reason!.querySelector('.substance-name')?.textContent).toContain('Protium');
    expect(container!.querySelector('.pump-amount-row')?.textContent).toContain('Доступно: 0');
    expect(submitButton().disabled).toBe(true);
    expect(container!.textContent).not.toContain('T1_Protium');
  });

  it('renders loaded substance name via SubstanceName in header and reason', async () => {
    useAppStore.setState({
      substancesById: {
        '101': {
          ledgerId: '101',
          name: 'MyFuel',
          tier: 'tier1',
          created: '0',
          free: '0',
          vault: '0',
          entropy: '0',
          balanced: true,
        },
      },
    });
    await renderSplitter();
    const header = container!.querySelector('.splitter-panel .panel-head');
    expect(header?.textContent).toContain('MyFuel');
    expect(header?.textContent).not.toContain('T1_Protium');
    const reason = container!.querySelector('.pump-reason');
    expect(reason?.textContent).toBe('В трюме нет MyFuel');
    expect(reason?.textContent).not.toContain('T1_Protium');
  });

  it('prefers empty tank reason over reserved by installed cell when fill is zero', async () => {
    useAppStore.setState({
      fuel: { ...baseFuel, protium: '0', cargoProtium: '15628', balanceProtium: '15628', installedCell101: '40650', freeTankReserve: '0' },
    });
    await renderSplitter();
    await clickDirection('БАК → ТРЮМ');
    const reason = container!.querySelector('.pump-reason');
    expect(reason?.textContent).toContain('Бак пуст (0 / 50K)');
    expect(reason?.textContent).not.toContain('зарезервирован установленной ячейкой');
    expect(submitButton().disabled).toBe(true);
  });

  it('shows full tank reason for to_tank when fill equals capacity and cargo has Protium', async () => {
    useAppStore.setState({
      fuel: { ...baseFuel, protium: '50000', cargoProtium: '100', balanceProtium: '50100', installedCell101: '0', freeTankReserve: '50000' },
    });
    await renderSplitter();
    const reason = container!.querySelector('.pump-reason');
    expect(reason?.textContent).toContain('Бак заполнен (50K / 50K)');
    expect(container!.querySelector('.pump-summary')?.textContent)
      .toBe('Бак: 50K / 50K · В трюме: 100');
    expect(container!.querySelector('.pump-amount-row')?.textContent).toContain('Доступно: 0');
    expect(submitButton().disabled).toBe(true);
  });

  it('clamps negative and malformed UInt128 strings to zero', async () => {
    useAppStore.setState({
      fuel: {
        ...baseFuel,
        protium: '-10',
        cargoProtium: '-5',
        balanceProtium: '-15',
        installedCell101: '-1',
        freeTankReserve: '-2',
      },
      cargo: { ...baseCargo, capacity: '50000', used: '-3' },
    });
    await renderSplitter();
    expect(container!.querySelector('.pump-summary')?.textContent)
      .toBe('Бак: 0 / 50K · В трюме: 0');
    expect(container!.querySelector('.pump-amount-row')?.textContent).toContain('Доступно: 0');
    expect(container!.querySelector('.pump-amount-row')?.textContent).not.toContain('-5');
    expect(container!.textContent).not.toContain('-5');
    expect(submitButton().disabled).toBe(true);
    expect(container!.querySelector('.pump-reason')?.textContent).toContain('В трюме нет');

    await clickDirection('БАК → ТРЮМ');
    expect(container!.querySelector('.pump-summary')?.textContent)
      .toBe('Бак: 0 / 50K · В трюме: 0');
    expect(container!.querySelector('.pump-reason')?.textContent)
      .toContain('Бак пуст (0 / 50K)');
    expect(submitButton().disabled).toBe(true);
    expect(container!.textContent).not.toContain('-10');
  });

  it('shows empty tank reason for to_cargo', async () => {
    useAppStore.setState({
      fuel: { ...baseFuel, protium: '0', cargoProtium: '15628', balanceProtium: '15628', installedCell101: '0', freeTankReserve: '0' },
    });
    await renderSplitter();
    await clickDirection('БАК → ТРЮМ');
    const reason = container!.querySelector('.pump-reason');
    expect(reason?.textContent).toContain('Бак пуст (0 / 50K)');
    expect(container!.querySelector('.pump-summary')?.textContent)
      .toBe('Бак: 0 / 50K · В трюме: 15.6K');
    expect(submitButton().disabled).toBe(true);
  });

  it('shows full cargo reason for to_cargo when tank has free reserve above installed cell', async () => {
    useAppStore.setState({
      fuel: { ...baseFuel, protium: '30000', cargoProtium: '0', balanceProtium: '30000', installedCell101: '10000', freeTankReserve: '20000' },
      cargo: { ...baseCargo, capacity: '50000', used: '50000' },
    });
    await renderSplitter();
    await clickDirection('БАК → ТРЮМ');
    const reason = container!.querySelector('.pump-reason');
    expect(reason?.textContent).toContain('Трюм переполнен');
    expect(reason?.textContent).toContain('50K / 50K');
    expect(container!.querySelector('.pump-amount-row')?.textContent).toContain('Доступно: 0');
    expect(submitButton().disabled).toBe(true);
  });

  it('enables to_cargo pump for free reserve and submits amount to store', async () => {
    useAppStore.setState({
      fuel: { ...baseFuel, protium: '30000', cargoProtium: '0', balanceProtium: '30000', installedCell101: '10000', freeTankReserve: '20000' },
      cargo: { ...baseCargo, capacity: '50000', used: '0' },
    });
    const pumpTank = vi.fn(async () => undefined);
    useAppStore.setState({ pumpTank });
    await renderSplitter();
    await clickDirection('БАК → ТРЮМ');
    expect(container!.querySelector('.pump-reason')).toBeNull();
    expect(container!.querySelector('.pump-amount-row')?.textContent).toContain('Доступно: 20K');
    expect(submitButton().disabled).toBe(false);
    await act(async () => { submitButton().click(); });
    expect(pumpTank).toHaveBeenCalledWith('33720', 'to_cargo', '20000');
  });

  it('uses entityDetails composition as installed cell fallback when fuel has no installedCell101', async () => {
    const legacyFuel: FuelState = {
      protium: '15628',
      tankCapacity: '50000',
      cargoProtium: '0',
      slag: '0',
      inTransit: true,
      antennaMode: 'receive',
      burnPerHour: '0',
      harvestPerHour: '0',
      burnSubstance: 101,
      wasteSubstance: 216,
      harvestSubstance: 302,
      harvestRadius: 0,
      massMode: 'total',
      mass: '0',
      totalMass: '0',
      cargoMass: '0',
      modifiers: 0,
    };
    const details: EntityDetails = {
      id: '33720',
      name: 'SHP-26XR',
      templateName: 'Ship',
      glyph: 'g',
      totalMass: '5000000',
      composition: [{ ledgerId: '101', name: 'T1_Protium', amount: '40650' }],
      properties: [],
    };
    useAppStore.setState({ fuel: legacyFuel, entityDetails: details });
    await renderSplitter();
    await clickDirection('БАК → ТРЮМ');
    expect(container!.querySelector('.pump-reason')?.textContent)
      .toContain('чертеже корабля (ячейка 101)');
    expect(submitButton().disabled).toBe(true);
  });
});
