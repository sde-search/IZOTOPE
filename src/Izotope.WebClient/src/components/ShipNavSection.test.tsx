import { act } from 'react';
import { createRoot } from 'react-dom/client';
import { afterEach, beforeEach, describe, expect, it } from 'vitest';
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
