// MudTail windows: non-modal windows that can be dragged, resized, minimised, maximised and restored, any number at
// once, with a stacking order (a click brings one to the front), a taskbar and full keyboard use. MudDialog stays the
// modal dialog; a window never blocks the page.
//
//   const win = openWindow({ title: 'Notes', content: element, width: 640, height: 420 });
//   win.minimize(); win.restore(); win.maximize(); win.close();
//
// Blazor renders its own window frames (ModuleDialogHost): getWindowManager().attach(frame, options) adds the same
// behaviour to markup it did not create. It never adds, moves or removes the frame's children; it sets only inline
// styles and data-state / data-active on the frame, which Blazor does not render, so Blazor's diffing is undisturbed.
//
// Markup (openWindow builds it; an adopted frame provides it):
//   <section class="mud-window" role="dialog" aria-modal="false" aria-labelledby="…">
//     <header class="mud-window__bar" data-window-drag tabindex="0">
//       <span class="mud-window__title" data-window-title id="…">Title</span>
//       <button data-window-action="minimize|maximize|close">…</button>
//     </header>
//     <div class="mud-window__body">…</div>
//     <div class="mud-window__resize" data-window-resize="n|s|e|w|ne|nw|se|sw"></div> ×8
//   </section>
//
// Windows are position: fixed with z-index var(--mud-zindex-window) (1250) + their place in the stack, re-packed on
// every change and capped below the modal dialogs (1300): windows sit over the app bar and drawers, never over a
// modal dialog, a popover, a tooltip or a toast.
import { t } from '../core/i18n.js';
import { getIconSvg } from '../core/icons.js';
import { isRtl } from '../core/direction.js';
import {
  WindowStack, toPixels, clampSize, clampToDesktop, cascadePosition, mirrorRect, keyboardStep, resizeRect,
  MIN_WIDTH, MIN_HEIGHT,
} from './model.js';

const Z_BASE = 1250;
const Z_SPAN = 49; // 1250 … 1299: always under --mud-zindex-dialog
const RESIZE_EDGES = ['n', 's', 'e', 'w', 'ne', 'nw', 'se', 'sw'];
const FOCUSABLE = 'a[href], button:not([disabled]), input:not([disabled]):not([type="hidden"]), select:not([disabled]), textarea:not([disabled]), [tabindex]:not([tabindex="-1"]), [contenteditable="true"]';
let seq = 0;

function px(n) {
  return `${Math.round(n)}px`;
}

function reducedMotion() {
  return !!globalThis.matchMedia?.('(prefers-reduced-motion: reduce)').matches;
}

// ───────────────────────── one window ─────────────────────────

export class MudWindow {
  constructor(manager, el, options) {
    this.manager = manager;
    this.el = el;
    this.options = options;
    this.id = options.id || el.dataset.windowId || `mud-window-${++seq}`;
    el.dataset.windowId = this.id;
    this.state = 'normal';
    this.rect = null;
    this.restoreRect = null;
    this._title = options.title ?? '';
    this._listeners = [];
    this._lastFocus = null;
    this._keyMode = null; // { start } while the keyboard moves / resizes it, so Escape can put it back
    this.bar = el.querySelector('[data-window-drag]');
    this.titleEl = el.querySelector('[data-window-title]');
    this._wire();
  }

  // ── setup ──

  _on(target, type, fn, opts) {
    target.addEventListener(type, fn, opts);
    this._listeners.push(() => target.removeEventListener(type, fn, opts));
  }

