// G3c: the CPM house campaign as a Prebid bidder: registration conditions, won / lost counting, sponsors unaffected.
import { test } from 'node:test';
import assert from 'node:assert/strict';
import { createAdsRuntime } from './runtime.js';
import { buildAdUnit, buildPbjsConfig } from './prebid/core/adunits.js';
import { consentConfig } from './prebid/core/consent.js';
import { houseAuctionResult } from './prebid/prebid.js';
import { HOUSE_BIDS_GLOBAL } from './prebid/house/houseBid.js';
import { fakeDoc, fakeWin, slotElement, jsonResponse, flush } from './fake-dom.js';

let counter = 0;
const HOUSE = { url: '/_ads/house', eventsUrl: '/_ads/house-events' };
const SLOT = { id: 'top', type: 'top-banner', adUnit: '/1/top', sizes: [{ minWidth: 0, sizes: [[728, 90]] }] };
const PB = { enabled: true, bidders: [{ code: 'b', mode: 'browser', params: { 'top-banner': { x: 1 } } }], failsafeMs: 1500 };
const creative = (extra = {}) => ({ id: 7, kind: 'image', width: 728, height: 90, alt: 'Shoes', sponsor: 'Acme', image: '/_ads/media/7', click: 'https://acme.example/shoes', ...extra });
const bidReply = (extra = {}) => ({ outcome: 'bid', bid: { cpm: 2.5, currency: 'USD', creative: creative(), ...extra } });
const SPONSOR = { outcome: 'sponsor', creative: creative() };

function fakePbjs() {
  const pbjs = { que: { push: (fn) => fn() }, config: null, units: [], handlers: {}, setConfig: (c) => { pbjs.config = c; }, setTargetingForGPTAsync() {}, onEvent: (n, fn) => { (pbjs.handlers[n] ??= []).push(fn); },
    requestBids: ({ adUnits, bidsBackHandler }) => { pbjs.units.push(adUnits[0]); pbjs.registered = JSON.parse(JSON.stringify(pbjs.win[HOUSE_BIDS_GLOBAL] ?? {})); pbjs.back = bidsBackHandler; },
    emit: (name, payload) => (pbjs.handlers[name] ?? []).forEach((fn) => fn(payload)) };
  return pbjs;
}

/** A page with GPT and Prebid faked. `reply` is the house reply's slots; `tcf` a consent API (none: no CMP). */
async function page({ reply = { top: bidReply() }, house = HOUSE, prebid = PB, tcf, https = false } = {}) {
  const env = fakeWin({ width: 1200, intersection: false, tcf, fetchHandler: (url) => (url === HOUSE.url ? jsonResponse({ slots: reply }) : jsonResponse({})) });
  const doc = fakeDoc();
  doc.querySelector = (sel) => (sel.includes('gpt.js') || sel.includes('prebid-') ? {} : null);
  const log = [];
  const pubads = { enableLazyLoad() {}, setTargeting() {}, collapseEmptyDivs() {}, addEventListener() {}, setPrivacySettings() {}, refresh: (s) => log.push(['refresh', s.length]) };
  const gslot = { defineSizeMapping() {}, setTargeting() {}, addService() {} };
  env.win.googletag = { cmd: { push: (fn) => fn() }, pubads: () => pubads, enableServices() {}, setConfig() {}, defineSlot: () => gslot, sizeMapping: () => ({ addSize() { return this; }, build: () => [] }), display() {}, destroySlots() {} };
  env.win.document = null;
  env.win.pbjs = fakePbjs();
  env.win.pbjs.win = env.win;
  env.win.requestIdleCallback = (fn) => fn();
  if (https) env.win.location = { origin: 'https://news.example' };
  const cfg = { enabled: true, gpt: { networkCode: '1', lazy: { fetchMarginPercent: 200 } }, targeting: { section: 'sports' }, slots: [SLOT], ...(house ? { house } : {}), ...(prebid ? { prebid } : {}) };
  const runtime = createAdsRuntime({ win: env.win, doc, config: cfg, gptUrl: '/gpt.js', prebidUrl: `/prebid-${++counter}.js` });
  runtime.configure(cfg);
  const el = slotElement(doc, 'top');
  runtime.attach(el);
  await flush(12);
  return { ...env, doc, runtime, el, pbjs: env.win.pbjs, log, counts: () => env.beacons.map((b) => b.blob).length };
}
const sentEvents = async (p) => (await Promise.all(p.beacons.map((b) => b.blob.text()))).flatMap((t) => JSON.parse(t).events);
const houseUnit = (p) => p.pbjs.units[0]?.bids.find((b) => b.bidder === 'house');

