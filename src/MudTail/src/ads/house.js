// MudTail Ads: house ads (G3b). The Ads Server decides, per slot, whether a booked sponsorship or one of our own
// campaigns fills it (outcome "sponsor" | "house") or the slot goes the usual way through GPT and Prebid ("bid").
// This file holds everything the browser does for that, apart from wiring it into a slot (runtime.js):
//
//   peekAuction     whether consent already allows an auction, read without waiting (house ads never wait for consent)
//   parseHouseReply the decision reply, checked: anything unexpected becomes "bid" (the slot is left to GPT)
//   createHouseClient   one batched decision call per page view, 400 ms timeout, any failure → null
//   createHouseEvents   `shown` / `click` counters through sendBeacon (fetch with keepalive as the fallback)
//   mountHouse      draws the creative (image or native card); text only through textContent and attributes
//   watchShown      calls back once when at least half of the element has been in view
//
// No cookies, no storage, no viewer id: the calls carry the page's section, language, post id, the device class and the
// slots, and the counters carry (type, creative, slot code). Nothing here loads GPT, Prebid or the CMP.

import { sizesAt } from './core/layout.js';
import { consentDecision } from './core/consent.js';
import { auctionAllowed } from './prebid/core/consent.js';
import { DESKTOP_MIN_WIDTH } from './core/config.js';

export const HOUSE_TIMEOUT_MS = 400;
export const HOUSE_MAX_SLOTS = 20;
const MAX_TEXT = 300;
const MAX_URL = 2048;

const isObject = (v) => v !== null && typeof v === 'object' && !Array.isArray(v);
const positiveInt = (v) => (Number.isInteger(v) && v > 0 && v <= 100000 ? v : null);
const text = (v) => (typeof v === 'string' ? v.trim().slice(0, MAX_TEXT) : '');
const BAD_URL_CHARS = /[\s\u0000-\u001f\u007f]/;

/** A picture address we draw: a path on the site (`/x`, not `//host` or `/\host`) or an https address. Else null. */
export function safeImage(value) {
  if (typeof value !== 'string' || value.length > MAX_URL || BAD_URL_CHARS.test(value)) return null;
  return /^\/(?![/\\])/.test(value) || /^https:\/\/[^/\\]/i.test(value) ? value : null;
}

/** An address a click goes to: https only. Else null. */
export function safeClick(value) {
  if (typeof value !== 'string' || value.length > MAX_URL || BAD_URL_CHARS.test(value)) return null;
  return /^https:\/\/[^/\\]/i.test(value) ? value : null;
}

/**
 * Whether the visitor's consent already allows an auction, decided from what the page knows right now and never by
 * waiting: house ads must not wait for the consent dialog.
 *   no CMP on the page and none named in the config → the same answer the GPT path gets (an auction is allowed)
 *   the CMP answers at once with a final decision   → auctionAllowed(that decision)
 *   anything else (CMP still loading, dialog open, no answer yet, error) → false
 * `false` is the safe side: it never claims a consent the visitor has not given. The Ads Server then lets a matching
 * house campaign fill the slot, which is exactly what the plan wants where no auction is allowed.
 */
export function peekAuction(win, cfg) {
  if (typeof win.__tcfapi !== 'function') return cfg?.cmp ? false : auctionAllowed(consentDecision(null));
  let decision = null;
  try {
    win.__tcfapi('getTCData', 2, (tcData, success) => { if (success && tcData) decision = consentDecision(tcData); });
  } catch { return false; }
  return Boolean(decision?.ready) && auctionAllowed(decision);
}

/** One creative of the reply → plain data, or null when it is not usable (then the slot is left to GPT). */
function parseCreative(raw) {
  if (!isObject(raw)) return null;
  const id = positiveInt(raw.id);
  if (!id || (raw.kind !== 'image' && raw.kind !== 'native')) return null;
  const image = safeImage(raw.image);
  const title = text(raw.title);
  if (raw.kind === 'image' && !image) return null;
  if (raw.kind === 'native' && !title) return null;
  return {
    id, kind: raw.kind, image, title,
    width: positiveInt(raw.width), height: positiveInt(raw.height),
    alt: text(raw.alt), sponsor: text(raw.sponsor), click: safeClick(raw.click),
  };
}

/**
 * The decision reply `{ slots: { code: { outcome, creative? } } }` → Map(code → { outcome, creative }) for the slots
 * a house ad fills. A `bid` slot, an unknown outcome, a missing or unusable creative are simply not in the map.
 */
