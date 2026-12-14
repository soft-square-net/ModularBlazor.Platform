import { test } from 'node:test';
import assert from 'node:assert/strict';
import { parseAdsConfig } from '../../core/config.js';
import { buildAdUnit, buildPbjsConfig, currencyConfig, priceBuckets, serverBidders } from './adunits.js';
import { runAuction } from './auction.js';
import { toKeyValues, hasBid, staleKeys } from './targeting.js';
import { createCollector, createAnalytics, MAX_EVENTS } from './analytics.js';
import { auctionAllowed, consentConfig } from './consent.js';

const PREBID = {
  enabled: true, timeoutMs: 800, failsafeMs: 1500, pbsUrl: 'https://pbs.example.com/', accountId: 'acc1', currency: 'USD',
  priceGranularity: { buckets: [{ max: 5, increment: 0.05 }, { max: 20, increment: 0.5 }] },
  floors: { url: '/api/ads/public/floors', currencyUrl: '/_ads/currency.json' },
  bidders: [
    { code: 'fakessp', mode: 'server', params: { 'top-banner': { placementId: 't1' }, 'in-article': { placementId: 'i1' } } },
    { code: 'rubicon', mode: 'browser', params: { 'top-banner': { accountId: 1, siteId: 2, zoneId: 3 } } },
  ],
  analytics: { url: '/_ads/analytics', sample: 25 },
};
const CONFIG = {
  enabled: true, gpt: { networkCode: '1' },
  slots: [
    { id: 'top', type: 'top-banner', adUnit: '/1/site/top', sizes: [{ minWidth: 0, sizes: [[320, 50]] }, { minWidth: 768, sizes: [[728, 90], [970, 250]] }] },
    { id: 'in', type: 'in-article', adUnit: '/1/site/in', sizes: [{ minWidth: 0, sizes: [[300, 250], 'fluid'] }] },
    { id: 'side', type: 'sidebar', adUnit: '/1/site/side', sizes: [{ minWidth: 0, sizes: [[300, 600]] }] },
  ],
  prebid: PREBID,
};
const parse = (c = CONFIG) => parseAdsConfig(c);

// --- config ------------------------------------------------------------------------------------------------

test('no prebid block, or enabled:false: config.prebid is null and nothing changes', () => {
  assert.equal(parse({ ...CONFIG, prebid: undefined }).config.prebid, null);
  assert.equal(parse({ ...CONFIG, prebid: { ...PREBID, enabled: false } }).config.prebid, null);
  assert.equal(parse({ ...CONFIG, prebid: 'yes' }).config.prebid, null);
});

test('the contract sample parses: times, bidders, buckets, urls', () => {
  const { config, errors } = parse();
  assert.deepEqual(errors, []);
  const p = config.prebid;
  assert.equal(p.timeoutMs, 800);
  assert.equal(p.failsafeMs, 1500);
  assert.equal(p.pbsUrl, 'https://pbs.example.com');
  assert.equal(p.currency, 'USD');
  assert.deepEqual(p.bidders.map((b) => b.code), ['fakessp', 'rubicon']);
  assert.deepEqual(p.floors, { url: '/api/ads/public/floors' });
  assert.equal(p.currencyUrl, '/_ads/currency.json');
  assert.deepEqual(p.analytics, { url: '/_ads/analytics', sample: 25 });
});

test('the failsafe is always later than the timeout; times are clamped', () => {
  const p = parse({ ...CONFIG, prebid: { ...PREBID, timeoutMs: 2000, failsafeMs: 500 } }).config.prebid;
  assert.equal(p.timeoutMs, 2000);
  assert.ok(p.failsafeMs >= 2100);
  assert.equal(parse({ ...CONFIG, prebid: { ...PREBID, timeoutMs: 5, failsafeMs: undefined } }).config.prebid.timeoutMs, 100);
});

test('bad bidders are dropped with a reason; none left → Prebid stays off', () => {
  const { config, errors } = parse({ ...CONFIG, prebid: { ...PREBID, bidders: [
    { code: 'ok', mode: 'browser', params: { sidebar: { a: 1 }, nope: { a: 1 } } },
    { code: 'ok', mode: 'browser' }, { code: 'bad code!', mode: 'browser' }, { code: 'x', mode: 'weird' },
  ] } });
  assert.deepEqual(config.prebid.bidders, [{ code: 'ok', mode: 'browser', params: { sidebar: { a: 1 } } }]);
  assert.equal(errors.length, 4);
  const none = parse({ ...CONFIG, prebid: { ...PREBID, bidders: [{ code: 'x', mode: 'weird' }] } });
  assert.equal(none.config.prebid, null);
  assert.equal(none.config.enabled, true); // G1 path still serves
});

