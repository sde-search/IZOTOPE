import { act, useRef, useState, type Dispatch, type ReactNode, type SetStateAction } from 'react';
import { createRoot } from 'react-dom/client';
import { afterEach, beforeEach, describe, expect, it } from 'vitest';
import { ScannerPanel } from './ScannerPanel';
import { useRadarInteraction } from '../hooks/useRadarInteraction';
import { useAppStore } from '../store';
import type { PolarContact, PolarSnapshot } from '../api/types';
import type { RadarDragState, RadarHoverState, RadarTarget } from '../radar/radarTypes';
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

const contactAtZero: PolarContact = {
  entityId: '33721',
  glyph: 'g-contact',
  bearingDeg: 0,
  distance: 50,
  explored: true,
  kind: 'Star',
  source: 'charted',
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

function pointerEvent(x: number, y: number, button = 0, target?: Element, shiftKey = false) {
  return {
    button,
    clientX: x,
    clientY: y,
    pointerId: 1,
    shiftKey,
    target: target ?? null,
    preventDefault() {},
    stopPropagation() {},
    currentTarget: { setPointerCapture() {}, releasePointerCapture() {} },
  } as unknown as React.PointerEvent<HTMLDivElement>;
}

let probeApi: ReturnType<typeof useRadarInteraction>;
let probeDrag: RadarDragState | null = null;
let probeDragHistory: Array<RadarDragState | null> = [];
let probeTarget: RadarTarget | null = null;
let probePan = { x: 0, y: 0 };

function CourseProbe({
  scannerOpen = false,
  busy = false,
  onPointCourse,
  onAim,
  snapshotValue = snapshot,
  children,
}: {
  scannerOpen?: boolean;
  busy?: boolean;
  onPointCourse: (bearingMillideg: number, distance: number) => void;
  onAim?: (deg: number) => void;
  snapshotValue?: PolarSnapshot;
  children?: ReactNode;
}) {
  const wrapperRef = useRef<HTMLDivElement | null>(null);
  const snapshotRef = useRef<PolarSnapshot | null>(snapshotValue);
  snapshotRef.current = snapshotValue;
  const viewportRef = useRef({ cx: 100, cy: 100, scale: 1, width: 200, height: 200, viewRange: 4000 });
  const pointerRef = useRef({ nx: 0, ny: 0 });
  const aimRef = useRef(0);
  const dragRef = useRef<RadarDragState | null>(null);
  const panRef = useRef({ x: 0, y: 0 });
  const hoverRef = useRef<RadarHoverState | null>(null);
  const [, setTargetState] = useState<RadarTarget | null>(null);
  const [, setDragState] = useState<RadarDragState | null>(null);
  const [, setHover] = useState<RadarHoverState | null>(null);
  const setTarget = (target: RadarTarget | null) => {
    probeTarget = target;
    setTargetState(target);
  };
  const setDrag: Dispatch<SetStateAction<RadarDragState | null>> = (action) => {
    setDragState((prev) => {
      const next = typeof action === 'function' ? action(prev) : action;
      probeDrag = next;
      probeDragHistory.push(next);
      dragRef.current = next;
      return next;
    });
  };
  probeApi = useRadarInteraction({
    wrapperRef, snapshotRef, viewportRef, pointerRef, aimRef, dragRef, panRef,
    onPan: (pan) => { panRef.current = pan; probePan = pan; },
    scannerOpen, busy, setTarget, setDrag, setHover, hoverRef,
    onPointCourse, onAim,
  });
  return <div ref={wrapperRef} style={{ width: 200, height: 200 }}>{children}</div>;
}

describe('radar pointer interaction', () => {
  it('opens target card on contact click, ignores buttons/card, and Shift+click/drag sends point course', async () => {
    const pointCalls: Array<[number, number]> = [];
    const aimCalls: number[] = [];
    const snapshotWithContact: PolarSnapshot = { ...snapshot, contacts: [contactAtZero] };
    probeDrag = null;
    probeDragHistory = [];
    probeTarget = null;

    await act(async () => {
      root!.render(
        <CourseProbe
          scannerOpen={false}
          snapshotValue={snapshotWithContact}
          onPointCourse={(bearingMillideg, distance) => pointCalls.push([bearingMillideg, distance])}
          onAim={(deg) => aimCalls.push(deg)}
        >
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
    expect(pointCalls).toHaveLength(0);

    // Клик по контакту (bearing 0, distance 50 → экран 150,100) открывает карточку цели.
    await act(async () => {
      probeApi.onPointerDown(pointerEvent(150, 100, 0));
      probeApi.onPointerUp(pointerEvent(150, 100, 0));
    });
    expect(probeTarget).toMatchObject({ kind: 'contact', entityId: '33721', glyph: 'g-contact' });
    expect(pointCalls).toHaveLength(0);
    expect(aimCalls).toHaveLength(0);

    // Shift обходит hit-test контактов: Shift+клик по контакту — точка курса, а не карточка цели.
    probeTarget = null;
    await act(async () => {
      probeApi.onPointerDown(pointerEvent(150, 100, 0, undefined, true));
      probeApi.onPointerUp(pointerEvent(150, 100, 0, undefined, true));
    });
    expect(probeTarget).toBeNull();
    expect(pointCalls).toHaveLength(1);
    expect(pointCalls[0]).toEqual([0, 50]);
    expect(probeDrag).toBeNull();

    // Одиночный клик и drag без Shift при закрытом сканере — no-op.
    await act(async () => {
      probeApi.onPointerDown(pointerEvent(10, 10, 0));
      probeApi.onPointerUp(pointerEvent(12, 12, 0));
      probeApi.onPointerDown(pointerEvent(120, 100, 0));
      probeApi.onPointerUp(pointerEvent(180, 100, 0));
    });
    expect(pointCalls).toHaveLength(1);
    expect(aimCalls).toHaveLength(0);
    expect(probeDrag).toBeNull();

    // Shift+клик без движения тоже шлёт точку курса (блокировка moved<6 снята).
    await act(async () => {
      probeApi.onPointerDown(pointerEvent(120, 100, 0, undefined, true));
      probeApi.onPointerUp(pointerEvent(122, 102, 0, undefined, true));
    });
    expect(pointCalls).toHaveLength(2);
    expect(pointCalls[1][0]).toBeGreaterThan(0);
    expect(pointCalls[1][1]).toBe(22);

    // Shift+drag: подпись drag обновляется, на отпускании уходит точка (азимут/дистанция).
    await act(async () => {
      probeApi.onPointerDown(pointerEvent(120, 100, 0, undefined, true));
      probeApi.onPointerMove(pointerEvent(150, 100, 0, undefined, true));
      probeApi.onPointerMove(pointerEvent(180, 100, 0, undefined, true));
    });
    const activeDrag = probeDrag as RadarDragState | null;
    expect(activeDrag?.mode).toBe('point');
    expect(activeDrag?.bearingDeg).toBe(0);
    expect(activeDrag?.bearingMillideg).toBe(0);
    expect(activeDrag?.distance).toBe(80);
    expect(probeDragHistory.some((item) => item?.mode === 'point' && item.bearingDeg === 0)).toBe(true);
    await act(async () => {
      probeApi.onPointerUp(pointerEvent(180, 100, 0, undefined, true));
    });
    expect(pointCalls).toHaveLength(3);
    expect(pointCalls[2]).toEqual([0, 80]);
    expect(probeDrag).toBeNull();
  });

  it('Shift+hover previews destination point and inTransit only shows hint without sending', async () => {
    const pointCalls: Array<[number, number]> = [];
    probeDrag = null;
    probeDragHistory = [];
    await act(async () => {
      root!.render(
        <CourseProbe
          scannerOpen={false}
          onPointCourse={(bearingMillideg, distance) => pointCalls.push([bearingMillideg, distance])}
        />,
      );
    });
    await act(async () => {
      probeApi.onPointerMove(pointerEvent(150, 100, 0, undefined, true));
    });
    expect((probeDrag as RadarDragState | null)?.mode).toBe('point');
    expect((probeDrag as RadarDragState | null)?.bearingMillideg).toBe(0);
    expect((probeDrag as RadarDragState | null)?.distance).toBe(50);
    await act(async () => {
      probeApi.onPointerMove(pointerEvent(150, 100, 0));
    });
    expect(probeDrag).toBeNull();

    const inTransitSnapshot: PolarSnapshot = {
      ...snapshot,
      observer: { ...snapshot.observer, inTransit: true, courseMode: 'target', targetGlyph: 'g-target' },
    };
    await act(async () => {
      root!.render(
        <CourseProbe
          scannerOpen={false}
          snapshotValue={inTransitSnapshot}
          onPointCourse={(bearingMillideg, distance) => pointCalls.push([bearingMillideg, distance])}
        />,
      );
    });
    await act(async () => {
      probeApi.onPointerDown(pointerEvent(150, 100, 0, undefined, true));
      probeApi.onPointerUp(pointerEvent(150, 100, 0, undefined, true));
    });
    expect(pointCalls).toHaveLength(0);
    expect(probeApi.shiftHint).toContain('в пути');
  });

  it('scannerOpen: drag on empty space only aims, never sends pulse/heading; right button pans camera', async () => {
    const aimCalls: number[] = [];
    const pointCalls: Array<[number, number]> = [];
    const sendPulseCalls: unknown[] = [];
    probePan = { x: 0, y: 0 };
    const before = useAppStore.getState();
    useAppStore.setState({ sendPulse: async (...args: unknown[]) => { sendPulseCalls.push(args); return null; } });

    await act(async () => {
      root!.render(
        <CourseProbe
          scannerOpen
          onPointCourse={(bearingMillideg, distance) => pointCalls.push([bearingMillideg, distance])}
          onAim={(deg) => aimCalls.push(deg)}
        />,
      );
    });
    // ЛКМ по пустому при открытом сканере ведёт луч: pointerdown (100,0) = 270°, move (200,100) = 0°, up (0,100) = 180°.
    await act(async () => {
      probeApi.onPointerDown(pointerEvent(100, 0, 0));
      probeApi.onPointerMove(pointerEvent(200, 100, 0));
      probeApi.onPointerUp(pointerEvent(0, 100, 0));
    });
    expect(aimCalls).toContain(270);
    expect(aimCalls).toContain(0);
    expect(aimCalls).toContain(180);
    expect(pointCalls).toHaveLength(0);
    expect(sendPulseCalls).toHaveLength(0);
    expect(probeApi.panning).toBe(false);

    // Shift+drag при открытом сканере — это курс, а не прицел.
    const aimCount = aimCalls.length;
    await act(async () => {
      probeApi.onPointerDown(pointerEvent(120, 100, 0, undefined, true));
      probeApi.onPointerUp(pointerEvent(180, 100, 0, undefined, true));
    });
    expect(pointCalls).toHaveLength(1);
    expect(pointCalls[0]).toEqual([0, 80]);
    expect(aimCalls).toHaveLength(aimCount);
    expect(sendPulseCalls).toHaveLength(0);

    await act(async () => {
      probeApi.onPointerDown(pointerEvent(100, 100, 2));
      probeApi.onPointerMove(pointerEvent(140, 70, 2));
      probeApi.onPointerUp(pointerEvent(140, 70, 2));
    });
    expect(probePan).toEqual({ x: 40, y: -30 });
    expect(probeApi.panning).toBe(false);
    expect(sendPulseCalls).toHaveLength(0);
    await act(async () => { useAppStore.setState(before); });
  });

  it('contact click opens target even when busy, but busy blocks aim and Shift+drag course', async () => {
    const aimCalls: number[] = [];
    const pointCalls: Array<[number, number]> = [];
    probeTarget = null;
    probeDrag = null;
    const snapshotWithContact: PolarSnapshot = { ...snapshot, contacts: [contactAtZero] };
    await act(async () => {
      root!.render(
        <CourseProbe
          scannerOpen
          busy
          snapshotValue={snapshotWithContact}
          onPointCourse={(bearingMillideg, distance) => pointCalls.push([bearingMillideg, distance])}
          onAim={(deg) => aimCalls.push(deg)}
        />,
      );
    });
    await act(async () => {
      probeApi.onPointerDown(pointerEvent(150, 100, 0));
      probeApi.onPointerUp(pointerEvent(150, 100, 0));
    });
    expect(probeTarget).toMatchObject({ kind: 'contact', glyph: 'g-contact' });
    expect(pointCalls).toHaveLength(0);
    expect(aimCalls).toHaveLength(0);

    // busy: aim-drag по пустому и Shift+drag не запускаются.
    await act(async () => {
      probeApi.onPointerDown(pointerEvent(100, 0, 0));
      probeApi.onPointerMove(pointerEvent(200, 100, 0));
      probeApi.onPointerUp(pointerEvent(0, 100, 0));
      probeApi.onPointerDown(pointerEvent(120, 100, 0, undefined, true));
      probeApi.onPointerUp(pointerEvent(180, 100, 0, undefined, true));
    });
    expect(aimCalls).toHaveLength(0);
    expect(pointCalls).toHaveLength(0);
    expect(probeDrag).toBeNull();
  });

  it('onPointerCancel resets point/aim drag and panning without calling onPointCourse or onAim', async () => {
    const aimCalls: number[] = [];
    const pointCalls: Array<[number, number]> = [];
    probeDrag = null;
    await act(async () => {
      root!.render(
        <CourseProbe
          scannerOpen
          onPointCourse={(bearingMillideg, distance) => pointCalls.push([bearingMillideg, distance])}
          onAim={(deg) => aimCalls.push(deg)}
        />,
      );
    });

    // Отмена курса (Shift+drag) не шлёт onHeading и сбрасывает drag.
    await act(async () => {
      probeApi.onPointerDown(pointerEvent(120, 100, 0, undefined, true));
      probeApi.onPointerMove(pointerEvent(180, 100, 0, undefined, true));
    });
    expect((probeDrag as RadarDragState | null)?.mode).toBe('point');
    await act(async () => {
      probeApi.onPointerCancel(pointerEvent(180, 100, 0, undefined, true));
    });
    expect(pointCalls).toHaveLength(0);
    expect(probeDrag).toBeNull();

    // Отмена прицела: после pointerdown (aim уже зафиксирован) cancel не шлёт новый onAim.
    await act(async () => {
      probeApi.onPointerDown(pointerEvent(100, 0, 0));
    });
    const aimAfterDown = aimCalls.length;
    expect(aimAfterDown).toBeGreaterThan(0);
    await act(async () => {
      probeApi.onPointerCancel(pointerEvent(100, 0, 0));
    });
    expect(aimCalls).toHaveLength(aimAfterDown);
    expect(pointCalls).toHaveLength(0);

    // Отмена панорамирования сбрасывает panning.
    await act(async () => {
      probeApi.onPointerDown(pointerEvent(100, 100, 2));
    });
    expect(probeApi.panning).toBe(true);
    await act(async () => {
      probeApi.onPointerCancel(pointerEvent(100, 100, 2));
    });
    expect(probeApi.panning).toBe(false);
  });

  it('contact click opens target also when scanner window is open and does not start aim', async () => {
    const aimCalls: number[] = [];
    const pointCalls: Array<[number, number]> = [];
    probeTarget = null;
    const snapshotWithContact: PolarSnapshot = { ...snapshot, contacts: [contactAtZero] };
    await act(async () => {
      root!.render(
        <CourseProbe
          scannerOpen
          snapshotValue={snapshotWithContact}
          onPointCourse={(bearingMillideg, distance) => pointCalls.push([bearingMillideg, distance])}
          onAim={(deg) => aimCalls.push(deg)}
        />,
      );
    });
    await act(async () => {
      probeApi.onPointerDown(pointerEvent(150, 100, 0));
      probeApi.onPointerUp(pointerEvent(150, 100, 0));
    });
    expect(probeTarget).toMatchObject({ kind: 'contact', glyph: 'g-contact' });
    expect(aimCalls).toHaveLength(0);
    expect(pointCalls).toHaveLength(0);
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
    await act(async () => { useAppStore.setState(previous); });
  });

  it('ScannerPanel has no mode buttons/radar-modes, handles angle draft safely and fires only on click', async () => {
    const before = useAppStore.getState();
    const pulseCalls: unknown[][] = [];
    useAppStore.setState({
      selectedEntityId: '33720',
      radar: snapshot,
      pending: [],
      scanSession: null,
      timeOffsetMs: 0,
      scannerSectorWidthDeg: 30,
      scannerAimDeg: 0,
      sendPulse: async (...args: unknown[]) => { pulseCalls.push(args); return null; },
    });
    await act(async () => root!.render(<ScannerPanel />));
    expect(container!.querySelector('.radar-modes')).toBeNull();
    const labels = Array.from(container!.querySelectorAll<HTMLButtonElement>('button'))
      .map((item) => item.textContent?.trim());
    expect(labels).not.toContain('КУРС');
    expect(labels).not.toContain('СКАНЕР');
    expect(labels).not.toContain('ОСМОТР');

    const input = container!.querySelector<HTMLInputElement>('input[aria-label="Угол прицела сканера"]')!;
    expect(input).not.toBeNull();
    expect(input.min).toBe('0');
    expect(input.max).toBe('359');
    const setter = Object.getOwnPropertyDescriptor(HTMLInputElement.prototype, 'value')!.set!;
    const typeAngle = async (value: string) => {
      await act(async () => {
        setter.call(input, value);
        input.dispatchEvent(new Event('input', { bubbles: true }));
      });
    };

    // Пустое промежуточное значение не падает и не меняет store.
    await typeAngle('');
    expect(input.value).toBe('');
    expect(useAppStore.getState().scannerAimDeg).toBe(0);
    expect(container!.textContent).toContain('Прицел 0°');

    await typeAngle('123');
    expect(useAppStore.getState().scannerAimDeg).toBe(123);
    expect(container!.textContent).toContain('Прицел 123°');
    let button = container!.querySelector<HTMLButtonElement>('button.scanner-fire-btn')!;
    expect(button.textContent).toContain('СКАНИРОВАТЬ 123° · ±15°');
    expect(pulseCalls).toHaveLength(0);

    // Отрицательное и >359 не применяются и не заворачиваются модулем.
    await typeAngle('-5');
    expect(useAppStore.getState().scannerAimDeg).toBe(123);
    expect(container!.textContent).toContain('Прицел 123°');
    await typeAngle('400');
    expect(useAppStore.getState().scannerAimDeg).toBe(123);
    expect(container!.textContent).toContain('Прицел 123°');
    expect(input.value).toBe('400');
    expect(pulseCalls).toHaveLength(0);

    // Явный клик «СКАНИРОВАТЬ» шлёт импульс по текущему aim=123 и ширине 30.
    button = container!.querySelector<HTMLButtonElement>('button.scanner-fire-btn')!;
    await act(async () => { button.click(); });
    expect(pulseCalls).toHaveLength(1);
    expect(pulseCalls[0]).toEqual([108, 138]);
    await act(async () => { useAppStore.setState(before); });
  });

  it('shows flagship fuel source explicitly for interstellar scanner module', async () => {
    const before = useAppStore.getState();
    const interstellar = {
      available: true, reason: null, requiresIdle: true, baseRange360: 400000, maxBeamRange: 2500000,
      waveSpeedUnitsPerSec: 30000, pulseSubstanceId: 101, pulseCost: '200', pulseCostMultiplier: 2,
      availableProtium: '500', resourceSource: 'flagship_cargo',
    };
    const substances = {
      '101': {
        ledgerId: '101', name: 'T1_Protium', tier: 'tier1', created: '1',
        free: '0', vault: '0', entropy: '0', balanced: false,
      },
    };
    useAppStore.setState({
      selectedEntityId: '34099',
      radar: withScannerSnapshot({ scanner: { ...snapshot.scanner!, interstellar } }),
      pending: [],
      scanSession: null,
      timeOffsetMs: 0,
      scannerBand: 'interstellar',
      scannerSectorWidthDeg: 360,
      scannerAimDeg: 0,
      substancesById: substances,
      sessionMe: { playerId: '1001', displayName: 'Пилот', shipEntityId: '33720', keyPrefix: 'izo_' },
      objects: [
        {
          id: '33720', name: 'SHP-26XR', displayName: 'SHP-26XR', templateName: 'Ship',
          blueprintId: null, glyph: 'g', isShip: true, hasAi: false, hasMining: false,
          hasCargo: true, hasSpeed: true, mechanics: ['cargo'],
        },
        {
          id: '34099', name: 'Межзвездный сканер', displayName: 'Межзвездный сканер', templateName: 'ShipModule',
          blueprintId: 'bp_lab_n_16e638bb', glyph: 'g2', isShip: false, hasAi: false, hasMining: false,
          hasCargo: false, hasSpeed: false, mechanics: ['scan'],
        },
      ] as never,
    });
    await act(async () => root!.render(<ScannerPanel />));
    const text = container!.textContent ?? '';
    expect(text).toContain('Топливо списывается из трюма флагмана:');
    expect(text).toContain('SHP-26XR');
    expect(text).toContain('нужно 200 / доступно 500');
    const flagship = container!.querySelector('.scanner-flagship-source');
    expect(flagship?.querySelector('img')?.getAttribute('src')).toBe('/api/icon/33720');
    expect(useAppStore.getState().scannerBand).toBe('interstellar');
    await act(async () => { useAppStore.setState(before); });
  });

  it('shows mounted module names from interstellar profile', async () => {
    const before = useAppStore.getState();
    const substances = {
      '101': {
        ledgerId: '101', name: 'T1_Protium', tier: 'tier1', created: '1',
        free: '0', vault: '0', entropy: '0', balanced: false,
      },
    };
    const interstellar = {
      available: true, reason: null, requiresIdle: true, baseRange360: 400000, maxBeamRange: 2500000,
      waveSpeedUnitsPerSec: 30000, pulseSubstanceId: 101, pulseCost: '200', pulseCostMultiplier: 2,
      availableProtium: '500', resourceSource: 'cargo', mountedModuleNames: ['Межзвездный сканер'],
    };
    useAppStore.setState({
      selectedEntityId: '33720',
      radar: withScannerSnapshot({ scanner: { ...snapshot.scanner!, interstellar } }),
      pending: [], scanSession: null, timeOffsetMs: 0,
      scannerBand: 'interstellar', scannerSectorWidthDeg: 360, scannerAimDeg: 0,
      substancesById: substances,
    });
    await act(async () => root!.render(<ScannerPanel />));
    expect(container!.querySelector('.scanner-mounted-line')?.textContent)
      .toBe('Модуль на борту: Межзвездный сканер');
    await act(async () => { useAppStore.setState(before); });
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

  it('interstellar band shows scan range and x2 price, and blocks unavailable or in-transit pulses', async () => {
    const before = useAppStore.getState();
    const pulseCalls: unknown[][] = [];
    const interstellar = {
      available: true, reason: null, requiresIdle: true, baseRange360: 400000, maxBeamRange: 2500000,
      waveSpeedUnitsPerSec: 30000, pulseSubstanceId: 101, pulseCost: '200', pulseCostMultiplier: 2,
      availableProtium: '500', resourceSource: 'cargo',
    };
    useAppStore.setState({
      selectedEntityId: '33720',
      radar: withScannerSnapshot({ scanner: { ...snapshot.scanner!, interstellar } }),
      pending: [],
      scanSession: null,
      timeOffsetMs: 0,
      scannerBand: 'system',
      scannerSectorWidthDeg: 360,
      scannerAimDeg: 0,
      substancesById: substances,
      sendPulse: async (...args: unknown[]) => { pulseCalls.push(args); return null; },
    });
    await act(async () => root!.render(<ScannerPanel />));
    const interButton = Array.from(container!.querySelectorAll<HTMLButtonElement>('.scanner-band-toggle button'))
      .find((item) => item.textContent?.includes('МЕЖЗВЁЗДНЫЙ'))!;
    await act(async () => { interButton.click(); });
    expect(useAppStore.getState().scannerBand).toBe('interstellar');
    const text = container!.textContent ?? '';
    expect(text).toContain('МЕЖЗВЁЗДНЫЙ · Круг 360° → дальность 400 000 ед.');
    expect(text).toContain('скорость 30 000 ед./с · ×2');
    expect(text).toContain('Цена межзвёздного импульса (×2): 200');
    expect(text).toContain('Protium');
    let button = container!.querySelector<HTMLButtonElement>('button.scanner-fire-btn')!;
    expect(button.textContent).toContain('МЕЖЗВЁЗДНЫЙ 360°');
    expect(button.disabled).toBe(false);
    await act(async () => { button.click(); });
    expect(pulseCalls).toHaveLength(1);
    expect(pulseCalls[0]).toEqual([0, 360]);

    await act(async () => {
      useAppStore.setState({
        radar: withScannerSnapshot({ scanner: { ...snapshot.scanner!, interstellar: { ...interstellar, available: false, reason: 'no_useful_mass', baseRange360: 0, maxBeamRange: 0 } } }),
      });
    });
    button = container!.querySelector<HTMLButtonElement>('button.scanner-fire-btn')!;
    expect(button.disabled).toBe(true);
    expect(container!.querySelector('.scanner-warning')?.textContent).toContain('нулевая полезная масса свойства scan');

    await act(async () => {
      const base = useAppStore.getState().radar!;
      useAppStore.setState({
        radar: {
          ...base,
          scanner: { ...base.scanner!, interstellar },
          observer: { ...base.observer, inTransit: true },
        },
      });
    });
    button = container!.querySelector<HTMLButtonElement>('button.scanner-fire-btn')!;
    expect(button.disabled).toBe(true);
    expect(container!.querySelector('.scanner-warning')?.textContent).toContain('только на стоянке');

    await act(async () => { useAppStore.setState(before); });
  });

  it('shows flagship fuel source explicitly for interstellar scanner module', async () => {
    const before = useAppStore.getState();
    const interstellar = {
      available: true, reason: null, requiresIdle: true, baseRange360: 400000, maxBeamRange: 2500000,
      waveSpeedUnitsPerSec: 30000, pulseSubstanceId: 101, pulseCost: '200', pulseCostMultiplier: 2,
      availableProtium: '500', resourceSource: 'flagship_cargo',
    };
    useAppStore.setState({
      selectedEntityId: '34099',
      radar: withScannerSnapshot({ scanner: { ...snapshot.scanner!, interstellar } }),
      pending: [],
      scanSession: null,
      timeOffsetMs: 0,
      scannerBand: 'interstellar',
      scannerSectorWidthDeg: 360,
      scannerAimDeg: 0,
      substancesById: substances,
      sessionMe: { playerId: '1001', displayName: 'Пилот', shipEntityId: '33720', keyPrefix: 'izo_' },
      objects: [
        {
          id: '33720', name: 'SHP-26XR', displayName: 'SHP-26XR', templateName: 'Ship',
          blueprintId: null, glyph: 'g', isShip: true, hasAi: false, hasMining: false,
          hasCargo: true, hasSpeed: true, mechanics: ['cargo'],
        },
        {
          id: '34099', name: 'Межзвездный сканер', displayName: 'Межзвездный сканер', templateName: 'ShipModule',
          blueprintId: 'bp_lab_n_16e638bb', glyph: 'g2', isShip: false, hasAi: false, hasMining: false,
          hasCargo: false, hasSpeed: false, mechanics: ['scan'],
        },
      ] as never,
    });
    await act(async () => root!.render(<ScannerPanel />));
    const text = container!.textContent ?? '';
    expect(text).toContain('Топливо списывается из трюма флагмана:');
    expect(text).toContain('SHP-26XR');
    expect(text).toContain('нужно 200 / доступно 500');
    const flagship = container!.querySelector('.scanner-flagship-source');
    expect(flagship?.querySelector('img')?.getAttribute('src')).toBe('/api/icon/33720');
    expect(useAppStore.getState().scannerBand).toBe('interstellar');
    await act(async () => { useAppStore.setState(before); });
  });
});
describe('Planet landing hit-test priority', () => {
  it('opens planet at ship center when landed, otherwise own ship', async () => {
    probeTarget = null;
    const shipsContact: PolarContact = {
      entityId: '33720', glyph: 'g-self', bearingDeg: 0, distance: 0,
      explored: true, kind: 'PlayerShip', source: 'own', name: 'SHP-26XR',
    };
    const planetContact: PolarContact = {
      entityId: '40', glyph: 'g-planet', bearingDeg: 0, distance: 0,
      explored: true, kind: 'RockyPlanet', source: 'charted', name: 'Луна-7',
    };
    const landedSnapshot: PolarSnapshot = {
      ...snapshot,
      observer: {
        ...snapshot.observer,
        planetStatus: 'landed', planetId: '40', planetName: 'Луна-7',
      },
      contacts: [shipsContact, planetContact],
    };
    await act(async () => {
      root!.render(
        <CourseProbe
          scannerOpen={false}
          snapshotValue={landedSnapshot}
          onPointCourse={() => undefined}
        />,
      );
    });
    await act(async () => {
      probeApi.onPointerDown(pointerEvent(100, 100, 0));
      probeApi.onPointerUp(pointerEvent(100, 100, 0));
    });
    expect(probeTarget).toMatchObject({ kind: 'contact', entityId: '40', glyph: 'g-planet' });

    const spaceSnapshot: PolarSnapshot = {
      ...landedSnapshot,
      observer: { ...snapshot.observer, planetStatus: 'space', planetId: null, planetName: null },
    };
    await act(async () => {
      root!.render(
        <CourseProbe
          scannerOpen={false}
          snapshotValue={spaceSnapshot}
          onPointCourse={() => undefined}
        />,
      );
    });
    await act(async () => {
      probeApi.onPointerDown(pointerEvent(100, 100, 0));
      probeApi.onPointerUp(pointerEvent(100, 100, 0));
    });
    expect(probeTarget).toMatchObject({ kind: 'contact', entityId: '33720', glyph: 'g-self' });
  });
});
