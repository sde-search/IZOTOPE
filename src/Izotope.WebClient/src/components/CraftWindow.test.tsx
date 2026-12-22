import { act, createElement } from 'react';
import { createRoot } from 'react-dom/client';
import { afterEach, beforeEach, describe, expect, it, vi } from 'vitest';
import type { CraftPlan, CraftStatus, OwnedObject } from '../api/types';
import { useAppStore } from '../store';

const mocks = vi.hoisted(() => ({
  craftBlueprints: vi.fn(),
  craftStatus: vi.fn(),
  craftPlan: vi.fn(),
  miningStatus: vi.fn(),
}));
vi.mock('../api/endpoints', () => ({
  api: {
    craftBlueprints: mocks.craftBlueprints,
    craftStatus: mocks.craftStatus,
    craftPlan: mocks.craftPlan,
    miningStatus: mocks.miningStatus,
  },
}));

import { MiningCraftTab } from './MiningCraftTab';

const object: OwnedObject = {
  id: '33720', name: 'SHP-26XR', displayName: 'SHP-26XR', templateName: 'Ship',
  blueprintId: 'bp_lab_n_193784f4', glyph: 'g', isShip: true,
  hasAi: false, hasMining: false, hasCargo: true, hasSpeed: true,
  mechanics: ['craft.t3'],
};

const basePlan: CraftPlan = {
  mechanicKey: 'craft.t3',
  blueprintId: 'bp_lab_n_16e638bb',
  blueprintName: 'Межзвездный сканер',
  category: 'Utility',
  required: [
    { ledgerId: 104, name: 'T1_Plazma', need: '1', available: '10', enough: true },
    { ledgerId: 207, name: 'T2_Electric', need: '4', available: '50', enough: true },
    { ledgerId: 212, name: 'T2_Radiowave', need: '1', available: '100', enough: true },
    { ledgerId: 301, name: 'T3_Stillum', need: '3', available: '5000', enough: true },
    { ledgerId: 304, name: 'T3_conglomerate03', need: '2', available: '2000', enough: true },
  ],
  totalMass: '11',
  busy: false,
  activeOrder: false,
  rate: 100,
  effectiveRate: 112,
  estimatedTicks: 1,
  canCraft: true,
  reasons: [],
  fuel: { substance: 101, name: 'T1_Protium', available: '49900', perHour: 4, enough: true },
};

const activeOrder: NonNullable<CraftStatus['order']> = {
  blueprintId: 'bp_lab_n_16e638bb',
  name: 'Межзвездный сканер',
  category: 'Utility',
  progress: '8',
  totalMass: '11',
  remainingMass: '6',
  remainingHours: 1,
  blocked: false,
  blockReason: null,
  fuelPerHour: 4,
  fuelAvailable: '49900',
  rate: 100,
  effectiveRate: 112,
};

let root: ReturnType<typeof createRoot> | null = null;
let container: HTMLDivElement | null = null;
const previous = useAppStore.getState();
let craftOrderMock: ReturnType<typeof vi.fn>;

beforeEach(() => {
  (globalThis as unknown as { IS_REACT_ACT_ENVIRONMENT: boolean }).IS_REACT_ACT_ENVIRONMENT = true;
  container = document.createElement('div');
  document.body.appendChild(container);
  root = createRoot(container);
  mocks.craftBlueprints.mockResolvedValue({
    blueprints: [{ blueprintId: 'bp_lab_n_16e638bb', name: 'Межзвездный сканер', category: 'Utility' }],
  });
  mocks.craftPlan.mockResolvedValue(basePlan);
  mocks.craftStatus.mockResolvedValue({ mechanicKey: 'craft.t3', order: null });
  mocks.miningStatus.mockResolvedValue({ entityId: '33720', channels: [] });
  craftOrderMock = vi.fn(async () => true);
  useAppStore.setState({
    mechanicVersion: 0,
    pending: [],
    substancesById: {
      '101': { ledgerId: '101', name: 'T1_Protium', tier: 'tier1', created: '0', free: '0', vault: '0', entropy: '0', balanced: true },
    },
    craftOrder: craftOrderMock as unknown as typeof previous.craftOrder,
  });
});

afterEach(async () => {
  if (root) await act(async () => root!.unmount());
  root = null;
  container?.remove();
  container = null;
  useAppStore.setState(previous);
});

async function flush() {
  await act(async () => {
    await Promise.resolve();
    await Promise.resolve();
    await Promise.resolve();
  });
}

