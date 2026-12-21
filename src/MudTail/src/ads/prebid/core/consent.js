// MudTail Ads / Prebid, DOM-free: the visitor's consent (the decision from ../../core/consent.js) mapped onto
// Prebid's consent modules. Prebid reads the TC string through __tcfapi itself (consentManagementTcf) and enforces
// purposes and vendors per bidder (tcfControl); we only configure them, and decide whether an auction runs at all.

/**
 * Whether to run the auction:
 *   personalized, npa  yes: Prebid's TCF enforcement drops the bidders that have no consent
 *   limited            no: without storage consent no SSP may be asked, and Google serves Limited Ads on its own
 *   unknown (gdpr null) no: the CMP the config names never answered. Prebid itself cancels an auction it cannot get
 *                      consent for ("TCF CMP not found"), so do not load it; GAM serves on its own
 * A `null` decision (no CMP on the page, not GDPR) runs the auction.
 */
export function auctionAllowed(decision) {
  return !decision || (decision.mode !== 'limited' && decision.gdpr !== null);
}

/**
 * pbjs.setConfig({ consentManagement }): the TCF v2 block. null when there is no CMP on the page and GDPR does not
 * apply: Prebid's TCF module would only log "TCF CMP not found" (an uncaught rejection) on every auction.
 */
// Our own `house` bidder (G3c) has no vendor on the Global Vendor List: it is first party, makes no request and sends nothing,
// so TCF vendor enforcement must not drop it (an auction only runs when consent allows one, see auctionAllowed).
const vendorExceptions = ['house'];

export function consentConfig(decision, { timeoutMs = 1000, hasCmp = true } = {}) {
  if (decision?.gdpr === false && !hasCmp) return null;
  return {
    gdpr: {
      cmpApi: 'iab',
      timeout: Math.min(timeoutMs, 3000),
      // No CMP answer in time: assume GDPR applies (enforce) unless the CMP told us it does not
      defaultGdprScope: decision?.gdpr !== false,
      rules: [
        { purpose: 'storage', enforcePurpose: true, enforceVendor: true, vendorExceptions },
        { purpose: 'basicAds', enforcePurpose: true, enforceVendor: true, vendorExceptions },
        { purpose: 'measurement', enforcePurpose: true, enforceVendor: true, vendorExceptions },
      ],
    },
  };
}
