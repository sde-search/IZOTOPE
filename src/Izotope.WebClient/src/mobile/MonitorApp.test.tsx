import { act } from 'react';
import { createRoot } from 'react-dom/client';
import { afterEach, beforeEach, describe, expect, it, vi } from 'vitest';
import { ApiError, type AntennaStatus, type CargoState, type EntityDetails, type EventRow, type FuelState, type MiningStatus, type OwnedObject, type PlayerMe, type PolarSnapshot } from '../api/types';

const mocks = vi.hoisted(() => ({
  resolveSession: vi.fn(),
  loginWithKey: vi.fn(),
  setApiKey: vi.fn(),
  objects: vi.fn(),
  radar: vi.fn(),
  antenna: vi.fn(),
  fuel: vi.fn(),
  cargo: vi.fn(),
  entity: vi.fn(),
  miningStatus: vi.fn(),
  events: vi.fn(),
}));

vi.mock('../api/client', async (importOriginal) => {
  const actual = await importOriginal<typeof import('../api/client')>();
  return {
    ...actual,
    resolveSession: mocks.resolveSession,
    loginWithKey: mocks.loginWithKey,
    setApiKey: mocks.setApiKey,
  };
});

vi.mock('../api/endpoints', () => ({
  api: {
    objects: mocks.objects,
    radar: mocks.radar,
    antenna: mocks.antenna,
    fuel: mocks.fuel,
    cargo: mocks.cargo,
    entity: mocks.entity,
    miningStatus: mocks.miningStatus,
    events: mocks.events,
  },
}));

import { AuthError } from '../api/client';
import { formatClockTime } from './monitorModel';
import { MonitorApp } from './MonitorApp';

const GLYPH = '⟨✸◈3Σ 1Ψ7Ω Ξ7Π✶ 519※ ΦΠ✦8 ✦7◇Ψ ◇4Ψ4 А✸6⌬ ◇ЖΩ✧ ◆2ЖΨ ✸ΩΦ9 9Ω0◇ ББ◈0 ◈Ω✶Π ◇7ΦБ ✸◈✶✧ 95◈✦ ◆◆4⟩';
const TARGET = '⟨007⟁ 77◆9 ЖЖΦ⬢ 6Σ◇Π ✧✧◆Φ ⬢2⬡⬢ ✸7Λ⬢ 42ΦΦ 7⬡◆Λ Ω✶80 ◈ΠΞΩ ⬢1✦✸ ◆✶92 ✶3◈✧ ※Ж6Б ✸АΣЖ ΩА✧Ψ ⟁3Ξ⟩';

const player: PlayerMe = {
  playerId: '1001',
  displayName: 'Пилот',
  shipEntityId: '34062',
  keyPrefix: 'izo_8ef2',
};

const object: OwnedObject = {
  id: '34062',
  name: 'SHP-26XR',
  displayName: 'Разведчик',
  templateName: 'Ship',
  blueprintId: 'bp_lab_n_193784f4',
  glyph: GLYPH,
  isShip: true,
  hasAi: false,
  hasMining: true,
  hasCargo: true,
  hasSpeed: true,
  inTransit: true,
  courseMode: 'target',
  mechanics: ['cargo', 'speed', 'mining.t1'],
};

const radar: PolarSnapshot = {
  serverUtc: '2026-12-21T10:00:00Z',
  currentTurn: 100,
  tickIntervalSeconds: 1,
  observer: {
    entityId: '34062',
    currentGlyph: GLYPH,
    inTransit: true,
    isDrifting: false,
    courseMode: 'target',
    targetGlyph: TARGET,
    headingDeg: 90,
    speed: 7,
    maxSpeed: 7,
    speedUnit: 'ед./ч',
    remainingDistance: '4200',
    estimatedArrivalUtc: '2026-12-21T11:00:00Z',
    antenna: { mode: 'receive', online: true, offlineUntilTurn: 0, listening: true, exposed: false },
  },
  passiveRadius: 15000,
  contacts: [],
  waves: [],
  echoes: [],
};

const antenna: AntennaStatus = {
  mode: 'receive',
  offlineUntilTurn: 0,
  offlineUntilUtc: null,
  online: true,
  currentTurn: 100,
  range: 0,
  beam: 0,
  sketch: true,
};