  _wire() {
    const el = this.el;
    if (!el.hasAttribute('role')) el.setAttribute('role', 'dialog');
    if (!el.hasAttribute('aria-modal')) el.setAttribute('aria-modal', 'false');
    if (!el.hasAttribute('tabindex')) el.tabIndex = -1;
    if (this.titleEl && !el.hasAttribute('aria-labelledby') && !el.hasAttribute('aria-label')) {
      if (!this.titleEl.id) this.titleEl.id = `${this.id}-title`;
      el.setAttribute('aria-labelledby', this.titleEl.id);
    }
    el.dataset.resizable = String(this.options.resizable !== false);
    if (this.bar) {
      if (!this.bar.hasAttribute('tabindex')) this.bar.tabIndex = 0;
      this.bar.setAttribute('aria-describedby', this.manager._hintId());
    }

    // A press anywhere in the window brings it to the front; so does focus arriving in it (Tab, a screen reader).
    this._on(el, 'pointerdown', () => this.focus({ moveFocus: false }), true);
    this._on(el, 'focusin', (e) => {
      this._lastFocus = e.target;
      this.focus({ moveFocus: false });
    });
    this._on(el, 'click', (e) => {
      const btn = e.target.closest?.('[data-window-action]');
      if (!btn || !el.contains(btn)) return;
      const action = btn.dataset.windowAction;
      if (action === 'minimize') this.minimize();
      else if (action === 'maximize') this.toggleMaximize();
      else if (action === 'close') this.close();
    });
    this._on(el, 'keydown', (e) => this._onKeyDown(e));
    if (this.bar) {
      this._on(this.bar, 'pointerdown', (e) => this._startDrag(e));
      this._on(this.bar, 'dblclick', (e) => {
        if (e.target.closest('button, a, input, select, textarea')) return;
        if (this.options.maximizable !== false) this.toggleMaximize();
      });
    }
    for (const handle of el.querySelectorAll('[data-window-resize]')) {
      this._on(handle, 'pointerdown', (e) => this._startResize(e, handle.dataset.windowResize));
    }
  }

  // ── geometry ──

  _desktop() {
    return this.manager.desktop();
  }

  _initialRect() {
    const desktop = this._desktop();
    const viewport = { width: globalThis.innerWidth || desktop.width, height: globalThis.innerHeight || desktop.height };
    const o = this.options;
    const size = clampSize(
      toPixels(o.width, desktop.width, viewport, 640),
      toPixels(o.height, desktop.height, viewport, 480),
      desktop,
      this._min(),
    );
    const rtl = isRtl();
    const pos = o.x !== undefined && o.y !== undefined
      ? { x: toPixels(o.x, desktop.width, viewport, 0), y: toPixels(o.y, desktop.height, viewport, 0) }
      : cascadePosition(this.manager._cascade++, size, desktop, rtl);
    return clampToDesktop({ ...pos, ...size }, desktop);
  }

  _min() {
    return { width: this.options.minWidth ?? MIN_WIDTH, height: this.options.minHeight ?? MIN_HEIGHT };
  }

  _apply() {
    const s = this.el.style;
    s.left = px(this.rect.x);
    s.top = px(this.rect.y);
    s.width = px(this.rect.width);
    s.height = px(this.rect.height);
  }

  /** Moves the window (CSS px from the desktop's top left); it stays reachable. */
  moveTo(x, y) {
    if (this.state === 'maximized') this.restore();
    this.rect = clampToDesktop({ ...this.rect, x, y }, this._desktop());
    this._apply();
    this.manager._emitChange(this);
  }

  /** Resizes the window, within its minimum and the desktop. */
  resizeTo(width, height) {
    if (this.state === 'maximized') this.restore();
    this.rect = { ...this.rect, ...clampSize(width, height, this._desktop(), this._min()) };
    this.rect = clampToDesktop(this.rect, this._desktop());
    this._apply();
    this.manager._emitChange(this);
  }

  getRect() {
    return { ...this.rect };
  }

  /** Mirrors the window (the page direction changed) and keeps it on the desktop (the viewport changed). */
  _relayout(mirror) {
    const desktop = this._desktop();
    if (mirror) {
      this.rect = mirrorRect(this.rect, desktop);
      if (this.restoreRect) this.restoreRect = mirrorRect(this.restoreRect, desktop);
    }
    this.rect = clampToDesktop({ ...this.rect, ...clampSize(this.rect.width, this.rect.height, desktop, this._min()) }, desktop);
    this._apply();
  }

  // ── pointer ──

  _startDrag(e) {
    if (e.button !== 0 || this.state === 'maximized') return;
    if (e.target.closest('button, a, input, select, textarea, [data-window-nodrag]')) return;
    e.preventDefault();
    const start = { ...this.rect };
    const sx = e.clientX;
    const sy = e.clientY;
    const desktop = this._desktop();
    this._gesture(e, this.bar, 'dragging', (ev) => {
      this.rect = clampToDesktop({ ...start, x: start.x + ev.clientX - sx, y: start.y + ev.clientY - sy }, desktop);
      this._apply();
    });
  }

