// MudTail Ads / Prebid: loads the custom Prebid.js build lazily (only when the page config has prebid.enabled),
// configures it from the page config and runs one slot's auction. Everything that decides something lives in
// ./core (DOM-free, tested); this file is the glue to window.pbjs.
//
// The build is `mudtail.prebid.js` (npm run build:prebid): a classic script that defines window.pbjs, served next to
// the ads script. Prebid is never a dependency of the plugin: a page without prebid.enabled never fetches it, and a
// page where it fails to load simply runs G1's path (the failsafe calls GAM without bids).

import { buildPbjsConfig } from './core/adunits.js';
import { AUDIENCE_KEY, activeHash, forgetUid2, forgetUserIds, uid2Allowed, userIdsAllowed } from '../core/audience.js';
import { DESKTOP_MIN_WIDTH } from '../core/config.js';
import { consentConfig } from './core/consent.js';
import { createAnalytics } from './core/analytics.js';

/** The build sits next to the file that loads it (dist/, or UI.MudTail's js/plugins/). */
export const PREBID_URL = new URL('./mudtail.prebid.js', import.meta.url).href;

/** Prebid events the analytics reducer reads. */
export const ANALYTICS_EVENTS = Object.freeze(['bidResponse', 'bidWon', 'bidRejected', 'bidTimeout', 'noBid']);

const loads = new Map(); // src -> Promise<pbjs>

/**
 * Loads the Prebid build once per page (a second call returns the same promise; a <script> already there is reused).
 * Resolves with window.pbjs when it has run; rejects when the script cannot load, and a later call tries again.
 */
export function loadPrebid({ win = window, doc = document, src = PREBID_URL } = {}) {
  if (loads.has(src)) return loads.get(src);
  win.pbjs = win.pbjs || {};
  win.pbjs.que = win.pbjs.que || [];
  const promise = new Promise((resolve, reject) => {
    if (!doc.querySelector(`script[src="${src}"]`)) {
      const script = doc.createElement('script');
      script.async = true;
      script.src = src;
      script.addEventListener('error', () => { loads.delete(src); script.remove?.(); reject(new Error('the Prebid build could not be loaded')); }, { once: true });
      doc.head.appendChild(script);
    }
    win.pbjs.que.push(() => resolve(win.pbjs));
  });
  loads.set(src, promise);
  return promise;
}

/** localStorage, or null when the browser blocks it (reading the property can throw). */
function localStorageOf(win) {
  try { return win.localStorage ?? null; } catch { return null; }
}

/** Removes the UID2 token Prebid stored, but keeps the reader's sign-up record (it may become usable after a consent change). */
function forgetUid2Tokens(storage) {
  let record = null;
  try { record = storage?.getItem?.(AUDIENCE_KEY) ?? null; } catch { /* blocked */ }
  forgetUid2(storage);
  if (record != null) { try { storage.setItem(AUDIENCE_KEY, record); } catch { /* blocked */ } }
}

/** sendBeacon with a JSON body; false when the browser has none or refuses it. */
export function beacon(win, url, body) {
  const nav = win.navigator;
  if (typeof nav?.sendBeacon !== 'function') return false;
  return nav.sendBeacon(url, new Blob([body], { type: 'application/json' }));
}

/**
 * The page's Prebid service.
 *   prebid     config.prebid (parsed)    decision  the consent decision
 *   init()     loads and configures Prebid once; resolves with pbjs, or null when it cannot load (never rejects)
 *   request(unit, done, { slotType, isLive })   runs one slot's auction; `done()` is called when the bids are back and their
 *              targeting is on the GPT slot (or on any failure after Prebid's own timeout). `isLive()` false → skip.
 *   remove(code)   forget a slot's unit
 */
export function createPrebid({ win = window, doc = document, src = PREBID_URL, prebid, decision, send = (url, body) => beacon(win, url, body), random = Math.random }) {
  let ready = null;
  const byCode = new Map(); // ad unit code → { slotType }
  let analytics = { record() {}, flush() { return 0; } };

  function init() {
    if (!ready) {
      ready = loadPrebid({ win, doc, src }).then((pbjs) => {
        const storage = localStorageOf(win);
        const allowed = uid2Allowed(decision, prebid.uid2, storage);
        if (!allowed && prebid.uid2) forgetUid2Tokens(storage); // no consent (or an opt-out) now: no token kept from before
        const idsAllowed = userIdsAllowed(decision); // SharedID and ID5: the same consent as UID2, without the sign-up
        if (!idsAllowed) forgetUserIds(prebid.userIds, { storage, doc, hostname: win.location?.hostname });
        pbjs.setConfig(buildPbjsConfig(
          idsAllowed ? prebid : { ...prebid, userIds: [] },
          consentConfig(decision, { timeoutMs: prebid.timeoutMs, hasCmp: typeof win.__tcfapi === 'function' }),
          { deviceType: () => (win.innerWidth >= DESKTOP_MIN_WIDTH ? 'desktop' : 'mobile'), emailHash: allowed ? activeHash(storage) : null },
        ));
        analytics = createAnalytics({
          config: prebid.analytics,
          lookup: (code) => byCode.get(code) ?? null,
          send,
          random,
        });
        if (analytics.sampled && typeof pbjs.onEvent === 'function') {
          for (const name of ANALYTICS_EVENTS) pbjs.onEvent(name, (payload) => analytics.record(name, payload));
          const flush = () => analytics.flush();
          win.addEventListener?.('pagehide', flush);
          doc.addEventListener?.('visibilitychange', () => { if (doc.visibilityState === 'hidden') flush(); });
        }
        return pbjs;
      }).catch((error) => {
        console.warn('[MudTail Ads] Prebid is off for this page:', error?.message ?? error); // the slots are requested without bids
        return null;
      });
    }
    return ready;
  }

  return {
    init,
    request(unit, done, { slotType = 'unknown', isLive = () => true } = {}) {
      byCode.set(unit.code, { slotType, size: unit.mediaTypes?.banner?.sizes?.[0]?.join('x') ?? null });
      return init().then((pbjs) => {
        if (!pbjs || !isLive()) { done(); return; }
        let answered = false;
        const back = () => {
          if (answered) return;
          answered = true;
          try { pbjs.setTargetingForGPTAsync([unit.code]); } catch { /* GAM is called without the key-values */ }
          done();
        };
        pbjs.requestBids({ adUnits: [unit], timeout: prebid.timeoutMs, bidsBackHandler: back });
      });
    },
    /** GPT's slotRenderEnded for the slot: `{ isBackfill, isEmpty }`. Lets analytics tell a lost bid from a won one. */
    slotRendered: (code, info) => analytics.slotRendered?.(code, info),
    remove(code) {
      byCode.delete(code);
    },
    flush: () => analytics.flush(),
    get sampled() { return Boolean(analytics.sampled); },
  };
}