test('a server bidder needs pbsUrl', () => {
  const { config, errors } = parse({ ...CONFIG, prebid: { ...PREBID, pbsUrl: undefined } });
  assert.deepEqual(config.prebid.bidders.map((b) => b.code), ['rubicon']);
  assert.ok(errors.some((e) => /pbsUrl/.test(e)));
  assert.equal(parse({ ...CONFIG, prebid: { ...PREBID, pbsUrl: 'ftp://x' } }).config.prebid.pbsUrl, null);
});

test('price buckets must ascend; empty falls back to the default; analytics sample is a whole percent', () => {
  const { config, errors } = parse({ ...CONFIG, prebid: { ...PREBID, priceGranularity: { buckets: [{ max: 5, increment: 0.1 }, { max: 3, increment: 1 }, { max: 9, increment: 0 }] }, analytics: { url: '/a', sample: 1 } } });
  assert.deepEqual(config.prebid.priceGranularity.buckets, [{ max: 5, increment: 0.1 }]);
  assert.equal(errors.length, 2);
  assert.equal(config.prebid.analytics.sample, 1); // 1 means 1 %, not 100 %
  assert.equal(parse({ ...CONFIG, prebid: { ...PREBID, analytics: { url: '/a', sample: 250 } } }).config.prebid.analytics.sample, 100);
  assert.equal(parse({ ...CONFIG, prebid: { ...PREBID, priceGranularity: {}, analytics: { url: '/a', sample: 0 } } }).config.prebid.analytics, null);
  assert.deepEqual(parse({ ...CONFIG, prebid: { ...PREBID, priceGranularity: {} } }).config.prebid.priceGranularity.buckets, [{ max: 20, increment: 0.1 }]);
});

// --- ad units ----------------------------------------------------------------------------------------------

test('an ad unit uses the element id as code, the sizes at the width, the bidders with params for the slot type', () => {
  const { config } = parse();
  const mobile = buildAdUnit(config.slots.get('top'), 'mud-ad-top-1', config.prebid, { width: 375 });
  assert.equal(mobile.code, 'mud-ad-top-1');
  assert.deepEqual(mobile.mediaTypes.banner.sizes, [[320, 50]]);
  assert.deepEqual(mobile.bids.map((b) => b.bidder), ['fakessp', 'rubicon']);
  assert.equal(mobile.ortb2Imp.ext.gpid, '/1/site/top');
  const desktop = buildAdUnit(config.slots.get('top'), 'x', config.prebid, { width: 1200 });
  assert.deepEqual(desktop.mediaTypes.banner.sizes, [[728, 90], [970, 250]]);
  assert.deepEqual(buildAdUnit(config.slots.get('in'), 'y', config.prebid, { width: 375 }).bids.map((b) => b.bidder), ['fakessp']);
  assert.deepEqual(buildAdUnit(config.slots.get('in'), 'y', config.prebid, { width: 375 }).mediaTypes.banner.sizes, [[300, 250]]); // fluid dropped
});

test('a deal marked "send" goes on its server bidder only, for its slot types', () => {
  const items = [
    { bidder: 'fakessp', dealId: 'A', slotTypes: ['top-banner'], send: true },
    { bidder: 'fakessp', dealId: 'B', slotTypes: ['top-banner'], send: true },
    { bidder: 'fakessp', dealId: 'QUIET', slotTypes: ['top-banner'] },
    { bidder: 'rubicon', dealId: 'BROWSER', slotTypes: ['top-banner'], send: true },
    { bidder: 'fakessp', dealId: 'BROKEN', send: true },
  ];
  const { config } = parse({ ...CONFIG, prebid: { ...PREBID, deals: { enforceFloor: false, items } } });
  const top = buildAdUnit(config.slots.get('top'), 'x', config.prebid, { width: 1200 });
  assert.deepEqual(top.bids[0].ortb2Imp, { pmp: { private_auction: 0, deals: [{ id: 'A' }, { id: 'B' }] } });
  assert.equal(top.bids[1].ortb2Imp, undefined); // a browser bidder
  assert.equal(top.ortb2Imp.pmp, undefined); // never on the shared imp
  assert.equal(buildAdUnit(config.slots.get('in'), 'y', config.prebid, { width: 375 }).bids[0].ortb2Imp, undefined); // another slot type
});