const fuel: FuelState = {
  protium: '21400',
  tankCapacity: '50000',
  cargoProtium: '100',
  slag: '50',
  inTransit: true,
  antennaMode: 'receive',
  burnPerHour: '410',
  harvestPerHour: '0',
  burnSubstance: 101,
  wasteSubstance: 216,
  harvestSubstance: 302,
  harvestRadius: 1000,
  massMode: 'total',
  mass: '5000000',
  totalMass: '5000600',
  cargoMass: '600',
  modifiers: 0,
};

const cargo: CargoState = {
  capacity: '50000',
  capacitySource: 'property',
  used: '0',
  overCapacity: false,
  lines: [],
};

const entity: EntityDetails = {
  id: '34062',
  name: 'SHP-26XR',
  templateName: 'Ship',
  blueprintId: 'bp_lab_n_193784f4',
  glyph: GLYPH,
  totalMass: '5000000',
  composition: [{ ledgerId: '101', name: 'T1_Protium', amount: '600' }],
  properties: ['prop_x'],
};

const mining: MiningStatus = { entityId: '34062', channels: [] };

function makeEvent(id: number, kind: string, message: string, turn = 100): EventRow {
  return {
    id,
    turn,
    kind,
    message,
    createdAt: '2026-12-21T10:00:00Z',
  };
}

let root: ReturnType<typeof createRoot> | null = null;
let container: HTMLDivElement | null = null;

beforeEach(() => {
  (globalThis as unknown as { IS_REACT_ACT_ENVIRONMENT: boolean }).IS_REACT_ACT_ENVIRONMENT = true;
  window.localStorage.clear();
  Reflect.deleteProperty(window, 'IZOTOPE_ANDROID');
  container = document.createElement('div');
  document.body.appendChild(container);
  root = createRoot(container);
  for (const mock of Object.values(mocks)) mock.mockReset();
  mocks.resolveSession.mockResolvedValue(player);
  mocks.loginWithKey.mockResolvedValue(player);
  mocks.objects.mockResolvedValue({ objects: [] });
  mocks.radar.mockResolvedValue(radar);
  mocks.antenna.mockResolvedValue(antenna);
  mocks.fuel.mockResolvedValue(fuel);
  mocks.cargo.mockResolvedValue(cargo);
  mocks.entity.mockResolvedValue(entity);
  mocks.miningStatus.mockResolvedValue(mining);
  mocks.events.mockResolvedValue([]);
});

afterEach(async () => {
  if (root) await act(async () => root!.unmount());
  root = null;
  container?.remove();
  container = null;
  Reflect.deleteProperty(window, 'IZOTOPE_ANDROID');
  vi.useRealTimers();
  vi.restoreAllMocks();
  Reflect.deleteProperty(document, 'hidden');
});

async function flush(times = 6) {
  for (let i = 0; i < times; i++) {
    await act(async () => { await Promise.resolve(); });
  }
}

async function renderApp() {
  await act(async () => { root!.render(<MonitorApp />); });
  await flush();
}

function findButton(label: string): HTMLButtonElement {
  const button = Array.from(container!.querySelectorAll<HTMLButtonElement>('button'))
    .find((item) => item.textContent === label);
  if (!button) throw new Error(`Кнопка не найдена: ${label}`);
  return button;
}

