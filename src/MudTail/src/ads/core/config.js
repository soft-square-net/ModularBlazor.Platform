// MudTail Ads, DOM-free: reads and checks the page config the Ads Server sends (GET /api/ads/public/page), the JSON
// Module.Site writes into <script type="application/json" id="mud-ads-config">. The contract is in the README
// (section "Ads") and in the G1 plan; unknown fields are kept out, so a newer server never breaks an older script.
//
//   const { config, errors } = parseAdsConfig(jsonTextOrObject);
//   config.slots.get('top') → { id, type, adUnit, sizes: [{ minWidth, sizes }], reserve: { mobile, desktop }, … }

/**
 * Slot types the script knows. Other types are skipped with an error (a later phase may add them). `rail` and `between` are the
 * kinds a post's design places itself (ad slots plan, A2): the Ads Server sends them by that name, so they must be known here,
 * or the placed slot's reserved room stays empty.
 */
export const SLOT_TYPES = Object.freeze(['top-banner', 'in-article', 'mobile-anchor', 'sidebar', 'rail', 'between']);

/** Defaults for GPT's lazy loading (percent of the viewport height, see googletag.PubAdsService.enableLazyLoad). */
export const DEFAULT_LAZY = Object.freeze({ fetchMarginPercent: 200, renderMarginPercent: 100, mobileScaling: 2 });

/** The breakpoint (CSS px) between the "mobile" and "desktop" reserve heights. */
export const DESKTOP_MIN_WIDTH = 768;

export class AdsConfigError extends Error {
  constructor(message) {
    super(message);
    this.name = 'AdsConfigError';
  }
}

const isObject = (v) => v !== null && typeof v === 'object' && !Array.isArray(v);
const clamp = (n, min, max, fallback) => (Number.isFinite(Number(n)) ? Math.min(max, Math.max(min, Number(n))) : fallback);

/** One size: [w, h] with positive integers, or 'fluid'. Returns null when it is neither. */
export function normalizeSize(size) {
  if (size === 'fluid') return 'fluid';
  if (!Array.isArray(size) || size.length !== 2) return null;
  const [w, h] = size.map(Number);
  return Number.isInteger(w) && Number.isInteger(h) && w > 0 && h > 0 ? [w, h] : null;
}

function normalizeSizes(input, where, errors) {
  if (!Array.isArray(input) || input.length === 0) {
    errors.push(`${where}: sizes must be a non-empty list of { minWidth, sizes }`);
    return [];
  }
  const rows = [];
  for (const [i, row] of input.entries()) {
    if (!isObject(row)) { errors.push(`${where}.sizes[${i}]: not an object`); continue; }
    const minWidth = Number(row.minWidth ?? 0);
    if (!Number.isFinite(minWidth) || minWidth < 0) { errors.push(`${where}.sizes[${i}]: minWidth must be a number ≥ 0`); continue; }
    const sizes = (Array.isArray(row.sizes) ? row.sizes : []).map(normalizeSize);
    if (sizes.some((s) => s === null)) errors.push(`${where}.sizes[${i}]: bad size skipped (use [width, height] or "fluid")`);
    // An empty list is allowed: it means "no ad at this width" (GPT's size mapping does the same).
    rows.push({ minWidth, sizes: sizes.filter(Boolean) });
  }
  if (new Set(rows.map((r) => r.minWidth)).size !== rows.length) errors.push(`${where}: two size rows have the same minWidth`);
  return rows.sort((a, b) => a.minWidth - b.minWidth);
}