test('a bid slot with a house bid adds bidder `house` to the ad unit and hands the bid over to the page', async () => {
  const p = await page({ https: true });
  assert.deepEqual(p.pbjs.units[0].bids.map((b) => b.bidder), ['b', 'house']);
  assert.deepEqual(houseUnit(p).params, {});
  const handed = p.pbjs.registered[p.el.id];
  assert.equal(handed.cpm, 2.5);
  assert.equal(handed.currency, 'USD');
  assert.equal(handed.creative.image, 'https://news.example/_ads/media/7', 'a path becomes an address GAM\'s frame can load');
  assert.equal(handed.label, 'Sponsored by');
  assert.equal(p.pbjs.config.sendBidsControl.bidLimit, 2, 'room for the house bid in the ad server key-values');
});

test('without a house block: no house call, no bidder, nothing handed over', async () => {
  const p = await page({ house: null });
  assert.equal(p.fetches.length, 0);
  assert.deepEqual(p.pbjs.units[0].bids.map((b) => b.bidder), ['b']);
  assert.equal(p.pbjs.registered[p.el.id], undefined);
  assert.equal(p.pbjs.handlers.auctionEnd, undefined, 'no house listeners');
});

test('no consent for an auction: no Prebid at all, so no house bid', async () => {
  const tcf = (cmd, v, cb) => cb({ gdprApplies: true, eventStatus: 'tcloaded', purpose: { consents: {} }, vendor: { consents: {} } }, true);
  const p = await page({ tcf, house: { ...HOUSE }, prebid: PB });
  assert.equal(p.pbjs.units.length, 0, 'the auction did not run');
  assert.equal(p.win[HOUSE_BIDS_GLOBAL], undefined);
});

test('a slot the sponsor or a house ad already filled never reaches Prebid', async () => {
  const p = await page({ reply: { top: SPONSOR } });
  assert.equal(p.pbjs.units.length, 0);
  assert.equal(p.win[HOUSE_BIDS_GLOBAL], undefined);
});

test('a house bid whose creative does not fit the slot sizes is not made', async () => {
  const p = await page({ reply: { top: bidReply({ creative: creative({ width: 300, height: 250 }) }) } });
  assert.deepEqual(p.pbjs.units[0].bids.map((b) => b.bidder), ['b']);
});

test('a bid slot with no bid, or an unusable one, runs as before', async () => {
  for (const reply of [{ top: { outcome: 'bid' } }, { top: bidReply({ cpm: 0 }) }, { top: bidReply({ currency: 'EUR' }) }]) {
    const p = await page({ reply });
    assert.deepEqual(p.pbjs.units[0].bids.map((b) => b.bidder), ['b']);
  }
});

test('bidWon for the house bidder sends `won` once; a repeat or a later auctionEnd sends nothing more', async () => {
  const p = await page();
  p.pbjs.emit('bidWon', { bidderCode: 'house', adUnitCode: p.el.id });
  p.pbjs.emit('bidWon', { bidderCode: 'house', adUnitCode: p.el.id });
  p.pbjs.emit('auctionEnd', { bidderRequests: [{ bidderCode: 'house', bids: [{ adUnitCode: p.el.id }] }], bidsReceived: [] });
  assert.deepEqual(await sentEvents(p), [{ type: 'won', creative: 7, slot: 'top' }]);
});

test('a bidWon of another bidder sends nothing', async () => {
  const p = await page();
  p.pbjs.emit('bidWon', { bidderCode: 'b', adUnitCode: p.el.id });
  assert.deepEqual(await sentEvents(p), []);
});

