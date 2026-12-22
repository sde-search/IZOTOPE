import { act } from 'react';
import { createRoot } from 'react-dom/client';
import { afterEach, beforeEach, describe, expect, it, vi } from 'vitest';
import { PolarRadarCanvas } from './PolarRadarCanvas';

vi.mock('../hooks/useRadarScene', () => ({
  useRadarScene: () => ({
    wrapperRef: { current: null },
    canvasRef: { current: null },
    graphicsRef: { current: null },
  }),
}));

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

describe('PolarRadarCanvas toolbar', () => {
  it('has no КУРС/СКАНЕР/ОСМОТР mode buttons and keeps pan/reset controls', async () => {
    await act(async () => {
      root!.render(
        <PolarRadarCanvas
          snapshot={null}
          fuel={null}
          serverNow={() => Date.now()}
          onCourse={() => undefined}
          onHeading={() => undefined}
        />,
      );
    });
    const toolbar = container!.querySelector('.radar-toolbar');
    expect(toolbar).not.toBeNull();
    expect(toolbar!.querySelector('.radar-modes')).toBeNull();
    const labels = Array.from(toolbar!.querySelectorAll<HTMLButtonElement>('button'))
      .map((item) => item.textContent?.trim());
    expect(labels).not.toContain('КУРС');
    expect(labels).not.toContain('СКАНЕР');
    expect(labels).not.toContain('ОСМОТР');
    expect(labels).toContain('К КОРАБЛЮ');
    expect(labels).toContain('БЛИЖНИЙ');
    expect(labels).toContain('ПОКАЗАТЬ ОТКРЫТЫЕ');
    expect(container!.querySelector('.radar-scale-bar')).not.toBeNull();
    const viewport = container!.querySelector('.radar-viewport');
    expect(viewport?.className).not.toContain('mode-');
  });
});
