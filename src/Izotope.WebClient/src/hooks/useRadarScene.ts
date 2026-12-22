import { useEffect, useRef } from 'react';
import type { MutableRefObject } from 'react';
import { Application, Container, Graphics } from 'pixi.js';
import { MAX_ZOOM, zoomFromWheel, type PanOffset } from '../radar/panMath';

interface Options {
  drawRef: MutableRefObject<() => void>;
  zoomRef: MutableRefObject<number>;
  maxZoomRef?: MutableRefObject<number>;
  panRef?: MutableRefObject<PanOffset>;
  onPan?: (pan: PanOffset) => void;
  onZoomChange: (zoom: number) => void;
}

/** PixiJS-сцена глубокого космоса: init, resize, ticker и зум колесом. */
export function useRadarScene({
  drawRef, zoomRef, maxZoomRef, panRef, onPan, onZoomChange,
}: Options) {
  const wrapperRef = useRef<HTMLDivElement | null>(null);
  const canvasRef = useRef<HTMLCanvasElement | null>(null);
  const graphicsRef = useRef<Graphics | null>(null);
  const onZoomRef = useRef(onZoomChange);
  onZoomRef.current = onZoomChange;
  const onPanRef = useRef(onPan);
  onPanRef.current = onPan;

  useEffect(() => {
    const canvas = canvasRef.current;
    const wrapper = wrapperRef.current;
    if (!canvas || !wrapper) return;
    let disposed = false;
    let app: Application | null = null;
    let ro: ResizeObserver | null = null;

    const init = async () => {
      const instance = new Application();
      await instance.init({
        canvas,
        backgroundAlpha: 0,
        antialias: true,
        autoDensity: true,
        resolution: Math.min(2, window.devicePixelRatio || 1),
        width: Math.max(1, wrapper.clientWidth),
        height: Math.max(1, wrapper.clientHeight),
      });
      if (disposed) {
        instance.destroy(false, { children: true });
        return;
      }
      app = instance;
      const root = new Container();
      const graphics = new Graphics();
      root.addChild(graphics);
      instance.stage.addChild(root);
      graphicsRef.current = graphics;
      ro = new ResizeObserver(() => {
        if (app) app.renderer.resize(Math.max(1, wrapper.clientWidth), Math.max(1, wrapper.clientHeight));
      });
      ro.observe(wrapper);
      instance.ticker.add(() => drawRef.current());
    };

    init().catch(() => undefined);
    return () => {
      disposed = true;
      ro?.disconnect();
      graphicsRef.current = null;
      if (app) {
        app.destroy(false, { children: true });
        app = null;
      }
    };
  }, [drawRef]);

  useEffect(() => {
    const wrapper = wrapperRef.current;
    if (!wrapper) return;
    const onWheel = (event: WheelEvent) => {
      const target = event.target as Element | null;
      if (
        target
        && typeof target.closest === 'function'
        && target.closest('.radar-target-card, .radar-observer, .glyph-menu, .substance-tooltip, .floating-window:not([data-window-id="map"])')
      ) {
        return;
      }
      event.preventDefault();
      const current = zoomRef.current;
      const maxZoom = maxZoomRef?.current ?? MAX_ZOOM;
      const next = zoomFromWheel(current, event.deltaY, maxZoom);
      if (next === current) return;
      // Зум колесом к позиции курсора: мировая точка под курсором остаётся на месте.
      if (panRef && onPanRef.current && current > 0) {
        const rect = wrapper.getBoundingClientRect();
        const mx = event.clientX - rect.left;
        const my = event.clientY - rect.top;
        const baseCx = Math.max(0, rect.width) / 2;
        const baseCy = Math.max(0, rect.height) / 2;
        const factor = next / current;
        const pan = panRef.current;
        const nextPan = {
          x: pan.x * factor + (mx - baseCx) * (1 - factor),
          y: pan.y * factor + (my - baseCy) * (1 - factor),
        };
        panRef.current = nextPan;
        onPanRef.current(nextPan);
      }
      zoomRef.current = next;
      onZoomRef.current(next);
    };
    wrapper.addEventListener('wheel', onWheel, { passive: false });
    return () => wrapper.removeEventListener('wheel', onWheel);
  }, [zoomRef, maxZoomRef, panRef]);

  return { wrapperRef, canvasRef, graphicsRef };
}
