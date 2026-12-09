import { test } from 'node:test';
import assert from 'node:assert/strict';
import { parseAdsConfig } from '../../core/config.js';
import { buildAdUnit, buildPbjsConfig, priceBuckets, serverBidders } from './adunits.js';
import { runAuction } from './auction.js';
import { toKeyValues, hasBid, staleKeys } from './targeting.js';
import { cpmBucket, createReducer, createAnalytics } from './analytics.js';
import { auctionAllowed, consentConfig } from './consent.js';

const PREBID = {
  enabled: true, timeoutMs: 800, failsafeMs: 1500, pbsUrl: 'https://pbs.example.com/', accountId: 'acc1', currency: 'USD',
  priceGranularity: { buckets: [{ max: 5, increment: 0.05 }, { max: 20, increment: 0.5 }] },
  floors: { url: '/api/ads/public/floors' },
  bidders: [
    { code: 'fakessp', mode: 'server', params: { 'top-banner': { placementId: 't1' }, 'in-article': { placementId: 'i1' } } },
    { code: 'rubicon', mode: 'browser', params: { 'top-banner': { accountId: 1, siteId: 2, zoneId: 3 } } },
  ],
  analytics: { url: '/api/ads/public/analytics', sample: 0.25 },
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
  assert.deepEqual(p.analytics, { url: '/api/ads/public/analytics', sample: 0.25 });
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

test('price buckets must ascend; empty falls back to the default; analytics sample accepts a percent', () => {
  const { config, errors } = parse({ ...CONFIG, prebid: { ...PREBID, priceGranularity: { buckets: [{ max: 5, increment: 0.1 }, { max: 3, increment: 1 }, { max: 9, increment: 0 }] }, analytics: { url: '/a', sample: 10 } } });
  assert.deepEqual(config.prebid.priceGranularity.buckets, [{ max: 5, increment: 0.1 }]);
  assert.equal(errors.length, 2);
  assert.equal(config.prebid.analytics.sample, 0.1);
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

test('no unit when no bidder has params for the type, or no size fits', () => {
  const { config } = parse();
  assert.equal(buildAdUnit(config.slots.get('side'), 'z', config.prebid, { width: 1200 }), null);
  assert.equal(buildAdUnit(config.slots.get('top'), 'z', config.prebid, { width: 375, maxHeight: 40 }), null);
});

test('pbjs config: timeout, currency, bucket mins, floors, consent, s2s with the server bidders only', () => {
  const { config } = parse();
  const c = buildPbjsConfig(config.prebid, consentConfig(null));
  assert.equal(c.timeout, 800);
  assert.deepEqual(c.currency, { adServerCurrency: 'USD', granularityMultiplier: 1 });
  assert.deepEqual(c.priceGranularity.buckets.map((b) => [b.min, b.max, b.increment]), [[0, 5, 0.05], [5, 20, 0.5]]);
  assert.equal(c.floors.endpoint.url, '/api/ads/public/floors');
  assert.ok(c.floors.auctionDelay <= 200);
  assert.deepEqual(c.s2sConfig.bidders, ['fakessp']);
  assert.equal(c.s2sConfig.accountId, 'acc1');
  assert.equal(c.s2sConfig.endpoint.p1Consent, 'https://pbs.example.com/openrtb2/auction');
  assert.ok(c.s2sConfig.timeout < c.timeout);
  assert.deepEqual(serverBidders(config.prebid), ['fakessp']);
  const browserOnly = { ...config.prebid, bidders: [config.prebid.bidders[1]], floors: null };
  const c2 = buildPbjsConfig(browserOnly, consentConfig(null));
  assert.equal(c2.s2sConfig, undefined);
  assert.equal(c2.floors, undefined);
  assert.deepEqual(priceBuckets([{ max: 1, increment: 0.5 }]), [{ min: 0, max: 1, increment: 0.5, precision: 2 }]);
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

test('cpm buckets follow the price granularity', () => {
  const b = [{ max: 5, increment: 0.05 }, { max: 20, increment: 0.5 }];
  assert.equal(cpmBucket(0.37, b), '0.35');
  assert.equal(cpmBucket(5.0, b), '5.00');
  assert.equal(cpmBucket(7.8, b), '7.50');
  assert.equal(cpmBucket(25, b), '20+');
  assert.equal(cpmBucket('x', b), null);
  assert.equal(cpmBucket(-1, b), null);
});

const lookup = (code) => ({ 'u-top': { slotType: 'top-banner' }, 'u-in': { slotType: 'in-article' } }[code] ?? null);
const BUCKETS = [{ max: 5, increment: 0.05 }];

test('reducer: a response is lost until bidWon; floors, timeouts and no-bids are counted; unknown units ignored', () => {
  const r = createReducer({ lookup, buckets: BUCKETS });
  r.push('bidResponse', { requestId: '1', bidder: 'a', adUnitCode: 'u-top', size: '728x90', cpm: 1.234 });
  r.push('bidResponse', { requestId: '2', bidder: 'b', adUnitCode: 'u-top', size: '728x90', cpm: 0.8 });
  r.push('bidWon', { requestId: '1', bidder: 'a', adUnitCode: 'u-top', cpm: 1.234 });
  r.push('bidRejected', { bidder: 'c', adUnitCode: 'u-in', width: 300, height: 250, cpm: 0.1, rejectionReason: 'Bid does not meet price floor' });
  r.push('bidTimeout', [{ bidder: 'd', adUnitCode: 'u-in' }]);
  r.push('noBid', { bidder: 'e', adUnitCode: 'u-in' });
  r.push('bidResponse', { requestId: '9', bidder: 'z', adUnitCode: 'unknown', cpm: 1 });
  const { items } = r.drain();
  const find = (bidder) => items.find((i) => i.bidder === bidder);
  assert.deepEqual(find('a'), { bidder: 'a', slotType: 'top-banner', size: '728x90', outcome: 'won', cpmBucket: '1.20', count: 1 });
  assert.equal(find('b').outcome, 'lost');
  assert.deepEqual([find('c').outcome, find('c').size, find('d').outcome, find('d').cpmBucket, find('e').outcome], ['below-floor', '300x250', 'timeout', null, 'nobid']);
  assert.equal(items.length, 5);
  assert.equal(r.drain().items.length, 0); // drained once
});

test('reducer folds equal rows into counts', () => {
  const r = createReducer({ lookup, buckets: BUCKETS });
  for (let i = 0; i < 3; i++) r.push('bidResponse', { requestId: `q${i}`, bidder: 'a', adUnitCode: 'u-top', size: '728x90', cpm: 1.01 });
  assert.deepEqual(r.drain().items.map((i) => i.count), [3]);
});

test('analytics: not sampled → collects and sends nothing; sampled → one batched beacon, on flush', () => {
  const sent = [];
  const off = createAnalytics({ config: { url: '/a', sample: 0.25, buckets: BUCKETS }, lookup, send: (...a) => sent.push(a), random: () => 0.9 });
  off.record('bidResponse', { requestId: '1', bidder: 'a', adUnitCode: 'u-top', cpm: 1 });
  assert.equal(off.flush(), 0);
  assert.equal(off.sampled, false);
  assert.deepEqual(sent, []);

  const clock = fakeClock();
  const on = createAnalytics({ config: { url: '/a', sample: 0.25, buckets: BUCKETS }, lookup, send: (...a) => sent.push(a), random: () => 0.1, ...clock, flushMs: 5000 });
  on.record('bidResponse', { requestId: '1', bidder: 'a', adUnitCode: 'u-top', size: '728x90', cpm: 1 });
  on.record('bidResponse', { requestId: '2', bidder: 'b', adUnitCode: 'u-top', size: '728x90', cpm: 2 });
  assert.equal(sent.length, 0);
  clock.advance(5000); // the batch timer
  assert.equal(sent.length, 1);
  assert.equal(sent[0][0], '/a');
  const body = JSON.parse(sent[0][1]);
  assert.equal(body.v, 1);
  assert.equal(body.items.length, 2);
  assert.equal(on.flush(), 0);
});

test('analytics: a full batch is sent at once; a throwing sender never breaks the page; no config → off', () => {
  const sent = [];
  const a = createAnalytics({ config: { url: '/a', sample: 1, buckets: BUCKETS }, lookup, send: (...x) => sent.push(x), random: () => 0, maxBatch: 2 });
  a.record('bidResponse', { requestId: '1', bidder: 'a', adUnitCode: 'u-top', cpm: 1 });
  a.record('bidResponse', { requestId: '2', bidder: 'b', adUnitCode: 'u-top', cpm: 1 });
  assert.equal(sent.length, 1);
  const bad = createAnalytics({ config: { url: '/a', sample: 1, buckets: BUCKETS }, lookup, send: () => { throw new Error('x'); }, random: () => 0 });
  bad.record('bidResponse', { requestId: '1', bidder: 'a', adUnitCode: 'u-top', cpm: 1 });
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