function normalizeSlot(input, index, errors) {
  const where = `slots[${index}]`;
  if (!isObject(input)) { errors.push(`${where}: not an object`); return null; }
  const id = typeof input.id === 'string' ? input.id.trim() : '';
  if (!/^[A-Za-z0-9_-]{1,64}$/.test(id)) { errors.push(`${where}: id must be 1-64 letters, digits, "-" or "_"`); return null; }
  const at = `slots["${id}"]`;
  if (!SLOT_TYPES.includes(input.type)) { errors.push(`${at}: unknown type "${input.type}"`); return null; }
  if (typeof input.adUnit !== 'string' || !/^\/\d+(\/[^/\s]+)+$/.test(input.adUnit)) {
    errors.push(`${at}: adUnit must be a GAM path like "/1234567/site/top"`);
    return null;
  }
  const sizes = normalizeSizes(input.sizes, at, errors);
  if (!sizes.some((r) => r.sizes.length)) { errors.push(`${at}: no usable size`); return null; }
  const reserve = isObject(input.reserve) ? input.reserve : {};
  const slot = {
    id,
    type: input.type,
    adUnit: input.adUnit,
    sizes,
    reserve: {
      mobile: reserve.mobile == null ? null : clamp(reserve.mobile, 0, 1200, null),
      desktop: reserve.desktop == null ? null : clamp(reserve.desktop, 0, 1200, null),
    },
    closable: input.type === 'mobile-anchor' ? input.closable !== false : false,
    refresh: input.refresh === true, // G3d: the Ads Server sets it only on slots that may refresh
    after: input.after == null ? null : clamp(input.after, 1, 1000, null),
    targeting: normalizeTargeting(input.targeting, `${at}.targeting`, errors),
  };
  return slot;
}

/** Key-values: { key: string | number | string[] }. Values become strings, as GPT wants them. */
export function normalizeTargeting(input, where = 'targeting', errors = []) {
  const out = {};
  if (input == null) return out;
  if (!isObject(input)) { errors.push(`${where}: must be an object`); return out; }
  for (const [key, value] of Object.entries(input)) {
    if (!/^[A-Za-z0-9_]{1,20}$/.test(key)) { errors.push(`${where}: key "${key}" skipped (1-20 letters, digits or "_")`); continue; }
    const list = (Array.isArray(value) ? value : [value]).filter((v) => v != null && v !== '').map(String);
    if (list.length) out[key] = list;
  }
  return out;
}

/** Prebid defaults: auction timeout, how long after it GAM is called anyway, and a medium price granularity (USD). */
export const PREBID_DEFAULTS = Object.freeze({ timeoutMs: 1000, failsafeMs: 1500, currency: 'USD', sample: 10, buckets: [{ max: 20, increment: 0.1 }] });

const BIDDER_CODE = /^[A-Za-z0-9_]{1,40}$/;
const isUrl = (v) => { try { return /^https?:$/.test(new URL(v, 'https://x.invalid').protocol); } catch { return false; } };

/** Price buckets: ascending `max`, positive `increment` (Prebid's custom price granularity). Bad rows are dropped. */
export function normalizeBuckets(input, errors = []) {
  const rows = [];
  for (const [i, row] of (Array.isArray(input) ? input : []).entries()) {
    const max = Number(row?.max);
    const increment = Number(row?.increment);
    if (!(max > 0) || !(increment > 0)) { errors.push(`prebid.priceGranularity.buckets[${i}]: max and increment must be > 0`); continue; }
    if (rows.length && max <= rows[rows.length - 1].max) { errors.push(`prebid.priceGranularity.buckets[${i}]: max must ascend`); continue; }
    rows.push({ max, increment });
  }
  return rows.length ? rows : PREBID_DEFAULTS.buckets.map((b) => ({ ...b }));
}

const ORTB2_MAX_STRING = 200;
const ORTB2_MAX_ITEMS = 10;
const ortbString = (v) => (typeof v === 'string' && v.trim() ? v.trim().slice(0, ORTB2_MAX_STRING) : undefined);
const ortbList = (v) => {
  if (!Array.isArray(v)) return undefined;
  const list = v.filter((x) => typeof x === 'string' && x.trim()).slice(0, ORTB2_MAX_ITEMS).map((x) => x.trim().slice(0, ORTB2_MAX_STRING));
  return list.length ? list : undefined;
};
const ortbNumber = (v) => (Number.isInteger(v) && v >= 0 && v < 1000 ? v : undefined);
const assign = (target, source) => { for (const [k, v] of Object.entries(source)) if (v !== undefined) target[k] = v; return target; };

