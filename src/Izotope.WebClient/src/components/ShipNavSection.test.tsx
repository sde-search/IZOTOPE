import { act } from 'react';
import { createRoot } from 'react-dom/client';
import { afterEach, beforeEach, describe, expect, it, vi } from 'vitest';
import type { FuelState, PolarObserver, SubstanceRow } from '../api/types';
import { useAppStore } from '../store';
import { ShipNavSection } from './ShipNavSection';

let root: ReturnType<typeof createRoot> | null = null;
let container: HTMLDivElement | null = null;

beforeEach(() => {
  (globalThis as unknown as { IS_REACT_ACT_ENVIRONMENT: boolean }).IS_REACT_ACT_ENVIRONMENT = true;
  container = document.createElement('div');
  document.body.appendChild(container);
  root = createRoot(container);
});

afterEach(async () => {
  if (root) await act(async () => root!.unmount());
  root = null;
  container?.remove();
  container = null;
});

function setInputValue(input: HTMLInputElement, value: string) {
  const setter = Object.getOwnPropertyDescriptor(HTMLInputElement.prototype, 'value')!.set!;
  setter.call(input, value);
  input.dispatchEvent(new Event('input', { bubbles: true }));
}

describe('ShipNavSection heading input', () => {
  it('submits heading and hours through setHeading and disables invalid/empty values', async () => {
    const calls: Array<[number, number, string | undefined]> = [];
    const before = useAppStore.getState();
    useAppStore.setState({
      selectedEntityId: '33720',
      glyphDraft: '',
      setHeading: async (deg, hours, entityId) => { calls.push([deg, hours, entityId]); },
    });
    await act(async () => {
      root!.render(
        <ShipNavSection observer={null} clockTurn={1} inTransit={false} etaSeconds={null} busy={false} />,
      );
    });

    const headingInput = container!.querySelector<HTMLInputElement>('input[aria-label="Азимут курса"]')!;
    const hoursInput = container!.querySelector<HTMLInputElement>('input[aria-label="Часы курса"]')!;
    expect(headingInput).not.toBeNull();
    expect(hoursInput).not.toBeNull();
    const button = Array.from(container!.querySelectorAll<HTMLButtonElement>('button'))
      .find((item) => item.textContent?.includes('АЗИМУТ'))!;
    expect(button).toBeTruthy();
    expect(headingInput.min).toBe('0');
    expect(headingInput.max).toBe('359');
    expect(hoursInput.min).toBe('1');
    expect(hoursInput.max).toBe('720');

    // Пустые поля — кнопка выключена.
    expect(button.disabled).toBe(true);

    await act(async () => { setInputValue(headingInput, '270'); });
    await act(async () => { setInputValue(hoursInput, '6'); });
    expect(button.disabled).toBe(false);
    await act(async () => { button.click(); });
    expect(calls).toEqual([[270, 6, '33720']]);

    // Невалидный азимут — кнопка выключена, запрос не уходит.
    await act(async () => { setInputValue(headingInput, '400'); });
    expect(button.disabled).toBe(true);
    await act(async () => { button.click(); });
    expect(calls).toHaveLength(1);

    // Пустые часы — кнопка выключена.
    await act(async () => { setInputValue(headingInput, '90'); });
    await act(async () => { setInputValue(hoursInput, ''); });
    expect(button.disabled).toBe(true);
    await act(async () => { button.click(); });
    expect(calls).toHaveLength(1);

    // Невалидные часы — кнопка выключена.
    await act(async () => { setInputValue(hoursInput, '721'); });
    expect(button.disabled).toBe(true);
    await act(async () => { button.click(); });
    expect(calls).toHaveLength(1);

    await act(async () => { useAppStore.setState(before); });
  });

  it('keeps glyph course input, disables heading submit when busy and Enter does not call setHeading', async () => {
    const calls: Array<[number, number, string | undefined]> = [];
    const before = useAppStore.getState();
    useAppStore.setState({
      selectedEntityId: '33720',
      glyphDraft: '',
      setHeading: async (deg, hours, entityId) => { calls.push([deg, hours, entityId]); },
    });
    await act(async () => {
      root!.render(
        <ShipNavSection observer={null} clockTurn={1} inTransit={false} etaSeconds={null} busy />,
      );
    });
    const button = Array.from(container!.querySelectorAll<HTMLButtonElement>('button'))
      .find((item) => item.textContent?.includes('АЗИМУТ'))!;
    const headingInput = container!.querySelector<HTMLInputElement>('input[aria-label="Азимут курса"]')!;
    const hoursInput = container!.querySelector<HTMLInputElement>('input[aria-label="Часы курса"]')!;
    await act(async () => { setInputValue(headingInput, '90'); });
    await act(async () => { setInputValue(hoursInput, '2'); });
    expect(button.disabled).toBe(true);
    await act(async () => {
      headingInput.dispatchEvent(new KeyboardEvent('keydown', { key: 'Enter', bubbles: true }));
      hoursInput.dispatchEvent(new KeyboardEvent('keydown', { key: 'Enter', bubbles: true }));
      button.click();
    });
    expect(calls).toHaveLength(0);
    expect(container!.querySelector<HTMLInputElement>('input[placeholder="Глиф курса ⟨…⟩"]')).not.toBeNull();
    await act(async () => { useAppStore.setState(before); });
  });
});

