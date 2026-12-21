// MudTail Ads: Google Publisher Tag (GPT). Loads gpt.js once, sets the page up (lazy loading, page key-values,
// non-personalised ads when consent says so), defines one GPT slot per ad element with its size mapping, and reports
// each slot's life on the element: ad:requested, ad:rendered, ad:empty.
//
// Everything that touches googletag runs in googletag.cmd, so the calls queue up until gpt.js has run.

export const GPT_URL = 'https://securepubads.g.doubleclick.net/tag/js/gpt.js';

const loads = new Map(); // src -> Promise<googletag>

/**
 * Loads gpt.js once per page (a second call returns the same promise; a <script> already on the page is reused).
 * Resolves with googletag when it has run; rejects when the script cannot load (an ad blocker, offline), and a
 * later call tries again.
 */
export function loadGpt({ win = window, doc = document, src = GPT_URL } = {}) {
  if (loads.has(src)) return loads.get(src);
  win.googletag = win.googletag || { cmd: [] };
  const promise = new Promise((resolve, reject) => {
    if (!doc.querySelector(`script[src="${src}"]`)) {
      const script = doc.createElement('script');
      script.async = true;
      script.src = src;
      script.crossOrigin = 'anonymous';
      script.addEventListener('error', () => { loads.delete(src); reject(new Error('gpt.js could not be loaded')); }, { once: true });
      doc.head.appendChild(script);
    }
    win.googletag.cmd.push(() => resolve(win.googletag));
  });
  loads.set(src, promise);
  return promise;
}

/**
 * The page's GPT service. `onSlotEvent(elementId, name, detail)` receives 'requested', 'rendered' and 'empty'.
 * start(config, decision) runs once; later configs only change the page key-values.
 */
export function createGptService({ win = window, onSlotEvent }) {
  let started = false;
  const cmd = (fn) => win.googletag.cmd.push(fn);
  const report = (name) => (event) => onSlotEvent(event.slot.getSlotElementId(), name, event);
  // Every creative in a cross-domain SafeFrame: a same-domain frame inherits the page's CSP, which breaks the
  // creative's own scripts (Google's CSP guide for GPT). Set once, before any slot is defined.
  let safeFrame = false;
  const forceSafeFrame = (googletag) => {
    if (safeFrame) return;
    safeFrame = true;
    if (typeof googletag.setConfig === 'function') googletag.setConfig({ safeFrame: { forceSafeFrame: true } });
    else googletag.pubads().setForceSafeFrame(true);
  };

  return {
    /**
     * `options.prebid` true: Prebid decides when each slot is requested. GPT's initial load is switched off and so is
     * its own lazy loading; the runtime runs the auction near the viewport and then calls refresh(slot).
     */
    start(config, decision, lazy, { prebid = false } = {}) {
      if (started) { this.setPageTargeting(config.targeting); return; }
      started = true;
      cmd(() => {
        const { googletag } = win;
        forceSafeFrame(googletag);
        const pubads = googletag.pubads();
        if (prebid) { // display() only registers the slot; refresh() fetches the ad
          if (typeof googletag.setConfig === 'function') googletag.setConfig({ disableInitialLoad: true });
          else pubads.disableInitialLoad();
        }
        else pubads.enableLazyLoad(lazy);
        for (const [key, values] of Object.entries(config.targeting)) pubads.setTargeting(key, values);
        // GPT reads the TC string itself; this only makes "non-personalised" explicit when that is all consent allows.
        if (decision?.npa) pubads.setPrivacySettings({ nonPersonalizedAds: true });
        // Empty slots are hidden by the slot itself (data-state="empty"), which also drops its reserved room.
        pubads.collapseEmptyDivs();
        pubads.addEventListener('slotRequested', report('requested'));
        pubads.addEventListener('slotRenderEnded', (event) => onSlotEvent(event.slot.getSlotElementId(), event.isEmpty ? 'empty' : 'rendered', event));
        // G3d: GPT counts an ad viewable (half in view for a second); the refresh controller waits for it
        pubads.addEventListener('impressionViewable', (event) => onSlotEvent(event.slot.getSlotElementId(), 'viewable', event));
        googletag.enableServices();
      });
    },

    setPageTargeting(targeting) {
      cmd(() => {
        const pubads = win.googletag.pubads();
        pubads.clearTargeting();
        for (const [key, values] of Object.entries(targeting)) pubads.setTargeting(key, values);
      });
    },

    /**
     * Defines and displays a slot in the element with id `elementId`. `mapping` is sizeMapping()'s output, `sizes`
     * every size it may ask for. Calls back with the GPT slot (null when GPT refused it, e.g. a duplicate id).
     */
    define({ elementId, adUnit, sizes, mapping, targeting }, done) {
      cmd(() => {
        const { googletag } = win;
        forceSafeFrame(googletag);
        const slot = googletag.defineSlot(adUnit, sizes, elementId);
        if (!slot) { done(null); return; }
        const builder = googletag.sizeMapping();
        for (const [viewport, list] of mapping) builder.addSize(viewport, list);
        slot.defineSizeMapping(builder.build());
        for (const [key, values] of Object.entries(targeting ?? {})) slot.setTargeting(key, values);
        slot.addService(googletag.pubads());
        googletag.display(elementId);
        done(slot);
      });
    },

    /** Requests the ad for a slot (with Prebid's key-values already set on it). */
    refresh(slot) {
      if (slot) cmd(() => win.googletag.pubads().refresh([slot]));
    },

    /** G3d: removes the last auction's `hb_*` key-values from the slot (`staleKeys` says which: all of them, the next round starts empty). */
    clearPrebidTargeting(slot, staleKeys) {
      if (!slot) return;
      cmd(() => {
        const keys = typeof slot.getTargetingKeys === 'function' ? slot.getTargetingKeys().filter((k) => /^hb_/i.test(k)) : [];
        for (const key of staleKeys(Object.fromEntries(keys.map((k) => [k, true])), {})) slot.clearTargeting?.(key);
      });
    },

    destroy(slot) {
      if (slot) cmd(() => win.googletag.destroySlots([slot]));
    },
  };
}