test('no unit when no bidder has params for the type, or no size fits', () => {
  const { config } = parse();
  assert.equal(buildAdUnit(config.slots.get('side'), 'z', config.prebid, { width: 1200 }), null);
  assert.equal(buildAdUnit(config.slots.get('top'), 'z', config.prebid, { width: 375, maxHeight: 40 }), null);
});

test('pbjs config: timeout, currency, bucket mins, floors, consent, s2s with the server bidders only', () => {
  const { config } = parse();
  const c = buildPbjsConfig(config.prebid, consentConfig(null));
  assert.equal(c.timeout, 800);
  assert.equal(c.currency.conversionRateFile, '/_ads/currency.json');
  assert.deepEqual(c.priceGranularity.buckets.map((b) => [b.min, b.max, b.increment]), [[0, 5, 0.05], [5, 20, 0.5]]);
  assert.equal(c.floors.endpoint.url, '/api/ads/public/floors');
  assert.ok(c.floors.auctionDelay <= 200);
  assert.deepEqual(c.s2sConfig.bidders, ['fakessp']);
  assert.equal(c.s2sConfig.accountId, 'acc1');
  assert.equal(c.s2sConfig.endpoint.p1Consent, 'https://pbs.example.com/openrtb2/auction');
  assert.ok(c.s2sConfig.timeout < c.timeout);
  assert.deepEqual(serverBidders(config.prebid), ['fakessp']);
  assert.equal(c.floors.additionalSchemaFields.deviceType(), 'desktop');
  assert.equal(buildPbjsConfig(config.prebid, null, { deviceType: () => 'mobile' }).floors.additionalSchemaFields.deviceType(), 'mobile');
  const browserOnly = { ...config.prebid, bidders: [config.prebid.bidders[1]], floors: null };
  const c2 = buildPbjsConfig(browserOnly, consentConfig(null));
  assert.equal(c2.s2sConfig, undefined);
  assert.equal(c2.floors, undefined);
  assert.deepEqual(priceBuckets([{ max: 1, increment: 0.5 }]), [{ min: 0, max: 1, increment: 0.5, precision: 2 }]);
});

test("s2sConfig.timeout: Prebid Server's timeout, else 80% of the bidder timeout, never above it", () => {
  const timeout = (extra) => buildPbjsConfig(parse({ ...CONFIG, prebid: { ...PREBID, ...extra } }).config.prebid, null).s2sConfig.timeout;
  assert.equal(timeout({ pbsTimeoutMs: 400 }), 400);
  assert.equal(timeout({}), 640);
  assert.equal(timeout({ pbsTimeoutMs: 0 }), 640);
  assert.equal(timeout({ pbsTimeoutMs: 'soon' }), 640);
  assert.equal(timeout({ pbsTimeoutMs: 2000 }), 800);
});

// --- timeout / failsafe flow -------------------------------------------------------------------------------

function fakeClock() {
  let t = 0; const timers = [];
  return {
    now: () => t,
    setTimer: (fn, ms) => { const timer = { fn, at: t + ms, live: true }; timers.push(timer); return timer; },
    clearTimer: (timer) => { timer.live = false; },
    advance(ms) { t += ms; for (const timer of timers) if (timer.live && timer.at <= t) { timer.live = false; timer.fn(); } },
  };
}

test('bids back in time → status bids, failsafe cleared', async () => {
  const clock = fakeClock();
  let done;
  const p = runAuction({ request: (cb) => { done = cb; }, failsafeMs: 1500, ...clock });
  clock.advance(400); done();
  assert.deepEqual(await p, { status: 'bids', ms: 400 });
});

test('Prebid never answers → the failsafe resolves at failsafeMs, a late answer is ignored', async () => {
  const clock = fakeClock();
  let done;
  const p = runAuction({ request: (cb) => { done = cb; }, failsafeMs: 1500, ...clock });
  clock.advance(1499);
  clock.advance(1);
  const r = await p;
  assert.equal(r.status, 'failsafe');
  done(); // late: no second resolve, no throw
});

test('a throw, a rejected promise, or no request at all still resolves (never blocks, never rejects)', async () => {
  const clock = fakeClock();
  assert.equal((await runAuction({ request: () => { throw new Error('x'); }, failsafeMs: 10, ...clock })).status, 'error');
  assert.equal((await runAuction({ request: () => Promise.reject(new Error('x')), failsafeMs: 10, ...clock })).status, 'error');
  assert.equal((await runAuction({ request: null, failsafeMs: 10, ...clock })).status, 'skipped');
});

// --- key-value mapping -------------------------------------------------------------------------------------

