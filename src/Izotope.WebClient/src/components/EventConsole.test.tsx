import { act } from 'react';
import { createRoot } from 'react-dom/client';
import { afterEach, beforeEach, describe, expect, it } from 'vitest';
import { useAppStore, type LogLine } from '../store';
import { EventConsole } from './EventConsole';
import { isServiceTickLine } from '../utils/etherFilter';

let root: ReturnType<typeof createRoot> | null = null;
let container: HTMLDivElement | null = null;
const previous = useAppStore.getState();

function line(id: string, kind: string, message: string): LogLine {
  return { id, turn: 1, kind, message, createdAt: '2026-01-01T00:00:00Z', live: true };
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

describe('EventConsole tick spam filter', () => {
  it('filters service tick lines by kind/message', () => {
    expect(isServiceTickLine(line('1', 'craft.t3', 'Механика craft.t3: tick'))).toBe(true);
    expect(isServiceTickLine(line('2', 'mining.t1', 'Механика mining.t1: tick'))).toBe(true);
    expect(isServiceTickLine(line('3', 'construction', 'Механика construction: tick'))).toBe(true);
    expect(isServiceTickLine(line('4', 'disintegration', 'Механика disintegration: tick'))).toBe(true);
    expect(isServiceTickLine(line('5', 'ai', 'Механика ai: tick'))).toBe(true);
    expect(isServiceTickLine(line('6', 'craft.t3', 'Производство «Станок» завершено'))).toBe(false);
    expect(isServiceTickLine(line('7', 'comms', 'Эфир g: «Привет»'))).toBe(false);
  });

  it('renders useful lines and hides tick spam even if it already exists in store lines', async () => {
    useAppStore.setState({
      selectedEntityId: '33720',
      liveLines: [
        line('a', 'craft.t3', 'Механика craft.t3: tick'),
        line('b', 'mining.t1', 'Механика mining.t1: tick'),
        line('c', 'ai', 'Механика ai: tick'),
        line('d', 'craft.t3', 'Механика craft.t3: complete'),
        line('e', 'comms', 'Эфир g: «Привет»'),
      ],
      events: [
        {
          id: 'ev1', turn: 1, kind: 'construction', message: 'Механика construction: tick',
          createdAt: '2026-01-01T00:00:00Z',
        },
        {
          id: 'ev2', turn: 1, kind: 'alert', message: 'Чужой импульс с пеленга 45°',
          createdAt: '2026-01-01T00:00:00Z',
        },
      ],
      pending: [],
      audioCue: null,
      glyphDraft: '',
      activeTarget: null,
    });
    await act(async () => { root!.render(<EventConsole />); });
    const text = container!.textContent ?? '';
    expect(text).not.toContain('craft.t3: tick');
    expect(text).not.toContain('mining.t1: tick');
    expect(text).not.toContain('construction: tick');
    expect(text).not.toContain('Механика ai: tick');
    expect(text).toContain('craft.t3: complete');
    expect(text).toContain('Эфир g: «Привет»');
    expect(text).toContain('Чужой импульс с пеленга 45°');
  });
});
