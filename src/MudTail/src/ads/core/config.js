// MudTail Ads, DOM-free: reads and checks the page config the Ads Server sends (GET /api/ads/public/page), the JSON
// Module.Site writes into <script type="application/json" id="mud-ads-config">. The contract is in the README
// (section "Ads") and in the G1 plan; unknown fields are kept out, so a newer server never breaks an older script.
//
//   const { config, errors } = parseAdsConfig(jsonTextOrObject);
//   config.slots.get('top') → { id, type, adUnit, sizes: [{ minWidth, sizes }], reserve: { mobile, desktop }, … }

/** Slot types G1 knows. Other types are skipped with an error (a later phase may add them). */
export const SLOT_TYPES = Object.freeze(['top-banner', 'in-article', 'mobile-anchor', 'sidebar']);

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
