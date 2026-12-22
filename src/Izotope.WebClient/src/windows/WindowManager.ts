export const MODULE_DEFS = [
  { id: 'map', title: 'КАРТА', buttonTitle: 'КАРТА' },
  { id: 'atlas', title: 'АТЛАС', buttonTitle: 'АТЛАС' },
  { id: 'navigation', title: 'НАВИГАЦИЯ', buttonTitle: 'НАВИГ.' },
  { id: 'antenna', title: 'АНТЕННА', buttonTitle: 'АНТ.' },
  { id: 'scanner', title: 'СКАНЕР', buttonTitle: 'СКАНЕР' },
  { id: 'fleet', title: 'ФЛОТ', buttonTitle: 'ФЛОТ' },
  { id: 'cargo', title: 'ТРЮМ', buttonTitle: 'ТРЮМ' },
  { id: 'mining', title: 'ДОБЫЧА', buttonTitle: 'ДОБЫЧА' },
  { id: 'craft', title: 'КРАФТ', buttonTitle: 'КРАФТ' },
  { id: 'construction', title: 'СТРОЙКА', buttonTitle: 'СТРОЙКА' },
  { id: 'blueprints', title: 'ЧЕРТЕЖИ', buttonTitle: 'ЧЕРТЕЖИ' },
  { id: 'ai', title: 'ИИ', buttonTitle: 'ИИ' },
  { id: 'broadcast', title: 'СООБЩЕНИЯ В ЭФИР', buttonTitle: 'СООБЩ.' },
  { id: 'ether', title: 'ЭФИР', buttonTitle: 'ЭФИР' },
  { id: 'scanResults', title: 'РЕЗ. СКАНА', buttonTitle: 'РЕЗ.' },
  { id: 'disintegration', title: 'РАСЩЕПЛЕНИЕ', buttonTitle: 'РАСЩ.' },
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

export const WINDOW_STORAGE_KEY = 'izo_windows_v3';
export const LEGACY_WINDOW_STORAGE_KEY = 'izo_windows_v1';
export const TOPBAR_HEIGHT = 46;
export const GRID_STEP = 20;
export const MIN_WINDOW_SCALE = 0.7;
export const MAX_WINDOW_SCALE = 1.3;
export const WINDOW_SCALE_STEP = 0.1;
const MIN_WIDTH = 200;
const MIN_HEIGHT = 120;
const TILE_GAP = 20;

export function clampWindowScale(value: unknown): number {
  const numeric = typeof value === 'number' && Number.isFinite(value) ? value : 1;
  const clamped = Math.min(MAX_WINDOW_SCALE, Math.max(MIN_WINDOW_SCALE, numeric));
  return Math.round(clamped * 10) / 10;
}

/** Минимальные размеры конкретного модуля: кнопка − не даёт сжать окно ниже. */
const MIN_SIZES: Record<ModuleId, { width: number; height: number }> = {
  map: { width: 480, height: 340 },
  atlas: { width: 700, height: 420 },
  navigation: { width: 560, height: 360 },
  antenna: { width: 360, height: 260 },
  scanner: { width: 360, height: 300 },
  fleet: { width: 320, height: 260 },
  cargo: { width: 380, height: 360 },
  mining: { width: 520, height: 360 },
  craft: { width: 560, height: 380 },
  construction: { width: 560, height: 380 },
  blueprints: { width: 620, height: 380 },
  ai: { width: 620, height: 420 },
  broadcast: { width: 360, height: 300 },
  ether: { width: 380, height: 260 },
  scanResults: { width: 420, height: 320 },
  disintegration: { width: 460, height: 420 },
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
  const left = 12;
  const navWidth = 560;
  const mapX = left + navWidth + 12;
  const raw: WindowLayout = {
    map: { open: true, x: mapX, y: top, width: Math.max(480, vw - mapX - left), height: Math.max(340, vh - top - left), zIndex: 1, scale: 1 },
    atlas: {
      open: false,
      x: Math.max(left, Math.round((vw - 960) / 2)),
      y: Math.max(top, Math.round((vh - 620) / 2)),
      width: 960,
      height: 620,
      zIndex: 15,
      scale: 1,
    },
    navigation: { open: true, x: left, y: top, width: navWidth, height: 360, zIndex: 2, scale: 1 },
    antenna: { open: true, x: left, y: top + 360 + 8, width: 360, height: 280, zIndex: 3, scale: 1 },
    scanner: { open: false, x: Math.max(left, vw - 592), y: Math.max(top, vh - 452), width: 580, height: 440, zIndex: 4, scale: 1 },
    fleet: { open: false, x: left, y: top, width: 460, height: 540, zIndex: 5, scale: 1 },
    cargo: { open: false, x: Math.max(left, vw - 632), y: top, width: 620, height: 620, zIndex: 6, scale: 1 },
    mining: { open: false, x: Math.max(left, Math.round((vw - 1020) / 2)), y: Math.max(top, 56), width: 1020, height: 620, zIndex: 7, scale: 1 },
    craft: { open: false, x: Math.max(left, vw - 1032), y: Math.max(top, 60), width: 1020, height: 640, zIndex: 8, scale: 1 },
    construction: { open: false, x: Math.max(left, vw - 1032), y: Math.max(top, 56), width: 1020, height: 660, zIndex: 9, scale: 1 },
    blueprints: { open: false, x: Math.max(left, vw - 1212), y: Math.max(top, 52), width: 1200, height: 760, zIndex: 10, scale: 1 },
    ai: { open: false, x: Math.max(left, vw - 1132), y: Math.max(top, 52), width: 1120, height: 740, zIndex: 11, scale: 1 },
    broadcast: { open: false, x: Math.max(left, vw - 380), y: Math.max(top, vh - 340), width: 360, height: 320, zIndex: 12, scale: 1 },
    ether: { open: false, x: Math.max(left, vw - 732), y: Math.max(top, vh - 532), width: 720, height: 520, zIndex: 13, scale: 1 },
    scanResults: { open: false, x: Math.max(left, vw - 652), y: top, width: 640, height: 460, zIndex: 14, scale: 1 },
    disintegration: { open: false, x: Math.max(left, Math.round((vw - 920) / 2)), y: Math.max(top, 70), width: 920, height: 620, zIndex: 16, scale: 1 },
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

export function snapToGrid(value: number, step: number = GRID_STEP): number {
  if (!Number.isFinite(value)) return 0;
  const safeStep = Number.isFinite(step) && step > 0 ? step : GRID_STEP;
  return Math.round(value / safeStep) * safeStep;
}

export function moveWindowSnapped(
  layout: WindowLayout,
  id: ModuleId,
  x: number,
  y: number,
  viewport: Viewport,
  snap: boolean = true,
  step: number = GRID_STEP,
): WindowLayout {
  if (!snap) return moveWindow(layout, id, x, y, viewport);
  const win = layout[id];
  if (!win) return layout;
  const sx = snapToGrid(x, step);
  const sy = snapToGrid(y, step);
  return { ...layout, [id]: clampWindowBox({ ...win, x: sx, y: sy }, viewport, id) };
}

export function resizeWindowSnapped(
  layout: WindowLayout,
  id: ModuleId,
  width: number,
  height: number,
  viewport: Viewport,
  snap: boolean = true,
  step: number = GRID_STEP,
): WindowLayout {
  if (!snap) return resizeWindow(layout, id, width, height, viewport);
  const win = layout[id];
  if (!win) return layout;
  return {
    ...layout,
    [id]: clampWindowBox({
      ...win,
      width: snapToGrid(width, step),
      height: snapToGrid(height, step),
    }, viewport, id),
  };
}

function stackColumn(
  layout: WindowLayout,
  ids: ModuleId[],
  x: number,
  width: number,
  top: number,
  height: number,
  viewport: Viewport,
): WindowLayout {
  if (ids.length === 0) return layout;
  const next = { ...layout };
  const gap = TILE_GAP;
  const mins = ids.map((id) => minWindowSize(id).height);
  const totalMin = mins.reduce((sum, h) => sum + h, 0) + gap * (ids.length - 1);
  const extra = Math.max(0, height - totalMin);
  const weights = mins.reduce((sum, h) => sum + h, 0) || 1;
  let cursorY = snapToGrid(top);
  for (let i = 0; i < ids.length; i += 1) {
    const id = ids[i];
    const win = next[id];
    const share = i === ids.length - 1
      ? Math.max(mins[i], top + height - cursorY - gap * (ids.length - 1 - i))
      : Math.max(mins[i], mins[i] + Math.floor(extra * mins[i] / weights));
    const cellHeight = snapToGrid(share);
    const clamped = clampWindowBox({
      ...win,
      x: snapToGrid(x),
      y: cursorY,
      width: Math.max(minWindowSize(id).width, snapToGrid(width)),
      height: Math.max(cellHeight, minWindowSize(id).height),
    }, viewport, id);
    next[id] = clamped;
    cursorY = clamped.y + clamped.height + gap;
  }
  return next;
}

/**
 * Раскладывает открытые окна по сетке без наложений: подбирает число колонок
 * по минимальным размерам и балансирует высоты окон по колонкам.
 */
export function tileWindows(layout: WindowLayout, viewport: Viewport): WindowLayout {
  const open = MODULE_DEFS.map((def) => def.id).filter((id) => layout[id]?.open);
  if (open.length === 0) return layout;
  const vw = Math.max(320, Math.round(viewport.width || 1440));
  const vh = Math.max(240, Math.round(viewport.height || 900));
  const left = snapToGrid(20);
  const top = snapToGrid(TOPBAR_HEIGHT + 14);
  const areaW = Math.max(1, vw - left * 2);
  const areaH = Math.max(1, vh - top - left);
  const sorted = [...open].sort((a, b) => minWindowSize(b).height - minWindowSize(a).height);

  for (let cols = Math.min(open.length, 3); cols >= 1; cols -= 1) {
    const columns: ModuleId[][] = Array.from({ length: cols }, () => []);
    const heights = Array.from({ length: cols }, () => 0);
    const widths = Array.from({ length: cols }, () => 0);
    let fits = true;
    for (const id of sorted) {
      const min = minWindowSize(id);
      let best = -1;
      let bestHeight = Infinity;
      for (let c = 0; c < cols; c += 1) {
        const nextHeight = heights[c] + (heights[c] > 0 ? TILE_GAP : 0) + min.height;
        if (nextHeight <= areaH && nextHeight < bestHeight) {
          best = c;
          bestHeight = nextHeight;
        }
      }
      if (best < 0) {
        fits = false;
        break;
      }
      columns[best].push(id);
      heights[best] = bestHeight;
      widths[best] = Math.max(widths[best], min.width);
    }
    if (!fits) continue;
    const totalWidth = widths.reduce((sum, w) => sum + w, 0) + TILE_GAP * (cols - 1);
    if (totalWidth > areaW) continue;

    const usableW = areaW - TILE_GAP * (cols - 1);
    const minWidthSum = widths.reduce((sum, w) => sum + w, 0) || 1;
    const colWidths = widths.map((w) => {
      const raw = w + Math.floor((usableW - minWidthSum) * w / minWidthSum);
      return Math.max(w, Math.floor(raw / GRID_STEP) * GRID_STEP);
    });
    let next = { ...layout };
    let cursorX = left;
    for (let c = 0; c < cols; c += 1) {
      if (columns[c].length > 0) {
        next = stackColumn(next, columns[c], cursorX, colWidths[c], top, areaH, viewport);
      }
      cursorX += colWidths[c] + TILE_GAP;
    }
    return next;
  }

  // Крайний случай: окна с минимальными размерами не помещаются — оставляем как есть.
  return layout;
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
