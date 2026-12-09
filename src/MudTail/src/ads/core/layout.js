// MudTail Ads, DOM-free: which sizes a slot asks for at a viewport width, how much room it reserves before the ad
// arrives (so nothing below it jumps: Cumulative Layout Shift), the mobile anchor's height limit, and GPT's lazy
// loading thresholds.

import { DESKTOP_MIN_WIDTH } from './config.js';

/** The share of the screen's height a mobile anchor may cover (Better Ads Standards: under 30 %). */
export const ANCHOR_MAX_SHARE = 0.3;

const heightOf = (size) => (size === 'fluid' ? 0 : size[1]);

/** The sizes row that applies at `width`: the one with the largest minWidth ≤ width (none → []). */
export function sizesAt(slot, width) {
  let match = [];
  for (const row of slot.sizes) if (row.minWidth <= width) match = row.sizes;
  return match;
}

/** Every size the slot may ask for, without duplicates (defineSlot's own size list). */
export function allSizes(slot) {
  const seen = new Map();
  for (const row of slot.sizes) for (const s of row.sizes) seen.set(s === 'fluid' ? 'fluid' : s.join('x'), s);
  return [...seen.values()];
}

/**
 * The size mapping GPT wants (googletag.sizeMapping().addSize(viewport, sizes)): [[[minWidth, 0], sizes], …],
 * widest first. `maxHeight` drops taller sizes (the anchor's 30 % limit).
 */
export function sizeMapping(slot, { maxHeight = Infinity } = {}) {
  return [...slot.sizes]
    .sort((a, b) => b.minWidth - a.minWidth)
    .map((row) => [[row.minWidth, 0], row.sizes.filter((s) => heightOf(s) <= maxHeight)]);
}

/** The tallest the mobile anchor may be on a screen this high (CSS px). */
export function anchorMaxHeight(viewportHeight) {
  return Math.floor(Math.max(0, viewportHeight) * ANCHOR_MAX_SHARE);
}

/** The anchor's sizes on this screen: those at `width` no taller than 30 % of `height`. */
export function anchorSizes(slot, width, height) {
  const max = anchorMaxHeight(height);
  return sizesAt(slot, width).filter((s) => s !== 'fluid' && s[1] <= max);
}

/** Whether a mobile anchor shows at all: only below the desktop breakpoint, and only when a size fits. */
export function anchorApplies(slot, width, height) {
  return slot.type === 'mobile-anchor' && width < DESKTOP_MIN_WIDTH && anchorSizes(slot, width, height).length > 0;
}

/**
 * The room (CSS px) the slot keeps before its ad arrives: the config's reserve for the device class, else the
 * smallest height it may serve at this width (a taller ad still pushes, a smaller one leaves a gap: the smallest
 * is the honest guess). 0 when no ad can serve at this width.
 */
export function reserveHeight(slot, width) {
  const own = width >= DESKTOP_MIN_WIDTH ? slot.reserve?.desktop : slot.reserve?.mobile;
  const sizes = sizesAt(slot, width);
  if (!sizes.length) return 0;
  if (own != null) return own;
  const heights = sizes.map(heightOf).filter((h) => h > 0);
  return heights.length ? Math.min(...heights) : 0;
}

/** GPT's enableLazyLoad options from the config's lazy block. */
export function lazyLoadOptions(config) {
  const { fetchMarginPercent, renderMarginPercent, mobileScaling } = config.gpt.lazy;
  return { fetchMarginPercent, renderMarginPercent, mobileScaling };
}

/**
 * Whether a box is within `marginPercent` of the viewport (the same rule GPT's lazy loading uses): for code that
 * must decide on its own, e.g. without GPT. `top`/`bottom` are relative to the viewport.
 */
export function isNearViewport({ top, bottom }, viewportHeight, marginPercent) {
  const margin = (viewportHeight * marginPercent) / 100;
  return bottom >= -margin && top <= viewportHeight + margin;
}