  _startResize(e, edge) {
    if (e.button !== 0 || this.state !== 'normal' || this.options.resizable === false) return;
    if (!RESIZE_EDGES.includes(edge)) return;
    e.preventDefault();
    e.stopPropagation();
    const start = { ...this.rect };
    const sx = e.clientX;
    const sy = e.clientY;
    const desktop = this._desktop();
    this._gesture(e, e.currentTarget, 'resizing', (ev) => {
      this.rect = resizeRect(start, edge, ev.clientX - sx, ev.clientY - sy, desktop, this._min());
      this._apply();
    });
  }

  _gesture(e, target, flag, move) {
    try { target.setPointerCapture?.(e.pointerId); } catch { /* not capturable (synthetic event) */ }
    this.el.dataset[flag] = 'true';
    const up = () => {
      target.removeEventListener('pointermove', move);
      target.removeEventListener('pointerup', up);
      target.removeEventListener('pointercancel', up);
      delete this.el.dataset[flag];
      this.manager._emitChange(this);
    };
    target.addEventListener('pointermove', move);
    target.addEventListener('pointerup', up);
    target.addEventListener('pointercancel', up);
  }

  // ── keyboard ──

  _onKeyDown(e) {
    if (e.key === 'Escape') {
      if (this._keyMode) {
        e.preventDefault();
        e.stopPropagation();
        this.rect = this._keyMode.start;
        this._keyMode = null;
        this._apply();
        this.manager._announce(t('window.moveCanceled', {}, 'Move cancelled'));
        return;
      }
      if (this.options.closeOnEscape && !e.defaultPrevented) {
        e.preventDefault();
        e.stopPropagation();
        this.close();
      }
      return;
    }
    if (e.target !== this.bar) return; // the keys below belong to the title bar; the content keeps its own
    if (e.key === 'Enter' || e.key === ' ') {
      if (this.options.maximizable === false) return;
      e.preventDefault();
      this.toggleMaximize();
      return;
    }
    if (!e.key.startsWith('Arrow') || e.altKey || e.metaKey) return;
    if (this.state !== 'normal') return;
    const mode = e.shiftKey ? 'resize' : 'move';
    if (mode === 'resize' && this.options.resizable === false) return;
    e.preventDefault();
    if (!this._keyMode) this._keyMode = { start: { ...this.rect } };
    this.rect = keyboardStep(this.rect, e.key, mode, this._desktop(), { large: e.ctrlKey, rtl: isRtl(), min: this._min() });
    this._apply();
    clearTimeout(this._keyTimer);
    // The step ends (and Escape stops undoing it) a moment after the last key.
    this._keyTimer = setTimeout(() => {
      this._keyMode = null;
      this.manager._emitChange(this);
    }, 1500);
  }

  // ── state ──

  /** Brings the window to the front, restores it when minimised, and (by default) moves the focus into it. */
  focus({ moveFocus = true } = {}) {
    if (this._disposed) return;
    if (this.state === 'minimized') this._setState(this.restoreState ?? 'normal');
    this.manager._activate(this);
    if (moveFocus && !this.el.contains(document.activeElement)) {
      const target = this._lastFocus && this.el.contains(this._lastFocus) ? this._lastFocus : this.bar ?? this.el;
      target.focus?.({ preventScroll: true });
    }
  }

  minimize() {
    if (this.state === 'minimized' || this.options.minimizable === false) return;
    const hadFocus = this.el.contains(document.activeElement);
    this.restoreState = this.state;
    this._setState('minimized');
    this.manager._minimized(this, hadFocus);
    this.manager._announce(t('window.minimized', { title: this.getTitle() }, '{title} minimised'));
  }

  maximize() {
    if (this.state === 'maximized' || this.options.maximizable === false) return;
    if (this.state === 'normal') this.restoreRect = { ...this.rect };
    this._setState('maximized');
    this.manager._activate(this);
    this.manager._announce(t('window.maximized', { title: this.getTitle() }, '{title} maximised'));
  }

