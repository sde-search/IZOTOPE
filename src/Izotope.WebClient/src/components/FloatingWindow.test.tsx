import { act } from 'react';
import { createRoot } from 'react-dom/client';
import { afterEach, beforeEach, describe, expect, it, vi } from 'vitest';
import { FloatingWindow } from './FloatingWindow';
import type { WindowState } from '../windows/WindowManager';

let root: ReturnType<typeof createRoot> | null = null;
let container: HTMLDivElement | null = null;

const win: WindowState = { open: true, x: 10, y: 50, width: 880, height: 640, zIndex: 1, scale: 1 };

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
  it('renders −, +, × and the resize handle at 100% scale', async () => {
    await act(async () => {
      root!.render(
        <FloatingWindow
          id="navigation" title="НАВИГАЦИЯ" win={win} viewport={{ width: 1440, height: 900 }}
          onFocus={() => undefined} onClose={() => undefined} onMove={() => undefined}
          onResize={() => undefined} onStepScale={() => undefined} onResetScale={() => undefined}
        ><div>body</div></FloatingWindow>,
      );
    });
    const actions = Array.from(container!.querySelectorAll('.floating-window-actions button'))
      .map((button) => button.textContent);
    expect(actions).toEqual(['−', '+', '×']);
    expect(container!.querySelector('.floating-window-resize')).not.toBeNull();
    const scaleRoot = container!.querySelector<HTMLElement>('.window-scale-root')!;
    expect(scaleRoot.getAttribute('data-scale')).toBe('1');
    expect(scaleRoot.style.zoom).toBe('1');
    expect(scaleRoot.parentElement?.classList.contains('floating-window-body')).toBe(true);
    expect(scaleRoot.querySelector('.floating-window-head')).toBeNull();
    expect(scaleRoot.querySelector('.floating-window-resize')).toBeNull();
    expect(container!.querySelector('.floating-window-body > .window-scale-root')).toBe(scaleRoot);
  });

  it('keeps scale root inside body and applies inline zoom/data-scale at 0.7, 1.0 and 1.3', async () => {
    for (const scale of [0.7, 1.0, 1.3]) {
      await act(async () => {
        root!.render(
          <FloatingWindow
            id="navigation" title="НАВИГАЦИЯ" win={{ ...win, scale }} viewport={{ width: 1440, height: 900 }}
            onFocus={() => undefined} onClose={() => undefined} onMove={() => undefined}
            onResize={() => undefined} onStepScale={() => undefined} onResetScale={() => undefined}
          ><div className="probe">body</div></FloatingWindow>,
        );
      });
      const body = container!.querySelector<HTMLElement>('.floating-window-body')!;
      const scaleRoot = container!.querySelector<HTMLElement>('.window-scale-root')!;
      expect(scaleRoot.parentElement).toBe(body);
      expect(scaleRoot.getAttribute('data-scale')).toBe(String(scale));
      expect(scaleRoot.style.zoom).toBe(String(scale));
      expect(scaleRoot.querySelector('.probe')).not.toBeNull();
      expect(body.querySelector('.floating-window-head')).toBeNull();
      expect(body.querySelector('.floating-window-resize')).toBeNull();
      expect(container!.querySelector('.floating-window-head .floating-window-title')?.textContent).toBe('НАВИГАЦИЯ');
      expect(container!.querySelector('.floating-window > .floating-window-resize')).not.toBeNull();
    }
  });

  it('calls scale/close callbacks without starting header drag or changing frame size', async () => {
    const onStepScale = vi.fn();
    const onResetScale = vi.fn();
    const onClose = vi.fn();
    const onMove = vi.fn();
    await act(async () => {
      root!.render(
        <FloatingWindow
          id="navigation" title="НАВИГАЦИЯ" win={win} viewport={{ width: 1440, height: 900 }}
          onFocus={() => undefined} onClose={onClose} onMove={onMove}
          onResize={() => undefined} onStepScale={onStepScale} onResetScale={onResetScale}
        ><div>body</div></FloatingWindow>,
      );
    });
    const section = container!.querySelector<HTMLElement>('.floating-window')!;
    expect(section.style.width).toBe('880px');
    expect(section.style.height).toBe('640px');
    const buttons = Array.from(container!.querySelectorAll<HTMLButtonElement>('.floating-window-actions button'));
    await act(async () => { buttons[1].click(); });
    expect(onStepScale).toHaveBeenCalledWith(0.1);
    await act(async () => { buttons[0].click(); });
    expect(onStepScale).toHaveBeenLastCalledWith(-0.1);
    expect(section.style.width).toBe('880px');
    expect(section.style.height).toBe('640px');
    expect(onMove).not.toHaveBeenCalled();
    expect(onResetScale).not.toHaveBeenCalled();
    expect(buttons.map((button) => button.textContent)).toEqual(['−', '+', '×']);
    await act(async () => { buttons[2].click(); });
    expect(onClose).toHaveBeenCalledTimes(1);
  });

  it('shows percent indicator and reset callback when content scale differs from 100%', async () => {
    const onResetScale = vi.fn();
    await act(async () => {
      root!.render(
        <FloatingWindow
          id="navigation" title="НАВИГАЦИЯ" win={{ ...win, scale: 1.2 }} viewport={{ width: 1440, height: 900 }}
          onFocus={() => undefined} onClose={() => undefined} onMove={() => undefined}
          onResize={() => undefined} onStepScale={() => undefined} onResetScale={onResetScale}
        ><div>body</div></FloatingWindow>,
      );
    });
    const scaleRoot = container!.querySelector<HTMLElement>('.window-scale-root')!;
    expect(scaleRoot.getAttribute('data-scale')).toBe('1.2');
    expect(scaleRoot.style.zoom).toBe('1.2');
    const indicator = container!.querySelector<HTMLButtonElement>('.window-scale-indicator')!;
    expect(indicator.textContent).toBe('120%');
    expect(indicator.title).toContain('100%');
    await act(async () => { indicator.click(); });
    expect(onResetScale).toHaveBeenCalledTimes(1);
  });

  it('disables − at 70% and + at 130%', async () => {
    const renderWith = async (scale: number) => {
      await act(async () => {
        root!.render(
          <FloatingWindow
            id="navigation" title="НАВИГАЦИЯ" win={{ ...win, scale }} viewport={{ width: 1440, height: 900 }}
            onFocus={() => undefined} onClose={() => undefined} onMove={() => undefined}
            onResize={() => undefined} onStepScale={() => undefined} onResetScale={() => undefined}
          ><div>body</div></FloatingWindow>,
        );
      });
    };
    await renderWith(0.7);
    let buttons = Array.from(container!.querySelectorAll<HTMLButtonElement>('.floating-window-actions button'));
    expect(buttons[0].textContent).toBe('−');
    expect(buttons[0].disabled).toBe(true);
    expect(buttons[1].textContent).toBe('+');
    expect(buttons[1].disabled).toBe(false);

    await renderWith(1.3);
    buttons = Array.from(container!.querySelectorAll<HTMLButtonElement>('.floating-window-actions button'));
    expect(buttons[0].disabled).toBe(false);
    expect(buttons[1].disabled).toBe(true);
  });

  it('renders entity badge beside unchanged title with icon, name and tag', async () => {
    await act(async () => {
      root!.render(
        <FloatingWindow
          id="scanner" title="СКАНЕР" win={win} viewport={{ width: 1440, height: 900 }}
          entityBadge={{ entityId: '34099', name: 'Межзвездный сканер', tag: 'МОДУЛЬ · СТАТИЧЕН' }}
          onFocus={() => undefined} onClose={() => undefined} onMove={() => undefined}
          onResize={() => undefined} onStepScale={() => undefined} onResetScale={() => undefined}
        ><div>body</div></FloatingWindow>,
      );
    });
    expect(container!.querySelector('.floating-window-title')?.textContent).toBe('СКАНЕР');
    const badge = container!.querySelector('.floating-window-entity')!;
    expect(badge).not.toBeNull();
    expect(badge.getAttribute('title')).toBe('Межзвездный сканер · МОДУЛЬ · СТАТИЧЕН');
    const icon = container!.querySelector<HTMLImageElement>('.floating-window-entity-icon')!;
    expect(icon.getAttribute('src')).toBe('/api/icon/34099');
    expect(icon.width).toBe(18);
    expect(container!.querySelector('.floating-window-entity-name')?.textContent).toBe('Межзвездный сканер');
    expect(container!.querySelector('.floating-window-entity-tag')?.textContent).toBe('МОДУЛЬ · СТАТИЧЕН');
    expect(Array.from(container!.querySelectorAll('.floating-window-actions button')).map((b) => b.textContent))
      .toEqual(['−', '+', '×']);
  });

  it('forwards antenna data attributes and maps −/+ to camera zoom without CSS zoom for map', async () => {
    const onStep = vi.fn();
    const onReset = vi.fn();
    await act(async () => {
      root!.render(
        <FloatingWindow
          id="antenna" title="АНТЕННА" win={win} viewport={{ width: 1440, height: 900 }}
          attrs={{ 'data-antenna-mode': 'receive', 'data-antenna-online': 'true', 'data-antenna-rebuilding': 'false' }}
          onFocus={() => undefined} onClose={() => undefined} onMove={() => undefined}
          onResize={() => undefined} onStepScale={() => undefined} onResetScale={() => undefined}
        ><div>antenna</div></FloatingWindow>,
      );
    });
    const antenna = container!.querySelector<HTMLElement>('.floating-window')!;
    expect(antenna.getAttribute('data-window-id')).toBe('antenna');
    expect(antenna.getAttribute('data-antenna-mode')).toBe('receive');
    expect(antenna.getAttribute('data-antenna-online')).toBe('true');
    expect(antenna.getAttribute('data-antenna-rebuilding')).toBe('false');

    await act(async () => {
      root!.render(
        <FloatingWindow
          id="map" title="КАРТА" win={win} viewport={{ width: 1440, height: 900 }}
          disableContentZoom
          zoomOverride={{
            value: 2, min: 0.3, max: 64, onStep, onReset, format: (value) => `×${value.toFixed(2)}`,
          }}
          onFocus={() => undefined} onClose={() => undefined} onMove={() => undefined}
          onResize={() => undefined} onStepScale={() => undefined} onResetScale={() => undefined}
        ><div className="probe">map</div></FloatingWindow>,
      );
    });
    const scaleRoot = container!.querySelector<HTMLElement>('.window-scale-root')!;
    expect(scaleRoot.style.zoom).toBe('');
    expect(scaleRoot.getAttribute('data-scale')).toBe('1');
    const buttons = Array.from(container!.querySelectorAll<HTMLButtonElement>('.floating-window-actions button'));
    expect(buttons.map((button) => button.textContent)).toEqual(['−', '+', '×2.00', '×']);
    await act(async () => { buttons[1].click(); });
    expect(onStep).toHaveBeenCalledWith(1);
    await act(async () => { buttons[0].click(); });
    expect(onStep).toHaveBeenLastCalledWith(-1);
    await act(async () => { buttons[2].click(); });
    expect(onReset).toHaveBeenCalledTimes(1);
  });
});
