// MudTail Ads: the package entry ('mudtail/ads'). The default export is the plugin; the named exports are the
// DOM-free helpers (config, sizes, consent), for servers, tests and tools that build or check page configs.

export { default, ADS_VERSION } from './plugin.js';
export { parseAdsConfig, parsePrebidConfig, PREBID_DEFAULTS, normalizeTargeting, normalizeSize, adLabel, AdsConfigError, SLOT_TYPES, DEFAULT_LAZY, DESKTOP_MIN_WIDTH } from './core/config.js';
export { sizesAt, allSizes, sizeMapping, reserveHeight, anchorMaxHeight, anchorSizes, anchorApplies, lazyLoadOptions, isNearViewport, ANCHOR_MAX_SHARE } from './core/layout.js';
export { consentDecision, GOOGLE_VENDOR_ID } from './core/consent.js';
export { createAdsRuntime } from './runtime.js';
export { GPT_URL } from './gpt.js';
export { buildAdUnit, buildPbjsConfig } from './prebid/core/adunits.js';
export { cpmBucket, createReducer as createBidReducer } from './prebid/core/analytics.js';
export { PREBID_URL } from './prebid/prebid.js';