  /** Back to the normal size and place (from maximised or minimised). */
  restore() {
    if (this.state === 'normal') return;
    const wasMinimized = this.state === 'minimized';
    this._setState('normal');
    if (this.restoreRect) {
      this.rect = clampToDesktop(this.restoreRect, this._desktop());
      this._apply();
    }
    this.manager._activate(this);
    if (!wasMinimized) this.manager._announce(t('window.restored', { title: this.getTitle() }, '{title} restored'));
  }

  toggleMaximize() {
    if (this.state === 'maximized') this.restore();
    else this.maximize();
  }

  _setState(state) {
    if (this.state === state) return;
    const previous = this.state;
    this.state = state;
    this.el.dataset.state = state;
    const maxBtn = this.el.querySelector('[data-window-action="maximize"]');
    if (maxBtn) {
      const label = state === 'maximized' ? t('window.restore', {}, 'Restore') : t('window.maximize', {}, 'Maximise');
      maxBtn.setAttribute('aria-label', label);
      maxBtn.title = label;
      if (this.options.owned) maxBtn.innerHTML = getIconSvg(state === 'maximized' ? 'restore' : 'maximize', 16);
    }
    this.manager._renderTaskbar();
    this.options.onStateChange?.(state, previous, this);
  }

  getState() {
    return this.state;
  }

  getTitle() {
    return this._title || this.titleEl?.textContent?.trim() || t('window.untitled', {}, 'Window');
  }

  setTitle(title) {
    this._title = String(title ?? '');
    if (this.options.owned && this.titleEl) this.titleEl.textContent = this._title;
    this.manager._renderTaskbar();
  }

  /**
   * Asks the window to close: onClose runs (Blazor cancels the dialog there and removes the frame), then a window
   * openWindow built is removed. onClose returning false keeps it open.
   */
  close() {
    if (this._disposed) return;
    if (this.options.onClose?.(this) === false) return;
    if (this.options.owned) this.dispose();
  }

  /** Removes the window from the manager (and from the page when openWindow built it). Idempotent. */
  dispose() {
    if (this._disposed) return;
    this._disposed = true;
    clearTimeout(this._keyTimer);
    for (const off of this._listeners) off();
    this._listeners = [];
    const hadFocus = this.el.contains(document.activeElement);
    this.manager._remove(this, hadFocus);
    if (this.options.owned) this.el.remove();
    this.options.content?.dispose?.();
  }
}

// ───────────────────────── the manager ─────────────────────────

export class MudWindowManager {
  constructor() {
    this.windows = new Map();
    this.stack = new WindowStack();
    this._cascade = 0;
    this._taskbarSlot = null;
    this._floating = null;
    this._live = null;
    this._hint = null;
    this._listeners = [];
    this._changeHandlers = new Set();
    const onResize = () => this._relayoutAll(false);
    const onDir = () => { this._relayoutAll(true); this._renderTaskbar(); };
    const onLocale = () => { this._updateHint(); this._renderTaskbar(); };
    const onKey = (e) => {
      // Alt+F6: the next window (as in desktop apps that have several windows).
      if (e.key === 'F6' && e.altKey && this.windows.size) {
        e.preventDefault();
        this.cycle(e.shiftKey ? -1 : 1);
      }
    };
    globalThis.addEventListener?.('resize', onResize);
    globalThis.addEventListener?.('mud-direction-changed', onDir);
    globalThis.addEventListener?.('mud-locale-changed', onLocale);
    globalThis.document?.addEventListener('keydown', onKey);
    this._listeners.push(
      () => globalThis.removeEventListener?.('resize', onResize),
      () => globalThis.removeEventListener?.('mud-direction-changed', onDir),
      () => globalThis.removeEventListener?.('mud-locale-changed', onLocale),
      () => globalThis.document?.removeEventListener('keydown', onKey),
    );
  }

  /** The area windows live in: the viewport above the taskbar. */
  desktop() {
    const taskbar = this._floating && !this._floating.hidden ? this._floating.offsetHeight : 0;
    return {
      width: document.documentElement.clientWidth || globalThis.innerWidth || 1024,
      height: (globalThis.innerHeight || document.documentElement.clientHeight || 768) - taskbar,
    };
  }

