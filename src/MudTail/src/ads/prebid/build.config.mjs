// The custom Prebid.js build (npm run build:prebid → dist/mudtail.prebid.js). Prebid is built from source with only
// the modules the Ads Server's page config can use, so the file stays small (every module you add costs bytes for
// every visitor). Changing this file means rebuilding the checked-in artifact in UI.MudTail's wwwroot/js/plugins.

/** The Prebid.js release the artifact is built from (npm: prebid.js). */
export const PREBID_VERSION = '11.55.0';

/** Always in the build: consent, floors, currency, GAM matching and Prebid Server. */
export const CORE_MODULES = [
  'consentManagementTcf', // reads the TC string through __tcfapi (the CMP the ads plugin already waits for)
  'tcfControl',           // enforces purposes and vendors per bidder: without it consent would only be forwarded
  'priceFloors',          // the floors endpoint (GET /api/ads/public/floors)
  'currency',             // the conversion file (GET /api/ads/public/currency.json)
  'gptPreAuction',        // sets the GPID/pbadslot from the GAM ad unit path
  'prebidServerBidAdapter', // s2sConfig: the self-hosted Prebid Server
  // User ID modules. They do nothing unless the page config lists the provider (prebid.userIds) and the TCF decision is
  // personalised (../core/audience.js); tcfControl still checks storage consent and the provider's vendor.
  'userId',               // the user ID framework (userSync.userIds): storage, refresh and eids for the bidders
  'sharedIdSystem',       // SharedID: a first-party cookie, no third party
  'id5IdSystem',          // ID5: needs the publisher's ID5 partner number
  'uid2IdSystem',         // UID2 from the reader's confirmed email hash (client-side token generation; no email leaves the browser)
];

/**
 * Browser-side bidders (a config bidder with mode "browser" needs its adapter here, a server bidder does not: it
 * runs in Prebid Server). Empty until a real SSP is signed; add the adapter module names, e.g. 'rubiconBidAdapter'.
 * Also settable per build: PREBID_BIDDERS=rubiconBidAdapter,appnexusBidAdapter npm run build:prebid
 */
export const BROWSER_BIDDERS = [];

/**
 * Our own Prebid modules (G3c): files of this repo that the build copies into the cached Prebid tree before gulp runs, and
 * the module names it adds to the list. `from` is relative to src/ads/prebid, `to` relative to the Prebid.js package.
 * houseBidAdapter is the `house` bidder: the Ads Server's CPM house campaign competes in the auction with no network call
 * (see house/houseBidAdapter.js). It imports from Prebid's tree, so it is written for the `to` path and cannot run in node;
 * houseBid.js (its pure part) is tested in node and shipped next to it under libraries/.
 */
export const LOCAL_FILES = [
  { from: 'house/houseBidAdapter.js', to: 'modules/houseBidAdapter.js' },
  { from: 'house/houseBid.js', to: 'libraries/mudtailHouse/houseBid.js' },
];
export const LOCAL_MODULES = ['houseBidAdapter'];
