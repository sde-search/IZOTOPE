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
] as const;

export type ModuleId = (typeof MODULE_DEFS)[number]['id'];

export interface WindowState {
  open: boolean;
  x: number;
  y: number;
  width: number;
  height: number;
  zIndex: number;
}

export type WindowLayout = Record<ModuleId, WindowState>;

export interface Viewport {
  width: number;
  height: number;
}

export const WINDOW_STORAGE_KEY = 'izo_windows_v1';
export const TOPBAR_HEIGHT = 40;
const MIN_WIDTH = 200;
const MIN_HEIGHT = 120;

export function resolveViewport(): Viewport {
  if (typeof window === 'undefined') return { width: 1440, height: 900 };
  return {
    width: Math.max(320, Math.round(window.innerWidth || 1440)),
    height: Math.max(240, Math.round(window.innerHeight || 900)),
  };
}

export function clampWindowBox(win: WindowState, viewport: Viewport): WindowState {
  const vw = Math.max(320, Math.round(viewport.width || 1440));
  const vh = Math.max(240, Math.round(viewport.height || 900));
  const maxW = Math.max(MIN_WIDTH, vw);
  const maxH = Math.max(MIN_HEIGHT, vh - TOPBAR_HEIGHT);
  const width = Math.min(Math.max(MIN_WIDTH, Math.round(win.width || MIN_WIDTH)), maxW);
  const height = Math.min(Math.max(MIN_HEIGHT, Math.round(win.height || MIN_HEIGHT)), maxH);
  const maxX = Math.max(0, vw - width);
  const maxY = Math.max(TOPBAR_HEIGHT, vh - height);
  const x = Math.min(Math.max(0, Math.round(win.x || 0)), maxX);
  const y = Math.min(Math.max(TOPBAR_HEIGHT, Math.round(win.y || TOPBAR_HEIGHT)), maxY);
  return { ...win, x, y, width, height };
}

export function defaultWindows(viewport: Viewport): WindowLayout {
  const vw = Math.max(320, Math.round(viewport.width || 1440));
  const vh = Math.max(240, Math.round(viewport.height || 900));
  const raw: WindowLayout = {
    navigation: { open: true, x: 12, y: 52, width: 290, height: 470, zIndex: 2 },
    scanner: { open: true, x: Math.max(12, vw - 336), y: Math.max(52, vh - 330), width: 320, height: 270, zIndex: 1 },
    fleet: { open: false, x: 12, y: 52, width: 300, height: 360, zIndex: 3 },
    cargo: { open: false, x: Math.max(12, vw - 344), y: 52, width: 332, height: 420, zIndex: 4 },
    mining: { open: false, x: 120, y: 110, width: 520, height: 420, zIndex: 5 },
    craft: { open: false, x: Math.max(12, vw - 650), y: 92, width: 600, height: 460, zIndex: 6 },
    construction: { open: false, x: Math.max(12, vw - 682), y: 84, width: 640, height: 480, zIndex: 7 },
    blueprints: { open: false, x: Math.max(12, vw - 804), y: 68, width: 760, height: 500, zIndex: 8 },
    ai: { open: false, x: Math.max(12, vw - 804), y: 58, width: 760, height: 560, zIndex: 9 },
    ether: { open: false, x: Math.max(12, vw - 444), y: Math.max(TOPBAR_HEIGHT, vh - 372), width: 420, height: 320, zIndex: 10 },
  };
  const result = {} as WindowLayout;
  for (const def of MODULE_DEFS) result[def.id] = clampWindowBox(raw[def.id], viewport);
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
  return { ...layout, [id]: clampWindowBox({ ...win, zIndex: maxZ(layout) + 1 }, viewport) };
}

export function openWindow(layout: WindowLayout, id: ModuleId, viewport: Viewport): WindowLayout {
  const win = clampWindowBox({ ...layout[id], open: true, zIndex: maxZ(layout) + 1 }, viewport);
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
  return { ...layout, [id]: clampWindowBox({ ...layout[id], x, y }, viewport) };
}

export function clampAllWindows(layout: WindowLayout, viewport: Viewport): WindowLayout {
  const result = {} as WindowLayout;
  for (const def of MODULE_DEFS) result[def.id] = clampWindowBox(layout[def.id], viewport);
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
      }, viewport);
    }
    return merged;
  } catch {
    return defaults;
  }
}

export function loadWindows(viewport: Viewport, storage: Storage | null = safeStorage()): WindowLayout {
  try {
    return parseWindows(storage?.getItem(WINDOW_STORAGE_KEY) ?? null, viewport);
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