export function parseHouseReply(json) {
  const out = new Map();
  const slots = isObject(json) && isObject(json.slots) ? json.slots : {};
  for (const [code, entry] of Object.entries(slots)) {
    if (!isObject(entry) || (entry.outcome !== 'sponsor' && entry.outcome !== 'house')) continue;
    const creative = parseCreative(entry.creative);
    if (creative) out.set(code, { outcome: entry.outcome, creative });
  }
  return out;
}

const first = (v) => (Array.isArray(v) ? v[0] : v) ?? undefined;

/** The slot's entry in the request: its code and type, and the largest fixed size it may serve at this width. */
function requestSlot(slot, width) {
  const sizes = sizesAt(slot, width).filter((s) => s !== 'fluid');
  const best = sizes.reduce((a, s) => (!a || s[0] * s[1] > a[0] * a[1] ? s : a), null);
  return { code: slot.id, type: slot.type, ...(best ? { width: best[0], height: best[1] } : {}) };
}

/**
 * The page's house decision calls.
 *   request(cfg, slot, { lang })  → Promise<{ outcome, creative } | null>   (null: carry on through GPT as before)
 * The first request of a page view opens a batch; slots that attach in the same tick join it and one call goes out
 * (at most 20 slots per call, the rest in a following call). A slot attaching after that makes its own call. A call
 * that times out (400 ms), fails or is not 2xx marks the page view as failed: later slots skip the call, so a broken
 * endpoint costs one wait, not one per slot. reset() starts a new page view (a Blazor route change).
 */
export function createHouseClient({ win = window, timeoutMs = HOUSE_TIMEOUT_MS } = {}) {
  let generation = 0;
  let batch = null;
  let started = false;
  let failed = false;

  function meta(cfg, lang) {
    const t = cfg.targeting ?? {};
    const body = {
      section: first(t.section), lang: first(t.lang) ?? (lang || undefined), post: first(t.post),
      auction: peekAuction(win, cfg),
      device: win.innerWidth < DESKTOP_MIN_WIDTH ? 'mobile' : 'desktop',
    };
    return Object.fromEntries(Object.entries(body).filter(([, v]) => v !== undefined && v !== ''));
  }

  /** One call: resolves with the Map of the slots a house ad fills, or null on any failure. */
  function call(cfg, slots, lang) {
    const mine = generation;
    const body = JSON.stringify({ ...meta(cfg, lang), slots: slots.map((s) => requestSlot(s.slot, s.width)) });
    return new Promise((resolve) => {
      let settled = false;
      const controller = typeof win.AbortController === 'function' ? new win.AbortController() : null;
      const timer = win.setTimeout(() => { controller?.abort(); done(null); }, timeoutMs);
      function done(value) {
        if (settled) return;
        settled = true;
        win.clearTimeout(timer);
        if (value === null && mine === generation) failed = true;
        resolve(value);
      }
      if (typeof win.fetch !== 'function') { done(null); return; }
      try {
        win.fetch(cfg.house.url, {
          method: 'POST', headers: { 'content-type': 'application/json' }, body,
          credentials: 'omit', cache: 'no-store', keepalive: false, signal: controller?.signal,
        })
          .then((response) => (response.ok ? response.json() : null))
          .then((json) => done(json === null ? null : parseHouseReply(json)))
          .catch(() => done(null));
      } catch { done(null); }
    });
  }

  function flush(b) {
    if (batch === b) batch = null;
    if (b.generation !== generation) return;
    started = true;
    for (let i = 0; i < b.items.length; i += HOUSE_MAX_SLOTS) {
      const chunk = b.items.slice(i, i + HOUSE_MAX_SLOTS);
      call(b.cfg, chunk, b.lang).then((map) => {
        for (const item of chunk) item.resolve(map?.get(item.slot.id) ?? null);
      });
    }
  }

  return {
    request(cfg, slot, { lang } = {}) {
      if (!cfg?.house || failed) return Promise.resolve(null);
      return new Promise((resolve) => {
        const item = { slot, width: win.innerWidth, resolve };
        if (started) { // after the page's batch: this slot asks for itself
          call(cfg, [item], lang).then((map) => resolve(map?.get(slot.id) ?? null));
          return;
        }
        if (!batch) {
          const b = batch = { cfg, lang, items: [], generation };
          Promise.resolve().then(() => flush(b));
        }
        batch.items.push(item);
      });
    },
    reset() { generation++; batch = null; started = false; failed = false; },
  };
}

/**
 * The counters: `send(cfg, type, creativeId, slotCode)` posts `{ events: [{ type, creative, slot }] }` to
 * cfg.house.eventsUrl with sendBeacon, or with fetch (keepalive) when the beacon is missing or refuses. Nothing that
 * identifies the viewer is sent, no cookies go along, and a failure is ignored.
 */
