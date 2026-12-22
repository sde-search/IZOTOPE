import { act } from 'react';
import { createRoot } from 'react-dom/client';
import { afterEach, beforeEach, describe, expect, it, vi } from 'vitest';
import type { CargoState, FuelState } from '../api/types';
import { useAppStore } from '../store';
import { CargoPanel } from './CargoPanel';

let root: ReturnType<typeof createRoot> | null = null;
let container: HTMLDivElement | null = null;
const prev = useAppStore.getState();

function cargoState(amount: string): CargoState {
  return {
    capacity: '1000',
    capacitySource: 'property',
    used: amount,
    overCapacity: false,
    lines: [{ ledgerId: 107, name: 'T1_Plasma', amount }],
  };
}

beforeEach(() => {
  (globalThis as unknown as { IS_REACT_ACT_ENVIRONMENT: boolean }).IS_REACT_ACT_ENVIRONMENT = true;
  container = document.createElement('div');
  document.body.appendChild(container);
  root = createRoot(container);
  useAppStore.setState({
    substancesById: {},
    cargo: cargoState('10'),
  });
});

afterEach(async () => {
  if (root) await act(async () => root!.unmount());
  root = null;
  container?.remove();
  container = null;
  useAppStore.setState(prev);
});

describe('CargoPanel delta flash', () => {
  it('renders +1 inline inside amount group next to quantity and updates on minus', async () => {
    await act(async () => {
      root!.render(<CargoPanel />);
    });
    await act(async () => { await Promise.resolve(); });
    expect(container!.querySelector('.delta-flash')).toBeNull();
    expect(container!.querySelector('.cargo-amount')?.textContent).toBe('10');

    await act(async () => {
      useAppStore.setState({ cargo: cargoState('11') });
    });
    const line = container!.querySelector<HTMLElement>('.cargo-line')!;
    const group = line.querySelector<HTMLElement>('.cargo-amount-group')!;
    const flash = group.querySelector<HTMLElement>('.delta-flash');
    if (!flash) throw new Error('delta-flash not rendered inside cargo-amount-group');
    expect(flash.textContent).toBe('+1');
    expect(flash.classList.contains('plus')).toBe(true);
    expect(group.querySelector('.cargo-amount')?.textContent).toBe('11');
    expect(group.children[0]).toBe(flash);
    expect(group.children[1].classList.contains('cargo-amount')).toBe(true);
    // Бейдж встроен в flex-группу количества; отсутствие absolute-позиционирования проверяется в styles.test.ts.
    expect(line.querySelectorAll('.delta-flash')).toHaveLength(1);

    await act(async () => {
      useAppStore.setState({ cargo: cargoState('9') });
    });
    const minus = container!.querySelector<HTMLElement>('.delta-flash');
    if (!minus) throw new Error('minus delta-flash not rendered');
    expect(minus.textContent).toBe('-2');
    expect(minus.classList.contains('minus')).toBe(true);
    expect(minus.parentElement?.classList.contains('cargo-amount-group')).toBe(true);
  });
});

