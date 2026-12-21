import { act } from 'react';
import { createRoot } from 'react-dom/client';
import { afterEach, beforeEach, describe, expect, it } from 'vitest';
import { SubstanceName } from './SubstanceName';
import { useAppStore } from '../store';
import type { SubstanceRow } from '../api/types';

let root: ReturnType<typeof createRoot> | null = null;
let container: HTMLDivElement | null = null;
const prev = useAppStore.getState();

const rows: Record<string, SubstanceRow> = {
  '1': {
    ledgerId: '1', name: 'T0_Energy', tier: 'tier0', created: '1', free: '0', vault: '0', entropy: '0', balanced: true,
    recipe: null, traits: { density: 1000, conductivity: 0, thermalResistance: 0, shielding: 0, energyOutput: 0, quantumFactor: 0, bioCompatibility: 0, decayPower: 0 },
    isSlag: false, spendable: true,
  },
  '101': {
    ledgerId: '101', name: 'T1_Protium', tier: 'tier1', created: '1', free: '0', vault: '0', entropy: '0', balanced: false,
    recipe: {
      outputAmount: 10,
      inputs: [{ ledgerId: '1', name: 'T0_Energy', amount: 5 }, { ledgerId: '2', name: 'T0_Decay', amount: 5 }],
      batch: '10',
      precursors: [{ ledgerId: '1', name: 'T0_Energy', amount: '5' }, { ledgerId: '2', name: 'T0_Decay', amount: '5' }],
    },
    traits: { density: 100, conductivity: 200, thermalResistance: 0, shielding: 0, energyOutput: 0, quantumFactor: 0, bioCompatibility: 0, decayPower: 0 },
    isSlag: false, spendable: true,
  },
  '216': {
    ledgerId: '216', name: 'T2_material15', tier: 'tier2', created: '1', free: '0', vault: '0', entropy: '0', balanced: false,
    recipe: { outputAmount: 10, inputs: [{ ledgerId: '101', name: 'T1_Protium', amount: 10 }], batch: '10', precursors: [{ ledgerId: '1', name: 'T0_Energy', amount: '10' }] },
    traits: { density: 0, conductivity: 0, thermalResistance: 0, shielding: 0, energyOutput: 0, quantumFactor: 0, bioCompatibility: 0, decayPower: 0 },
    isSlag: true, spendable: false,
  },
};

beforeEach(() => {
  (globalThis as unknown as { IS_REACT_ACT_ENVIRONMENT: boolean }).IS_REACT_ACT_ENVIRONMENT = true;
  container = document.createElement('div');
  document.body.appendChild(container);
  root = createRoot(container);
  useAppStore.setState({ substancesById: rows });
});

afterEach(async () => {
  if (root) await act(async () => root!.unmount());
  root = null;
  container?.remove();
  container = null;
  document.querySelectorAll('.substance-tooltip').forEach((node) => node.remove());
  useAppStore.setState(prev);
});

async function hover(ledgerId: number) {
  await act(async () => {
    root!.render(<SubstanceName ledgerId={ledgerId} fallbackName="fallback" />);
  });
  const el = container!.querySelector<HTMLElement>('.substance-name')!;
  await act(async () => { el.dispatchEvent(new MouseEvent('mouseover', { bubbles: true })); });
  return document.body.querySelector('.substance-tooltip');
}

describe('SubstanceName', () => {
  it('renders portal tooltip with direct inputs and T0 precursors', async () => {
    const tooltip = await hover(101);
    expect(tooltip).not.toBeNull();
    expect(tooltip!.textContent).toContain('РЕЦЕПТ (ВЫХОД ×10)');
    expect(tooltip!.textContent).toContain('T0_Energy');
    expect(tooltip!.textContent).toContain('БАЗОВЫЕ ПРЕКУРСОРЫ T0 (НА ПАРТИЮ 10)');
    expect(tooltip!.textContent).toContain('×5');
  });

  it('shows T0 base element note and slag badge', async () => {
    const base = await hover(1);
    expect(base!.textContent).toContain('Базовый элемент (T0)');

    await act(async () => { root!.unmount(); });
    root = createRoot(container!);
    const slag = await hover(216);
    expect(slag!.textContent).toContain('ШЛАК · не кормит свойства, не тратится');
  });
});
