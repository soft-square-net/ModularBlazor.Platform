// MudTail Ads / Prebid: the house bidder's pure parts (G3c). No Prebid and no DOM imports, so node tests can load it, and the
// Prebid build copies it next to the adapter (libraries/mudtailHouse/houseBid.js, see scripts/build-prebid.mjs), so it must
// stay free of imports from the plugin.
//
//   parseCreative / parseHouseBid   the Ads Server's creative and bid, checked: anything unexpected is null
//   buildHouseAd                    the markup of a house bid, from ONE fixed template: every value is escaped or validated,
//                                   no script, no advertiser HTML
//   buildHouseBids                  the Prebid bid objects for the requests of one auction

export const HOUSE_BIDDER = 'house';
/** The page-side hand-over: window.__mudtailHouseBids[adUnitCode] = { cpm, currency, creative, label }. */
export const HOUSE_BIDS_GLOBAL = '__mudtailHouseBids';
export const HOUSE_TTL = 300;
export const MAX_CPM = 1000;

const MAX_TEXT = 300;
const MAX_URL = 2048;
const BAD_URL_CHARS = /[\s\u0000-\u001f\u007f]/;

const isObject = (v) => v !== null && typeof v === 'object' && !Array.isArray(v);
const positiveInt = (v) => (Number.isInteger(v) && v > 0 && v <= 100000 ? v : null);
const text = (v) => (typeof v === 'string' ? v.trim().slice(0, MAX_TEXT) : '');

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

/** One creative of the reply → plain data, or null when it is not usable. */
export function parseCreative(raw) {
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
 * The `bid` of a house reply slot → `{ cpm, currency: 'USD', creative }`, or null. A bid needs a price above zero (and
 * below MAX_CPM), USD, and a creative with a known size (Prebid and GAM match on it).
 */
export function parseHouseBid(raw) {
  if (!isObject(raw)) return null;
  const cpm = typeof raw.cpm === 'number' && Number.isFinite(raw.cpm) && raw.cpm > 0 && raw.cpm <= MAX_CPM ? raw.cpm : null;
  if (cpm === null || raw.currency !== 'USD') return null;
  const creative = parseCreative(raw.creative);
  if (!creative || !creative.width || !creative.height) return null;
  return { cpm, currency: 'USD', creative };
}

const ESCAPES = { '&': '&amp;', '<': '&lt;', '>': '&gt;', '"': '&quot;', "'": '&#39;', '`': '&#96;' };
/** Text for an HTML text node or a quoted attribute. */
export const escapeHtml = (value) => String(value ?? '').replace(/[&<>"'`]/g, (c) => ESCAPES[c]);

/** The host of an https address (lower case), or null. */
export function hostOf(url) {
  const m = /^https:\/\/([^/\\?#:@]+)/i.exec(typeof url === 'string' ? url : '');
  return m ? m[1].toLowerCase() : null;
}

/**
 * The creative's markup: the same fixed card for every campaign.
 *   image   <a><img></a>
 *   native  <a><img><span>title / «Sponsored» sponsor</span></a>
 * The link opens in a new tab with rel="sponsored noopener"; the picture must be a / path or an https address, the click an
 * https address (otherwise there is no link, or no picture); every text and address goes through escapeHtml. Returns '' when
 * the creative cannot be drawn (the bid is then not made).
 */
export function buildHouseAd(creative, { label = 'Sponsored' } = {}) {
  const c = parseCreative(creative);
  if (!c || !c.width || !c.height) return '';
  const w = c.width;
  const h = c.height;
  const click = safeClick(c.click);
  const img = c.image
    ? `<img src="${escapeHtml(c.image)}" alt="${escapeHtml(c.alt)}" width="${w}" height="${h}" decoding="async" referrerpolicy="no-referrer" style="display:block;border:0;${c.kind === 'native' ? 'flex:none;max-height:100%;width:auto' : 'max-width:100%;height:auto'}">`
    : '';
  let inner = img;
  if (c.kind === 'native') {
    const sponsor = c.sponsor ? `<span style="display:block;font-size:11px;opacity:.7">${escapeHtml(text(label) || 'Sponsored')} ${escapeHtml(c.sponsor)}</span>` : '';
    inner = `${img}<span dir="auto" style="display:flex;flex-direction:column;justify-content:center;gap:4px;padding:0 10px;min-width:0"><strong style="font:600 14px/1.3 system-ui,sans-serif">${escapeHtml(c.title)}</strong>${sponsor}</span>`;
  }
  const box = `display:${c.kind === 'native' ? 'flex' : 'block'};width:${w}px;height:${h}px;max-width:100%;overflow:hidden;color:inherit;text-decoration:none;${c.kind === 'native' ? 'align-items:stretch;font-family:system-ui,sans-serif' : ''}`;
  const open = click
    ? `<a href="${escapeHtml(click)}" target="_blank" rel="sponsored noopener"${c.alt || c.title ? ` aria-label="${escapeHtml(c.title || c.alt)}"` : ''} style="${box}">`
    : `<div style="${box}">`;
  return `<div style="margin:0;padding:0">${open}${inner}${click ? '</a>' : '</div>'}</div>`;
}

/**
 * The bid for one request: `entry` is `{ bidId, adUnitCode, house }` where `house` is a parseHouseBid() result with an
 * optional `label`. Returns null when it cannot be made (no price, nothing to draw).
 */
export function buildHouseBid(entry) {
  const house = entry?.house;
  const parsed = parseHouseBid(house);
  if (!parsed || !entry.bidId) return null;
  const ad = buildHouseAd(parsed.creative, { label: house.label });
  if (!ad) return null;
  const host = hostOf(parsed.creative.click);
  return {
    requestId: entry.bidId,
    cpm: parsed.cpm,
    currency: 'USD',
    width: parsed.creative.width,
    height: parsed.creative.height,
    ad,
    ttl: HOUSE_TTL,
    creativeId: String(parsed.creative.id),
    netRevenue: true,
    mediaType: 'banner',
    meta: { advertiserDomains: host ? [host] : [] },
  };
}

/** The bids of one auction (request entries without a usable house bid are skipped). */
export const buildHouseBids = (entries) => (Array.isArray(entries) ? entries : []).map(buildHouseBid).filter(Boolean);

/** The house bid the page registered for an ad unit (window.__mudtailHouseBids), or null. */
export function readHouseBid(globalObject, adUnitCode) {
  const store = globalObject?.[HOUSE_BIDS_GLOBAL];
  const raw = isObject(store) ? store[adUnitCode] : null;
  const parsed = parseHouseBid(raw);
  return parsed ? { ...parsed, label: typeof raw.label === 'string' ? text(raw.label) : '' } : null;
}
