// MudTail Ads / Prebid, DOM-free: the Prebid ad units for the page's slots, and the pbjs.setConfig() object.
// An ad unit's `code` is the slot's element id: that is how Prebid finds the GPT slot again
// (setTargetingForGPTAsync([code])), so the id must be set before the unit is built.

import { sizesAt } from '../../core/layout.js';
import { UID2_STORAGE } from '../../core/audience.js';
import { HOUSE_BIDDER } from '../house/houseBid.js';

/** The banner sizes Prebid may ask for at this width (no "fluid": Prebid has no such size). */
export function bannerSizes(slot, width) {
  return sizesAt(slot, width).filter((s) => s !== 'fluid');
}

/**
 * `imp.pmp` with this server bidder's deals for the slot type, or null. It goes on the bid, not the ad unit: Prebid's
 * server adapter sends a bid's `ortb2Imp` as `imp.ext.prebid.imp.<bidder>`, and Prebid Server merges that into this
 * bidder's imp only, so no bidder sees another's deal ids.
 */
function dealsFor(prebid, bidder, slotType) {
  const deals = (prebid.sentDeals ?? []).filter((d) => d.bidder === bidder && d.slotTypes.includes(slotType)).map((d) => ({ id: d.dealId }));
  return deals.length ? { private_auction: 0, deals } : null;
}

/**
 * The ad unit for one slot at this viewport width, or null when nothing can bid: no banner size here (e.g. a
 * mobile anchor on desktop) or no bidder has params for this slot type.
 * `maxHeight` is the mobile anchor's height limit.
 */
export function buildAdUnit(slot, elementId, prebid, { width, maxHeight = Infinity, house = null } = {}) {
  const sizes = bannerSizes(slot, width).filter((s) => s[1] <= maxHeight);
  if (!sizes.length) return null;
  const bids = [];
  for (const bidder of prebid.bidders) {
    const params = bidder.params[slot.type];
    if (!params) continue;
    const bid = { bidder: bidder.code, params: { ...params } };
    const pmp = bidder.mode === 'server' ? dealsFor(prebid, bidder.code, slot.type) : null;
    if (pmp) bid.ortb2Imp = { pmp };
    bids.push(bid);
  }
  // G3c: the CPM house campaign bids as `house` when its creative is one of the sizes this slot takes here
  if (house && sizes.some((s) => s[0] === house.creative.width && s[1] === house.creative.height)) bids.push({ bidder: HOUSE_BIDDER, params: {} });
  if (!bids.length) return null;
  return {
    code: elementId,
    mediaTypes: { banner: { sizes } },
    // The GAM path as GPID: floors, analytics and gptPreAuction match on it
    ortb2Imp: { ext: { gpid: slot.adUnit, data: { pbadslot: slot.adUnit } } },
    bids,
  };
}

/** Prebid's custom price buckets: each row starts where the previous one ends. */
export function priceBuckets(buckets) {
  let min = 0;
  return buckets.map((b) => { const row = { min, max: b.max, increment: b.increment, precision: 2 }; min = b.max; return row; });
}

/**
 * Prebid's currency module. Without `conversionRateFile` it fetches its default file from jsdelivr (a third party, and
 * blocked or slow for many visitors); we use the Ads Server's. `defaultRates` (USD to USD) stands in when the fetch
 * fails, and no `auctionDelay` is set, so a slow or dead rate file never holds an auction: bids in another currency wait
 * for the rates only until the auction times out. With no `currencyUrl` nothing is fetched (`rates`: USD only).
 */
export function currencyConfig(prebid) {
  const base = { adServerCurrency: prebid.currency, granularityMultiplier: 1 };
  const usd = { [prebid.currency]: { [prebid.currency]: 1 } };
  return prebid.currencyUrl ? { ...base, conversionRateFile: prebid.currencyUrl, defaultRates: usd } : { ...base, rates: usd };
}

const DAY = 30; // storage lifetime in days: never longer than the 30 days the design allows

/**
 * `userSync.userIds` for the providers the Ads Server enabled (G2.5 H3), in Prebid's own shape. Only a configured
 * provider is initialised by Prebid's userId module, so no other source can reach a bidder (Prebid v11 has no separate
 * eids allow-list; a per-provider `bidders` list would only narrow it further). ../prebid.js passes the providers on only
 * with a personalised TCF decision (or outside GDPR); Prebid's tcfControl then also gates every module on TCF purpose 1
 * and the provider's vendor before it reads or writes storage or adds an eid.
 */
