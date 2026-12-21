import { act } from 'react';
import { createRoot } from 'react-dom/client';
import { afterEach, beforeEach, describe, expect, it } from 'vitest';
import type { CargoState } from '../api/types';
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
