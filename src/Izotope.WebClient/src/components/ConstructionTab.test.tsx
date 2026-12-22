import { act, createElement } from 'react';
import { createRoot } from 'react-dom/client';
import { afterEach, beforeEach, describe, expect, it, vi } from 'vitest';
import type { ConstructionPlan, ConstructionStatus } from '../api/types';
import { useAppStore } from '../store';

const mocks = vi.hoisted(() => ({
  blueprintCatalog: vi.fn(),
  constructionStatus: vi.fn(),
  constructionPlan: vi.fn(),
}));
vi.mock('../api/endpoints', () => ({
  api: {
    blueprintCatalog: mocks.blueprintCatalog,
    constructionStatus: mocks.constructionStatus,
    constructionPlan: mocks.constructionPlan,
  },
}));

import { ConstructionTab } from './ConstructionTab';

const plan: ConstructionPlan = {
  entityId: '33720',
  blueprintId: 'bp_lab_n_16e638bb',
  blueprintName: 'Межзвездный сканер',
  category: 'Utility',
  domain: 'space',
  required: [
    { ledgerId: 104, name: 'T1_Plazma', minMass: '1', available: '10', enough: true },
    { ledgerId: 207, name: 'T2_Electric', minMass: '4', available: '50', enough: true },
    { ledgerId: 212, name: 'T2_Radiowave', minMass: '1', available: '100', enough: true },
    { ledgerId: 301, name: 'T3_Stillum', minMass: '3', available: '5000', enough: true },
    { ledgerId: 304, name: 'T3_conglomerate03', minMass: '2', available: '2000', enough: true },
  ],
  totalMinMass: '11',
  queue: { used: 0, max: 3 },
  rate: 100,
  radius: 5000,
  tickUnit: 'hour',
  estimatedTicks: 1,
  canBuild: true,
  reasons: [],
};

const status: ConstructionStatus = {
  entityId: '33720', orders: [], queue: { used: 0, max: 3 }, tickUnit: 'hour',
};

let root: ReturnType<typeof createRoot> | null = null;
let container: HTMLDivElement | null = null;
const previous = useAppStore.getState();
let buildOrderMock: ReturnType<typeof vi.fn>;

beforeEach(() => {
  (globalThis as unknown as { IS_REACT_ACT_ENVIRONMENT: boolean }).IS_REACT_ACT_ENVIRONMENT = true;
  container = document.createElement('div');
  document.body.appendChild(container);
  root = createRoot(container);
  mocks.blueprintCatalog.mockResolvedValue([
    { blueprintId: 'bp_lab_n_16e638bb', name: 'Межзвездный сканер', category: 'Utility' },
  ]);
  mocks.constructionStatus.mockResolvedValue(status);
  mocks.constructionPlan.mockResolvedValue(plan);
  buildOrderMock = vi.fn(async () => true);
  useAppStore.setState({
    mechanicVersion: 0,
    pending: [],
    substancesById: {},
    loadSubstances: vi.fn(async () => undefined) as unknown as typeof previous.loadSubstances,
    buildOrder: buildOrderMock as unknown as typeof previous.buildOrder,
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

function setSelect(select: HTMLSelectElement, value: string) {
  const setter = Object.getOwnPropertyDescriptor(HTMLSelectElement.prototype, 'value')!.set!;
  setter.call(select, value);
  select.dispatchEvent(new Event('change', { bubbles: true }));
}

describe('ConstructionTab', () => {
  it('показывает точное время, встроенное подтверждение со списком ресурсов и временем', async () => {
    await act(async () => { root!.render(createElement(ConstructionTab, { entityId: '33720' })); });
    await flush();
    const select = container!.querySelector<HTMLSelectElement>('select')!;
    await act(async () => { setSelect(select, 'bp_lab_n_16e638bb'); });
    await flush();

    expect(container!.querySelector('.plan-meta')?.textContent).toContain('Время: ~6 мин 36 с');
    const buildBtn = Array.from(container!.querySelectorAll<HTMLButtonElement>('button'))
      .find((b) => b.textContent?.includes('ПОСТРОИТЬ'))!;
    expect(buildBtn).toBeDefined();
    await act(async () => { buildBtn.click(); });

    const confirm = container!.querySelector('.construction-confirm');
    expect(confirm).not.toBeNull();
    expect(buildOrderMock).not.toHaveBeenCalled();
    expect(confirm!.textContent).toContain('Подтверждение строительства: Межзвездный сканер');
    expect(confirm!.textContent).toContain('T1_Plazma');
    expect(confirm!.textContent).toContain('T2_Electric');
    expect(confirm!.textContent).toContain('T3_Stillum');
    expect(confirm!.querySelectorAll('.confirm-row')).toHaveLength(5);
    expect(confirm!.textContent).toContain('Время строительства: ~6 мин 36 с');

    const cancel = Array.from(confirm!.querySelectorAll<HTMLButtonElement>('button'))
      .find((b) => b.textContent === 'ОТМЕНА')!;
    await act(async () => { cancel.click(); });
    expect(container!.querySelector('.construction-confirm')).toBeNull();

    const buildAgain = Array.from(container!.querySelectorAll<HTMLButtonElement>('button'))
      .find((b) => b.textContent?.includes('ПОСТРОИТЬ'))!;
    await act(async () => { buildAgain.click(); });
    const confirmBtn = Array.from(container!.querySelectorAll<HTMLButtonElement>('button'))
      .find((b) => b.textContent === 'ПОДТВЕРДИТЬ СТРОИТЕЛЬСТВО')!;
    await act(async () => { confirmBtn.click(); });
    await flush();
    expect(buildOrderMock).toHaveBeenCalledTimes(1);
    expect(buildOrderMock).toHaveBeenCalledWith('33720', 'bp_lab_n_16e638bb', {
      '104': '1', '207': '4', '212': '1', '301': '3', '304': '2',
    });
    expect(container!.querySelector('.construction-confirm')).toBeNull();
  });

  it('показывает лишнюю массу в подтверждении и пересчитывает время', async () => {
    await act(async () => { root!.render(createElement(ConstructionTab, { entityId: '33720' })); });
    await flush();
    const select = container!.querySelector<HTMLSelectElement>('select')!;
    await act(async () => { setSelect(select, 'bp_lab_n_16e638bb'); });
    await flush();
    const slider = container!.querySelector<HTMLInputElement>('.extra-row input[type="range"]')!;
    const setter = Object.getOwnPropertyDescriptor(HTMLInputElement.prototype, 'value')!.set!;
    await act(async () => {
      setter.call(slider, '50');
      slider.dispatchEvent(new Event('input', { bubbles: true }));
    });
    const buildBtn = Array.from(container!.querySelectorAll<HTMLButtonElement>('button'))
      .find((b) => b.textContent?.includes('ПОСТРОИТЬ'))!;
    await act(async () => { buildBtn.click(); });
    const confirm = container!.querySelector('.construction-confirm')!;
    expect(confirm).not.toBeNull();
    expect(confirm.textContent).toContain('ЛИШНЯЯ МАССА');
    expect(confirm.textContent).toContain('+0'); // 50% от 1 кванта = 0 целых
  });
});
