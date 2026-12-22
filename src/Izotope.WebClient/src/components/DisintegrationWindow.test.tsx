import { act } from 'react';
import { createRoot } from 'react-dom/client';
import { afterEach, beforeEach, describe, expect, it, vi } from 'vitest';
import type { DisintegrationStatus, OwnedObject } from '../api/types';
import { useAppStore } from '../store';
import { DisintegrationWindow } from './DisintegrationWindow';

let root: ReturnType<typeof createRoot> | null = null;
let container: HTMLDivElement | null = null;
const previous = useAppStore.getState();

const ship: OwnedObject = {
  id: '33720', name: 'SHP-26XR', displayName: 'SHP-26XR', templateName: 'Ship',
  blueprintId: 'bp_lab_n_193784f4', glyph: 'g-self', isShip: true, hasAi: false,
  hasMining: false, hasCargo: true, hasSpeed: true, mechanics: ['cargo', 'speed'],
};
const miner: OwnedObject = {
  ...ship, id: '34100', name: 'Буровой корабль', displayName: 'Буровой корабль',
  templateName: 'PlayerShip', isShip: false, hasMining: true, mechanics: ['cargo', 'mining.t1'],
};

function status(patch: Partial<DisintegrationStatus> = {}): DisintegrationStatus {
  return {
    entityId: '33720',
    hasDevice: true,
    mode: 'mounted',
    device: {
      entityId: '34200', name: 'Расщепитель T3', templateName: 'ShipModule',
      blueprintId: 'bp_lab_t3_242049b4', propertyId: 'prop_n_862b9c9d', hasMechanic: true,
      usefulMass: '1', efficiencyPermille: 1000, ratePerHour: '1200',
    },
    source: {
      entityId: '33720', name: 'SHP-26XR', templateName: 'Ship',
      distance: '0', maxDistance: '5000', inRange: true,
    },
    settings: {
      rate: 1200, yieldPermille: 800, inputSubstance: 216, outputSubstance: 101,
      inputName: 'T2_Slag', outputName: 'T1_Protium',
    },
    input: { ledgerId: 216, name: 'T2_Slag', available: '49990', balance: '49990', installed: '0' },
    output: { ledgerId: 101, name: 'T1_Protium', balance: '0', cargoAvailable: '0' },
    ratePerHour: '1200',
    order: null,
    paused: false,
    pauseReason: null,
    canStart: true,
    blockedReasons: [],
    preview: { amount: '49990', output: '39992', loss: '9998', seconds: '149970' },
    ...patch,
  };
}

beforeEach(() => {
  (globalThis as unknown as { IS_REACT_ACT_ENVIRONMENT: boolean }).IS_REACT_ACT_ENVIRONMENT = true;
  container = document.createElement('div');
  document.body.appendChild(container);
  root = createRoot(container);
  useAppStore.setState({
    selectedEntityId: '33720',
    objects: [ship, miner],
    disintegration: null,
    pending: [],
    mechanicVersion: 0,
    substancesById: {},
    refreshDisintegration: vi.fn().mockResolvedValue(undefined),
    startDisintegration: vi.fn().mockResolvedValue(true),
    stopDisintegration: vi.fn().mockResolvedValue(true),
    openModule: vi.fn(),
  });
});

afterEach(async () => {
  if (root) await act(async () => root!.unmount());
  root = null;
  container?.remove();
  container = null;
  useAppStore.setState(previous);
});

async function renderWindow(entityId = '33720', objects: OwnedObject[] = [ship, miner]) {
  await act(async () => {
    root!.render(<DisintegrationWindow entityId={entityId} objects={objects} />);
  });
  await act(async () => { await Promise.resolve(); });
}