test('targeting: only hb_ keys within GPT limits, values as string lists', () => {
  const kv = toKeyValues({ hb_pb: '1.50', hb_bidder: 'fakessp', hb_size: '300x250', hb_adid_fakessp: ['a1'], hb_pb_averyveryverylongbidder: '1', other: 'x', hb_empty: '' });
  assert.deepEqual(kv, { hb_pb: ['1.50'], hb_bidder: ['fakessp'], hb_size: ['300x250'], hb_adid_fakessp: ['a1'] });
  assert.equal(hasBid(kv), true);
  assert.equal(hasBid({}), false);
  assert.deepEqual(toKeyValues(null), {});
  assert.deepEqual(staleKeys({ hb_pb: ['1'], hb_bidder: ['a'] }, { hb_pb: ['2'] }), ['hb_bidder']);
});

// --- analytics ---------------------------------------------------------------------------------------------

const lookup = (code) => ({ 'u-top': { slotType: 'top-banner', size: '728x90' }, 'u-in': { slotType: 'in-article', size: '300x250' } }[code] ?? null);

test('collector: one event per bid or outcome, no aggregation; a winner is a bid and a won', () => {
  const c = createCollector({ lookup });
  c.push('bidResponse', { requestId: '1', bidder: 'a', adUnitCode: 'u-top', size: '728x90', cpm: 1.23456 });
  c.push('bidResponse', { requestId: '2', bidder: 'b', adUnitCode: 'u-top', size: '728x90', cpm: 0.8 });
  c.push('bidWon', { requestId: '1', bidder: 'a', adUnitCode: 'u-top', size: '728x90', cpm: 1.23456 });
  c.push('bidRejected', { bidder: 'c', adUnitCode: 'u-in', width: 300, height: 250, cpm: 0.1, rejectionReason: 'Bid does not meet price floor' });
  c.push('bidTimeout', [{ bidder: 'd', adUnitCode: 'u-in' }]);
  c.push('noBid', { bidder: 'e', adUnitCode: 'u-in' });
  assert.deepEqual(c.drain(), [
    { bidder: 'a', slotType: 'top-banner', size: '728x90', outcome: 'bid', cpm: 1.2346 },
    { bidder: 'b', slotType: 'top-banner', size: '728x90', outcome: 'bid', cpm: 0.8 },
    { bidder: 'a', slotType: 'top-banner', size: '728x90', outcome: 'won', cpm: 1.2346 },
    { bidder: 'c', slotType: 'in-article', size: '300x250', outcome: 'belowfloor', cpm: 0.1, reason: 'floor' },
    { bidder: 'd', slotType: 'in-article', size: '300x250', outcome: 'timeout', cpm: null, reason: 'timeout' }, // size from the ad unit
    { bidder: 'e', slotType: 'in-article', size: '300x250', outcome: 'nobid', cpm: null },
  ]);
  assert.deepEqual(c.drain(), []);
});

test('collector: dealId only when the bid has a valid one', () => {
  const c = createCollector({ lookup });
  c.push('bidResponse', { bidder: 'a', adUnitCode: 'u-top', size: '728x90', cpm: 1, dealId: 'DEAL_1' });
  c.push('bidResponse', { bidder: 'b', adUnitCode: 'u-top', size: '728x90', cpm: 1, dealId: 'bad id with spaces' });
  c.push('bidResponse', { bidder: 'c', adUnitCode: 'u-top', size: '728x90', cpm: 1, dealId: 5 });
  assert.deepEqual(c.drain().map((e) => e.dealId), ['DEAL_1', undefined, undefined]);
});

const bid = (bidder, cpm, extra = {}) => ({ bidder, adUnitCode: 'u-top', size: '728x90', cpm, ...extra });

test('collector: a bid with no bidWon after a GPT backfill render is lost-google, for the highest bid only', () => {
  const c = createCollector({ lookup });
  c.push('bidResponse', bid('a', 1)); c.push('bidResponse', bid('b', 2.5, { dealId: 'D9' })); c.drain();
  c.slotRendered('u-top', { isBackfill: true });
  c.settle('u-top');
  assert.deepEqual(c.drain(), [{ bidder: 'b', slotType: 'top-banner', size: '728x90', outcome: 'lost', cpm: 2.5, reason: 'lost-google', dealId: 'D9' }]);
});