/**
 * The optional `prebid.ortb2` object (contextual signals from the Ads Server): site.keywords/cat/sectioncat/pagecat/
 * cattax and site.content.language/keywords/cat/cattax. Strings are capped at 200 characters, lists at 10 strings, and
 * anything else is dropped. Never throws; absent or empty → null (nothing is sent to Prebid).
 */
export function parseOrtb2(raw) {
  if (!isObject(raw) || !isObject(raw.site)) return null;
  const s = raw.site;
  const site = assign({}, {
    keywords: ortbString(s.keywords), cat: ortbList(s.cat), sectioncat: ortbList(s.sectioncat), pagecat: ortbList(s.pagecat), cattax: ortbNumber(s.cattax),
  });
  if (isObject(s.content)) {
    const c = s.content;
    const content = assign({}, { language: ortbString(c.language), keywords: ortbString(c.keywords), cat: ortbList(c.cat), cattax: ortbNumber(c.cattax) });
    if (Object.keys(content).length) site.content = content;
  }
  return Object.keys(site).length ? { site } : null;
}

// User ID providers (G2.5 H3): the names the Ads Server may list in prebid.userIds, and the public params each needs.
// Params are public strings (partner number, public key, subscription id), never secrets and never a user's data.
const USER_ID_PARAMS = { sharedid: [], id5: ['partner'], uid2: ['serverPublicKey', 'subscriptionId'] };
const USER_ID_PARAM = /^[A-Za-z0-9+/=_.:-]{1,200}$/;

/**
 * The optional `prebid.userIds` array: `[{ name: 'sharedid'|'id5'|'uid2', params }]`, only the providers the admin
 * enabled. Known names only, each provider once, and a provider whose required params are not all strings in the
 * allowed pattern (A-Z a-z 0-9 + / = _ . : -, 1..200) is dropped. Never throws; absent or nothing usable → [].
 */
export function parseUserIds(raw) {
  if (!Array.isArray(raw)) return [];
  const out = [];
  for (const u of raw) {
    if (!isObject(u) || typeof u.name !== 'string' || !Object.hasOwn(USER_ID_PARAMS, u.name) || out.some((x) => x.name === u.name)) continue;
    const src = isObject(u.params) ? u.params : {};
    const params = {};
    for (const key of USER_ID_PARAMS[u.name]) if (typeof src[key] === 'string' && USER_ID_PARAM.test(src[key])) params[key] = src[key];
    if (Object.keys(params).length !== USER_ID_PARAMS[u.name].length) continue;
    if (u.name === 'id5' && !/^\d{1,15}$/.test(params.partner)) continue; // the ID5 partner is a number
    out.push({ name: u.name, params });
  }
  return out;
}

/**
 * The optional `prebid.uid2` block (the Ads Server's UID2 setup): `{ serverPublicKey, subscriptionId, baseUrl? }`, the
 * values Prebid's uid2IdSystem needs to ask the UID2 operator for a token from an email hash. The key is public (the
 * operator's client-side key pair), not a secret. Incomplete or malformed → null (no UID2, a note in `errors`).
 */
export function parseUid2(raw, errors = []) {
  if (raw == null) return null;
  const key = isObject(raw) && typeof raw.serverPublicKey === 'string' ? raw.serverPublicKey.trim() : '';
  const sub = isObject(raw) && typeof raw.subscriptionId === 'string' ? raw.subscriptionId.trim() : '';
  if (!/^UID2-X-[A-Z]-[A-Za-z0-9+/=_-]{20,}$/.test(key) || !/^[A-Za-z0-9_-]{3,100}$/.test(sub)) { errors.push('prebid.uid2: serverPublicKey and subscriptionId are needed, UID2 stays off'); return null; }
  const baseUrl = typeof raw.baseUrl === 'string' && /^https:\/\//.test(raw.baseUrl) && isUrl(raw.baseUrl) ? raw.baseUrl.replace(/\/+$/, '') : null;
  if (raw.baseUrl != null && !baseUrl) errors.push('prebid.uid2.baseUrl is not an https URL, the default operator is used');
  return { serverPublicKey: key, subscriptionId: sub, baseUrl };
}