describe('DisintegrationWindow preparation', () => {
  it('shows device/source/nearby, calculates preview and confirms start', async () => {
    const refresh = vi.fn().mockResolvedValue(undefined);
    const start = vi.fn().mockResolvedValue(true);
    const openModule = vi.fn();
    useAppStore.setState({
      disintegration: status(),
      refreshDisintegration: refresh,
      startDisintegration: start,
      openModule,
    });
    await renderWindow();

    const rootEl = container!.querySelector('.disintegration-window')!;
    expect(rootEl.textContent).toContain('РАСЩЕПЛЕНИЕ');
    expect(rootEl.textContent).toContain('МОДУЛЬ НА БОРТУ');
    expect(rootEl.textContent).toContain('Расщепитель T3');
    expect(rootEl.textContent).toContain('доступно 49990');
    expect(rootEl.textContent).toContain('800‰');
    expect(rootEl.textContent).toContain('1200 квант/ч');
    expect(rootEl.textContent).toContain('SHP-26XR');
    expect(rootEl.textContent).toContain('В РАДИУСЕ');
    const nearby = rootEl.querySelector('.disintegration-nearby')!;
    expect(nearby.textContent).toContain('ИСТОЧНИКИ РЯДОМ');
    expect(nearby.textContent).toContain('Буровой корабль');
    expect(refresh).toHaveBeenCalledWith('33720');

    const amount = rootEl.querySelector<HTMLInputElement>('.disintegration-amount')!;
    expect(amount.value).toBe('49990');
    const preview = rootEl.querySelector('.disintegration-preview')!;
    expect(preview.textContent).toContain('39992');
    expect(preview.textContent).toContain('9998');
    expect(preview.textContent).toContain('41 ч 39 мин 30 с');

    await act(async () => {
      rootEl.querySelector<HTMLButtonElement>('.disintegration-open-cargo')!.click();
    });
    expect(openModule).toHaveBeenCalledWith('cargo');

    await act(async () => {
      rootEl.querySelector<HTMLButtonElement>('.disintegration-fill-all')!.click();
    });
    expect(amount.value).toBe('49990');

    await act(async () => {
      rootEl.querySelector<HTMLButtonElement>('.disintegration-start')!.click();
    });
    const confirm = rootEl.querySelector('.disintegration-confirm')!;
    expect(confirm.textContent).toContain('Запустить расщепление 49990 T2_Slag → 39992 T1_Protium?');
    expect(confirm.textContent).toContain('Потери: 9998');
    expect(confirm.textContent).toContain('источник: SHP-26XR');
    expect(start).not.toHaveBeenCalled();

    await act(async () => {
      confirm.querySelector<HTMLButtonElement>('.disintegration-confirm-start')!.click();
    });
    await act(async () => { await Promise.resolve(); });
    expect(start).toHaveBeenCalledWith('33720', '49990', '33720');
    expect(rootEl.querySelector('.disintegration-confirm')).toBeNull();
  });

  it('shows blocked stationary reasons and disables start', async () => {
    useAppStore.setState({
      disintegration: status({
        mode: 'stationary',
        hasDevice: true,
        device: {
          entityId: '34300', name: 'Стационарный расщепитель', templateName: 'ShipModule',
          blueprintId: 'bp_lab_t3_242049b4', propertyId: 'prop', hasMechanic: true,
          usefulMass: '1', efficiencyPermille: 1000, ratePerHour: '1200',
        },
        source: {
          entityId: '33720', name: 'SHP-26XR', templateName: 'Ship',
          distance: '6000', maxDistance: '5000', inRange: false,
        },
        input: { ledgerId: 216, name: 'T2_Slag', available: '0', balance: '0', installed: '0' },
        canStart: false,
        blockedReasons: ['source_out_of_range', 'no_input'],
      }),
    });
    await renderWindow();

    const rootEl = container!.querySelector('.disintegration-window')!;
    expect(rootEl.textContent).toContain('СТАЦИОНАРНЫЙ ПРИБОР');
    expect(rootEl.textContent).toContain('ВНЕ РАДИУСА');
    expect(rootEl.querySelector('.disintegration-reasons')?.textContent)
      .toContain('источник сырья вне радиуса 5000');
    expect(rootEl.querySelector('.disintegration-reasons')?.textContent)
      .toContain('в источнике нет свободного шлака');
    expect(rootEl.querySelector<HTMLButtonElement>('.disintegration-start')!.disabled).toBe(true);
    expect(rootEl.querySelector<HTMLButtonElement>('.disintegration-fill-all')!.disabled).toBe(true);
  });
});

describe('DisintegrationWindow active order', () => {
  it('shows active progress and stops the order', async () => {
    const stop = vi.fn().mockResolvedValue(true);
    useAppStore.setState({
      stopDisintegration: stop,
      disintegration: status({
        canStart: false,
        order: {
          sourceEntityId: '33720', initial: '49990', remaining: '3800', processed: '46190',
          startedTurn: 1, lastTickTurn: 2, paused: false, pauseReason: null,
          remainingSeconds: '11400',
        },
      }),
    });
    await renderWindow();

    const rootEl = container!.querySelector('.disintegration-window')!;
    expect(rootEl.querySelector('.disintegration-prepare')).toBeNull();
    const active = rootEl.querySelector('.disintegration-active')!;
    expect(active.textContent).toContain('АКТИВНЫЙ ЗАКАЗ');
    expect(active.textContent).toContain('В РАБОТЕ');
    expect(active.textContent).toContain('3800 / 49990');
    expect(active.textContent).toContain('3 ч 10 мин 0 с');
    expect(active.textContent).toContain('SHP-26XR');

    await act(async () => {
      active.querySelector<HTMLButtonElement>('.disintegration-stop')!.click();
    });
    await act(async () => { await Promise.resolve(); });
    expect(stop).toHaveBeenCalledWith('33720');
  });

  it('marks paused order with source_out_of_range reason', async () => {
    useAppStore.setState({
      disintegration: status({
        canStart: false,
        paused: true,
        pauseReason: 'source_out_of_range',
        order: {
          sourceEntityId: '33720', initial: '49990', remaining: '3800', processed: '46190',
          startedTurn: 1, lastTickTurn: 3, paused: true, pauseReason: 'source_out_of_range',
          remainingSeconds: '11400',
        },
      }),
    });
    await renderWindow();
    const active = container!.querySelector('.disintegration-active')!;
    expect(active.textContent).toContain('ПАУЗА · источник сырья вне радиуса 5000');
  });

  it('renders empty hint when status is missing', async () => {
    await renderWindow();
    expect(container!.textContent).toContain('Нет данных о расщеплении.');
  });
});
