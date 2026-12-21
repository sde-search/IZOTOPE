import { act } from 'react';
import { createRoot } from 'react-dom/client';
import { afterEach, beforeEach, describe, expect, it, vi } from 'vitest';
import { FloatingWindow } from './FloatingWindow';
import type { WindowState } from '../windows/WindowManager';

let root: ReturnType<typeof createRoot> | null = null;
let container: HTMLDivElement | null = null;

const win: WindowState = { open: true, x: 10, y: 50, width: 880, height: 640, zIndex: 1 };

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

describe('FloatingWindow', () => {
  it('renders −, +, × and the resize handle', async () => {
    await act(async () => {
      root!.render(
        <FloatingWindow
          id="navigation" title="НАВИГАЦИЯ" win={win} viewport={{ width: 1440, height: 900 }}
          onFocus={() => undefined} onClose={() => undefined} onMove={() => undefined}
          onResize={() => undefined} onScale={() => undefined}
        ><div>body</div></FloatingWindow>,
      );
    });
    const actions = Array.from(container!.querySelectorAll('.floating-window-actions button'))
      .map((button) => button.textContent);
    expect(actions).toEqual(['−', '+', '×']);
    expect(container!.querySelector('.floating-window-resize')).not.toBeNull();
  });

  it('calls scale/close callbacks without starting header drag', async () => {
    const onScale = vi.fn();
    const onClose = vi.fn();
    await act(async () => {
      root!.render(
        <FloatingWindow
          id="navigation" title="НАВИГАЦИЯ" win={win} viewport={{ width: 1440, height: 900 }}
          onFocus={() => undefined} onClose={onClose} onMove={() => undefined}
          onResize={() => undefined} onScale={onScale}
        ><div>body</div></FloatingWindow>,
      );
    });
    const buttons = Array.from(container!.querySelectorAll<HTMLButtonElement>('.floating-window-actions button'));
    await act(async () => { buttons[1].click(); });
    expect(onScale).toHaveBeenCalledWith(1.15);
    await act(async () => { buttons[0].click(); });
    expect(onScale).toHaveBeenLastCalledWith(1 / 1.15);
    await act(async () => { buttons[2].click(); });
    expect(onClose).toHaveBeenCalledTimes(1);
  });
});
