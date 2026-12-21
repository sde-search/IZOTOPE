import { act } from 'react';
import { createRoot } from 'react-dom/client';
import { afterEach, beforeEach, describe, expect, it, vi } from 'vitest';
import type { PolarSnapshot } from '../api/types';
import { useAppStore } from '../store';
import { BroadcastPanel } from './BroadcastPanel';

let root: ReturnType<typeof createRoot> | null = null;
let container: HTMLDivElement | null = null;
const previous = useAppStore.getState();

function snapshot(mode = 'transmit'): PolarSnapshot {
  return {
    serverUtc: '2026-01-01T00:00:00Z',
    currentTurn: 1,
    tickIntervalSeconds: 1,
    passiveRadius: 300,
    observer: {
      entityId: '33720',
      currentGlyph: 'g-self',
      inTransit: false,
      courseMode: 'idle',
      speed: 0,
      maxSpeed: 7,
      speedUnit: 'ед./ч',
      remainingDistance: '0',
      antenna: { mode, online: true, offlineUntilTurn: 0, listening: mode === 'receive', exposed: mode === 'transmit' },
    },
    scanner: {
      nearPassiveRadius: 300, baseRange360: 1000, maxBeamRange: 36000,
      minSectorDeg: 10, scannerPowerPercent: 100, pulseFuelCost: 100, effectivePulseFuelCost: '100',
    },
    contacts: [],
    waves: [],
    echoes: [],
  };
}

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
  useAppStore.setState(previous);
});

function setTextarea(textarea: HTMLTextAreaElement, value: string) {
  const setter = Object.getOwnPropertyDescriptor(HTMLTextAreaElement.prototype, 'value')!.set!;
  setter.call(textarea, value);
  textarea.dispatchEvent(new Event('input', { bubbles: true }));
}

describe('BroadcastPanel', () => {
  it('shows sector from aim/width and sends chat with sector bounds when antenna is transmit', async () => {
    const sendChat = vi.fn().mockResolvedValue(undefined);
    useAppStore.setState({
      selectedEntityId: '33720',
      radar: snapshot('transmit'),
      antenna: { mode: 'transmit', online: true, offlineUntilTurn: 0, currentTurn: 1, range: 0, beam: 0, sketch: true },
      scannerAimDeg: 90,
      scannerSectorWidthDeg: 30,
      pending: [],
      timeOffsetMs: 0,
      sendChat,
    });
    await act(async () => root!.render(<BroadcastPanel />));
    expect(container!.textContent).toContain('Сектор 75°–105° · ширина 30°');
    expect(container!.textContent).toContain('Режим антенны: transmit');
    const textarea = container!.querySelector<HTMLTextAreaElement>('.broadcast-message')!;
    const button = container!.querySelector<HTMLButtonElement>('.broadcast-actions button')!;
    expect(button.disabled).toBe(true);
    await act(async () => { setTextarea(textarea, 'Привет'); });
    expect(button.disabled).toBe(false);
    await act(async () => { button.click(); });
    expect(sendChat).toHaveBeenCalledWith('Привет', 75, 105);
    expect(textarea.value).toBe('');
  });

  it('warns and disables send when antenna is not transmit/radar-active', async () => {
    useAppStore.setState({
      selectedEntityId: '33720',
      radar: snapshot('receive'),
      antenna: { mode: 'receive', online: true, offlineUntilTurn: 0, currentTurn: 1, range: 0, beam: 0, sketch: true },
      scannerAimDeg: 90,
      scannerSectorWidthDeg: 30,
      pending: [],
      timeOffsetMs: 0,
    });
    await act(async () => root!.render(<BroadcastPanel />));
    expect(container!.querySelector('.broadcast-warning')?.textContent).toContain('ПЕРЕДАЧА');
    const textarea = container!.querySelector<HTMLTextAreaElement>('.broadcast-message')!;
    const button = container!.querySelector<HTMLButtonElement>('.broadcast-actions button')!;
    await act(async () => { setTextarea(textarea, 'Привет'); });
    expect(button.disabled).toBe(true);
  });
});