test('auctionEnd with the house bid below another bid sends `lost` once', async () => {
  const p = await page();
  const end = { bidderRequests: [{ bidderCode: 'house', bids: [{ adUnitCode: p.el.id }] }], bidsReceived: [{ bidderCode: 'house', adUnitCode: p.el.id, cpm: 2.5 }, { bidderCode: 'b', adUnitCode: p.el.id, cpm: 3 }] };
  p.pbjs.emit('auctionEnd', end);
  p.pbjs.emit('auctionEnd', end);
  assert.deepEqual(await sentEvents(p), [{ type: 'lost', creative: 7, slot: 'top' }]);
});

test('auctionEnd with the house bid on top is still open (GAM chooses): nothing is sent, and a later win is counted', async () => {
  const p = await page();
  p.pbjs.emit('auctionEnd', { bidderRequests: [{ bidderCode: 'house', bids: [{ adUnitCode: p.el.id }] }], bidsReceived: [{ bidderCode: 'house', adUnitCode: p.el.id, cpm: 4 }, { bidderCode: 'b', adUnitCode: p.el.id, cpm: 3 }] });
  assert.deepEqual(await sentEvents(p), []);
  p.pbjs.emit('bidWon', { bidderCode: 'house', adUnitCode: p.el.id });
  assert.deepEqual((await sentEvents(p)).map((e) => e.type), ['won']);
});

test('shown and click are not counted in the page for a house bid (they happen inside Prebid\'s creative)', async () => {
  const p = await page();
  p.pbjs.emit('bidWon', { bidderCode: 'house', adUnitCode: p.el.id });
  assert.deepEqual((await sentEvents(p)).map((e) => e.type), ['won']);
});

test('houseAuctionResult: not in the auction → null; dropped bid → lost; tie → pending', () => {
  const req = [{ bidderCode: 'house', bids: [{ adUnitCode: 'u' }] }];
  assert.equal(houseAuctionResult({ bidderRequests: [], bidsReceived: [] }, 'u'), null);
  assert.equal(houseAuctionResult({ bidderRequests: req, bidsReceived: [] }, 'u'), 'lost');
  assert.equal(houseAuctionResult({ bidderRequests: req, bidsReceived: [{ bidderCode: 'house', adUnitCode: 'u', cpm: 2 }, { bidderCode: 'x', adUnitCode: 'u', cpm: 2 }] }, 'u'), 'pending');
  assert.equal(houseAuctionResult({ bidderRequests: req, bidsReceived: [{ bidderCode: 'house', adUnitCode: 'u', cpm: 2 }, { bidderCode: 'x', adUnitCode: 'v', cpm: 9 }] }, 'u'), 'pending');
});

test('buildAdUnit: `house` option adds the bidder even when no other bidder has params, and only for a fitting size', () => {
  const bare = { bidders: [] };
  const house = { creative: { width: 728, height: 90 } };
  assert.equal(buildAdUnit(SLOT, 'e', bare, { width: 1200 }), null);
  assert.deepEqual(buildAdUnit(SLOT, 'e', bare, { width: 1200, house }).bids, [{ bidder: 'house', params: {} }]);
  assert.equal(buildAdUnit(SLOT, 'e', bare, { width: 1200, house: { creative: { width: 300, height: 250 } } }), null);
});

test('config: the house bidder is exempt from TCF vendor enforcement and gets room in the bid limit', () => {
  const rules = consentConfig({ gdpr: true, mode: 'personalized' }).gdpr.rules;
  assert.ok(rules.every((r) => r.vendorExceptions.includes('house') && r.enforcePurpose && r.enforceVendor));
  const pb = { timeoutMs: 800, currency: 'USD', priceGranularity: { buckets: [{ max: 20, increment: 0.1 }] }, bidders: [{ code: 'b', mode: 'browser', params: {} }] };
  assert.equal(buildPbjsConfig(pb, null).sendBidsControl.bidLimit, 1);
  assert.equal(buildPbjsConfig(pb, null, { houseBidder: true }).sendBidsControl.bidLimit, 2);
});