/**
 * The page config's `prebid.deals.items` that go into the request: the ones the Ads Server marks `send` (a server bidder
 * that wants its deals in `imp.pmp`). The others are for reporting only; a bad item is skipped, never thrown.
 */
function parseSentDeals(raw) {
  const items = isObject(raw) && Array.isArray(raw.items) ? raw.items : [];
  return items.filter((d) => isObject(d) && d.send === true && typeof d.bidder === 'string' && typeof d.dealId === 'string' && d.dealId && Array.isArray(d.slotTypes))
    .map((d) => ({ bidder: d.bidder, dealId: d.dealId, slotTypes: d.slotTypes.filter((t) => typeof t === 'string') }));
}

/**
 * The `prebid` block of the page config → null (G1 behaviour: no Prebid code is loaded) or the usable settings.
 * Absent, `enabled !== true`, no usable bidder, or a server bidder without `pbsUrl` (that bidder is dropped) all
 * degrade, never throw. Times: timeoutMs 100..5000, failsafeMs always above timeoutMs; pbsTimeoutMs (Prebid Server's)
 * 50..5000, or null when the config has none.
 */
export function parsePrebidConfig(raw, errors = []) {
  if (!isObject(raw) || raw.enabled !== true) return null;
  const timeoutMs = Math.round(clamp(raw.timeoutMs, 100, 5000, PREBID_DEFAULTS.timeoutMs));
  const failsafeMs = Math.round(Math.max(clamp(raw.failsafeMs, 200, 10000, timeoutMs + 500), timeoutMs + 100));
  const pbsTimeoutMs = raw.pbsTimeoutMs > 0 ? Math.round(clamp(raw.pbsTimeoutMs, 50, 5000, null)) : null;
  const userIds = parseUserIds(raw.userIds);
  const pbsUrl = typeof raw.pbsUrl === 'string' && isUrl(raw.pbsUrl) ? raw.pbsUrl.replace(/\/+$/, '') : null;
  if (raw.pbsUrl != null && !pbsUrl) errors.push('prebid.pbsUrl is not an http(s) URL');
  const accountId = raw.accountId == null ? null : String(raw.accountId);
  const currency = typeof raw.currency === 'string' && /^[A-Za-z]{3}$/.test(raw.currency) ? raw.currency.toUpperCase() : PREBID_DEFAULTS.currency;

  const bidders = [];
  for (const [i, b] of (Array.isArray(raw.bidders) ? raw.bidders : []).entries()) {
    const where = `prebid.bidders[${i}]`;
    if (!isObject(b) || typeof b.code !== 'string' || !BIDDER_CODE.test(b.code)) { errors.push(`${where}: code must be 1-40 letters, digits or "_"`); continue; }
    if (b.mode !== 'server' && b.mode !== 'browser') { errors.push(`${where}: mode must be "server" or "browser"`); continue; }
    if (b.mode === 'server' && !pbsUrl) { errors.push(`${where}: a server bidder needs prebid.pbsUrl`); continue; }
    if (bidders.some((x) => x.code === b.code)) { errors.push(`${where}: duplicate bidder "${b.code}" skipped`); continue; }
    const params = {};
    for (const [slotType, p] of Object.entries(isObject(b.params) ? b.params : {})) {
      if (!SLOT_TYPES.includes(slotType)) { errors.push(`${where}.params: unknown slot type "${slotType}"`); continue; }
      if (isObject(p)) params[slotType] = p; else errors.push(`${where}.params.${slotType}: not an object`);
    }
    bidders.push({ code: b.code, mode: b.mode, params });
  }
  if (!bidders.length) { errors.push('prebid: no usable bidder, Prebid stays off'); return null; }

  const floorsUrl = isObject(raw.floors) && typeof raw.floors.url === 'string' && isUrl(raw.floors.url) ? raw.floors.url : null;
  const currencyUrl = isObject(raw.floors) && typeof raw.floors.currencyUrl === 'string' && isUrl(raw.floors.currencyUrl) ? raw.floors.currencyUrl : null;
  const analyticsUrl = isObject(raw.analytics) && typeof raw.analytics.url === 'string' && isUrl(raw.analytics.url) ? raw.analytics.url : null;
  let sample = isObject(raw.analytics) ? Number(raw.analytics.sample) : NaN;
  // The Ads Server sends the sample as a whole percent (1-100); 0 turns analytics off
  sample = Number.isFinite(sample) ? Math.min(100, Math.max(0, Math.round(sample))) : PREBID_DEFAULTS.sample;

  return {
    timeoutMs, pbsTimeoutMs, failsafeMs, pbsUrl, accountId, currency,
    priceGranularity: { buckets: normalizeBuckets(isObject(raw.priceGranularity) ? raw.priceGranularity.buckets : null, errors) },
    floors: floorsUrl ? { url: floorsUrl } : null,
    // Prebid's currency module fetches this (conversionRateFile); null = no fetch at all, USD only
    currencyUrl,
    bidders,
    ortb2: parseOrtb2(raw.ortb2),
    // Enabled user ID providers (empty = none). UID2 is kept apart: it only runs with the reader's sign-up (core/audience.js).
    userIds: userIds.filter((u) => u.name !== 'uid2'),
    // The Ads Server lists UID2 with the other providers; a hand-written config may use prebid.uid2 (with a baseUrl).
    uid2: parseUid2(raw.uid2 ?? userIds.find((u) => u.name === 'uid2')?.params, errors),
    // Whether the floors also apply to deal bids (the Ads Server's setting; off by default, buyers expect their deal price)
    enforceDealFloors: isObject(raw.deals) && raw.deals.enforceFloor === true,
    sentDeals: parseSentDeals(raw.deals),
    analytics: analyticsUrl && sample > 0 ? { url: analyticsUrl, sample } : null,
  };
}