test('collector: another line item rendering is lost-other; a bidWon, an empty render or no bid at all is not a loss', () => {
  const c = createCollector({ lookup });
  c.push('bidResponse', bid('a', 1)); c.drain();
  c.slotRendered('u-top', { isBackfill: false });
  c.settle('u-top');
  assert.deepEqual(c.drain().map((e) => [e.outcome, e.reason]), [['lost', 'lost-other']]);

  c.push('bidResponse', bid('a', 1)); c.push('bidWon', bid('a', 1)); c.drain();
  c.slotRendered('u-top', { isBackfill: true }); c.settle('u-top');
  assert.deepEqual(c.drain(), []); // won

  c.push('bidResponse', bid('a', 1)); c.drain();
  c.slotRendered('u-top', { isEmpty: true }); c.settle('u-top');
  assert.deepEqual(c.drain(), []); // nothing rendered

  c.push('bidRejected', bid('a', 1, { rejectionReason: 'Bid does not meet price floor' })); c.push('noBid', bid('b', 0)); c.drain();
  c.slotRendered('u-top', { isBackfill: true }); c.settle('u-top');
  assert.deepEqual(c.drain(), []); // no bid cleared the floor

  c.slotRendered('unknown', {}); c.settle('unknown'); c.settle('u-top'); // settling twice or an unknown unit is harmless
  assert.deepEqual(c.drain(), []);
});

test('collector: a new auction of the slot starts clean after the verdict', () => {
  const c = createCollector({ lookup });
  c.push('bidResponse', bid('a', 3)); c.slotRendered('u-top', { isBackfill: true }); c.settle('u-top'); c.drain();
  c.push('bidResponse', bid('b', 1)); c.slotRendered('u-top', { isBackfill: true }); c.settle('u-top');
  assert.deepEqual(c.drain().filter((e) => e.outcome === 'lost').map((e) => [e.bidder, e.cpm]), [['b', 1]]);
});

test('analytics: the loss verdict waits for a late bidWon (the creative sends it after GPT renders)', () => {
  const sent = []; const timers = []; const clock = { setTimer: (fn) => timers.push(fn) - 1, clearTimer: () => {} };
  const a = createAnalytics({ config: { url: '/a', sample: 100 }, lookup, send: (...x) => sent.push(x), random: () => 0, ...clock });
  a.record('bidResponse', bid('a', 1));
  a.slotRendered('u-top', { isBackfill: false });
  a.record('bidWon', bid('a', 1)); // late
  while (timers.length) timers.shift()(); // grace over, then the flush timer
  const events = sent.flatMap(([, body]) => JSON.parse(body).events);
  assert.deepEqual(events.map((e) => e.outcome), ['bid', 'won']);

  const a2 = createAnalytics({ config: { url: '/a', sample: 100 }, lookup, send: (...x) => sent.push(x), random: () => 0, ...clock });
  sent.length = 0; timers.length = 0;
  a2.record('bidResponse', bid('a', 1));
  a2.slotRendered('u-top', { isBackfill: true });
  while (timers.length) timers.shift()();
  assert.deepEqual(sent.flatMap(([, body]) => JSON.parse(body).events).map((e) => e.outcome), ['bid', 'lost']);
});

test('collector drops what the server would refuse: unknown units, no bidder, bad size, missing cpm, other rejections', () => {
  const c = createCollector({ lookup });
  c.push('bidResponse', { bidder: 'z', adUnitCode: 'unknown', cpm: 1 });
  c.push('bidResponse', { adUnitCode: 'u-top', cpm: 1 });
  c.push('bidResponse', { bidder: 'a', adUnitCode: 'u-top', size: 'big', cpm: 1, width: 0 });
  c.push('bidResponse', { bidder: 'a', adUnitCode: 'u-top', size: '728x90' });
  c.push('bidResponse', { bidder: 'a', adUnitCode: 'u-top', size: '728x90', cpm: -1 });
  c.push('bidRejected', { bidder: 'a', adUnitCode: 'u-top', cpm: 1, rejectionReason: 'Bid failed validation' });
  c.push('bidWon', null);
  assert.equal(c.drain().length, 1); // the bad size falls back to the unit's size
});

test('analytics: not sampled → collects and sends nothing; sampled → one batched beacon with the contract body', () => {
  const sent = [];
  const off = createAnalytics({ config: { url: '/a', sample: 25 }, lookup, send: (...a) => sent.push(a), random: () => 0.9 });
  off.record('bidResponse', { requestId: '1', bidder: 'a', adUnitCode: 'u-top', cpm: 1 });
  assert.equal(off.flush(), 0);
  assert.equal(off.sampled, false);
  assert.deepEqual(sent, []);

  const clock = fakeClock();
  const on = createAnalytics({ config: { url: '/a', sample: 25 }, lookup, send: (...a) => sent.push(a), random: () => 0.1, ...clock, flushMs: 5000 });
  on.record('bidResponse', { requestId: '1', bidder: 'a', adUnitCode: 'u-top', size: '728x90', cpm: 1 });
  on.record('bidResponse', { requestId: '2', bidder: 'b', adUnitCode: 'u-top', size: '728x90', cpm: 2 });
  assert.equal(sent.length, 0);
  clock.advance(5000); // the batch timer
  assert.equal(sent.length, 1);
  assert.equal(sent[0][0], '/a');
  const body = JSON.parse(sent[0][1]);
  assert.deepEqual(Object.keys(body), ['sample', 'events']);
  assert.equal(body.sample, 25);
  assert.deepEqual(body.events[0], { bidder: 'a', slotType: 'top-banner', size: '728x90', outcome: 'bid', cpm: 1 });
  assert.equal(on.flush(), 0);
});