  /**
   * Adds window behaviour to a frame (see the markup at the top of this file).
   * options: { id?, title?, width?, height?, x?, y?, minWidth?, minHeight?, resizable?, minimizable?, maximizable?,
   *            maximized?, closeOnEscape?, onClose?, onFocus?, onStateChange?, owned? }
   */
  attach(el, options = {}) {
    const win = new MudWindow(this, el, options);
    if (this.windows.has(win.id)) throw new Error(`MudTail: a window "${win.id}" is already open`);
    this.windows.set(win.id, win);
    this.stack.add(win.id);
    this._renderTaskbar(); // first, so the desktop already leaves room for it
    el.classList.add('mud-window');
    el.dataset.state = 'normal';
    win.rect = win._initialRect();
    win._apply();
    if (!reducedMotion()) {
      el.dataset.opening = 'true';
      setTimeout(() => { delete el.dataset.opening; }, 200);
    }
    if (options.maximized) win.maximize();
    win.focus({ moveFocus: options.focus !== false });
    this._renderTaskbar();
    return win;
  }

  /** The window with this id, or null. */
  get(id) {
    return this.windows.get(id) ?? null;
  }

  /** The open windows, back to front. */
  list() {
    return this.stack.order.map((id) => this.windows.get(id));
  }

  /** The front-most window that is not minimised, or null. */
  active() {
    const id = this.stack.front((i) => this.windows.get(i)?.state !== 'minimized');
    return id ? this.windows.get(id) : null;
  }

  /** Focuses the next (1) or previous (-1) window that is not minimised. */
  cycle(direction = 1) {
    const visible = (id) => this.windows.get(id)?.state !== 'minimized';
    const current = this.active()?.id ?? null;
    let id;
    if (direction >= 0) id = this.stack.next(current, visible);
    else {
      const ids = this.stack.order.filter(visible); // back to front: the back-most one is the "previous"
      id = ids.length ? ids[0] : null;
    }
    if (id) this.windows.get(id).focus();
  }

  closeAll() {
    for (const win of this.list()) win.close();
  }

  /** Raised after a window moved, resized, opened, closed or changed state: fn(window | null). Returns off(). */
  onChange(fn) {
    this._changeHandlers.add(fn);
    return () => this._changeHandlers.delete(fn);
  }

  _emitChange(win) {
    for (const fn of this._changeHandlers) {
      try { fn(win); } catch (e) { console.error('[MudTail] window change handler failed', e); }
    }
  }

  /**
   * Puts the taskbar into a slot of the shell (an empty element it renders, e.g. in its footer or app bar); null goes
   * back to the floating bar at the bottom of the page.
   */
  setTaskbar(slot) {
    if (this._taskbarSlot) this._taskbarSlot.replaceChildren();
    this._taskbarSlot = slot instanceof Element ? slot : null;
    this._renderTaskbar();
    this._relayoutAll(false);
  }

  _activate(win) {
    const changed = this.stack.bringToFront(win.id);
    const active = this.active();
    for (const w of this.windows.values()) {
      if (w === active) w.el.dataset.active = 'true';
      else delete w.el.dataset.active;
    }
    this._restack();
    if (changed || active === win) win.options.onFocus?.(win);
    this._renderTaskbar();
  }

  _minimized(win, hadFocus) {
    this.stack.sendToBack(win.id);
    this._restack();
    const next = this.active();
    if (next) next.el.dataset.active = 'true';
    delete win.el.dataset.active;
    this._renderTaskbar();
    if (hadFocus) {
      // The focus goes to the window's taskbar button, so the user can bring it back with Enter.
      const btn = this._taskbarEl()?.querySelector(`[data-window-target="${CSS.escape(win.id)}"]`);
      (btn ?? next?.bar ?? null)?.focus?.();
    }
  }

  _remove(win, hadFocus) {
    this.windows.delete(win.id);
    this.stack.remove(win.id);
    if (!this.windows.size) this._cascade = 0;
    this._restack();
    const next = this.active();
    if (next) next.el.dataset.active = 'true';
    this._renderTaskbar();
    if (hadFocus && next) next.focus();
    this._emitChange(null);
  }

  _restack() {
    this.stack.order.forEach((id, i) => {
      const w = this.windows.get(id);
      if (w) w.el.style.zIndex = String(Z_BASE + Math.min(i, Z_SPAN - 1) + 1);
    });
  }

  _relayoutAll(mirror) {
    for (const w of this.windows.values()) w._relayout(mirror);
  }

