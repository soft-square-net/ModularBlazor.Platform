// The `house` bid adapter: a Prebid 11 MODULE, not plugin code. scripts/build-prebid.mjs copies this file to Prebid's
// modules/houseBidAdapter.js (and ./houseBid.js to libraries/mudtailHouse/houseBid.js) before the gulp build, so the import
// paths below are the ones of that destination and this file cannot be loaded by node.
//
// It bids for the Ads Server's CPM house campaign without any network call. The plugin has already asked the Ads Server
// (the house decision call) and puts the answer on the page: window.__mudtailHouseBids[adUnitCode] = { cpm, currency,
// creative, label }. Prebid's bidderFactory insists on an HTTP request, so the request this adapter builds never leaves the
// page: after registerBidder() the adapter's callBids gets a local `ajax` that answers with the request's own data. Everything
// else (bid validation, floors, currency, TCF enforcement, events, targeting) is Prebid's normal pipeline.

import { registerBidder } from '../src/adapters/bidderFactory.js';
import adapterManager from '../src/adapterManager.js';
import { BANNER } from '../src/mediaTypes.js';
import { HOUSE_BIDDER, buildHouseBids, readHouseBid } from '../libraries/mudtailHouse/houseBid.js';

/** Never fetched: the local ajax below answers instead. */
const LOCAL_URL = 'https://house.invalid/local';

export const spec = {
  code: HOUSE_BIDDER,
  supportedMediaTypes: [BANNER],

  isBidRequestValid: (bid) => readHouseBid(globalThis, bid.adUnitCode) !== null,

  buildRequests(bidRequests) {
    const bids = bidRequests
      .map((r) => ({ bidId: r.bidId, adUnitCode: r.adUnitCode, house: readHouseBid(globalThis, r.adUnitCode) }))
      .filter((b) => b.house);
    return bids.length ? { method: 'POST', url: LOCAL_URL, data: { bids } } : [];
  },

  interpretResponse: (response) => buildHouseBids(response?.body?.bids),
};

registerBidder(spec);

/** An `ajax` that never touches the network: it hands the request body straight back as the response. */
function localAjax(url, callbacks, payload) {
  Promise.resolve().then(() => {
    try { callbacks.success(payload, { getResponseHeader: () => null }); } catch (e) { callbacks.error?.('house bid failed', { status: 0, error: e }); }
  });
}

const adapter = adapterManager.getBidAdapter(HOUSE_BIDDER);
if (adapter && typeof adapter.callBids === 'function') {
  const callBids = adapter.callBids;
  adapter.callBids = function (bidderRequest, addBidResponse, done, _ajax, ...rest) {
    return callBids.call(this, bidderRequest, addBidResponse, done, localAjax, ...rest);
  };
}