test('analytics: 1 % really is 1 %; a full batch (40) is sent at once; a throwing sender never breaks the page', () => {
  assert.equal(createAnalytics({ config: { url: '/a', sample: 1 }, lookup, send: () => {}, random: () => 0.5 }).sampled, false);
  assert.equal(createAnalytics({ config: { url: '/a', sample: 1 }, lookup, send: () => {}, random: () => 0.005 }).sampled, true);
  const sent = [];
  const a = createAnalytics({ config: { url: '/a', sample: 100 }, lookup, send: (...x) => sent.push(x), random: () => 0 });
  for (let i = 0; i < MAX_EVENTS; i++) a.record('noBid', { bidder: 'a', adUnitCode: 'u-top' });
  assert.equal(sent.length, 1);
  assert.equal(JSON.parse(sent[0][1]).events.length, 40);
  const bad = createAnalytics({ config: { url: '/a', sample: 100 }, lookup, send: () => { throw new Error('x'); }, random: () => 0 });
  bad.record('noBid', { bidder: 'a', adUnitCode: 'u-top' });
  assert.doesNotThrow(() => bad.flush());
  assert.equal(createAnalytics({ config: null, lookup, send: () => {} }).sampled, false);
});

// --- consent -----------------------------------------------------------------------------------------------

test('consent: limited ads skip the auction; personalised and npa run it; the TCF block enforces', () => {
  assert.equal(auctionAllowed(null), true);
  assert.equal(auctionAllowed({ mode: 'personalized' }), true);
  assert.equal(auctionAllowed({ mode: 'npa' }), true);
  assert.equal(auctionAllowed({ mode: 'limited' }), false);
  const c = consentConfig({ gdpr: true, mode: 'npa' }, { timeoutMs: 800 });
  assert.equal(c.gdpr.cmpApi, 'iab');
  assert.equal(c.gdpr.timeout, 800);
  assert.equal(c.gdpr.defaultGdprScope, true);
  assert.equal(consentConfig({ gdpr: false, mode: 'personalized' }).gdpr.defaultGdprScope, false);
  assert.ok(c.gdpr.rules.every((r) => r.enforcePurpose && r.enforceVendor));
});

test('consent: no CMP on the page and no GDPR → no consentManagement block (Prebid would only log errors); a CMP, or an unknown scope, keeps it', () => {
  assert.equal(consentConfig({ gdpr: false, mode: 'personalized' }, { hasCmp: false }), null);
  assert.ok(consentConfig({ gdpr: false, mode: 'personalized' }, { hasCmp: true }));
  assert.ok(consentConfig({ gdpr: null, mode: 'npa' }, { hasCmp: false })); // the CMP never answered: enforce
  const { config } = parse();
  assert.equal('consentManagement' in buildPbjsConfig(config.prebid, null), false);
});

test('currency: the Ads Server file, USD defaults when it fails, no auctionDelay; no URL means no fetch at all (not the third-party default)', () => {
  const { config } = parse();
  const withUrl = currencyConfig(config.prebid);
  assert.deepEqual(withUrl, { adServerCurrency: 'USD', granularityMultiplier: 1, conversionRateFile: '/_ads/currency.json', defaultRates: { USD: { USD: 1 } } });
  assert.equal('auctionDelay' in withUrl, false); // a slow rate file must not hold an auction
  const without = currencyConfig({ ...config.prebid, currencyUrl: null });
  assert.equal('conversionRateFile' in without, false);
  assert.deepEqual(without.rates, { USD: { USD: 1 } }); // explicit rates: the module does not fetch
  assert.equal(parse({ ...CONFIG, prebid: { ...PREBID, floors: { url: '/f', currencyUrl: 'ftp://x' } } }).config.prebid.currencyUrl, null);
});

