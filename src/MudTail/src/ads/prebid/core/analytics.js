// MudTail Ads / Prebid, DOM-free: analytics for the floor measurement (G2 plan, "Contract" 4). Prebid's events are
// reduced into small counters (bidder, slot type, size, outcome, CPM bucket); a sampled page view posts them in
// batches with sendBeacon. The Ads Server stores them aggregated per day and adds the viewer's tier itself (it
// knows the geo header), so the payload carries no tier and nothing that identifies the visitor.
//
// Outcomes: 'won' (rendered), 'lost' (a bid GAM did not pick), 'below-floor' (rejected by the floors module),
// 'timeout' (the bidder did not answer in time), 'nobid' (answered without a bid).

export const OUTCOMES = Object.freeze(['won', 'lost', 'below-floor', 'timeout', 'nobid']);

/** The label of the bucket a CPM falls into: floored to the bucket's increment, "20+" above the last max. */
export function cpmBucket(cpm, buckets) {
  const value = Number(cpm);
  if (!Number.isFinite(value) || value < 0 || !buckets?.length) return null;
  let min = 0;
  for (const { max, increment } of buckets) {
    if (value < max) return (min + Math.floor((value - min) / increment + 1e-9) * increment).toFixed(2);
    min = max;
  }
  return `${buckets[buckets.length - 1].max}+`;
}

const sizeLabel = (size) => (Array.isArray(size) ? size.join('x') : typeof size === 'string' ? size : 'unknown');

/**
 * A reducer over Prebid events. `lookup(adUnitCode)` → { slotType } (or null for an unknown unit).
 *   push(eventName, payload)   'bidResponse' | 'bidWon' | 'bidRejected' | 'bidTimeout' | 'noBid'
 *   drain()                    → { items: [{ bidder, slotType, size, outcome, cpmBucket, count }], pending: n } and clears
 * A bid is counted once, in drain(), with its last known outcome: 'lost' until a 'bidWon' for it arrives.
 */
export function createReducer({ lookup, buckets }) {
  const bids = new Map(); // bidId → { bidder, slotType, size, outcome, bucket }
  let seq = 0;
  const unit = (code) => lookup(code);

  function add(id, bid, outcome, withCpm) {
    const info = unit(bid.adUnitCode);
    if (!info || !bid.bidder) return;
    bids.set(id, {
      bidder: String(bid.bidder), slotType: info.slotType, size: sizeLabel(bid.size ?? (bid.width && bid.height ? [bid.width, bid.height] : null)),
      outcome, bucket: withCpm ? cpmBucket(bid.cpm, buckets) : null,
    });
  }

  return {
    push(name, payload) {
      if (!payload || typeof payload !== 'object') return;
      if (name === 'bidResponse') add(payload.requestId ?? payload.adId ?? `r${++seq}`, payload, 'lost', true);
      else if (name === 'bidWon') {
        const id = payload.requestId ?? payload.adId;
        if (bids.has(id)) bids.get(id).outcome = 'won'; else add(id ?? `w${++seq}`, payload, 'won', true);
      }
      else if (name === 'bidRejected') add(`x${++seq}`, payload, /floor/i.test(String(payload.rejectionReason ?? '')) ? 'below-floor' : 'nobid', true);
      else if (name === 'bidTimeout') for (const t of Array.isArray(payload) ? payload : [payload]) add(`t${++seq}`, { ...t, bidder: t.bidder ?? t.bidderCode }, 'timeout', false);
      else if (name === 'noBid') add(`n${++seq}`, payload, 'nobid', false);
    },

    drain() {
      const counts = new Map();
      for (const b of bids.values()) {
        const key = [b.bidder, b.slotType, b.size, b.outcome, b.bucket ?? ''].join('|');
        const row = counts.get(key);
        if (row) row.count++;
        else counts.set(key, { bidder: b.bidder, slotType: b.slotType, size: b.size, outcome: b.outcome, cpmBucket: b.bucket, count: 1 });
      }
      const n = bids.size;
      bids.clear();
      return { items: [...counts.values()], pending: n };
    },

    get size() { return bids.size; },
  };
}

/** The analytics body the Ads Server takes (POST /api/ads/public/analytics): versioned, compact. */
export const analyticsPayload = (items) => JSON.stringify({ v: 1, items });

/**
 * The sampled, batched reporter. The page view is in the sample or not, decided once (`random() < sample`), so a
 * sampled view reports all its auctions. Not sampled → every call is a no-op (nothing is even collected).
 *   record(name, payload)  feed a Prebid event
 *   flush()                send what is collected now (also on page hide, and `flushMs` after the first event)
 * `send(url, body)` → boolean (navigator.sendBeacon); it never throws into the page.
 */
export function createAnalytics({ config, lookup, send, random = Math.random, setTimer = setTimeout, clearTimer = clearTimeout, flushMs = 8000, maxBatch = 50 }) {
  const sampled = Boolean(config) && random() < config.sample;
  if (!sampled) return { sampled: false, record() {}, flush() { return 0; } };
  const reducer = createReducer({ lookup, buckets: config.buckets });
  let timer = null;

  function flush() {
    if (timer != null) { clearTimer(timer); timer = null; }
    const { items } = reducer.drain();
    if (!items.length) return 0;
    try { send(config.url, analyticsPayload(items.slice(0, 200))); } catch { /* analytics never breaks the page */ }
    return items.length;
  }

  return {
    sampled: true,
    record(name, payload) {
      try { reducer.push(name, payload); } catch { return; }
      if (reducer.size >= maxBatch) flush();
      else if (timer == null) timer = setTimer(flush, flushMs);
    },
    flush,
  };
}
