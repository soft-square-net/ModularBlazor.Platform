// The window manager's state and geometry, without the DOM: the stacking order, where a new window goes, how a
// rectangle stays on the desktop, keyboard steps and RTL mirroring. MudWindowManager.js draws it; this file is unit
// tested (model.test.js).
//
// A rectangle is { x, y, width, height } in CSS pixels, physical (x from the left edge), relative to the desktop:
// the area windows live in (the viewport minus the taskbar).

export const MIN_WIDTH = 280;
export const MIN_HEIGHT = 160;
/** How much of a window must stay on the desktop when it is dragged away: its bar must stay reachable. */
export const KEEP_VISIBLE = 96;
export const BAR_HEIGHT = 40;
export const CASCADE_STEP = 28;
export const KEY_STEP = 10;
export const KEY_STEP_LARGE = 50;

/** The stacking order: window ids, the front-most last. */
export class WindowStack {
  constructor() {
    this.order = [];
  }

  add(id) {
    this.remove(id);
    this.order.push(id);
    return this;
  }

  remove(id) {
    const i = this.order.indexOf(id);
    if (i >= 0) this.order.splice(i, 1);
    return this;
  }

  /** Brings a window to the front. Returns true when the order changed. */
  bringToFront(id) {
    const i = this.order.indexOf(id);
    if (i < 0 || i === this.order.length - 1) return false;
    this.order.splice(i, 1);
    this.order.push(id);
    return true;
  }

  /** Sends a window to the back (a minimised window gives the front to the next one). */
  sendToBack(id) {
    const i = this.order.indexOf(id);
    if (i <= 0) return false;
    this.order.splice(i, 1);
    this.order.unshift(id);
    return true;
  }

  /** The front-most id that passes the filter (e.g. not minimised), or null. */
  front(filter = () => true) {
    for (let i = this.order.length - 1; i >= 0; i--) if (filter(this.order[i])) return this.order[i];
    return null;
  }

  /** The z-index offset of a window: 0 at the back. */
  indexOf(id) {
    return this.order.indexOf(id);
  }

  /** The id after `id` in the cycle (Alt+F6), from the front going back, wrapping; skips ids the filter refuses. */
  next(id, filter = () => true) {
    const ids = [...this.order].reverse().filter(filter);
    if (!ids.length) return null;
    const i = ids.indexOf(id);
    return ids[(i + 1) % ids.length];
  }

  get size() {
    return this.order.length;
  }
}

/** Parses a size: a number (px), "640px", or a percentage / vw / vh of the desktop; anything else → fallback. */
export function toPixels(value, axisSize, viewport = { width: axisSize, height: axisSize }, fallback = 0) {
  if (typeof value === 'number' && Number.isFinite(value)) return value;
  if (typeof value !== 'string') return fallback;
  const m = value.trim().match(/^(-?\d+(?:\.\d+)?)(px|%|vw|vh)?$/);
  if (!m) return fallback;
  const n = parseFloat(m[1]);
  switch (m[2]) {
    case '%': return (n / 100) * axisSize;
    case 'vw': return (n / 100) * viewport.width;
    case 'vh': return (n / 100) * viewport.height;
    default: return n;
  }
}

/** A size no smaller than the minimum and no larger than the desktop. */
export function clampSize(width, height, desktop, min = { width: MIN_WIDTH, height: MIN_HEIGHT }) {
  const minW = Math.min(min.width, desktop.width);
  const minH = Math.min(min.height, desktop.height);
  return {
    width: Math.round(Math.max(minW, Math.min(width, desktop.width))),
    height: Math.round(Math.max(minH, Math.min(height, desktop.height))),
  };
}

/**
 * Keeps a rectangle reachable: its title bar never goes above the desktop, and at least KEEP_VISIBLE pixels of it
 * stay inside horizontally and its bar vertically, so it can always be dragged back.
 */
