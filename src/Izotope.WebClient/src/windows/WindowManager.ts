export const MODULE_DEFS = [
  { id: 'navigation', title: 'НАВИГАЦИЯ' },
  { id: 'scanner', title: 'СКАНЕР' },
  { id: 'fleet', title: 'ФЛОТ' },
  { id: 'cargo', title: 'ТРЮМ' },
  { id: 'mining', title: 'ДОБЫЧА' },
  { id: 'craft', title: 'КРАФТ' },
  { id: 'construction', title: 'СТРОЙКА' },
  { id: 'blueprints', title: 'ЧЕРТЕЖИ' },
  { id: 'ai', title: 'ИИ' },
  { id: 'ether', title: 'ЭФИР' },
  { id: 'scanResults', title: 'РЕЗ. СКАНА' },
] as const;

export type ModuleId = (typeof MODULE_DEFS)[number]['id'];

export interface WindowState {
  open: boolean;
  x: number;
  y: number;
  width: number;
  height: number;
  zIndex: number;
  scale: number;
}

export type WindowLayout = Record<ModuleId, WindowState>;

export interface Viewport {
  width: number;
  height: number;
}

export const WINDOW_STORAGE_KEY = 'izo_windows_v2';
export const LEGACY_WINDOW_STORAGE_KEY = 'izo_windows_v1';
export const TOPBAR_HEIGHT = 46;
export const MIN_WINDOW_SCALE = 0.7;
export const MAX_WINDOW_SCALE = 1.3;
export const WINDOW_SCALE_STEP = 0.1;
const MIN_WIDTH = 200;
const MIN_HEIGHT = 120;

export function clampWindowScale(value: unknown): number {
  const numeric = typeof value === 'number' && Number.isFinite(value) ? value : 1;
  const clamped = Math.min(MAX_WINDOW_SCALE, Math.max(MIN_WINDOW_SCALE, numeric));
  return Math.round(clamped * 10) / 10;
}

/** Минимальные размеры конкретного модуля: кнопка − не даёт сжать окно ниже. */
const MIN_SIZES: Record<ModuleId, { width: number; height: number }> = {
  navigation: { width: 560, height: 360 },
  scanner: { width: 360, height: 300 },
  fleet: { width: 320, height: 260 },
  cargo: { width: 380, height: 360 },
  mining: { width: 520, height: 360 },
  craft: { width: 560, height: 380 },
  construction: { width: 560, height: 380 },
  blueprints: { width: 620, height: 380 },
  ai: { width: 620, height: 420 },
  ether: { width: 380, height: 260 },
  scanResults: { width: 420, height: 320 },
};

export function minWindowSize(id: ModuleId): { width: number; height: number } {
  return MIN_SIZES[id];
}

export function resolveViewport(): Viewport {
  if (typeof window === 'undefined') return { width: 1440, height: 900 };
  return {
    width: Math.max(320, Math.round(window.innerWidth || 1440)),
    height: Math.max(240, Math.round(window.innerHeight || 900)),
  };
}

export function clampWindowBox(win: WindowState, viewport: Viewport, id?: ModuleId): WindowState {
  const vw = Math.max(320, Math.round(viewport.width || 1440));
  const vh = Math.max(240, Math.round(viewport.height || 900));
  const min = id ? MIN_SIZES[id] : { width: MIN_WIDTH, height: MIN_HEIGHT };
  const maxW = Math.max(1, vw);
  const maxH = Math.max(1, vh - TOPBAR_HEIGHT);
  const lowerW = Math.min(min.width, maxW);
  const lowerH = Math.min(min.height, maxH);
  const width = Math.min(Math.max(lowerW, Math.round(win.width || lowerW)), maxW);
  const height = Math.min(Math.max(lowerH, Math.round(win.height || lowerH)), maxH);
  const maxX = Math.max(0, vw - width);
  const maxY = Math.max(TOPBAR_HEIGHT, vh - height);
  const x = Math.min(Math.max(0, Math.round(win.x || 0)), maxX);
  const y = Math.min(Math.max(TOPBAR_HEIGHT, Math.round(win.y || TOPBAR_HEIGHT)), maxY);
  return { ...win, x, y, width, height, scale: clampWindowScale(win.scale) };
}