  // ── screen reader helpers: one shared hint and one live region ──

  _hintId() {
    if (!this._hint) {
      this._hint = document.createElement('span');
      this._hint.id = 'mud-window-hint';
      this._hint.hidden = true; // still read through aria-describedby
      document.body.appendChild(this._hint);
      this._updateHint();
    }
    return this._hint.id;
  }

  _updateHint() {
    if (this._hint) {
      this._hint.textContent = t('window.hint', {}, 'Arrow keys move the window, Shift with the arrow keys resizes it, Enter maximises or restores it.');
    }
  }

  _announce(text) {
    if (!this._live) {
      this._live = document.createElement('div');
      this._live.className = 'mud-sr-only';
      this._live.setAttribute('aria-live', 'polite');
      this._live.setAttribute('role', 'status');
      document.body.appendChild(this._live);
    }
    this._live.textContent = '';
    setTimeout(() => { if (this._live) this._live.textContent = text; }, 30);
  }

  // ── taskbar ──

  _taskbarEl() {
    if (this._taskbarSlot) return this._taskbarSlot;
    if (!this._floating) {
      this._floating = document.createElement('nav');
      this._floating.className = 'mud-taskbar mud-taskbar--floating';
      document.body.appendChild(this._floating);
    }
    return this._floating;
  }

  _renderTaskbar() {
    const bar = this._taskbarEl();
    const hasWindows = this.windows.size > 0;
    if (this._floating) {
      this._floating.hidden = !!this._taskbarSlot || !hasWindows;
      document.documentElement.style.setProperty('--mud-taskbar-height', this._floating.hidden ? '0px' : '44px');
    }
    bar.setAttribute('role', 'toolbar');
    bar.setAttribute('aria-label', t('window.taskbar', {}, 'Open windows'));
    bar.classList.add('mud-taskbar');
    const focusedId = document.activeElement?.closest?.('[data-window-target]')?.dataset.windowTarget ?? null;
    const active = this.active();
    // Taskbar order is the opening order, not the stacking order, so buttons do not jump around.
    const buttons = [...this.windows.values()].map((w) => {
      const btn = document.createElement('button');
      btn.type = 'button';
      btn.className = 'mud-taskbar__button';
      btn.dataset.windowTarget = w.id;
      btn.dataset.state = w.state;
      if (w === active) btn.dataset.active = 'true';
      btn.setAttribute('aria-pressed', String(w === active));
      const title = w.getTitle();
      btn.title = w.state === 'minimized' ? t('window.minimizedTitle', { title }, '{title} (minimised)') : title;
      btn.innerHTML = `<span class="mud-taskbar__icon" aria-hidden="true">${getIconSvg('window', 14)}</span><span class="mud-taskbar__label"></span>`;
      btn.querySelector('.mud-taskbar__label').textContent = title;
      btn.addEventListener('click', () => {
        if (w === this.active() && w.state !== 'minimized' && w.options.minimizable !== false) w.minimize();
        else w.focus();
      });
      btn.addEventListener('keydown', (e) => {
        if (e.key !== 'ArrowLeft' && e.key !== 'ArrowRight' && e.key !== 'Home' && e.key !== 'End') return;
        const all = [...bar.querySelectorAll('.mud-taskbar__button')];
        const i = all.indexOf(btn);
        const forward = (e.key === 'ArrowRight') !== isRtl(bar); // the visual next one, in either direction
        let j = e.key === 'Home' ? 0 : e.key === 'End' ? all.length - 1 : forward ? i + 1 : i - 1;
        j = (j + all.length) % all.length;
        e.preventDefault();
        all[j]?.focus();
      });
      return btn;
    });
    bar.replaceChildren(...buttons);
    if (focusedId) bar.querySelector(`[data-window-target="${CSS.escape(focusedId)}"]`)?.focus();
  }

  /** Closes every window, removes the taskbar and the helpers. */
  dispose() {
    for (const w of [...this.windows.values()]) w.dispose();
    for (const off of this._listeners) off();
    this._floating?.remove();
    this._live?.remove();
    this._hint?.remove();
    this._taskbarSlot?.replaceChildren();
    document.documentElement.style.removeProperty('--mud-taskbar-height');
    if (instance === this) instance = null;
  }
}

let instance = null;

