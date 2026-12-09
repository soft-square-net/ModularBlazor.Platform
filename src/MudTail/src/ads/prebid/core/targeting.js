// MudTail Ads / Prebid, DOM-free: Prebid's ad-server targeting (hb_pb, hb_bidder, hb_pb_<bidder>, …) made safe for
// GPT. Prebid's own setTargetingForGPTAsync normally does the work; this is the mapping we check it against, and
// the fallback when we must set the key-values ourselves.

const KEY = /^hb_[a-z0-9_]{1,17}$/i; // GPT key limit is 20 characters

/** Targeting object from Prebid (values string | string[]) → { key: string[] } for GPT, only `hb_*` keys. */
export function toKeyValues(raw) {
  const out = {};
  if (!raw || typeof raw !== 'object') return out;
  for (const [key, value] of Object.entries(raw)) {
    if (!KEY.test(key)) continue;
    const list = (Array.isArray(value) ? value : [value]).filter((v) => v != null && v !== '').map(String);
    if (list.length) out[key] = list;
  }
  return out;
}

/** Whether the targeting holds a winning bid (hb_pb and hb_bidder both set). */
export const hasBid = (kv) => Boolean(kv?.hb_pb?.length && kv?.hb_bidder?.length);

/** The key-values to clear on a slot before it is requested again (a refresh with no bids must not keep old ones). */
export const staleKeys = (previous, next) => Object.keys(previous ?? {}).filter((k) => !(k in (next ?? {})));