export function clampToDesktop(rect, desktop) {
  const keep = Math.min(KEEP_VISIBLE, rect.width);
  const x = Math.max(keep - rect.width, Math.min(rect.x, desktop.width - keep));
  const y = Math.max(0, Math.min(rect.y, desktop.height - BAR_HEIGHT));
  return { ...rect, x: Math.round(x), y: Math.round(y) };
}

/**
 * Where the n-th new window goes: a cascade from the inline-start top corner (the left in LTR, the right in RTL),
 * wrapping back when it would leave the desktop.
 */
export function cascadePosition(index, size, desktop, rtl = false) {
  const margin = 24;
  const roomX = Math.max(1, desktop.width - size.width - margin * 2);
  const roomY = Math.max(1, desktop.height - size.height - margin * 2);
  const steps = Math.max(1, Math.min(Math.floor(roomX / CASCADE_STEP), Math.floor(roomY / CASCADE_STEP)) + 1);
  const k = index % steps;
  const offset = margin + k * CASCADE_STEP;
  const y = Math.min(offset, Math.max(0, desktop.height - size.height));
  const xStart = Math.min(offset, Math.max(0, desktop.width - size.width));
  const x = rtl ? desktop.width - size.width - xStart : xStart;
  return { x: Math.round(Math.max(0, x)), y: Math.round(y) };
}

/** The same rectangle, mirrored (the page direction changed): x counts from the other edge. */
export function mirrorRect(rect, desktop) {
  return { ...rect, x: Math.round(desktop.width - rect.x - rect.width) };
}

/**
 * The rectangle after a keyboard step. key: 'ArrowLeft' | 'ArrowRight' | 'ArrowUp' | 'ArrowDown'.
 * mode 'move' moves it; mode 'resize' grows / shrinks its width and height from the bottom right in LTR, from the
 * bottom left in RTL (the corner opposite the bar's start, where the user's resize grip is). Arrows are physical.
 */
export function keyboardStep(rect, key, mode, desktop, { large = false, rtl = false, min } = {}) {
  const step = large ? KEY_STEP_LARGE : KEY_STEP;
  const dx = key === 'ArrowLeft' ? -step : key === 'ArrowRight' ? step : 0;
  const dy = key === 'ArrowUp' ? -step : key === 'ArrowDown' ? step : 0;
  if (!dx && !dy) return rect;
  if (mode === 'move') return clampToDesktop({ ...rect, x: rect.x + dx, y: rect.y + dy }, desktop);
  // Resize: in RTL the grip is bottom-left, so Left grows the window (its left edge moves left).
  const dw = rtl ? -dx : dx;
  const size = clampSize(rect.width + dw, rect.height + dy, desktop, min);
  const x = rtl ? rect.x + rect.width - size.width : rect.x;
  return { ...rect, x, width: size.width, height: size.height };
}

/**
 * Applies a pointer resize: `edge` is any combination of n, s, e, w ('se', 'n', …); dx/dy the pointer's movement
 * since the gesture started; `start` the rectangle when it started.
 */
export function resizeRect(start, edge, dx, dy, desktop, min = { width: MIN_WIDTH, height: MIN_HEIGHT }) {
  let { x, y, width, height } = start;
  if (edge.includes('e')) width = start.width + dx;
  if (edge.includes('s')) height = start.height + dy;
  if (edge.includes('w')) width = start.width - dx;
  if (edge.includes('n')) height = start.height - dy;
  const size = clampSize(width, height, desktop, min);
  if (edge.includes('w')) x = start.x + start.width - size.width;
  if (edge.includes('n')) y = start.y + start.height - size.height;
  if (y < 0) { // the top edge never leaves the desktop
    size.height += y;
    y = 0;
  }
  return { x: Math.round(x), y: Math.round(y), width: size.width, height: size.height };
}

/** The states a window can be in. */
export const WINDOW_STATES = ['normal', 'minimized', 'maximized'];