export function userIdConfigs(userIds) {
  const out = [];
  for (const { name, params } of userIds ?? []) {
    if (name === 'sharedid') out.push({ name: 'sharedId', storage: { type: 'cookie', name: '_sharedid', expires: DAY } });
    else if (name === 'id5') out.push({ name: 'id5Id', params: { partner: Number(params.partner) }, storage: { type: 'html5', name: 'id5id', expires: DAY, refreshInSeconds: 28800 } });
    // UID2 is not built here: it needs the reader's confirmed email hash, see buildPbjsConfig.
  }
  return out;
}

/** The bidders that run in Prebid Server (they are listed in s2sConfig), in config order. */
export const serverBidders = (prebid) => prebid.bidders.filter((b) => b.mode === 'server').map((b) => b.code);

/**
 * The object for pbjs.setConfig(). `consent` is consentConfig() from ./consent.js.
 * `deviceType()` → 'mobile' | 'desktop', the floors schema's third field. Prebid's own auction timeout is timeoutMs; the failsafe (later) is ours, in ./auction.js.
 */
export function buildPbjsConfig(prebid, consent, { deviceType = () => 'desktop', emailHash = null, houseBidder = false } = {}) {
  const config = {
    timeout: prebid.timeoutMs,
    enableSendAllBids: true, // hb_pb_<bidder> for every bidder: the line items match per bidder (G2 plan)
    sendBidsControl: { bidLimit: prebid.bidders.length + (houseBidder ? 1 : 0) },
    currency: currencyConfig(prebid),
    priceGranularity: { buckets: priceBuckets(prebid.priceGranularity.buckets) },
    userSync: { syncEnabled: true, syncDelay: 3000, filterSettings: { iframe: { bidders: '*', filter: 'include' } } },
    gptPreAuction: { enabled: true, mcmEnabled: false },
  };
  if (consent) config.consentManagement = consent;
  const userIds = userIdConfigs(prebid.userIds);
  // UID2 from the reader's own confirmed email hash (core/audience.js decides whether there may be one). Prebid stores the
  // token under UID2_STORAGE; it is never asked to wait for it (no auctionDelay): the first auction may run without it.
  if (emailHash && prebid.uid2) {
    const { serverPublicKey, subscriptionId, baseUrl } = prebid.uid2; // Prebid's name for the operator's base URL is uid2ApiBase (a param it does not know is ignored)
    userIds.push({
      name: 'uid2',
      params: { emailHash, serverPublicKey, subscriptionId, ...(baseUrl ? { uid2ApiBase: baseUrl } : {}) },
      storage: { type: 'html5', name: UID2_STORAGE, expires: 1 },
    });
  }
  // enforceStorageType: a module may only store where this config says (cookie or localStorage), never elsewhere
  if (userIds.length) config.userSync = { ...config.userSync, userIds, enforceStorageType: true };
  if (prebid.ortb2) config.ortb2 = prebid.ortb2; // contextual signals for the browser bidders; Prebid copies the global ortb2 into the server request
  if (prebid.floors) config.floors = { enforcement: { floorDeals: prebid.enforceDealFloors === true, bidAdjustment: true }, auctionDelay: Math.min(150, Math.floor(prebid.timeoutMs / 4)), endpoint: { url: prebid.floors.url },
      // The Ads Server's floor rows are keyed mediaType|size|deviceType; Prebid has no deviceType field of its own
      additionalSchemaFields: { deviceType } };
  const server = serverBidders(prebid);
  if (server.length) {
    config.s2sConfig = {
      accountId: prebid.accountId ?? '',
      bidders: server,
      adapter: 'prebidServer',
      enabled: true,
      endpoint: { p1Consent: `${prebid.pbsUrl}/openrtb2/auction`, noP1Consent: `${prebid.pbsUrl}/openrtb2/auction` },
      syncEndpoint: { p1Consent: `${prebid.pbsUrl}/cookie_sync`, noP1Consent: `${prebid.pbsUrl}/cookie_sync` },
      // Prebid sends this as the server request's tmax. The Ads Server's setting, else 80% of the bidder timeout; never
      // above it: PBS must answer before the browser bidders' deadline.
      timeout: Math.min(prebid.timeoutMs, prebid.pbsTimeoutMs ?? Math.max(100, Math.floor(prebid.timeoutMs * 0.8))),
      allowUnknownBidderCodes: false,
    };
  }
  return config;
}