export function defaultWindows(viewport: Viewport): WindowLayout {
  const vw = Math.max(320, Math.round(viewport.width || 1440));
  const vh = Math.max(240, Math.round(viewport.height || 900));
  const top = TOPBAR_HEIGHT + 10;
  const raw: WindowLayout = {
    navigation: { open: true, x: 12, y: top, width: 880, height: 640, zIndex: 2, scale: 1 },
    scanner: { open: true, x: Math.max(12, vw - 592), y: Math.max(top, vh - 452), width: 580, height: 440, zIndex: 1, scale: 1 },
    fleet: { open: false, x: 12, y: top, width: 460, height: 540, zIndex: 3, scale: 1 },
    cargo: { open: false, x: Math.max(12, vw - 632), y: top, width: 620, height: 620, zIndex: 4, scale: 1 },
    mining: { open: false, x: Math.max(12, Math.round((vw - 1020) / 2)), y: Math.max(top, 56), width: 1020, height: 620, zIndex: 5, scale: 1 },
    craft: { open: false, x: Math.max(12, vw - 1032), y: Math.max(top, 60), width: 1020, height: 640, zIndex: 6, scale: 1 },
    construction: { open: false, x: Math.max(12, vw - 1032), y: Math.max(top, 56), width: 1020, height: 660, zIndex: 7, scale: 1 },
    blueprints: { open: false, x: Math.max(12, vw - 1212), y: Math.max(top, 52), width: 1200, height: 760, zIndex: 8, scale: 1 },
    ai: { open: false, x: Math.max(12, vw - 1132), y: Math.max(top, 52), width: 1120, height: 740, zIndex: 9, scale: 1 },
    ether: { open: false, x: Math.max(12, vw - 732), y: Math.max(top, vh - 532), width: 720, height: 520, zIndex: 10, scale: 1 },
    scanResults: { open: false, x: Math.max(12, vw - 652), y: top, width: 640, height: 460, zIndex: 11, scale: 1 },
  };
  const result = {} as WindowLayout;
  for (const def of MODULE_DEFS) result[def.id] = clampWindowBox(raw[def.id], viewport, def.id);
  return result;
}

function maxZ(layout: WindowLayout): number {
  let max = 0;
  for (const def of MODULE_DEFS) max = Math.max(max, layout[def.id]?.zIndex ?? 0);
  return max;
}

export function topWindowId(layout: WindowLayout): ModuleId | null {
  let top: ModuleId | null = null;
  let z = -1;
  for (const def of MODULE_DEFS) {
    const win = layout[def.id];
    if (win?.open && win.zIndex > z) {
      z = win.zIndex;
      top = def.id;
    }
  }
  return top;
}

export function focusWindow(layout: WindowLayout, id: ModuleId, viewport: Viewport): WindowLayout {
  const win = layout[id];
  if (!win?.open) return layout;
  if (topWindowId(layout) === id) return layout;
  return { ...layout, [id]: clampWindowBox({ ...win, zIndex: maxZ(layout) + 1 }, viewport, id) };
}

export function openWindow(layout: WindowLayout, id: ModuleId, viewport: Viewport): WindowLayout {
  const win = clampWindowBox({ ...layout[id], open: true, zIndex: maxZ(layout) + 1 }, viewport, id);
  return { ...layout, [id]: win };
}

export function closeWindow(layout: WindowLayout, id: ModuleId): WindowLayout {
  return { ...layout, [id]: { ...layout[id], open: false } };
}

export function toggleWindow(layout: WindowLayout, id: ModuleId, viewport: Viewport): WindowLayout {
  const win = layout[id];
  if (!win?.open) return openWindow(layout, id, viewport);
  if (topWindowId(layout) === id) return closeWindow(layout, id);
  return focusWindow(layout, id, viewport);
}

export function moveWindow(
  layout: WindowLayout,
  id: ModuleId,
  x: number,
  y: number,
  viewport: Viewport,
): WindowLayout {
  return { ...layout, [id]: clampWindowBox({ ...layout[id], x, y }, viewport, id) };
}

