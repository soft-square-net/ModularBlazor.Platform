// MudTail Ads: ad refresh (G3d), one controller per slot. Off unless the page config has a valid `refresh` block.
//
// The rules live here, in code, not in settings:
//   - the waiting time (`seconds`) counts only while the slot is eligible: at least half in view, tab visible, window
//     focused. It pauses when any of those fails and resumes with what is left (it never restarts);
//   - the previous ad must have rendered (not empty) and been viewable (GPT impressionViewable after its last load);
//   - at most `max` refreshes per slot per page view;
//   - before each refresh the consent decision is read again: if an auction is no longer allowed, the slot stops for good;
//   - any failure stops the slot. dispose() clears every timer and listener.
//
// The controller is DOM-free: the clock, the visibility source and every callback are injected, so the tests run it
// with fake timers. createVisibility() is the browser's visibility source.

/** Seconds of eligible time between loads: the Ads Server clamps to this range, anything else here means "off". */
export const REFRESH_SECONDS = Object.freeze({ min: 30, max: 300 });
/** Refreshes per slot per page view. */
export const REFRESH_MAX = Object.freeze({ min: 1, max: 5 });

/**
 * options:
 *   seconds, max        from the page config (already validated by parseRefresh)
 *   clock               { setTimeout, clearTimeout, now }
 *   visibility          { eligible(): boolean, subscribe(fn): unsubscribe }  (half in view + visible + focused)
 *   consentAllowed()    → boolean | Promise<boolean>: whether an auction is still allowed
 *   refresh()           → Promise|void: clears last round's targeting, runs the new auction, requests the slot
 *   onRefresh(count)    called after each refresh was requested
 *   onStop(reason)      called once when the slot stops for good ('max' | 'consent' | 'empty' | 'error' | 'disposed')
 *
 * The runtime tells the controller what GPT reports: rendered(isEmpty), viewable(), loading() (a new request started).
 */
export function createRefreshController({ seconds, max, clock, visibility, consentAllowed, refresh, onRefresh = () => {}, onStop = () => {} }) {
  const interval = seconds * 1000;
  let remaining = interval; // eligible time still to wait
  let timer = null;
  let startedAt = 0; // clock.now() when the running timer began
  let rendered = false; // the current ad rendered (not empty)
  let viewable = false; // GPT impressionViewable fired after the last load
  let due = false; // the waiting time is over; only the viewability is missing
  let busy = false; // a refresh is in progress
  let stopped = false;
  let count = 0;
  let unsubscribe = null;

  const pause = () => {
    if (timer == null) return;
    clock.clearTimeout(timer);
    timer = null;
    remaining = Math.max(0, remaining - (clock.now() - startedAt));
  };

  function stop(reason) {
    if (stopped) return;
    stopped = true;
    if (timer != null) { clock.clearTimeout(timer); timer = null; }
    unsubscribe?.();
    unsubscribe = null;
    onStop(reason);
  }

  async function fire() {
    timer = null;
    remaining = 0;
    if (stopped || busy) return;
    if (count >= max) { stop('max'); return; }
    if (!viewable) { due = true; return; } // waits for impressionViewable, then fires at once
    due = false;
    busy = true;
    try {
      if (!(await consentAllowed())) { stop('consent'); return; }
      if (stopped) return;
      rendered = false; // the next render decides whether the slot goes on
      viewable = false;
      remaining = interval;
      await refresh();
      if (stopped) return;
      count++;
      onRefresh(count);
      if (count >= max) { stop('max'); return; }
    } catch {
      stop('error');
      return;
    } finally {
      busy = false;
    }
    update(); // the new ad may have rendered while the call was in flight
  }

  /** Starts or pauses the timer according to the current state. */
  function update() {
    if (stopped || busy) return;
    const eligible = rendered && visibility.eligible();
    if (!eligible) { pause(); return; }
    if (due) { if (viewable) fire(); return; }
    if (timer != null) return;
    startedAt = clock.now();
    timer = clock.setTimeout(fire, remaining);
  }

  return {
    /** Starts watching; call when the slot's first ad has rendered. */
    start() {
      if (stopped || unsubscribe) return;
      rendered = true;
      unsubscribe = visibility.subscribe(update);
      update();
    },
    /** GPT's slotRenderEnded for this slot. An empty ad ends the refreshing. */
    rendered(isEmpty) {
      if (stopped) return;
      if (isEmpty) { stop('empty'); return; }
      rendered = true;
      update();
    },
    /** GPT's impressionViewable for this slot. */
    viewable() {
      if (stopped) return;
      viewable = true;
      update();
    },
    /** GPT started a new request for the slot: the viewable flag starts over. */
    loading() { viewable = false; },
    dispose() { stop('disposed'); },
    get count() { return count; },
    get stopped() { return stopped; },
  };
}

/**
 * The browser's visibility source for one element: at least half in view (IntersectionObserver), the tab visible
 * (document.visibilityState) and the window focused (focus / blur, document.hasFocus()). Without an
 * IntersectionObserver the slot is never "in view": no refresh rather than a blind one.
 */
export function createVisibility({ win, doc, element }) {
  let inView = false;
  let observer = null;
  const listeners = new Set();
  const notify = () => { for (const fn of [...listeners]) fn(); };
  const visible = () => doc?.visibilityState !== 'hidden';
  const focused = () => (typeof doc?.hasFocus === 'function' ? doc.hasFocus() : true);
  const onFocus = notify;
  const onVisibility = notify;
  let attached = false;

  const attach = () => {
    if (attached) return;
    attached = true;
    if (typeof win.IntersectionObserver === 'function') {
      observer = new win.IntersectionObserver((records) => {
        const last = records[records.length - 1];
        inView = Boolean(last) && last.isIntersecting && last.intersectionRatio >= 0.5;
        notify();
      }, { threshold: [0, 0.5, 1] });
      observer.observe(element);
    }
    win.addEventListener?.('focus', onFocus);
    win.addEventListener?.('blur', onFocus);
    doc?.addEventListener?.('visibilitychange', onVisibility);
  };
  const detach = () => {
    if (!attached) return;
    attached = false;
    observer?.disconnect();
    observer = null;
    win.removeEventListener?.('focus', onFocus);
    win.removeEventListener?.('blur', onFocus);
    doc?.removeEventListener?.('visibilitychange', onVisibility);
  };

  return {
    eligible: () => inView && visible() && focused(),
    subscribe(fn) {
      listeners.add(fn);
      attach();
      return () => { listeners.delete(fn); if (!listeners.size) detach(); };
    },
  };
}