describe('MonitorApp', () => {
  it('renders header and empty state after session resolve', async () => {
    await renderApp();
    expect(container!.querySelector('.mob-title')?.textContent).toBe('IZOTOPE // АКТИВЫ');
    expect(container!.textContent).toContain('Пилот');
    expect(container!.textContent).toContain('izo_8ef2');
    expect(container!.querySelector('.mob-empty')?.textContent).toBe('Активов нет.');
    expect(container!.querySelector('.mob-updated')?.textContent).toMatch(/Обновлено: \d{2}:\d{2}:\d{2}/);
  });

  it('keeps the card and last data when a later poll fails', async () => {
    mocks.objects.mockResolvedValueOnce({ objects: [object] });
    await renderApp();
    expect(container!.querySelector('.mob-card-name')?.textContent).toBe('Разведчик');
    expect(container!.querySelector('.mob-banner-error')).toBeNull();

    mocks.objects.mockRejectedValueOnce(new ApiError(500, { error: 'Сервер сломан' }));
    await act(async () => { findButton('ОБНОВИТЬ').click(); });
    await flush();
    expect(container!.querySelector('.mob-card-name')?.textContent).toBe('Разведчик');
    expect(container!.querySelector('.mob-status')?.textContent).toBe('В ПУТИ');
    const banner = container!.querySelector('.mob-banner-error');
    expect(banner?.textContent).toContain('Сервер сломан');
    expect(banner?.textContent).toContain('Последние успешные данные');
  });

  it('manual refresh calls objects again and updates data and time', async () => {
    const nowSpy = vi.spyOn(Date, 'now');
    nowSpy.mockReturnValue(1_700_000_000_000);
    mocks.objects.mockResolvedValueOnce({ objects: [object] });
    await renderApp();
    expect(container!.querySelector('.mob-updated')?.textContent).toContain(formatClockTime(1_700_000_000_000));
    expect(mocks.objects).toHaveBeenCalledTimes(1);

    nowSpy.mockReturnValue(1_700_000_010_000);
    mocks.objects.mockResolvedValueOnce({ objects: [{ ...object, displayName: 'Обновлённый' }] });
    await act(async () => { findButton('ОБНОВИТЬ').click(); });
    await flush();
    expect(mocks.objects).toHaveBeenCalledTimes(2);
    expect(container!.querySelector('.mob-card-name')?.textContent).toBe('Обновлённый');
    expect(container!.querySelector('.mob-updated')?.textContent).toContain(formatClockTime(1_700_000_010_000));
  });

  it('pauses polling while hidden and refreshes immediately on return', async () => {
    vi.useFakeTimers();
    mocks.objects.mockResolvedValue({ objects: [object] });
    await renderApp();
    expect(mocks.objects).toHaveBeenCalledTimes(1);

    await act(async () => { await vi.advanceTimersByTimeAsync(4000); });
    await flush();
    expect(mocks.objects).toHaveBeenCalledTimes(2);

    Object.defineProperty(document, 'hidden', { configurable: true, get: () => true });
    await act(async () => { document.dispatchEvent(new Event('visibilitychange')); });
    await act(async () => { await vi.advanceTimersByTimeAsync(12000); });
    await flush();
    expect(mocks.objects).toHaveBeenCalledTimes(2);

    Object.defineProperty(document, 'hidden', { configurable: true, get: () => false });
    await act(async () => { document.dispatchEvent(new Event('visibilitychange')); });
    await flush();
    expect(mocks.objects).toHaveBeenCalledTimes(3);
    await act(async () => { await vi.advanceTimersByTimeAsync(4000); });
    await flush();
    expect(mocks.objects).toHaveBeenCalledTimes(4);
  });

  it('treats 401 from auxiliary live request as expired session', async () => {
    mocks.objects.mockResolvedValue({ objects: [object] });
    mocks.radar.mockRejectedValue(new ApiError(401, { error: 'no' }));
    await renderApp();
    const banner = container!.querySelector('.mob-banner-error');
    expect(banner?.textContent).toContain('Сессия истекла (401)');
    expect(banner?.textContent).toContain('ВОЙТИ ЗАНОВО');
  });

  it('shows login screen when auto-login fails and logs in with a key', async () => {
    mocks.resolveSession.mockRejectedValue(new AuthError('Автовход недоступен. Введите API-ключ игрока.'));
    await renderApp();
    expect(container!.querySelector('.mob-login-title')?.textContent).toBe('ВХОД');
    expect(container!.querySelector('.mob-login-error')?.textContent).toContain('Автовход недоступен');
    const input = container!.querySelector<HTMLInputElement>('#mob-api-key')!;
    expect(input.type).toBe('password');
    const setter = Object.getOwnPropertyDescriptor(HTMLInputElement.prototype, 'value')!.set!;
    await act(async () => {
      setter.call(input, 'izo_manual_key');
      input.dispatchEvent(new Event('input', { bubbles: true }));
    });
    const button = container!.querySelector<HTMLButtonElement>('.mob-login-panel button[type="submit"]')!;
    expect(button.textContent).toBe('ВОЙТИ');
    await act(async () => { button.click(); });
    await flush();
    expect(mocks.loginWithKey).toHaveBeenCalledWith('izo_manual_key');
    expect(container!.querySelector('.mob-title')?.textContent).toBe('IZOTOPE // АКТИВЫ');
  });

  it('stops on 401 and lets the user return to login', async () => {
    mocks.objects.mockRejectedValue(new ApiError(401, { error: 'unauthorized' }));
    await renderApp();
    const banner = container!.querySelector('.mob-banner-error');
    expect(banner?.textContent).toContain('Сессия истекла (401)');
    const relogin = Array.from(container!.querySelectorAll<HTMLButtonElement>('.mob-banner-error button'))
      .find((button) => button.textContent === 'ВОЙТИ ЗАНОВО');
    expect(relogin).toBeTruthy();
    await act(async () => { relogin!.click(); });
    expect(mocks.setApiKey).toHaveBeenCalledWith('');
    expect(container!.querySelector('.mob-login-title')?.textContent).toBe('ВХОД');
    expect(container!.querySelector('.mob-login-error')).toBeNull();
  });

  it('polls in-transit and mining objects and loads expanded details', async () => {
    mocks.objects.mockResolvedValue({ objects: [object] });
    await renderApp();
    expect(mocks.radar).toHaveBeenCalledWith('34062');
    expect(mocks.miningStatus).toHaveBeenCalledWith('34062');
    expect(container!.querySelector('.mob-card-name')?.textContent).toBe('Разведчик');
    expect(container!.querySelector('.mob-status')?.textContent).toBe('В ПУТИ');

    mocks.radar.mockClear();
    mocks.fuel.mockClear();
    await act(async () => {
      container!.querySelector<HTMLButtonElement>('.mob-expand-btn')!.click();
    });
    await flush();
    expect(mocks.fuel).toHaveBeenCalledWith('34062');
    expect(mocks.cargo).toHaveBeenCalledWith('34062');
    expect(mocks.entity).toHaveBeenCalledWith('34062');
    const details = container!.querySelector('.mob-details');
    expect(details).not.toBeNull();
    expect(details!.textContent).toContain('ТОПЛИВО');
    expect(details!.textContent).toContain('трюм пуст');
    expect(details!.textContent).toContain('СОСТАВ (ПРОЕКТНЫЙ)');
    expect(details!.textContent).toContain('T1_Protium');
  });

  it('sets events baseline silently, notifies on new events and clears unread on events tab', async () => {
    vi.useFakeTimers();
    const notifyEvent = vi.fn();
    (window as unknown as { IZOTOPE_ANDROID: { notifyEvent: typeof notifyEvent } }).IZOTOPE_ANDROID = { notifyEvent };
    mocks.events.mockResolvedValueOnce([makeEvent(10, 'arrival', 'Старое событие')]);
    await renderApp();
    expect(mocks.events).toHaveBeenCalledWith(50);
    expect(notifyEvent).not.toHaveBeenCalled();
    expect(window.localStorage.getItem('izo_mobile_last_event_id')).toBe('10');
    expect(container!.querySelector('.mob-tab-badge')).toBeNull();

    mocks.events.mockResolvedValue([
      makeEvent(12, 'echo', 'Новое эхо'),
      makeEvent(11, 'scan', 'Новый скан'),
      makeEvent(10, 'arrival', 'Старое событие'),
    ]);
    await act(async () => { await vi.advanceTimersByTimeAsync(4000); });
    await flush();
    expect(notifyEvent).toHaveBeenCalledTimes(2);
    expect(notifyEvent).toHaveBeenNthCalledWith(1, 'IZOTOPE · scan', 'Новый скан');
    expect(notifyEvent).toHaveBeenNthCalledWith(2, 'IZOTOPE · echo', 'Новое эхо');
    expect(window.localStorage.getItem('izo_mobile_last_event_id')).toBe('12');
    expect(container!.querySelector('.mob-tab-badge')?.textContent).toBe('2');
    expect(container!.querySelector('.mob-events')).toBeNull();

    await act(async () => { container!.querySelector<HTMLButtonElement>('.mob-tab-events')!.click(); });
    await flush();
    expect(container!.querySelector('.mob-title')?.textContent).toBe('IZOTOPE // СОБЫТИЯ');
    expect(container!.querySelector('.mob-tab-badge')).toBeNull();
    expect(container!.querySelector('.mob-tab-events')?.getAttribute('aria-pressed')).toBe('true');
    expect(container!.querySelector('.mob-tab-events')?.getAttribute('aria-current')).toBe('page');
    const eventItems = Array.from(container!.querySelectorAll('.mob-event'));
    expect(eventItems).toHaveLength(3);
    expect(eventItems[0].textContent).toContain('echo');
    expect(eventItems[0].textContent).toContain('Новое эхо');
    expect(eventItems[0].textContent).toContain('Ход #100');
  });

  it('notifies for events newer than stored last-event-id', async () => {
    const notifyEvent = vi.fn();
    window.localStorage.setItem('izo_mobile_last_event_id', '20');
    (window as unknown as { IZOTOPE_ANDROID: { notifyEvent: typeof notifyEvent } }).IZOTOPE_ANDROID = { notifyEvent };
    mocks.events.mockResolvedValue([
      makeEvent(22, 'fuel', 'Топливо 30000'),
      makeEvent(21, 'antenna', 'Антенна выключена'),
      makeEvent(20, 'old', 'Старое'),
    ]);
    await renderApp();
    expect(notifyEvent).toHaveBeenCalledTimes(2);
    expect(notifyEvent).toHaveBeenNthCalledWith(1, 'IZOTOPE · antenna', 'Антенна выключена');
    expect(notifyEvent).toHaveBeenNthCalledWith(2, 'IZOTOPE · fuel', 'Топливо 30000');
    expect(window.localStorage.getItem('izo_mobile_last_event_id')).toBe('22');
    expect(container!.querySelector('.mob-tab-badge')?.textContent).toBe('2');
  });

  it('keeps assets and previous events when events request fails', async () => {
    mocks.objects.mockResolvedValue({ objects: [object] });
    mocks.events.mockResolvedValueOnce([makeEvent(1, 'arrival', 'Прибытие')]);
    await renderApp();
    expect(container!.querySelector('.mob-card-name')?.textContent).toBe('Разведчик');

    mocks.events.mockRejectedValueOnce(new ApiError(500, { error: 'События недоступны' }));
    await act(async () => { findButton('ОБНОВИТЬ').click(); });
    await flush();
    expect(container!.querySelector('.mob-card-name')?.textContent).toBe('Разведчик');
    expect(container!.querySelector('.mob-banner-error')).toBeNull();

    await act(async () => { container!.querySelector<HTMLButtonElement>('.mob-tab-events')!.click(); });
    await flush();
    expect(container!.querySelector('.mob-event-message')?.textContent).toBe('Прибытие');
    expect(container!.querySelector('.mob-events-error')?.textContent).toContain('События недоступны');
  });

  it('treats 401 from events as expired session', async () => {
    mocks.objects.mockResolvedValue({ objects: [object] });
    mocks.events.mockRejectedValue(new ApiError(401, { error: 'no' }));
    await renderApp();
    const banner = container!.querySelector('.mob-banner-error');
    expect(banner?.textContent).toContain('Сессия истекла (401)');
    expect(banner?.textContent).toContain('ВОЙТИ ЗАНОВО');
  });

  it('ticks live ETA every second without extra radar requests', async () => {
    vi.useFakeTimers();
    mocks.objects.mockResolvedValue({ objects: [object] });
    await renderApp();
    expect(mocks.radar).toHaveBeenCalledTimes(1);
    expect(container!.textContent).toContain('ETA: ~1 ч');

    await act(async () => { await vi.advanceTimersByTimeAsync(1000); });
    await flush();
    expect(container!.textContent).toContain('ETA: ~59 м 59 с');
    expect(mocks.radar).toHaveBeenCalledTimes(1);
  });
});