export function resizeWindow(
  layout: WindowLayout,
  id: ModuleId,
  width: number,
  height: number,
  viewport: Viewport,
): WindowLayout {
  const win = layout[id];
  if (!win) return layout;
  return { ...layout, [id]: clampWindowBox({ ...win, width, height }, viewport, id) };
}

export function stepWindowScale(
  layout: WindowLayout,
  id: ModuleId,
  delta: number,
  _viewport?: Viewport,
): WindowLayout {
  const win = layout[id];
  if (!win) return layout;
  const step = Number.isFinite(delta) ? delta : 0;
  const next = clampWindowScale(win.scale + step);
  if (next === win.scale) return layout;
  return { ...layout, [id]: { ...win, scale: next } };
}

export function resetWindowScale(layout: WindowLayout, id: ModuleId): WindowLayout {
  const win = layout[id];
  if (!win || win.scale === 1) return layout;
  return { ...layout, [id]: { ...win, scale: 1 } };
}

export function clampAllWindows(layout: WindowLayout, viewport: Viewport): WindowLayout {
  const result = {} as WindowLayout;
  for (const def of MODULE_DEFS) result[def.id] = clampWindowBox(layout[def.id], viewport, def.id);
  return result;
}

export function parseWindows(raw: string | null, viewport: Viewport): WindowLayout {
  const defaults = defaultWindows(viewport);
  if (!raw) return defaults;
  try {
    const parsed = JSON.parse(raw) as Record<string, Partial<WindowState>> | null;
    if (!parsed || typeof parsed !== 'object') return defaults;
    const merged = {} as WindowLayout;
    for (const def of MODULE_DEFS) {
      const saved = parsed[def.id];
      const base = defaults[def.id];
      if (!saved || typeof saved !== 'object') {
        merged[def.id] = base;
        continue;
      }
      const num = (value: unknown, fallback: number) =>
        (typeof value === 'number' && Number.isFinite(value) ? value : fallback);
      merged[def.id] = clampWindowBox({
        open: typeof saved.open === 'boolean' ? saved.open : base.open,
        x: num(saved.x, base.x),
        y: num(saved.y, base.y),
        width: num(saved.width, base.width),
        height: num(saved.height, base.height),
        zIndex: Math.max(0, Math.round(num(saved.zIndex, base.zIndex))),
        scale: clampWindowScale(num(saved.scale, base.scale)),
      }, viewport, def.id);
    }
    return merged;
  } catch {
    return defaults;
  }
}

/** v1 хранил старые маленькие размеры; переносим только open, геометрию берём из новых дефолтов. */
function parseLegacyOpen(raw: string | null, viewport: Viewport): WindowLayout {
  const result = defaultWindows(viewport);
  if (!raw) return result;
  try {
    const parsed = JSON.parse(raw) as Record<string, Partial<WindowState>> | null;
    if (!parsed || typeof parsed !== 'object') return result;
    for (const def of MODULE_DEFS) {
      const saved = parsed[def.id];
      if (saved && typeof saved.open === 'boolean') {
        result[def.id] = { ...result[def.id], open: saved.open };
      }
    }
    return clampAllWindows(result, viewport);
  } catch {
    return result;
  }
}

export function loadWindows(viewport: Viewport, storage: Storage | null = safeStorage()): WindowLayout {
  try {
    const current = storage?.getItem(WINDOW_STORAGE_KEY) ?? null;
    if (current) return parseWindows(current, viewport);
    const legacy = storage?.getItem(LEGACY_WINDOW_STORAGE_KEY) ?? null;
    if (legacy) return parseLegacyOpen(legacy, viewport);
    return defaultWindows(viewport);
  } catch {
    return defaultWindows(viewport);
  }
}

export function saveWindows(layout: WindowLayout, storage: Storage | null = safeStorage()): void {
  try {
    storage?.setItem(WINDOW_STORAGE_KEY, JSON.stringify(layout));
  } catch {
    // localStorage may be unavailable in private mode.
  }
}

function safeStorage(): Storage | null {
  try {
    return typeof localStorage === 'undefined' ? null : localStorage;
  } catch {
    return null;
  }
}
