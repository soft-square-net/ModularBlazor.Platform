// MudTail Ads / Prebid, DOM-free: analytics for the floor measurement (G2 plan, "Contract" 4). Prebid's events become
// small events, one per bid or outcome, and a sampled page view posts them in batches with sendBeacon:
//   POST { "sample": <1-100>, "events": [{ bidder, slotType, size: "300x250", outcome, cpm: <USD> | null }] }
// The Ads Server buckets the CPM itself, aggregates per day and adds the viewer's tier from its geo header, so the
// payload carries no tier and nothing that identifies the visitor. Limits (server): 40 events and 8 KB per post.
//
// Outcomes (Ads Server BidOutcomes): 'bid' (a bid came in), 'won' (it went to GAM as key-values and rendered),
// 'belowfloor' (rejected by the floors module, reason 'floor'), 'timeout' (no answer in time, reason 'timeout'),
// 'nobid' (answered without a bid), 'lost' (G2.5: a bid cleared the floor, but GPT rendered something else; reason
// 'lost-google' when that was AdSense backfill, 'lost-other' for another line item).
// A winning bid is reported twice, as 'bid' and as 'won'. cpm is set for bid, won, belowfloor and lost only.
// `dealId` (the bid's own, a short string) is added when the bid has one. No creative, advertiser or line item id is sent.

export const OUTCOMES = Object.freeze(['bid', 'won', 'belowfloor', 'timeout', 'nobid', 'lost']);
export const REASONS = Object.freeze(['floor', 'timeout', 'lost-google', 'lost-other']);
const WITH_CPM = new Set(['bid', 'won', 'belowfloor', 'lost']);
const DEAL_ID = /^[\w.:@|-]{1,64}$/;
const dealOf = (bid) => (typeof bid.dealId === 'string' && DEAL_ID.test(bid.dealId.trim()) ? bid.dealId.trim() : null);

/** The server's limit per post. */
export const MAX_EVENTS = 40;

const SIZE = /^\d{1,4}x\d{1,4}$/;
const sizeOf = (bid, fallback) => {
  const size = Array.isArray(bid.size) ? bid.size.join('x') : typeof bid.size === 'string' ? bid.size : bid.width && bid.height ? `${bid.width}x${bid.height}` : fallback;
  return SIZE.test(size ?? '') ? size : fallback;
};
const roundCpm = (cpm) => { const n = Number(cpm); return Number.isFinite(n) && n >= 0 ? Math.round(n * 10000) / 10000 : null; };

/**
 * Turns Prebid events into analytics events. `lookup(adUnitCode)` → { slotType, size } (the ad unit's slot type and
 * first size, the fallback for events that carry none, e.g. timeouts) or null for an unknown unit.
 *   push(eventName, payload)   'bidResponse' | 'bidWon' | 'bidRejected' | 'bidTimeout' | 'noBid'
 *   drain()                    → the collected events, cleared
 *   slotRendered(code, { isBackfill, isEmpty })   GPT's slotRenderEnded for that ad unit: marks it for settle()
 *   settle(code)               after a short grace (bidWon comes from the creative, after the render): a unit that had
 *                              a bid but no bidWon emits 'lost' for its highest bid
 * Events the server would refuse (no bidder, unknown unit, no usable size, a missing CPM) are dropped here.
 */