/** A same-site path (`/x`, not `//host`) or an https address: where the house endpoints may be. Anything else is refused. */
function houseAddress(v) {
  if (typeof v !== 'string') return null;
  const text = v.trim();
  if (/^\/(?![/\\])/.test(text)) return isUrl(text) ? text : null;
  return /^https:\/\//i.test(text) && isUrl(text) ? text : null;
}

/**
 * The optional `house` block (G3b): `{ url, eventsUrl }`, the Ads Server's house-ads decision call and its counting
 * call, both through the site. Both are needed (an ad that cannot be counted is not shown). Absent or invalid → null:
 * the feature is off and every slot goes through GPT as before (a note in `errors` when the block was there but bad).
 */
export function parseHouse(raw, errors = []) {
  if (raw == null) return null;
  const url = isObject(raw) ? houseAddress(raw.url) : null;
  const eventsUrl = isObject(raw) ? houseAddress(raw.eventsUrl) : null;
  if (!url || !eventsUrl) { errors.push('house: url and eventsUrl must each be a /path or an https address, house ads stay off'); return null; }
  return { url, eventsUrl };
}

/**
 * The optional `refresh` block (G3d): `{ seconds, max }`, null (refresh off) when it is missing or invalid. Nothing is
 * clamped: seconds must be 30..300 and max 1..5 (whole numbers), else off. Which slots refresh is each slot's own `refresh: true`.
 */