describe('CargoPanel jettison into public container', () => {
  it('shows container/substance selectors, presets, inline confirmation and calls jettisonContainer', async () => {
    const jettison = vi.fn().mockResolvedValue(true);
    useAppStore.setState({
      substancesById: {},
      cargo: {
        capacity: '50000',
        capacitySource: 'property',
        used: '61309',
        overCapacity: true,
        lines: [
          { ledgerId: 216, name: 'T2_Slag', amount: '49990' },
          { ledgerId: 315, name: 'T3_Chondrite', amount: '11319' },
        ],
      },
      objects: [{
        id: '30', name: 'Контейнер', displayName: 'Контейнер', templateName: 'ShipModule',
        blueprintId: null, glyph: 'g', isShip: false, hasAi: false, hasMining: false,
        hasCargo: true, hasSpeed: false, mechanics: ['cargo'],
      }],
      pending: [],
      selectedEntityId: '33720',
      jettisonContainer: jettison,
    });
    await act(async () => { root!.render(<CargoPanel />); });
    await act(async () => { await Promise.resolve(); });

    const section = container!.querySelector('.cargo-jettison')!;
    expect(section.textContent).toContain('СБРОС В КОНТЕЙНЕР');
    const containerSelect = section.querySelector<HTMLSelectElement>('.cargo-jettison-container')!;
    expect(Array.from(containerSelect.options).map((option) => option.textContent)).toContain('Контейнер');
    const substanceSelect = section.querySelector<HTMLSelectElement>('.cargo-jettison-substance')!;
    expect(Array.from(substanceSelect.options).length).toBe(2);
    const amountInput = section.querySelector<HTMLInputElement>('.cargo-jettison-amount')!;
    const preset = (label: string) => Array.from(
      section.querySelectorAll<HTMLButtonElement>('.cargo-jettison-presets button'),
    ).find((button) => button.textContent === label)!;

    await act(async () => { preset('Весь шлак').click(); });
    expect(substanceSelect.value).toBe('216');
    expect(amountInput.value).toBe('49990');

    await act(async () => { preset('Снять перегруз').click(); });
    expect(amountInput.value).toBe('11309');

    await act(async () => { preset('Макс').click(); });
    expect(amountInput.value).toBe('49990');

    await act(async () => {
      section.querySelector<HTMLButtonElement>('.cargo-jettison-submit')!.click();
    });
    expect(jettison).not.toHaveBeenCalled();
    const confirm = section.querySelector('.cargo-jettison-confirm')!;
    expect(confirm.textContent).toContain('Сбросить 49.9K T2_Slag');
    expect(confirm.textContent).toContain('«Контейнер»');
    expect(confirm.textContent).toContain('радиусе 5000');

    const buttons = Array.from(confirm.querySelectorAll<HTMLButtonElement>('button'));
    await act(async () => {
      buttons.find((button) => button.textContent === 'ОТМЕНА')!.click();
    });
    expect(section.querySelector('.cargo-jettison-confirm')).toBeNull();
    expect(jettison).not.toHaveBeenCalled();

    await act(async () => {
      section.querySelector<HTMLButtonElement>('.cargo-jettison-submit')!.click();
    });
    await act(async () => {
      const confirmAgain = section.querySelector('.cargo-jettison-confirm')!;
      const submit = Array.from(confirmAgain.querySelectorAll<HTMLButtonElement>('button'))
        .find((button) => button.textContent === 'ПОДТВЕРДИТЬ СБРОС')!;
      submit.click();
    });
    await act(async () => { await Promise.resolve(); });
    expect(jettison).toHaveBeenCalledWith('30', [{ ledgerId: '216', amount: '49990' }]);
  });

  it('validates amount and shows hints when container or cargo is missing', async () => {
    useAppStore.setState({
      substancesById: {},
      cargo: {
        capacity: '1000', capacitySource: 'property', used: '100', overCapacity: false,
        lines: [{ ledgerId: 216, name: 'T2_Slag', amount: '100' }],
      },
      objects: [{
        id: '30', name: 'Контейнер', displayName: 'Контейнер', templateName: 'ShipModule',
        blueprintId: null, glyph: 'g', isShip: false, hasAi: false, hasMining: false,
        hasCargo: true, hasSpeed: false, mechanics: ['cargo'],
      }],
      pending: [], selectedEntityId: '33720',
      jettisonContainer: vi.fn().mockResolvedValue(true),
    });
    await act(async () => { root!.render(<CargoPanel />); });
    await act(async () => { await Promise.resolve(); });
    const presetExcess = Array.from(
      container!.querySelectorAll<HTMLButtonElement>('.cargo-jettison-presets button'),
    ).find((button) => button.textContent === 'Снять перегруз')!;
    expect(presetExcess.disabled).toBe(true);

    const amountInput = container!.querySelector<HTMLInputElement>('.cargo-jettison-amount')!;
    await act(async () => {
      const setter = Object.getOwnPropertyDescriptor(HTMLInputElement.prototype, 'value')!.set!;
      setter.call(amountInput, '101');
      amountInput.dispatchEvent(new Event('input', { bubbles: true }));
    });
    await act(async () => {
      container!.querySelector<HTMLButtonElement>('.cargo-jettison-submit')!.click();
    });
    expect(container!.querySelector('.overlay-error')?.textContent).toContain('больше свободного остатка');

    await act(async () => {
      useAppStore.setState({ objects: [] });
    });
    expect(container!.textContent).toContain('Нет своих контейнеров');
  });
});

const fuelBase: FuelState = {
  protium: '1000',
  tankCapacity: '50000',
  cargoProtium: '0',
  balanceProtium: '1000',
  installedCell101: '0',
  freeTankReserve: '1000',
  slag: '0',
  inTransit: false,
  antennaMode: 'silence',
  burnPerHour: '0',
  harvestPerHour: '4200',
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

describe('CargoPanel tank refill indicator', () => {
  it('shows tank filling, hourly rate and full state', async () => {
    useAppStore.setState({ substancesById: {}, cargo: cargoState('10'), fuel: fuelBase });
    await act(async () => { root!.render(<CargoPanel />); });
    await act(async () => { await Promise.resolve(); });

    const block = container!.querySelector('.cargo-tank-status')!;
    expect(block).not.toBeNull();
    expect(block.getAttribute('data-filling')).toBe('true');
    expect(block.textContent).toContain('БАК');
    expect(block.textContent).toContain('НАПОЛНЯЕТСЯ');
    expect(block.textContent).toContain('1K / 50K');
    expect(block.textContent).toContain('+4 200/ч');
    expect(block.textContent).toContain('до полного');
    expect(block.querySelector('.tank-filling')).not.toBeNull();

    await act(async () => {
      useAppStore.setState({ fuel: { ...fuelBase, protium: '50000', harvestPerHour: '0' } });
    });
    const full = container!.querySelector('.cargo-tank-status')!;
    expect(full.getAttribute('data-filling')).toBe('false');
    expect(full.textContent).toContain('ПОЛОН');
    expect(full.textContent).not.toContain('НАПОЛНЯЕТСЯ');
  });
});