export function createCollector({ lookup }) {
  let events = [];
  const units = new Map(); // ad unit code → { best: the highest bid that cleared the floor, won, render: { isBackfill, isEmpty } | null }
  const unitOf = (code) => { let u = units.get(code); if (!u) { u = { best: null, won: false, render: null }; units.set(code, u); } return u; };

  function add(bid, outcome, reason) {
    const info = bid && bid.bidder ? lookup(bid.adUnitCode) : null;
    if (!info) return;
    const size = sizeOf(bid, info.size);
    if (!size) return;
    const cpm = WITH_CPM.has(outcome) ? roundCpm(bid.cpm) : null;
    if (WITH_CPM.has(outcome) && cpm === null) return;
    const event = { bidder: String(bid.bidder), slotType: info.slotType, size, outcome, cpm };
    if (reason) event.reason = reason;
    const dealId = dealOf(bid);
    if (dealId) event.dealId = dealId;
    events.push(event);
  }

  return {
    push(name, payload) {
      if (!payload || typeof payload !== 'object') return;
      if (name === 'bidResponse') {
        add(payload, 'bid');
        const cpm = roundCpm(payload.cpm);
        if (payload.bidder && cpm !== null && payload.adUnitCode) {
          const u = unitOf(payload.adUnitCode);
          if (!u.best || cpm > u.best.cpm) u.best = { ...payload, cpm };
        }
      }
      else if (name === 'bidWon') { add(payload, 'won'); if (payload.adUnitCode) unitOf(payload.adUnitCode).won = true; }
      else if (name === 'bidRejected') { if (/floor/i.test(String(payload.rejectionReason ?? ''))) add(payload, 'belowfloor', 'floor'); }
      else if (name === 'bidTimeout') for (const t of Array.isArray(payload) ? payload : [payload]) add({ ...t, bidder: t?.bidder ?? t?.bidderCode }, 'timeout', 'timeout');
      else if (name === 'noBid') add(payload, 'nobid');
    },
    slotRendered(code, { isBackfill = false, isEmpty = false } = {}) {
      const u = units.get(code);
      if (u) u.render = { isBackfill: Boolean(isBackfill), isEmpty: Boolean(isEmpty) };
    },
    settle(code) {
      const u = units.get(code);
      if (!u) return;
      units.delete(code); // the next auction of the slot starts clean
      // An empty render says nothing about who won: only a creative that rendered without a Prebid win is a loss
      if (u.won || !u.best || !u.render || u.render.isEmpty) return;
      add(u.best, 'lost', u.render.isBackfill ? 'lost-google' : 'lost-other');
    },
    drain() {
      const out = events;
      events = [];
      return out;
    },
    get size() { return events.length; },
  };
}

/** The body the Ads Server takes (POST /_ads/analytics): `sample` is the whole percent the page was sampled at. */
export const analyticsPayload = (sample, events) => JSON.stringify({ sample, events });

/**
 * The sampled, batched reporter. The page view is in the sample or not, decided once (`random() * 100 < sample`),
 * so a sampled view reports all its auctions. Not sampled → every call is a no-op (nothing is even collected).
 *   config  { url, sample }  (sample: whole percent, 1-100)
 *   record(name, payload)    feed a Prebid event
 *   flush()                  send what is collected now, 40 events per post (also on page hide, `flushMs` after the first event)
 * `send(url, body)` → boolean (navigator.sendBeacon); it never throws into the page.
 */
export function createAnalytics({ config, lookup, send, random = Math.random, setTimer = setTimeout, clearTimer = clearTimeout, flushMs = 8000, graceMs = 3000 }) {
  const sampled = Boolean(config) && random() * 100 < config.sample;
  if (!sampled) return { sampled: false, record() {}, slotRendered() {}, flush() { return 0; } };
  const collector = createCollector({ lookup });
  let timer = null;

  function flush() {
    if (timer != null) { clearTimer(timer); timer = null; }
    const events = collector.drain();
    for (let i = 0; i < events.length; i += MAX_EVENTS) {
      try { send(config.url, analyticsPayload(config.sample, events.slice(i, i + MAX_EVENTS))); } catch { /* analytics never breaks the page */ }
    }
    return events.length;
  }

  function queued() {
    if (collector.size >= MAX_EVENTS) flush();
    else if (collector.size > 0 && timer == null) timer = setTimer(flush, flushMs);
  }

  return {
    sampled: true,
    record(name, payload) {
      try { collector.push(name, payload); } catch { return; }
      queued();
    },
    /** GPT rendered the slot's ad: Prebid's bidWon (sent by the creative) may still come, so the verdict waits `graceMs`. */
    slotRendered(code, info) {
      try { collector.slotRendered(code, info); } catch { return; }
      setTimer(() => { try { collector.settle(code); } catch { return; } queued(); }, graceMs);
    },
    flush,
  };
}