export function parseRefresh(raw, errors = []) {
  if (raw == null) return null;
  const whole = (v, min, max) => typeof v === 'number' && Number.isInteger(v) && v >= min && v <= max;
  if (!isObject(raw) || !whole(raw.seconds, 30, 300) || !whole(raw.max, 1, 5)) { errors.push('refresh: seconds must be 30-300 and max 1-5, refresh stays off'); return null; }
  return { seconds: raw.seconds, max: raw.max };
}

/**
 * Reads the page config (JSON text or object). Never throws for a bad slot: the slot is dropped and the reason is
 * in `errors`, so one broken slot does not take the page's other ads with it. Throws AdsConfigError only when the
 * input is not a config at all.
 * Returns { config, errors }; config.enabled is false when ads are off or nothing usable is left.
 */
export function parseAdsConfig(input) {
  let raw = input;
  if (typeof input === 'string') {
    try { raw = JSON.parse(input); } catch (e) { throw new AdsConfigError(`the ads config is not JSON: ${e.message}`); }
  }
  if (!isObject(raw)) throw new AdsConfigError('the ads config must be a JSON object');
  const errors = [];

  const gpt = isObject(raw.gpt) ? raw.gpt : {};
  const networkCode = gpt.networkCode == null ? null : String(gpt.networkCode);
  if (networkCode !== null && !/^\d+$/.test(networkCode)) errors.push('gpt.networkCode must be digits');
  const lazy = isObject(gpt.lazy) ? gpt.lazy : {};

  const slots = new Map();
  for (const [i, s] of (Array.isArray(raw.slots) ? raw.slots : []).entries()) {
    const slot = normalizeSlot(s, i, errors);
    if (!slot) continue;
    if (slots.has(slot.id)) { errors.push(`slots["${slot.id}"]: duplicate id skipped`); continue; }
    if (networkCode && !slot.adUnit.startsWith(`/${networkCode}/`)) errors.push(`slots["${slot.id}"]: adUnit is outside network ${networkCode}`);
    slots.set(slot.id, slot);
  }

  const cmp = isObject(raw.cmp) && typeof raw.cmp.kind === 'string' ? { kind: raw.cmp.kind, publisherId: raw.cmp.publisherId ?? null } : null;
  const label = {};
  if (isObject(raw.label)) for (const [lang, text] of Object.entries(raw.label)) if (typeof text === 'string' && text.trim()) label[lang.toLowerCase()] = text.trim();

  const config = {
    enabled: raw.enabled === true && slots.size > 0,
    gpt: {
      networkCode,
      lazy: {
        fetchMarginPercent: clamp(lazy.fetchMarginPercent, 0, 1000, DEFAULT_LAZY.fetchMarginPercent),
        renderMarginPercent: clamp(lazy.renderMarginPercent, 0, 1000, DEFAULT_LAZY.renderMarginPercent),
        mobileScaling: clamp(lazy.mobileScaling, 1, 10, DEFAULT_LAZY.mobileScaling),
      },
    },
    cmp,
    label,
    targeting: normalizeTargeting(raw.targeting, 'targeting', errors),
    slots,
    // null = G1 behaviour; Prebid's code is only loaded when this is set (see ./prebid/)
    prebid: parsePrebidConfig(raw.prebid, errors),
    // null = no house ads (G3b): { url, eventsUrl }
    house: parseHouse(raw.house, errors),
    // null = no refresh (G3d): { seconds, max }
    refresh: parseRefresh(raw.refresh, errors),
  };
  return { config, errors };
}

/**
 * The label above an ad for a language: the config's own text for that language (or its base language), else the
 * plugin's message, else English. `lang` is a BCP 47 tag ('ar', 'ar-EG', 'en').
 */
export function adLabel(config, lang, messages = {}) {
  const tag = String(lang || 'en').toLowerCase();
  const base = tag.split('-')[0];
  return config?.label?.[tag] ?? config?.label?.[base] ?? messages[tag] ?? messages[base] ?? 'Advertisement';
}