export function createHouseEvents({ win = window } = {}) {
  return {
    send(cfg, type, creative, slot) {
      const url = cfg?.house?.eventsUrl;
      if (!url) return;
      const body = JSON.stringify({ events: [{ type, creative, slot }] });
      try {
        const Blob_ = win.Blob ?? globalThis.Blob;
        const payload = typeof Blob_ === 'function' ? new Blob_([body], { type: 'application/json' }) : body;
        if (typeof win.navigator?.sendBeacon === 'function' && win.navigator.sendBeacon(url, payload)) return;
      } catch { /* fall back to fetch */ }
      try {
        win.fetch?.(url, { method: 'POST', headers: { 'content-type': 'application/json' }, body, keepalive: true, credentials: 'omit' })?.catch?.(() => {});
      } catch { /* counting never breaks the page */ }
    },
  };
}

/**
 * Draws a creative inside `el` and wires it. Everything is built with createElement, textContent and attributes.
 *   image   an <img> (inside the link when there is a click address)
 *   native  a card: image, title, and «برعاية» / "Sponsored" with the sponsor's name
 * The link opens in a new tab with rel="sponsored noopener". Callbacks: onReady() once the picture has loaded (at
 * once without one), onFail() when it cannot load, onClick() on each click of the link.
 * Returns { root, dispose() } (dispose removes the node and every listener).
 */
export function mountHouse(doc, el, creative, { sponsoredLabel = 'Sponsored', onReady, onFail, onClick } = {}) {
  const click = safeClick(creative.click);
  const image = safeImage(creative.image);
  const root = doc.createElement(click ? 'a' : 'div');
  root.className = `mud-ad__house mud-ad__house--${creative.kind}`;
  const cleanups = [];
  const listen = (target, name, fn) => { target.addEventListener(name, fn); cleanups.push(() => target.removeEventListener(name, fn)); };

  if (click) {
    root.setAttribute('href', click);
    root.setAttribute('target', '_blank');
    root.setAttribute('rel', 'sponsored noopener');
    if (creative.alt || creative.title) root.setAttribute('aria-label', creative.title || creative.alt);
    if (onClick) {
      listen(root, 'click', () => onClick());
      listen(root, 'auxclick', (e) => { if (e.button === 1) onClick(); });
    }
  }

  let img = null;
  if (image) {
    img = doc.createElement('img');
    img.className = 'mud-ad__house-image';
    listen(img, 'load', () => onReady?.());
    listen(img, 'error', () => onFail?.());
    img.setAttribute('alt', creative.alt || '');
    if (creative.width) img.setAttribute('width', String(creative.width));
    if (creative.height) {
      img.setAttribute('height', String(creative.height));
      // a picture that is not the size it says must not push the page around: the slot keeps the declared height
      img.style.maxBlockSize = `${creative.height}px`;
      img.style.objectFit = 'contain';
    }
    img.setAttribute('decoding', 'async');
    img.setAttribute('referrerpolicy', 'no-referrer');
    img.setAttribute('src', image);
    root.appendChild(img);
  }

  if (creative.kind === 'native') {
    const body = doc.createElement('span');
    body.className = 'mud-ad__house-body';
    const title = doc.createElement('strong');
    title.className = 'mud-ad__house-title';
    title.textContent = creative.title;
    body.appendChild(title);
    if (creative.sponsor) {
      const sponsor = doc.createElement('span');
      sponsor.className = 'mud-ad__sponsor';
      sponsor.textContent = `${sponsoredLabel} ${creative.sponsor}`;
      body.appendChild(sponsor);
    }
    root.appendChild(body);
  }

  el.appendChild(root);
  if (!img) onReady?.();
  return {
    root,
    dispose() {
      for (const fn of cleanups.splice(0)) fn();
      root.remove();
    },
  };
}

/**
 * Calls `fn` once, the first time at least half of `el` is in view (IntersectionObserver, threshold 0.5). Without an
 * IntersectionObserver it counts at once (on render). Returns a stop function that disconnects the observer.
 */
export function watchShown(win, el, fn) {
  if (typeof win.IntersectionObserver !== 'function') { fn(); return () => {}; }
  let observer = null;
  observer = new win.IntersectionObserver((records) => {
    if (!records.some((r) => r.isIntersecting && r.intersectionRatio >= 0.5)) return;
    observer.disconnect();
    fn();
  }, { threshold: [0.5] });
  observer.observe(el);
  return () => observer.disconnect();
}
