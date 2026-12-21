// MudTail Ads: the slot runtime both editions share. attach(element) turns
//   <div class="mud-ad" data-mud="ad-slot" data-ad-id="top"></div>
// into an ad: it reserves the room, labels it («إعلان» / "Advertisement"), waits for consent, loads GPT once and
// defines the slot from the page config. dispose() destroys the GPT slot and puts the element back as it was (a
// Blazor route change, or the element leaving the page).
//
// House ads (G3b): when the page config has a `house` block, the first thing a slot does is ask the Ads Server (one batched
// call per page view, 400 ms) whether a sponsorship or one of our own campaigns fills it. If so, house.js draws it:
// no GPT, no Prebid, no consent wait. Any other answer, an error or a timeout carries on exactly as below.
//
// The element itself is GPT's container (it gets an id when it has none) and the label is its ::before, so the
// behaviour adds no child of its own, except the mobile anchor's close button.
//
// Events, bubbling from the element (detail: { id, type, adUnit, … }):
//   ad:requested  GPT asked for an ad (with lazy loading, when the slot came near the viewport)
//   ad:auction    Prebid only: the auction is over (detail.status: 'bids' | 'failsafe' | 'error' | 'skipped', detail.ms); the
//                 slot is requested right after
//   ad:rendered   an ad is shown (detail.size = [w, h]; detail.house = true for a house ad, with detail.creative = its id)
//   ad:empty      no ad (detail.reason: 'no-fill' | 'unavailable'): the slot collapses
//   ad:closed     the visitor closed the mobile anchor
//   ad:refresh    (G3d, only with a valid `refresh` block) the slot was refreshed (detail.count = refreshes so far)

import { parseAdsConfig, adLabel } from './core/config.js';
import { sizeMapping, allSizes, reserveHeight, anchorApplies, anchorMaxHeight, lazyLoadOptions } from './core/layout.js';
import { loadGpt, createGptService, GPT_URL } from './gpt.js';
import { createPrebid, PREBID_URL } from './prebid/prebid.js';
import { buildAdUnit } from './prebid/core/adunits.js';
import { runAuction } from './prebid/core/auction.js';
import { auctionAllowed } from './prebid/core/consent.js';
import { staleKeys } from './prebid/core/targeting.js';
import { createRefreshController, createVisibility } from './refresh.js';
import { waitForConsent } from './consent.js';
import { createHouseClient, createHouseEvents, mountHouse, watchShown, HOUSE_TIMEOUT_MS } from './house.js';
import { ADS_EN, ADS_AR } from './messages.js';

const CONFIG_ID = 'mud-ads-config';
let counter = 0;

/**
 * options:
 *   config     the page config (object or JSON text); omitted → read from <script id="mud-ads-config"> on first use
 *   translate  (key) → text or undefined: extra texts for languages other than English and Arabic (MudTail's t())
 *   gptUrl, prebidUrl, consentTimeout, houseTimeout, now   for tests and special hosts
 */