test('consent: a CMP that never answered (gdpr null) skips the auction; Prebid would cancel it anyway', () => {
  assert.equal(auctionAllowed({ ready: false, gdpr: null, mode: 'npa', npa: true }), false);
  assert.equal(auctionAllowed({ gdpr: true, mode: 'npa' }), true);
});

// --- ortb2 (G2.5 H1) ----------------------------------------------------------------------------------------

test('prebid.ortb2: strings and string lists are kept within the caps, everything else is dropped, nothing throws', () => {
  const long = 'x'.repeat(300);
  const ortb2 = { site: {
    keywords: 'a,b', cat: ['IAB1-2', 5, null, '', 'IAB2'], sectioncat: Array.from({ length: 15 }, (_, i) => `s${i}`), pagecat: 'not-a-list', cattax: 7,
    content: { language: 'ar', keywords: long, cat: ['c'], cattax: '7', extra: 1 }, evil: { a: 1 },
  }, user: { id: 'no' } };
  const { site } = parse({ ...CONFIG, prebid: { ...PREBID, ortb2 } }).config.prebid.ortb2;
  assert.equal(site.keywords, 'a,b');
  assert.deepEqual(site.cat, ['IAB1-2', 'IAB2']);
  assert.equal(site.sectioncat.length, 10);
  assert.equal('pagecat' in site, false);
  assert.equal(site.cattax, 7);
  assert.equal(site.content.language, 'ar');
  assert.equal(site.content.keywords.length, 200);
  assert.deepEqual(site.content.cat, ['c']);
  assert.equal('cattax' in site.content, false);
  assert.equal('evil' in site, false);
  for (const bad of [undefined, null, 'x', [], { site: 'x' }, { site: {} }, { site: { cat: [1] } }]) assert.equal(parse({ ...CONFIG, prebid: { ...PREBID, ortb2: bad } }).config.prebid.ortb2, null);
});

test('pbjs config carries ortb2 only when the page has contextual signals', () => {
  const withSignals = parse({ ...CONFIG, prebid: { ...PREBID, ortb2: { site: { keywords: 'k' } } } }).config.prebid;
  assert.deepEqual(buildPbjsConfig(withSignals, null).ortb2, { site: { keywords: 'k' } });
  assert.equal('ortb2' in buildPbjsConfig(parse({ ...CONFIG, prebid: PREBID }).config.prebid, null), false);
});

// --- deals (G2.5 H2) ----------------------------------------------------------------------------------------

test('deals: floors do not apply to deal bids unless the Ads Server says so', () => {
  assert.equal(parse({ ...CONFIG, prebid: { ...PREBID } }).config.prebid.enforceDealFloors, false);
  assert.equal(parse({ ...CONFIG, prebid: { ...PREBID, deals: { enforceFloor: true, items: [] } } }).config.prebid.enforceDealFloors, true);
  assert.equal(parse({ ...CONFIG, prebid: { ...PREBID, deals: { enforceFloor: 'yes' } } }).config.prebid.enforceDealFloors, false);
  const off = buildPbjsConfig(parse({ ...CONFIG, prebid: { ...PREBID } }).config.prebid, {});
  assert.equal(off.floors.enforcement.floorDeals, false);
  const on = buildPbjsConfig(parse({ ...CONFIG, prebid: { ...PREBID, deals: { enforceFloor: true } } }).config.prebid, {});
  assert.equal(on.floors.enforcement.floorDeals, true);
});

// --- UID2 (the reader's own confirmed email hash) ----------------------------------------------------------

test('buildPbjsConfig gives uid2IdSystem the hash only when the page config has a UID2 setup and a hash is passed', () => {
  const uid2 = { serverPublicKey: 'UID2-X-L-' + 'a'.repeat(30), subscriptionId: 'sub_1', baseUrl: null };
  const { config } = parse({ ...CONFIG, prebid: { ...PREBID, uid2 } });
  const hash = 'tMmiiTI7IaAcPpQPFQ65uMVCWH8av9jw4cwf/F5HVRQ=';
  const withId = buildPbjsConfig(config.prebid, null, { emailHash: hash });
  assert.deepEqual(withId.userSync.userIds, [{ name: 'uid2', params: { emailHash: hash, serverPublicKey: uid2.serverPublicKey, subscriptionId: 'sub_1' }, storage: { type: 'html5', name: 'mudtail_uid2', expires: 1 } }]);
  assert.equal(withId.userSync.auctionDelay, undefined, 'an auction never waits for the ID');
  assert.equal(buildPbjsConfig(config.prebid, null, {}).userSync.userIds, undefined, 'no hash: no ID');
  assert.equal(buildPbjsConfig(parse().config.prebid, null, { emailHash: hash }).userSync.userIds, undefined, 'no UID2 setup: no ID');
  const custom = parse({ ...CONFIG, prebid: { ...PREBID, uid2: { ...uid2, baseUrl: 'https://op.example.com' } } }).config.prebid;
  assert.equal(buildPbjsConfig(custom, null, { emailHash: hash }).userSync.userIds[0].params.uid2ApiBase, 'https://op.example.com');
});

