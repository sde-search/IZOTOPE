import { act, useRef, useState, type ReactNode } from 'react';
import { createRoot } from 'react-dom/client';
import { afterEach, beforeEach, describe, expect, it } from 'vitest';
import { ScannerPanel } from './ScannerPanel';
import { useRadarInteraction } from '../hooks/useRadarInteraction';
import { useAppStore } from '../store';
import type { PolarSnapshot } from '../api/types';
import type { RadarDragState, RadarTarget } from '../radar/radarTypes';
import { formatExact, formatUInt128 } from '../realtime/bigint';

const snapshot: PolarSnapshot = {
  serverUtc: '2026-01-01T00:00:00Z',
  currentTurn: 1,
  tickIntervalSeconds: 1,
  passiveRadius: 300,
  observer: {
    entityId: '33720',
    currentGlyph: 'g',
    inTransit: false,
    isDrifting: false,
    courseMode: 'idle',
    speed: 0,
    maxSpeed: 7,
    speedUnit: 'ед./ч',
    remainingDistance: '0',
    antenna: { mode: 'transmit', online: true, offlineUntilTurn: 0, listening: false, exposed: true },
  },
  scanner: {
    nearPassiveRadius: 300, baseRange360: 1000, maxBeamRange: 36000,
    minSectorDeg: 10, scannerPowerPercent: 100, pulseFuelCost: 100,
    cargoProtium: '9007199254740993', hasCargo: true, hasTank: true, effectivePulseFuelCost: '100',
  },
  activeScan: { active: false, pendingEchoes: 0 },
  contacts: [],
  waves: [],
  echoes: [],
};

let root: ReturnType<typeof createRoot> | null = null;
let container: HTMLDivElement | null = null;
const originalRect = HTMLElement.prototype.getBoundingClientRect;

beforeEach(() => {
  (globalThis as unknown as { IS_REACT_ACT_ENVIRONMENT: boolean }).IS_REACT_ACT_ENVIRONMENT = true;
  HTMLElement.prototype.getBoundingClientRect = () => ({
    left: 0, top: 0, right: 200, bottom: 200, width: 200, height: 200, x: 0, y: 0, toJSON: () => ({}),
  }) as DOMRect;
  container = document.createElement('div');
  document.body.appendChild(container);
  root = createRoot(container);
});

afterEach(async () => {
  if (root) await act(async () => root!.unmount());
  root = null;
  container?.remove();
  container = null;
  HTMLElement.prototype.getBoundingClientRect = originalRect;
});

function pointerEvent(x: number, y: number, button = 0, target?: Element) {
  return {
    button,
    clientX: x,
    clientY: y,
    pointerId: 1,
    target: target ?? null,
    preventDefault() {},
    stopPropagation() {},
    currentTarget: { setPointerCapture() {}, releasePointerCapture() {} },
  } as unknown as React.PointerEvent<HTMLDivElement>;
}

let probeApi: ReturnType<typeof useRadarInteraction>;

function CourseProbe({
  onHeading,
  children,
}: {
  onHeading: (deg: number, hours: number) => void;
  children?: ReactNode;
}) {
  const wrapperRef = useRef<HTMLDivElement | null>(null);
  const snapshotRef = useRef<PolarSnapshot | null>(snapshot);
  const viewportRef = useRef({ cx: 100, cy: 100, scale: 1, width: 200, height: 200, viewRange: 4000 });
  const pointerRef = useRef({ nx: 0, ny: 0 });
  const aimRef = useRef(0);
  const dragRef = useRef<RadarDragState | null>(null);
  const panRef = useRef({ x: 0, y: 0 });
  const hoverRef = useRef<{ glyph: string; x: number; y: number } | null>(null);
  const [, setTarget] = useState<RadarTarget | null>(null);
  const [, setDrag] = useState<RadarDragState | null>(null);
  const [, setHover] = useState<{ glyph: string; x: number; y: number } | null>(null);
  probeApi = useRadarInteraction({
    wrapperRef, snapshotRef, viewportRef, pointerRef, aimRef, dragRef, panRef,
    onPan: (pan) => { panRef.current = pan; },
    mode: 'course', busy: false, setTarget, setDrag, setHover, hoverRef,
    onHeading,
  });
  return <div ref={wrapperRef} style={{ width: 200, height: 200 }}>{children}</div>;
}