export function createAdsRuntime({ win = window, doc = document, config = null, translate = null, gptUrl = GPT_URL, prebidUrl: initialPrebidUrl = PREBID_URL, consentTimeout = 4000, houseTimeout = HOUSE_TIMEOUT_MS, now = () => Date.now() } = {}) {
  let current = null; // parsed config
  let prebidUrl = initialPrebidUrl; // where the custom Prebid build loads from (setPrebidUrl)
  let prebidService = null; // the Prebid service once prepared (null = G1's path)
  let ready = null; // Promise<{ prebid }>: consent + GPT + page setup (prebid: the service, or null = G1's path)
  const active = new Map(); // elementId -> entry
  const texts = { en: ADS_EN, ar: ADS_AR };
  const houseClient = createHouseClient({ win, timeoutMs: houseTimeout });
  const houseEvents = createHouseEvents({ win });
  const shownSlots = new Set(); // slot codes already counted `shown` in this page view
  const houseBids = new Map(); // ad unit code (element id) → { slotId, creativeId }: house bids put into an auction this page view
  const houseResolved = new Set(); // slot ids already counted `won` or `lost` in this page view

  const gpt = createGptService({
    win,
    onSlotEvent: (elementId, name, event) => {
      if (name === 'viewable') { active.get(elementId)?.refresh?.viewable(); return; }
      if (name !== 'requested') prebidService?.slotRendered(elementId, { isBackfill: event?.isBackfill === true, isEmpty: name === 'empty' });
      const entry = active.get(elementId);
      if (!entry || entry.disposed) return;
      if (name === 'requested') { entry.refresh?.loading(); entry.state('requested'); entry.emit('requested'); return; }
      if (name === 'empty') { entry.state('empty'); entry.emit('empty', { reason: 'no-fill' }); entry.refresh?.rendered(true); return; }
      entry.state('rendered');
      entry.rendered?.(); // GPT replaces the container's children when it renders: the close button goes in after
      entry.emit('rendered', { size: Array.isArray(event.size) ? event.size : null, creativeId: event.creativeId ?? null, lineItemId: event.lineItemId ?? null });
      if (entry.refresh) entry.refresh.rendered(false); else startRefresh(entry);
    },
  });

  function configure(input) {
    const { config: parsed, errors } = parseAdsConfig(input);
    if (errors.length) console.warn('[MudTail Ads] config problems:', errors);
    current = parsed;
    houseClient.reset(); // a new config is a new page view: one batched house call, `shown` counted again
    shownSlots.clear();
    houseBids.clear();
    houseResolved.clear();
    if (ready) gpt.setPageTargeting(parsed.targeting);
    return { enabled: parsed.enabled, errors };
  }

  function getConfig() {
    if (current) return current;
    const node = doc.getElementById(CONFIG_ID);
    if (!node) return null;
    try { configure(node.textContent); } catch (e) { console.warn('[MudTail Ads]', e.message); current = parseAdsConfig({}).config; }
    return current;
  }

  function prepare(cfg) {
    if (!ready) {
      ready = waitForConsent({ win, expectCmp: Boolean(cfg.cmp), timeout: consentTimeout })
        .then((decision) => loadGpt({ win, doc, src: gptUrl }).then(() => {
          // Prebid only when the config asks for it and consent allows an auction; otherwise nothing of it is loaded.
          const prebid = cfg.prebid && auctionAllowed(decision)
            ? createPrebid({ win, doc, src: prebidUrl, prebid: cfg.prebid, decision, house: Boolean(cfg.house), onHouseResult: (type, code) => houseResult(cfg, type, code) })
            : null;
          prebidService = prebid;
          gpt.start(cfg, decision, lazyLoadOptions(cfg), { prebid: Boolean(prebid) });
          // The Prebid build loads once GPT is up, off the critical path
          if (prebid) {
            const start = () => prebid.init(); // never rejects
            if (typeof win.requestIdleCallback === 'function') win.requestIdleCallback(start); else win.setTimeout(start, 1); // called on win: a detached call is an Illegal invocation
          }
          return { prebid };
        }));
      ready.catch(() => { ready = null; }); // a later slot tries again
    }
    return ready;
  }

  /** The house bid's auction result (G3c): `won` or `lost`, once per slot per page view. `shown` and `click` happen inside Prebid's creative, not here. */
  function houseResult(cfg, type, code) {
    const info = houseBids.get(code);
    if (!info || houseResolved.has(info.slotId)) return;
    houseResolved.add(info.slotId);
    houseEvents.send(cfg, type, info.creativeId, info.slotId);
  }

  /** A picture path becomes an absolute address on an https page: the creative is drawn inside GAM's frame, where `/x` would point at GAM. */
  function absoluteImage(image) {
    const origin = win.location?.origin;
    return typeof image === 'string' && image.startsWith('/') && typeof origin === 'string' && origin.startsWith('https://') ? `${origin}${image}` : image;
  }

  function text(key, lang) {
    const base = String(lang || 'en').toLowerCase().split('-')[0];
    if (base !== 'en') return texts[base]?.[key] ?? translate?.(key) ?? ADS_EN[key];
    return ADS_EN[key];
  }

  /** Whether an auction (or, on a plain GPT page, an ad request) is still allowed: the consent answer read again. No answer in time = no. */
  function consentStillAllowed() {
    let timer = null;
    const none = new Promise((resolve) => { timer = win.setTimeout(() => resolve(null), 1500); });
    return Promise.race([waitForConsent({ win, expectCmp: false, timeout: 0 }), none]).then((decision) => { win.clearTimeout(timer); return decision !== null && auctionAllowed(decision); }, () => { win.clearTimeout(timer); return false; });
  }

  /**
   * G3d: after a normal bid slot first renders, a controller refreshes it by the rules in refresh.js. Only for a slot the server marked `refresh: true` (a refreshable type, no direct deal). Never for a closed one, or one the house path (sponsor, house) filled: those never get here.
   */
  function startRefresh(entry) {
    const cfg = entry.cfg;
    if (!cfg?.refresh || entry.disposed || !entry.doRefresh || entry.slotConfig.refresh !== true) return;
    if (entry.element.dataset.state === 'closed' || !entry.gptSlot) return;
    entry.refresh = createRefreshController({
      seconds: cfg.refresh.seconds,
      max: cfg.refresh.max,
      clock: { setTimeout: win.setTimeout.bind(win), clearTimeout: win.clearTimeout.bind(win), now },
      visibility: createVisibility({ win, doc, element: entry.element }),
      consentAllowed: consentStillAllowed,
      refresh: () => { if (entry.disposed || entry.element.dataset.state === 'closed') throw new Error('slot is gone'); return entry.doRefresh(); },
      onRefresh: (count) => entry.emit('refresh', { count }),
    });
    entry.refresh.start();
  }

  /**
   * With Prebid on, GPT does not fetch the ad by itself (disableInitialLoad). When the slot comes near the viewport
   * (the lazy margins, like GPT's own lazy loading) the auction runs, then the slot is refreshed: with the bids'
   * key-values, or without them when Prebid is late (failsafe), fails or has no unit for this slot. The page is
   * never blocked and the ad is always requested.
   */
  function serveWithPrebid(entry, slot, prebid, cfg, limits, lang) {
    const el = entry.element;
    // G3c: a CPM house campaign the Ads Server priced for this slot competes as the `house` bidder
    const bid = cfg.house ? houseClient.bidFor(slot.id) : null;
    const unit = buildAdUnit(slot, el.id, cfg.prebid, { width: win.innerWidth, ...limits, house: bid });
    const houseBid = bid && unit?.bids.some((b) => b.bidder === 'house')
      ? { cpm: bid.cpm, currency: bid.currency, creative: { ...bid.creative, image: absoluteImage(bid.creative.image) }, label: text('ads.sponsored', lang) }
      : null;
    if (houseBid) houseBids.set(el.id, { slotId: slot.id, creativeId: bid.creative.id });
    let over = false;
    const run = () => {
      if (entry.disposed || over) return;
      over = true;
      runAuction({
        request: unit ? (done) => prebid.request(unit, done, { slotType: slot.type, isLive: () => !entry.disposed && !entryDone(), houseBid }) : null,
        failsafeMs: cfg.prebid.failsafeMs,
        setTimer: win.setTimeout.bind(win),
        clearTimer: win.clearTimeout.bind(win),
      }).then((result) => {
        if (entry.disposed || entryDone()) return;
        entry.emit('auction', { status: result.status, ms: result.ms });
        gpt.refresh(entry.gptSlot);
      });
    };
    const entryDone = () => el.dataset.state === 'closed';
    // G3d: a refresh is a new auction for this ad unit without the house bidder (no house bid is handed over, so house counts
    // stay one per slot per page view), after the last round's key-values are cleared from the slot
    entry.doRefresh = async () => {
      gpt.clearPrebidTargeting(entry.gptSlot, staleKeys);
      const next = buildAdUnit(slot, el.id, cfg.prebid, { width: win.innerWidth, ...limits, house: null });
      const result = await runAuction({
        request: next ? (done) => prebid.request(next, done, { slotType: slot.type, isLive: () => !entry.disposed && !entryDone(), houseBid: null }) : null,
        failsafeMs: cfg.prebid.failsafeMs,
        setTimer: win.setTimeout.bind(win),
        clearTimer: win.clearTimeout.bind(win),
      });
      if (entry.disposed || entryDone()) throw new Error('slot is gone');
      entry.emit('auction', { status: result.status, ms: result.ms });
      gpt.refresh(entry.gptSlot);
    };
    entry.stopWatching = watchNearViewport(el, cfg, run);
  }

  /** Calls `fn` once when the element is within the lazy-load margin of the viewport. Returns a stop function. */
  function watchNearViewport(el, cfg, fn) {
    if (typeof win.IntersectionObserver !== 'function') { fn(); return () => {}; }
    const { fetchMarginPercent, mobileScaling } = cfg.gpt.lazy;
    const percent = fetchMarginPercent * (win.innerWidth < 768 ? mobileScaling : 1);
    const observer = new win.IntersectionObserver((records) => {
      if (records.some((r) => r.isIntersecting)) { observer.disconnect(); fn(); }
    }, { rootMargin: `${percent}% 0px ${percent}% 0px` });
    observer.observe(el);
    return () => observer.disconnect();
  }

  /** Attaches the ad to an element. Returns { dispose } or null (no config, ads off, unknown slot). */
  function attach(el) {
    const cfg = getConfig();
    if (!cfg?.enabled || !el) return null;
    const slot = cfg.slots.get(el.dataset.adId);
    if (!slot) {
      if (el.dataset.adId) console.warn(`[MudTail Ads] no slot "${el.dataset.adId}" in the config`);
      return null;
    }

    const lang = el.closest('[lang]')?.getAttribute('lang') || doc.documentElement.lang || 'en';
    const width = win.innerWidth;
    const height = win.innerHeight;
    const ownId = !el.id;
    if (ownId) el.id = `mud-ad-${slot.id}-${++counter}`;
    const addedClasses = ['mud-ad', `mud-ad--${slot.type}`].filter((c) => !el.classList.contains(c));
    el.classList.add(...addedClasses);
    el.dataset.adLabel = adLabel(cfg, lang, { [String(lang).toLowerCase().split('-')[0]]: text('ads.label', lang) });

    const entry = {
      slotId: slot.id,
      element: el,
      disposed: false,
      gptSlot: null,
      close: null,
      cfg,
      slotConfig: slot,
      refresh: null,
      doRefresh: null,
      state(value) { el.dataset.state = value; },
      emit(name, extra = {}) {
        el.dispatchEvent(new CustomEvent(`ad:${name}`, { bubbles: true, detail: { id: slot.id, type: slot.type, adUnit: slot.adUnit, ...extra } }));
      },
    };

    const isAnchor = slot.type === 'mobile-anchor';
    if (isAnchor && !anchorApplies(slot, width, height)) {
      entry.state('off'); // a phone-only format: nothing on wider screens
    } else {
      el.style.setProperty('--mud-ad-reserve', `${isAnchor ? 0 : reserveHeight(slot, width)}px`);
      entry.state('loading');
      if (isAnchor && slot.closable) {
        entry.rendered = () => {
          if (entry.close?.isConnected) return;
          const button = doc.createElement('button');
          button.type = 'button';
          button.className = 'mud-ad__close';
          button.setAttribute('aria-label', text('ads.close', lang));
          button.textContent = '×';
          button.addEventListener('click', () => {
            entry.state('closed');
            entry.refresh?.dispose();
            gpt.destroy(entry.gptSlot);
            entry.gptSlot = null;
            entry.stopHouse?.();
            entry.emit('closed');
          });
          el.appendChild(button);
          entry.close = button;
        };
      }
      active.set(el.id, entry);
      const serveGpt = () => {
        const mapping = isAnchor ? sizeMapping(slot, { maxHeight: anchorMaxHeight(height) }) : sizeMapping(slot);
        const sizes = isAnchor ? allSizes(slot).filter((s) => s !== 'fluid' && s[1] <= anchorMaxHeight(height)) : allSizes(slot);
        prepare(cfg).then(
          ({ prebid }) => {
            if (entry.disposed || el.dataset.state === 'closed') return;
            gpt.define({ elementId: el.id, adUnit: slot.adUnit, sizes, mapping, targeting: slot.targeting }, (gptSlot) => {
              if (entry.disposed) { gpt.destroy(gptSlot); return; }
              entry.gptSlot = gptSlot;
              if (!gptSlot) { entry.state('failed'); entry.emit('empty', { reason: 'unavailable' }); return; }
              if (prebid) serveWithPrebid(entry, slot, prebid, cfg, isAnchor ? { maxHeight: anchorMaxHeight(height) } : {}, lang);
              else entry.doRefresh = () => { gpt.refresh(entry.gptSlot); }; // plain GPT: the same rules, no auction
            });
          },
          () => {
            if (entry.disposed) return;
            entry.state('failed'); // gpt.js blocked or offline: give the room back to the article
            entry.emit('empty', { reason: 'unavailable' });
          },
        );
      };
      const serveHouse = (result) => {
        if (entry.disposed || el.dataset.state === 'closed') return;
        const creative = result.creative;
        const fail = () => {
          if (entry.disposed || el.dataset.state === 'closed') return;
          entry.stopHouse?.();
          entry.state('failed'); // the picture would not load: give the room back, like an empty GPT slot
          entry.emit('empty', { reason: 'unavailable', house: true });
        };
        const ready = () => {
          if (entry.disposed || el.dataset.state === 'closed' || el.dataset.state === 'rendered') return;
          entry.state('rendered');
          entry.rendered?.();
          entry.emit('rendered', { size: creative.width && creative.height ? [creative.width, creative.height] : null, creativeId: creative.id, house: true, outcome: result.outcome });
          // `shown`: once per slot per page view, when half of it is in view (on render without an IntersectionObserver)
          entry.stopWatching = watchShown(win, el, () => {
            if (entry.disposed || shownSlots.has(slot.id)) return;
            shownSlots.add(slot.id);
            houseEvents.send(cfg, 'shown', creative.id, slot.id);
          });
        };
        const mounted = mountHouse(doc, el, creative, {
          sponsoredLabel: text('ads.sponsored', lang),
          onReady: ready,
          onFail: fail,
          onClick: () => houseEvents.send(cfg, 'click', creative.id, slot.id),
        });
        entry.stopHouse = () => { entry.stopWatching?.(); entry.stopWatching = null; mounted.dispose(); entry.stopHouse = null; };
      };
      if (cfg.house) {
        houseClient.request(cfg, slot, { lang }).then((result) => {
          if (entry.disposed || el.dataset.state === 'closed') return;
          if (result) serveHouse(result); else serveGpt();
        });
      } else serveGpt();
    }

    return {
      id: slot.id,
      element: el,
      get state() { return el.dataset.state; },
      dispose() {
        if (entry.disposed) return;
        entry.disposed = true;
        entry.refresh?.dispose();
        entry.stopWatching?.();
        entry.stopHouse?.();
        gpt.destroy(entry.gptSlot);
        if (active.get(el.id) === entry) active.delete(el.id);
        entry.close?.remove();
        el.classList.remove(...addedClasses);
        el.style.removeProperty('--mud-ad-reserve');
        delete el.dataset.state;
        delete el.dataset.adLabel;
        if (ownId) el.removeAttribute('id');
      },
    };
  }

  return {
    attach,
    configure,
    /** Loads the custom Prebid build from another URL (before the first slot attaches). */
    setPrebidUrl(url) { prebidUrl = url; },
    /** The parsed config (null until configured or read from the page). */
    get config() { return getConfig(); },
    /** The live slots: [{ id, elementId, state }]. */
    slots: () => [...active.entries()].map(([elementId, e]) => ({ id: e.slotId, elementId, state: e.element.dataset.state ?? null })),
    texts,
  };
}