// --- user ids (G2.5 H3) -------------------------------------------------------------------------------------

const UIDS = [
  { name: 'sharedid' },
  { name: 'id5', params: { partner: '173' } },
  { name: 'uid2', params: { serverPublicKey: 'UID2-X-L-' + 'a'.repeat(30), subscriptionId: 'sub_1' } },
];

test('prebid.userIds: only known providers with valid public params survive, nothing throws', () => {
  const ids = (userIds) => parse({ ...CONFIG, prebid: { ...PREBID, userIds } }).config.prebid.userIds;
  assert.deepEqual(ids(UIDS), [
    { name: 'sharedid', params: {} },
    { name: 'id5', params: { partner: '173' } },
  ]);
  // UID2 is kept apart, in the form prebid.uid2 has: it only runs with the reader's sign-up
  assert.deepEqual(parse({ ...CONFIG, prebid: { ...PREBID, userIds: UIDS } }).config.prebid.uid2, { ...UIDS[2].params, baseUrl: null });
  for (const bad of [undefined, null, 'x', {}, 5, [], [null, 3, 'id5', {}], [{ name: 'liveramp' }], [{ name: '__proto__' }], [{ name: 'toString' }]]) assert.deepEqual(ids(bad), []);
  assert.deepEqual(ids([{ name: 'id5' }, { name: 'id5', params: { partner: 'abc' } }, { name: 'id5', params: { partner: 173 } }, { name: 'id5', params: { partner: '1 2' } }]), []);
  assert.deepEqual(ids([{ name: 'uid2', params: { serverPublicKey: 'k' } }, { name: 'uid2', params: { serverPublicKey: '<x>', subscriptionId: 's' } }, { name: 'uid2', params: { serverPublicKey: 'k'.repeat(201), subscriptionId: 's' } }]), []);
  assert.deepEqual(ids([{ name: 'sharedid', params: { evil: 'x' } }, { name: 'sharedid' }]), [{ name: 'sharedid', params: {} }]); // extra params dropped, duplicates skipped
});

test('pbjs config: userSync.userIds only for the enabled providers, storage within 30 days', () => {
  const cfg = buildPbjsConfig(parse({ ...CONFIG, prebid: { ...PREBID, userIds: UIDS } }).config.prebid, {});
  assert.deepEqual(cfg.userSync.userIds, [
    { name: 'sharedId', storage: { type: 'cookie', name: '_sharedid', expires: 30 } },
    { name: 'id5Id', params: { partner: 173 }, storage: { type: 'html5', name: 'id5id', expires: 30, refreshInSeconds: 28800 } },
  ]);
  // with the reader's confirmed email hash, the Ads Server's UID2 entry joins them
  const hash = 'tMmiiTI7IaAcPpQPFQ65uMVCWH8av9jw4cwf/F5HVRQ=';
  const signedUp = buildPbjsConfig(parse({ ...CONFIG, prebid: { ...PREBID, userIds: UIDS } }).config.prebid, {}, { emailHash: hash });
  assert.deepEqual(signedUp.userSync.userIds.map((u) => u.name), ['sharedId', 'id5Id', 'uid2']);
  assert.equal(signedUp.userSync.userIds[2].params.emailHash, hash);
  assert.equal(cfg.userSync.enforceStorageType, true);
  assert.equal(cfg.userSync.syncEnabled, true); // the existing userSync settings stay
  for (const u of cfg.userSync.userIds) assert.ok(!u.storage || u.storage.expires <= 30);
  const one = buildPbjsConfig(parse({ ...CONFIG, prebid: { ...PREBID, userIds: [{ name: 'id5', params: { partner: '9' } }] } }).config.prebid, {});
  assert.deepEqual(one.userSync.userIds.map((u) => u.name), ['id5Id']);
});

test('pbjs config: no user id configuration when prebid.userIds is absent or empty', () => {
  for (const userIds of [undefined, [], [{ name: 'nope' }]]) {
    const cfg = buildPbjsConfig(parse({ ...CONFIG, prebid: { ...PREBID, userIds } }).config.prebid, {});
    assert.equal('userIds' in cfg.userSync, false);
    assert.equal('enforceStorageType' in cfg.userSync, false);
  }
});