describe('radar pointer interaction', () => {
  it('course mode ignores pointer events on buttons/card and single click without drag, but real drag calls onHeading', async () => {
    const headingCalls: Array<[number, number]> = [];
    await act(async () => {
      root!.render(
        <CourseProbe onHeading={(deg, hours) => headingCalls.push([deg, hours])}>
          <div className="radar-target-card">
            <button className="target-spoiler-head">СОСТАВ</button>
            <button className="btn primary full">ПРОЛОЖИТЬ КУРС</button>
            <span id="card-child">child</span>
          </div>
        </CourseProbe>,
      );
    });
    const spoiler = container!.querySelector<HTMLButtonElement>('.target-spoiler-head')!;
    const courseBtn = container!.querySelector<HTMLButtonElement>('.btn.primary.full')!;
    const cardChild = container!.querySelector<HTMLElement>('#card-child')!;
    for (const element of [spoiler, courseBtn, cardChild]) {
      await act(async () => {
        probeApi.onPointerDown(pointerEvent(100, 100, 0, element));
        probeApi.onPointerUp(pointerEvent(160, 100, 0, element));
      });
    }
    expect(headingCalls).toHaveLength(0);

    await act(async () => {
      probeApi.onPointerDown(pointerEvent(10, 10, 0));
      probeApi.onPointerUp(pointerEvent(12, 12, 0));
    });
    expect(headingCalls).toHaveLength(0);

    await act(async () => {
      probeApi.onPointerDown(pointerEvent(120, 100, 0));
      probeApi.onPointerUp(pointerEvent(180, 100, 0));
    });
    expect(headingCalls).toHaveLength(1);
    expect(headingCalls[0][0]).toBe(0);
    expect(headingCalls[0][1]).toBeGreaterThan(0);
  });

  it('sector pointerup fixes aim and never calls sendPulse; right button pans camera', async () => {
    let api!: ReturnType<typeof useRadarInteraction>;
    const aimCalls: number[] = [];
    const pans: Array<{ x: number; y: number }> = [];
    const sendPulseCalls: unknown[] = [];
    const previousSendPulse = useAppStore.getState().sendPulse;
    useAppStore.setState({ sendPulse: async (...args: unknown[]) => { sendPulseCalls.push(args); return null; } });

    function Probe() {
      const wrapperRef = useRef<HTMLDivElement | null>(null);
      const snapshotRef = useRef<PolarSnapshot | null>(snapshot);
      const viewportRef = useRef({ cx: 100, cy: 100, scale: 1, width: 200, height: 200, viewRange: 4000 });
      const pointerRef = useRef({ nx: 0, ny: 0 });
      const aimRef = useRef(0);
      const dragRef = useRef<RadarDragState | null>(null);
      const panRef = useRef({ x: 0, y: 0 });
      const hoverRef = useRef<{ glyph: string; x: number; y: number } | null>(null);
      const [, setTarget] = useState<RadarTarget | null>(null);
      const [, setDrag] = useState<RadarDragState | null>(null);
      const [, setHover] = useState<{ glyph: string; x: number; y: number } | null>(null);
      api = useRadarInteraction({
        wrapperRef, snapshotRef, viewportRef, pointerRef, aimRef, dragRef, panRef,
        onPan: (pan) => { panRef.current = pan; pans.push(pan); },
        mode: 'sector', busy: false, setTarget, setDrag, setHover, hoverRef,
        onHeading: () => undefined, onAim: (deg) => aimCalls.push(deg),
      });
      return <div ref={wrapperRef} style={{ width: 200, height: 200 }} />;
    }

    await act(async () => root!.render(<Probe />));

    await act(async () => {
      api.onPointerDown(pointerEvent(100, 0, 0));
      api.onPointerUp(pointerEvent(100, 0, 0));
    });
    expect(aimCalls).toContain(270);
    expect(api.panning).toBe(false);
    expect(sendPulseCalls).toHaveLength(0);
    expect(pans).toHaveLength(0);

    await act(async () => {
      api.onPointerDown(pointerEvent(100, 100, 2));
      api.onPointerMove(pointerEvent(140, 70, 2));
      api.onPointerUp(pointerEvent(140, 70, 2));
    });
    expect(pans.at(-1)).toEqual({ x: 40, y: -30 });
    expect(api.panning).toBe(false);
    expect(sendPulseCalls).toHaveLength(0);
    await act(async () => { useAppStore.setState({ sendPulse: previousSendPulse }); });
  });

  it('СКАНИРОВАТЬ button sends pulse only on explicit click with selected sector', async () => {
    const calls: unknown[][] = [];
    const previous = useAppStore.getState();
    useAppStore.setState({
      selectedEntityId: '33720',
      radar: snapshot,
      pending: [],
      scanSession: null,
      timeOffsetMs: 0,
      scannerMode: 'sector',
      scannerSectorWidthDeg: 30,
      scannerAimDeg: 42,
      sendPulse: async (...args: unknown[]) => { calls.push(args); return null; },
    });
    await act(async () => root!.render(<ScannerPanel />));
    const button = container!.querySelector<HTMLButtonElement>('button.scanner-fire-btn')!;
    expect(button).not.toBeNull();
    expect(button.textContent).toContain('СКАНИРОВАТЬ 42° · ±15°');
    expect(calls).toHaveLength(0);
    await act(async () => { button.click(); });
    expect(calls).toHaveLength(1);
    expect(calls[0]).toEqual([27, 57]);
    await act(async () => {
      useAppStore.setState({
        selectedEntityId: previous.selectedEntityId,
        radar: previous.radar,
        pending: previous.pending,
        scanSession: previous.scanSession,
        scannerMode: previous.scannerMode,
        scannerSectorWidthDeg: previous.scannerSectorWidthDeg,
        scannerAimDeg: previous.scannerAimDeg,
        sendPulse: previous.sendPulse,
      });
    });
  });
});