describe('CraftPanel (окно КРАФТ)', () => {
  it('показывает ПРОИЗВОДСТВО вверху, чистую карточку и точный таймер без блока ТОПЛИВО И ПРОГРЕСС', async () => {
    mocks.craftStatus.mockResolvedValue({ mechanicKey: 'craft.t3', order: activeOrder });
    await act(async () => { root!.render(createElement(MiningCraftTab, { entityId: '33720', objects: [object], mode: 'craft' })); });
    await flush();

    const top = container!.querySelector('.craft-topbar');
    expect(top).not.toBeNull();
    expect(container!.querySelector('.craft-status-pill')?.textContent).toBe('ПРОИЗВОДСТВО');
    expect(container!.querySelector('.craft-active-card')).not.toBeNull();
    expect(container!.querySelector('.data-table')).toBeNull();
    expect(container!.textContent).not.toContain('ТОПЛИВО И ПРОГРЕСС');
    expect(container!.textContent).not.toContain('BigInt');
    expect(container!.textContent).not.toContain('ЗАПУСТИТЬ');
    expect(container!.textContent).toContain('Межзвездный сканер');
    expect(container!.textContent).toContain('8');
    expect(container!.textContent).toContain('/ 11');
    expect(container!.textContent).toContain('осталось 6');
    expect(container!.textContent).toMatch(/3 мин 1[23] с/);
    expect(container!.textContent).toContain('49.9K');
    expect(container!.textContent).toContain('расход 4/ч');
    expect(container!.querySelector('.craft-active-timer')?.textContent).toContain('скорость 112/ч');
  });

  it('показывает ПАУЗА · НЕТ ТОПЛИВА при заблокированном станке', async () => {
    mocks.craftStatus.mockResolvedValue({
      mechanicKey: 'craft.t3',
      order: { ...activeOrder, blocked: true, blockReason: 'Нет топлива' },
    });
    await act(async () => { root!.render(createElement(MiningCraftTab, { entityId: '33720', objects: [object], mode: 'craft' })); });
    await flush();
    expect(container!.querySelector('.craft-status-pill.paused')?.textContent).toBe('ПАУЗА · НЕТ ТОПЛИВА');
    expect(container!.querySelector('.craft-active-card.blocked')).not.toBeNull();
    expect(container!.textContent).toContain('Нет топлива');
  });

  it('в свободном режиме показывает строку ТОПЛИВО, итоговое время и встроенное подтверждение', async () => {
    await act(async () => { root!.render(createElement(MiningCraftTab, { entityId: '33720', objects: [object], mode: 'craft' })); });
    await flush();

    expect(container!.querySelector('.craft-status-pill.ready')?.textContent).toBe('ГОТОВ');
    const fuelRow = container!.querySelector('.craft-fuel-row-table');
    expect(fuelRow).not.toBeNull();
    expect(fuelRow!.textContent).toContain('ТОПЛИВО');
    expect(fuelRow!.textContent).toContain('~1 ед.');
    expect(fuelRow!.textContent).toContain('4/ч');
    expect(fuelRow!.textContent).toContain('49.9K');
    expect(fuelRow!.textContent).toContain('ХВАТАЕТ');
    const meta = container!.querySelector('.plan-meta')?.textContent ?? '';
    expect(meta).toContain('Масса: 11');
    expect(meta).toContain('Скорость: 112/ч');
    expect(meta).toContain('Время: ~5 мин 54 с');

    const launchBtn = Array.from(container!.querySelectorAll<HTMLButtonElement>('button'))
      .find((b) => b.textContent?.includes('ЗАПУСТИТЬ CRAFT.T3'))!;
    expect(launchBtn).toBeDefined();
    await act(async () => { launchBtn.click(); });
    const confirm = container!.querySelector('.craft-confirm');
    expect(confirm).not.toBeNull();
    expect(confirm!.textContent).toContain('Подтверждение производства: Межзвездный сканер');
    expect(confirm!.querySelectorAll('.confirm-row')).toHaveLength(6);
    expect(confirm!.textContent).toContain('T1_Plazma');
    expect(confirm!.textContent).toContain('T2_Electric');
    expect(confirm!.textContent).toContain('ТОПЛИВО');
    expect(confirm!.textContent).toContain('~1 ед. · 4/ч');
    expect(confirm!.textContent).toContain('Время производства: ~5 мин 54 с');

    const cancelBtn = Array.from(confirm!.querySelectorAll<HTMLButtonElement>('button'))
      .find((b) => b.textContent === 'ОТМЕНА')!;
    await act(async () => { cancelBtn.click(); });
    expect(container!.querySelector('.craft-confirm')).toBeNull();
    expect(craftOrderMock).not.toHaveBeenCalled();

    const launchAgain = Array.from(container!.querySelectorAll<HTMLButtonElement>('button'))
      .find((b) => b.textContent?.includes('ЗАПУСТИТЬ CRAFT.T3'))!;
    await act(async () => { launchAgain.click(); });
    const confirmBtn = Array.from(container!.querySelectorAll<HTMLButtonElement>('button'))
      .find((b) => b.textContent === 'ПОДТВЕРДИТЬ ЗАПУСК')!;
    await act(async () => { confirmBtn.click(); });
    await flush();
    expect(craftOrderMock).toHaveBeenCalledWith('33720', 'craft.t3', 'bp_lab_n_16e638bb');
  });

  it('переключатель станков в шапке передаёт выбранный ключ в status/plan', async () => {
    const multi = { ...object, mechanics: ['craft.t3', 'craft.t1'] };
    await act(async () => { root!.render(createElement(MiningCraftTab, { entityId: '33720', objects: [multi], mode: 'craft' })); });
    await flush();
    const t1 = Array.from(container!.querySelectorAll<HTMLButtonElement>('.craft-station-switch button'))
      .find((b) => b.textContent?.includes('T1'))!;
    await act(async () => { t1.click(); });
    await flush();
    expect(mocks.craftStatus).toHaveBeenCalledWith('33720', 'craft.t1');
    expect(mocks.craftPlan).toHaveBeenCalledWith('33720', 'bp_lab_n_16e638bb', 'craft.t1');
  });
});