const fuelBase: FuelState = {
  protium: '21400',
  tankCapacity: '50000',
  cargoProtium: '100',
  balanceProtium: '21500',
  installedCell101: '0',
  freeTankReserve: '21400',
  slag: '50',
  inTransit: true,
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
  '101': { ledgerId: '101', name: 'Protium', tier: 'tier1', created: '0', free: '0', vault: '0', entropy: '0', balanced: true },
  '216': { ledgerId: '216', name: 'Слаг', tier: 'tier2', created: '0', free: '0', vault: '0', entropy: '0', balanced: true, isSlag: true },
};

function buttonByText(text: string): HTMLButtonElement | undefined {
  return Array.from(container!.querySelectorAll<HTMLButtonElement>('button'))
    .find((item) => item.textContent?.trim() === text);
}

describe('ShipNavSection emergency stop', () => {
  it('shows ОСТАНОВИТЬ КОРАБЛЬ only in transit, opens inline confirmation with exact fuel and cancels safely', async () => {
    const before = useAppStore.getState();
    const onStop = vi.fn();
    const onPauseAi = vi.fn();
    useAppStore.setState({
      selectedEntityId: '33720',
      glyphDraft: '',
      fuel: fuelBase,
      substancesById: substanceRows,
    });
    const renderNav = async (inTransit: boolean) => {
      await act(async () => {
        root!.render(
          <ShipNavSection
            observer={null}
            clockTurn={1}
            inTransit={inTransit}
            etaSeconds={null}
            busy={false}
            aiRunning
            onStop={onStop}
            onPauseAi={onPauseAi}
          />,
        );
      });
    };

    await renderNav(false);
    expect(buttonByText('ОСТАНОВИТЬ КОРАБЛЬ')).toBeUndefined();

    await renderNav(true);
    expect(buttonByText('ОЧИСТИТЬ')).toBeTruthy();
    const stopButton = buttonByText('ОСТАНОВИТЬ КОРАБЛЬ')!;
    expect(stopButton).toBeTruthy();
    expect(container!.querySelector('.stop-confirm')).toBeNull();

    await act(async () => { stopButton.click(); });
    const confirm = container!.querySelector('.stop-confirm');
    expect(confirm).not.toBeNull();
    expect(confirm!.textContent).toContain('Protium');
    expect(confirm!.textContent).toContain('50%');
    expect(confirm!.textContent).toContain('10 700');
    expect(confirm!.textContent).toContain('21 400');
    expect(confirm!.textContent).toContain('останется');
    expect(confirm!.textContent).toContain('10 700');
    expect(confirm!.textContent).toContain('Запас в трюме (100) не пострадает');
    expect(confirm!.textContent).toContain('ИИ активен');
    const checkbox = confirm!.querySelector<HTMLInputElement>('input[type="checkbox"]')!;
    expect(checkbox.checked).toBe(true);

    const cancel = Array.from(confirm!.querySelectorAll<HTMLButtonElement>('button'))
      .find((item) => item.textContent?.trim() === 'ОТМЕНА')!;
    await act(async () => { cancel.click(); });
    expect(container!.querySelector('.stop-confirm')).toBeNull();
    expect(onStop).not.toHaveBeenCalled();
    expect(onPauseAi).not.toHaveBeenCalled();

    await act(async () => { useAppStore.setState(before); });
  });

  it('pauses AI before stopping when the checkbox is kept and skips pause when unchecked', async () => {
    const before = useAppStore.getState();
    useAppStore.setState({
      selectedEntityId: '33720',
      glyphDraft: '',
      fuel: fuelBase,
      substancesById: substanceRows,
    });
    const calls: string[] = [];
    const onStop = vi.fn(async () => { calls.push('stop'); });
    const onPauseAi = vi.fn(async () => { calls.push('pause'); });
    await act(async () => {
      root!.render(
        <ShipNavSection
          observer={null}
          clockTurn={1}
          inTransit
          etaSeconds={null}
          busy={false}
          aiRunning
          onStop={onStop}
          onPauseAi={onPauseAi}
        />,
      );
    });

    await act(async () => { buttonByText('ОСТАНОВИТЬ КОРАБЛЬ')!.click(); });
    const confirm = container!.querySelector('.stop-confirm')!;
    const confirmButton = Array.from(confirm.querySelectorAll<HTMLButtonElement>('button'))
      .find((item) => item.textContent?.includes('ПОДТВЕРДИТЬ ОСТАНОВКУ'))!;
    expect(confirmButton).toBeTruthy();
    await act(async () => { confirmButton.click(); });
    expect(calls).toEqual(['pause', 'stop']);
    expect(onStop).toHaveBeenCalledTimes(1);
    expect(onPauseAi).toHaveBeenCalledTimes(1);
    expect(container!.querySelector('.stop-confirm')).toBeNull();

    onStop.mockClear();
    onPauseAi.mockClear();
    calls.length = 0;
    await act(async () => { buttonByText('ОСТАНОВИТЬ КОРАБЛЬ')!.click(); });
    const secondConfirm = container!.querySelector('.stop-confirm')!;
    const checkbox = secondConfirm.querySelector<HTMLInputElement>('input[type="checkbox"]')!;
    expect(checkbox.checked).toBe(true);
    await act(async () => { checkbox.click(); });
    expect(checkbox.checked).toBe(false);
    const secondConfirmButton = Array.from(secondConfirm.querySelectorAll<HTMLButtonElement>('button'))
      .find((item) => item.textContent?.includes('ПОДТВЕРДИТЬ ОСТАНОВКУ'))!;
    await act(async () => { secondConfirmButton.click(); });
    expect(onStop).toHaveBeenCalledTimes(1);
    expect(onPauseAi).not.toHaveBeenCalled();
    expect(calls).toEqual(['stop']);

    await act(async () => { useAppStore.setState(before); });
  });

  it('explains empty tank stop without fuel loss', async () => {
    const before = useAppStore.getState();
    const onStop = vi.fn();
    useAppStore.setState({
      selectedEntityId: '33720',
      glyphDraft: '',
      fuel: { ...fuelBase, protium: '0', cargoProtium: '500' },
      substancesById: substanceRows,
    });
    await act(async () => {
      root!.render(
        <ShipNavSection
          observer={null}
          clockTurn={1}
          inTransit
          etaSeconds={null}
          busy={false}
          onStop={onStop}
        />,
      );
    });
    await act(async () => { buttonByText('ОСТАНОВИТЬ КОРАБЛЬ')!.click(); });
    const confirm = container!.querySelector('.stop-confirm')!;
    expect(confirm.textContent).toContain('Бак пуст — курс будет снят без потери топлива');
    const confirmButton = Array.from(confirm.querySelectorAll<HTMLButtonElement>('button'))
      .find((item) => item.textContent?.includes('ПОДТВЕРДИТЬ ОСТАНОВКУ'))!;
    await act(async () => { confirmButton.click(); });
    expect(onStop).toHaveBeenCalledTimes(1);

    await act(async () => { useAppStore.setState(before); });
  });

  it('falls back gracefully when fuel data is unavailable', async () => {
    const before = useAppStore.getState();
    useAppStore.setState({
      selectedEntityId: '33720',
      glyphDraft: '',
      fuel: null,
      substancesById: substanceRows,
    });
    await act(async () => {
      root!.render(
        <ShipNavSection
          observer={null}
          clockTurn={1}
          inTransit
          etaSeconds={null}
          busy={false}
        />,
      );
    });
    await act(async () => { buttonByText('ОСТАНОВИТЬ КОРАБЛЬ')!.click(); });
    const confirm = container!.querySelector('.stop-confirm');
    expect(confirm).not.toBeNull();
    expect(confirm!.textContent).toContain('Нет данных о топливе');
    await act(async () => { useAppStore.setState(before); });
  });
});
describe('ShipNavSection planet landing controls', () => {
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

  it('shows orbit status and ПОСАДКА НА <name> calling land', async () => {
    const before = useAppStore.getState();
    const land = vi.fn().mockResolvedValue(null);
    const takeoff = vi.fn().mockResolvedValue(null);
    useAppStore.setState({
      selectedEntityId: '33720', glyphDraft: '', pending: [], land, takeoff,
    });
    await act(async () => {
      root!.render(
        <ShipNavSection
          observer={{ ...observerBase, planetStatus: 'orbit', planetId: '20', planetName: 'Луна-7' }}
          clockTurn={1} inTransit={false} etaSeconds={null} busy={false}
        />,
      );
    });
    expect(container!.textContent).toContain('НА ОРБИТЕ · Луна-7');
    const button = buttonByText('ПОСАДКА НА Луна-7');
    expect(button).toBeTruthy();
    await act(async () => { button!.click(); });
    expect(land).toHaveBeenCalledWith('33720');
    expect(takeoff).not.toHaveBeenCalled();
    await act(async () => { useAppStore.setState(before); });
  });

  it('shows landed status and ВЗЛЁТ НА ОРБИТУ calling takeoff', async () => {
    const before = useAppStore.getState();
    const land = vi.fn().mockResolvedValue(null);
    const takeoff = vi.fn().mockResolvedValue(null);
    useAppStore.setState({
      selectedEntityId: '33720', glyphDraft: '', pending: [], land, takeoff,
    });
    await act(async () => {
      root!.render(
        <ShipNavSection
          observer={{ ...observerBase, planetStatus: 'landed', planetId: '20', planetName: 'Луна-7' }}
          clockTurn={1} inTransit={false} etaSeconds={null} busy={false}
        />,
      );
    });
    expect(container!.textContent).toContain('НА ПЛАНЕТЕ · Луна-7');
    const button = buttonByText('ВЗЛЁТ НА ОРБИТУ');
    expect(button).toBeTruthy();
    await act(async () => { button!.click(); });
    expect(takeoff).toHaveBeenCalledWith('33720');
    expect(land).not.toHaveBeenCalled();
    await act(async () => { useAppStore.setState(before); });
  });
});