function withScannerSnapshot(patch: Partial<PolarSnapshot>): PolarSnapshot {
  return {
    ...snapshot,
    scanner: { ...snapshot.scanner!, ...(patch.scanner ?? {}) },
    ...patch,
  };
}

describe('ScannerPanel cargo Protium 101 and active scan', () => {
  const substances = {
    '101': {
      ledgerId: '101', name: 'T1_Protium', tier: 'tier1', created: '1',
      free: '0', vault: '0', entropy: '0', balanced: false,
    },
  };

  it('shows cargo Protium 101 and effective pulse fuel cost with enabled fire button', async () => {
    const before = useAppStore.getState();
    useAppStore.setState({
      selectedEntityId: '33720',
      radar: snapshot,
      pending: [],
      scanSession: null,
      timeOffsetMs: 0,
      substancesById: substances,
    });
    await act(async () => root!.render(<ScannerPanel />));
    const text = container!.textContent ?? '';
    expect(text).toContain(`в трюме: ${formatUInt128('9007199254740993')}`);
    expect(text).toContain('Расход импульса: 100');
    const fuelSpans = Array.from(container!.querySelectorAll<HTMLElement>('.scanner-fuel-line > span'));
    expect(fuelSpans[0].title).toBe(formatExact('9007199254740993'));
    expect(fuelSpans[1].title).toBe(formatExact('100'));
    expect(container!.querySelector('.scanner-fuel-line .substance-name')?.textContent).toContain('T1_Protium');
    const button = container!.querySelector<HTMLButtonElement>('button.scanner-fire-btn')!;
    expect(button.disabled).toBe(false);
    expect(container!.querySelector('.scanner-warning')).toBeNull();
    expect(container!.querySelector('.scanner-aim-line')?.textContent).not.toContain('импульс');
    await act(async () => { useAppStore.setState(before); });
  });

  it('disables pulse without cargo hold or with insufficient cargo Protium', async () => {
    const before = useAppStore.getState();
    useAppStore.setState({
      selectedEntityId: '33720',
      radar: withScannerSnapshot({ scanner: { ...snapshot.scanner!, hasCargo: false, cargoProtium: '150' } }),
      pending: [],
      scanSession: null,
      substancesById: substances,
    });
    await act(async () => root!.render(<ScannerPanel />));
    let button = container!.querySelector<HTMLButtonElement>('button.scanner-fire-btn')!;
    expect(container!.querySelector('.scanner-warning')?.textContent).toContain('У объекта нет трюма');
    expect(button.disabled).toBe(true);

    await act(async () => {
      useAppStore.setState({
        radar: withScannerSnapshot({ scanner: { ...snapshot.scanner!, hasCargo: true, cargoProtium: '50', effectivePulseFuelCost: '100' } }),
      });
    });
    button = container!.querySelector<HTMLButtonElement>('button.scanner-fire-btn')!;
    expect(container!.querySelector('.scanner-warning')?.textContent)
      .toContain('Недостаточно Protium 101 в трюме (перекачайте из бака в трюм)');
    expect(button.disabled).toBe(true);
    await act(async () => { useAppStore.setState(before); });
  });

  it('shows countdown and open-results shortcut while activeScan is active', async () => {
    const before = useAppStore.getState();
    const expiresAtUtc = new Date(Date.now() + 5000).toISOString();
    useAppStore.setState({
      selectedEntityId: '33720',
      radar: withScannerSnapshot({
        scanner: { ...snapshot.scanner! },
        activeScan: {
          active: true, waveId: 9, kind: 'scan_pulse', angleStart: 0, angleEnd: 360,
          currentRadius: 100, maxRadius: 1000, expiresAtUtc, pendingEchoes: 2,
        },
      }),
      pending: [],
      scanSession: {
        entityId: '33720', waveId: 9, angleStart: 0, angleEnd: 360, maxRadius: 1000,
        cargoProtium: '50', fuelSpent: '100', results: [], localPending: false,
      },
      timeOffsetMs: 0,
      substancesById: substances,
    });
    await act(async () => root!.render(<ScannerPanel />));
    const button = container!.querySelector<HTMLButtonElement>('button.scanner-fire-btn')!;
    expect(button.disabled).toBe(true);
    expect(button.textContent).toContain('СКАНИРОВАНИЕ…');
    expect(button.textContent).toContain('ост.');
    const openBtn = container!.querySelector<HTMLButtonElement>('button.scanner-open-results')!;
    expect(openBtn.textContent).toContain('ОТКРЫТЬ РЕЗУЛЬТАТЫ');
    expect(useAppStore.getState().windows.scanResults.open).toBe(false);
    await act(async () => { openBtn.click(); });
    expect(useAppStore.getState().windows.scanResults.open).toBe(true);
    expect(openBtn).not.toBeNull();
    await act(async () => { useAppStore.setState(before); });
  });
});
