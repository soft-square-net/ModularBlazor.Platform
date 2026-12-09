// MudTail Ads / Prebid, DOM-free: the timing of one slot's auction. The rule that matters: the page is never
// blocked and GAM is always called. Whatever happens (bids back, Prebid's own timeout, an error, Prebid never
// loading), the promise resolves once, no later than `failsafeMs`, and the caller then sets targeting and
// refreshes the slot.

/**
 * Runs `request` (starts the auction, calls `done(bids)` when Prebid has bids back or its timeout passed) against
 * the failsafe clock. Resolves once, never rejects, with
 *   { status: 'bids' | 'failsafe' | 'error' | 'skipped', ms }
 * `request` may also return a promise; a throw or rejection is status 'error'. When the failsafe wins, the late
 * `done` is ignored here (the caller may still read Prebid's targeting then: it is only what has arrived).
 */
export function runAuction({ request, failsafeMs, now = () => Date.now(), setTimer = setTimeout, clearTimer = clearTimeout }) {
  const started = now();
  return new Promise((resolve) => {
    let settled = false;
    let timer = null;
    const finish = (status) => {
      if (settled) return;
      settled = true;
      if (timer != null) clearTimer(timer);
      resolve({ status, ms: now() - started });
    };
    timer = setTimer(() => finish('failsafe'), failsafeMs);
    if (!request) { finish('skipped'); return; }
    try {
      const result = request(() => finish('bids'));
      if (result && typeof result.then === 'function') result.then(undefined, () => finish('error'));
    } catch {
      finish('error');
    }
  });
}