/** The page's window manager (created on first use). */
export function getWindowManager() {
  if (!instance) instance = new MudWindowManager();
  return instance;
}

/** Builds the frame markup openWindow uses. */
function buildFrame(options) {
  const id = options.id || `mud-window-${++seq}`;
  const el = document.createElement('section');
  el.className = `mud-window ${options.className ?? ''}`.trim();
  el.dataset.windowId = id;
  el.setAttribute('role', 'dialog');
  el.setAttribute('aria-modal', 'false');
  el.setAttribute('aria-labelledby', `${id}-title`);

  const bar = document.createElement('header');
  bar.className = 'mud-window__bar';
  bar.setAttribute('data-window-drag', '');
  bar.tabIndex = 0;
  const title = document.createElement('span');
  title.className = 'mud-window__title';
  title.id = `${id}-title`;
  title.setAttribute('data-window-title', '');
  title.textContent = options.title ?? t('window.untitled', {}, 'Window');
  const actions = document.createElement('div');
  actions.className = 'mud-window__actions';
  const button = (action, icon, label) => {
    const b = document.createElement('button');
    b.type = 'button';
    b.className = 'mud-window__action';
    b.dataset.windowAction = action;
    b.setAttribute('aria-label', label);
    b.title = label;
    b.innerHTML = getIconSvg(icon, 16);
    return b;
  };
  if (options.minimizable !== false) actions.appendChild(button('minimize', 'minus', t('window.minimize', {}, 'Minimise')));
  if (options.maximizable !== false) actions.appendChild(button('maximize', 'maximize', t('window.maximize', {}, 'Maximise')));
  actions.appendChild(button('close', 'close', t('common.close', {}, 'Close')));
  bar.append(title, actions);

  const body = document.createElement('div');
  body.className = 'mud-window__body';
  const content = options.content;
  if (typeof content === 'string') body.innerHTML = content;
  else if (content instanceof Element) body.appendChild(content);
  else if (content?.getElement) body.appendChild(content.getElement());

  el.append(bar, body);
  if (options.resizable !== false) {
    for (const edge of RESIZE_EDGES) {
      const h = document.createElement('div');
      h.className = `mud-window__resize mud-window__resize--${edge}`;
      h.dataset.windowResize = edge;
      h.setAttribute('aria-hidden', 'true');
      el.appendChild(h);
    }
  }
  return { el, id, body };
}

/**
 * Opens a window and returns it (a MudWindow: focus, minimize, maximize, restore, toggleMaximize, moveTo, resizeTo,
 * setTitle, getState, getRect, close, dispose).
 * options: { id?, title, content (Element | HTML string | { getElement(), dispose? }), width?, height? (px or CSS
 *            length: '640px', '60vw', '50%'), x?, y?, minWidth?, minHeight?, resizable?, minimizable?, maximizable?,
 *            maximized?, closeOnEscape? (default false: Escape stays with the content), className?,
 *            onClose?(win) (return false to keep it open), onFocus?(win), onStateChange?(state, previous, win) }
 */
export function openWindow(options = {}) {
  const manager = options.manager ?? getWindowManager();
  const { el, id, body } = buildFrame(options);
  (options.container ?? document.body).appendChild(el);
  const win = manager.attach(el, { ...options, id, owned: true });
  win.body = body;
  return win;
}

/**
 * Keeps Tab and Shift+Tab inside an element (a modal dialog). Windows never trap the focus. Returns release().
 */
export function trapFocus(el) {
  if (!el) return () => {};
  const onKey = (e) => {
    if (e.key !== 'Tab') return;
    const items = [...el.querySelectorAll(FOCUSABLE)].filter((n) => n.offsetParent !== null || n === document.activeElement);
    if (!items.length) {
      e.preventDefault();
      el.focus?.();
      return;
    }
    const first = items[0];
    const last = items[items.length - 1];
    const inside = el.contains(document.activeElement);
    if (e.shiftKey && (document.activeElement === first || !inside || document.activeElement === el)) {
      e.preventDefault();
      last.focus();
    } else if (!e.shiftKey && (document.activeElement === last || !inside)) {
      e.preventDefault();
      first.focus();
    }
  };
  el.addEventListener('keydown', onKey);
  return () => el.removeEventListener('keydown', onKey);
}
