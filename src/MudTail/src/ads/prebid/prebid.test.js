import { test, after } from 'node:test';
import assert from 'node:assert/strict';
import { loadPrebid, createPrebid } from './prebid.js';
import { createAdsRuntime } from '../runtime.js';

function fakeDoc() {
  const scripts = [];
  return {
    scripts,
    querySelector: (sel) => scripts.find((s) => sel.includes(s.src)) ?? null,
    createElement: () => ({ addEventListener(ev, fn) { this[`on${ev}`] = fn; }, remove() { const i = scripts.indexOf(this); if (i >= 0) scripts.splice(i, 1); } }),
    head: { appendChild: (s) => scripts.push(s) },
    addEventListener() {},
    visibilityState: 'visible',
  };
}

function fakePbjs() {
  const calls = [];
  const handlers = {};
  const pbjs = {
    que: [],
    calls,
    setConfig: (c) => calls.push(['setConfig', c]),
    onEvent: (n, fn) => { handlers[n] = fn; },
    setTargetingForGPTAsync: (codes) => calls.push(['targeting', codes]),
    requestBids: ({ adUnits, timeout, bidsBackHandler }) => { calls.push(['requestBids', adUnits[0].code, timeout]); pbjs.back = bidsBackHandler; },
    handlers,
  };
  return pbjs;
}
const PREBID = { timeoutMs: 800, failsafeMs: 1500, pbsUrl: null, accountId: null, currency: 'USD', priceGranularity: { buckets: [{ max: 20, increment: 0.1 }] }, floors: null, bidders: [{ code: 'b', mode: 'browser', params: {} }], analytics: { url: '/a', sample: 100 } };

test('loadPrebid injects the script once and resolves when it has run; a failed load can be retried', async () => {
  const doc = fakeDoc();
  const win = {};
  const p1 = loadPrebid({ win, doc, src: '/x/prebid.js' });
  const p2 = loadPrebid({ win, doc, src: '/x/prebid.js' });
  assert.equal(p1, p2);
  assert.equal(doc.scripts.length, 1);
  win.pbjs.que.forEach((fn) => fn());
  assert.equal(await p1, win.pbjs);

  const win2 = {}; const doc2 = fakeDoc();
  const bad = loadPrebid({ win: win2, doc: doc2, src: '/y/prebid.js' });
  doc2.scripts[0].onerror();
  await assert.rejects(bad);
  loadPrebid({ win: win2, doc: doc2, src: '/y/prebid.js' }); // not cached, and the failed script is gone: injects again
  assert.equal(doc2.scripts.length, 1);
});

test('request: configures once, runs the auction, sets targeting on the GPT slot, then calls done', async () => {
  const doc = fakeDoc(); const win = { addEventListener() {} };
  const pb = createPrebid({ win, doc, src: '/p.js', prebid: PREBID, decision: null, send: () => true, random: () => 0 });
  win.pbjs = fakePbjs();
  const done = [];
  const r = pb.request({ code: 'el1' }, () => done.push(1), { slotType: 'top-banner' });
  win.pbjs.que.forEach((f) => f());
  await r;
  assert.deepEqual(win.pbjs.calls.map((c) => c[0]), ['setConfig', 'requestBids']);
  assert.equal(win.pbjs.calls[1][2], 800);
  assert.equal(done.length, 0);
  win.pbjs.back(); win.pbjs.back();
  assert.deepEqual(win.pbjs.calls.at(-1), ['targeting', ['el1']]);
  assert.equal(done.length, 1);
  await pb.request({ code: 'el2' }, () => done.push(2), { slotType: 'in-article' });
  assert.equal(win.pbjs.calls.filter((c) => c[0] === 'setConfig').length, 1);
});

test('request: a Prebid that cannot load calls done at once (GAM without bids); a dead slot is skipped', async () => {
  const doc = fakeDoc(); const win = {};
  const pb = createPrebid({ win, doc, src: '/q.js', prebid: PREBID, decision: null, send: () => true });
  const warn = console.warn; const warned = []; console.warn = (...a) => warned.push(a);
  after(() => { console.warn = warn; });
  let n = 0;
  const r = pb.request({ code: 'a' }, () => n++);
  doc.scripts[0].onerror();
  await r;
  assert.equal(n, 1);
  assert.match(String(warned[0]?.[0]), /Prebid is off/); // the failure is not silent

  const doc2 = fakeDoc(); const win2 = { addEventListener() {} };
  const pb2 = createPrebid({ win: win2, doc: doc2, src: '/r.js', prebid: PREBID, decision: null, send: () => true, random: () => 0 });
  win2.pbjs = fakePbjs();
  const r2 = pb2.request({ code: 'a' }, () => n++, { isLive: () => false });
  win2.pbjs.que.forEach((f) => f());
  await r2;
  assert.equal(win2.pbjs.calls.some((c) => c[0] === 'requestBids'), false);
});

test('analytics events from Prebid reach the sampled beacon', async () => {
  const doc = fakeDoc(); const win = { addEventListener() {} }; const sent = [];
  const pb = createPrebid({ win, doc, src: '/s.js', prebid: PREBID, decision: null, send: (u, b) => sent.push([u, JSON.parse(b)]), random: () => 0 });
  win.pbjs = fakePbjs();
  const r = pb.request({ code: 'el1' }, () => {}, { slotType: 'top-banner' });
  win.pbjs.que.forEach((f) => f());
  await r;
  win.pbjs.handlers.bidResponse({ requestId: '1', bidder: 'b', adUnitCode: 'el1', size: '728x90', cpm: 1 });
  win.pbjs.handlers.bidWon({ requestId: '1', bidder: 'b', adUnitCode: 'el1', size: '728x90', cpm: 1 });
  assert.equal(pb.flush(), 2); // the bid and the win are two events
  assert.equal(sent[0][0], '/a');
  assert.equal(sent[0][1].sample, 100);
  assert.deepEqual(sent[0][1].events.map((e) => e.outcome), ['bid', 'won']);
});

// --- runtime -----------------------------------------------------------------------------------------------

let envCount = 0; // the loader caches per src: one src per test
function runtimeEnv({ prebid, withObserver = true, loadPrebidOk = true }) {
  const log = [];
  const timers = [];
  const pubads = {
    disableInitialLoad: () => log.push('disableInitialLoad-deprecated'), enableLazyLoad: () => log.push('enableLazyLoad'), setTargeting() {}, collapseEmptyDivs() {},
    addEventListener() {}, setPrivacySettings() {}, refresh: (slots) => log.push(['refresh', slots.length]),
  };
  const gslot = { defineSizeMapping() {}, setTargeting() {}, addService() {} };
  const googletag = {
    cmd: { push: (fn) => fn() }, pubads: () => pubads, enableServices() {}, setConfig: (c) => { if (c.disableInitialLoad) log.push('disableInitialLoad'); }, defineSlot: () => gslot,
    sizeMapping: () => ({ addSize() { return this; }, build: () => [] }), display() {}, destroySlots() {},
  };
  let observed = null;
  const win = {
    googletag, innerWidth: 1200, innerHeight: 800, document: null,
    setTimeout: (fn, ms) => { const t = { fn, ms }; timers.push(t); return t; }, clearTimeout: (t) => { t.dead = true; },
    requestIdleCallback(fn) { if (this !== win) throw new TypeError('Illegal invocation'); fn(); }, // like the browser: must be called on window
    ...(withObserver ? { IntersectionObserver: class { constructor(cb, o) { observed = { cb, o, observer: this }; } observe() {} disconnect() { observed.gone = true; } } } : {}),
  };
  const doc = {
    documentElement: { lang: 'en' }, getElementById: () => null,
    querySelector: (sel) => (sel.includes('gpt.js') || sel.includes('prebid-') ? {} : null),
    createElement: () => ({ addEventListener() {} }), head: { appendChild() {} }, addEventListener() {},
  };
  if (loadPrebidOk) { win.pbjs = fakePbjs(); win.pbjs.que.push = (fn) => fn(); }
  const el = { id: 'ad1', dataset: { adId: 'top' }, classList: { add() {}, remove() {}, contains: () => false }, style: { setProperty() {}, removeProperty() {} }, closest: () => null, dispatchEvent() {}, setAttribute() {}, removeAttribute() {}, appendChild() {} };
  const config = {
    enabled: true, gpt: { networkCode: '1', lazy: { fetchMarginPercent: 200 } },
    slots: [{ id: 'top', type: 'top-banner', adUnit: '/1/x', sizes: [{ minWidth: 0, sizes: [[728, 90]] }] }],
    ...(prebid ? { prebid } : {}),
  };
  const runtime = createAdsRuntime({ win, doc, gptUrl: '/gpt.js', prebidUrl: `/prebid-${++envCount}.js` });
  runtime.configure(config);
  return { runtime, win, el, log, timers, observed: () => observed };
}
const tick = () => new Promise((r) => setImmediate(r));
const PB = { enabled: true, bidders: [{ code: 'b', mode: 'browser', params: { 'top-banner': { x: 1 } } }], failsafeMs: 1500 };

test('without prebid the G1 path is unchanged: lazy loading on, no initial-load switch-off, no refresh', async () => {
  const { runtime, el, log, win } = runtimeEnv({ prebid: null });
  runtime.attach(el);
  await tick(); await tick();
  assert.deepEqual(log, ['enableLazyLoad']);
});

test('with prebid: initial load is off; the auction runs near the viewport, then the slot is refreshed', async () => {
  const env = runtimeEnv({ prebid: PB });
  env.runtime.attach(env.el);
  await tick(); await tick();
  assert.deepEqual(env.log, ['disableInitialLoad']);
  assert.equal(env.observed().o.rootMargin, '200% 0px 200% 0px');
  assert.equal(env.win.pbjs.calls.some((c) => c[0] === 'requestBids'), false); // not near yet
  env.observed().cb([{ isIntersecting: true }]);
  await tick(); await tick();
  assert.equal(env.win.pbjs.calls.some((c) => c[0] === 'requestBids'), true);
  assert.equal(env.log.some((l) => l[0] === 'refresh'), false); // bids not back yet
  env.win.pbjs.back();
  await tick();
  assert.deepEqual(env.log.at(-1), ['refresh', 1]);
});

test('with prebid: Prebid never answers → the failsafe still refreshes the slot', async () => {
  const env = runtimeEnv({ prebid: PB });
  env.runtime.attach(env.el);
  await tick(); await tick();
  env.observed().cb([{ isIntersecting: true }]);
  await tick(); await tick();
  const failsafe = env.timers.find((t) => t.ms === 1500);
  assert.ok(failsafe);
  failsafe.fn();
  await tick();
  assert.deepEqual(env.log.at(-1), ['refresh', 1]);
});

test('with prebid: no IntersectionObserver → the auction starts at once', async () => {
  const env = runtimeEnv({ prebid: PB, withObserver: false });
  env.runtime.attach(env.el);
  await tick(); await tick(); await tick();
  assert.equal(env.win.pbjs.calls.some((c) => c[0] === 'requestBids'), true);
});

test('dispose before the slot is near stops watching and never refreshes', async () => {
  const env = runtimeEnv({ prebid: PB });
  const handle = env.runtime.attach(env.el);
  await tick(); await tick();
  handle.dispose();
  assert.equal(env.observed().gone, true);
  assert.equal(env.log.some((l) => l[0] === 'refresh'), false);
});

test('slotRendered: a bid that GPT did not render as a Prebid win is reported as lost-google', async () => {
  const doc = fakeDoc(); const win = { addEventListener() {} };
  const sent = [];
  const pb = createPrebid({ win, doc, src: '/lost.js', prebid: PREBID, decision: null, send: (url, body) => { sent.push(JSON.parse(body)); return true; }, random: () => 0 });
  win.pbjs = fakePbjs();
  const r = pb.request({ code: 'el1', mediaTypes: { banner: { sizes: [[728, 90]] } } }, () => {}, { slotType: 'top-banner' });
  win.pbjs.que.forEach((f) => f());
  await r;
  win.pbjs.handlers.bidResponse({ bidder: 'b', adUnitCode: 'el1', size: '728x90', cpm: 1.5 });
  pb.slotRendered('el1', { isBackfill: true });
  await new Promise((res) => setTimeout(res, 3100));
  pb.flush();
  assert.deepEqual(sent.flatMap((b) => b.events).map((e) => [e.outcome, e.reason]), [['bid', undefined], ['lost', 'lost-google']]);
});

// --- UID2 from the reader's confirmed sign-up ----------------------------------------------------------------

const HASH = 'tMmiiTI7IaAcPpQPFQ65uMVCWH8av9jw4cwf/F5HVRQ=';
const UID2 = { serverPublicKey: 'UID2-X-L-' + 'a'.repeat(30), subscriptionId: 'sub_1', baseUrl: null };
function storageWith(seed) {
  const data = new Map(Object.entries(seed));
  return { getItem: (k) => data.get(k) ?? null, setItem: (k, v) => data.set(k, v), removeItem: (k) => data.delete(k), data };
}
const activeRecord = JSON.stringify({ state: 'active', hash: HASH, wording: 'v1', at: 1 });

async function configure(storage, decision) {
  const doc = fakeDoc(); const win = { addEventListener() {}, localStorage: storage };
  const pb = createPrebid({ win, doc, src: `/u${Math.random()}.js`, prebid: { ...PREBID, uid2: UID2 }, decision, send: () => true, random: () => 0 });
  win.pbjs = fakePbjs();
  const r = pb.request({ code: 'el' }, () => {});
  win.pbjs.que.forEach((f) => f());
  await r;
  return win.pbjs.calls.find((c) => c[0] === 'setConfig')[1];
}

test('UID2: an active record and personalised consent give Prebid the hash; the sign-up record stays', async () => {
  const s = storageWith({ 'mudtail.audience.v1': activeRecord });
  const config = await configure(s, { gdpr: true, mode: 'personalized' });
  assert.equal(config.userSync.userIds[0].params.emailHash, HASH);
  assert.equal(s.getItem('mudtail.audience.v1'), activeRecord);
});

test('UID2: without personalised consent no ID is configured and a token kept from before is removed (the record stays)', async () => {
  const s = storageWith({ 'mudtail.audience.v1': activeRecord, mudtail_uid2: 'tok', mudtail_uid2_exp: 'x' });
  const config = await configure(s, { gdpr: true, mode: 'npa' });
  assert.equal(config.userSync.userIds, undefined);
  assert.equal(s.getItem('mudtail_uid2'), null);
  assert.equal(s.getItem('mudtail_uid2_exp'), null);
  assert.equal(s.getItem('mudtail.audience.v1'), activeRecord);
});

test('UID2: a pending sign-up, no record, or blocked storage give no ID and no failure', async () => {
  for (const s of [storageWith({ 'mudtail.audience.v1': JSON.stringify({ state: 'pending', hash: HASH, at: 1 }) }), storageWith({}), null]) {
    assert.equal((await configure(s, null)).userSync.userIds, undefined);
  }
});

// --- SharedID and ID5: the same consent gate as UID2 ---------------------------------------------------------

const USER_IDS = [{ name: 'sharedid', params: {} }, { name: 'id5', params: { partner: '173' } }];
const ID5_KEYS = ['id5id', 'id5id_exp', 'id5id_last', 'id5id_cst'];

async function configureIds(decision, { userIds = USER_IDS, storage = storageWith({}) } = {}) {
  const doc = fakeDoc(); const written = [];
  Object.defineProperty(doc, 'cookie', { get: () => '', set: (v) => written.push(v) });
  const win = { addEventListener() {}, localStorage: storage, location: { hostname: 'news.example.com' } };
  const pb = createPrebid({ win, doc, src: `/i${Math.random()}.js`, prebid: { ...PREBID, userIds }, decision, send: () => true, random: () => 0 });
  win.pbjs = fakePbjs();
  const r = pb.request({ code: 'el' }, () => {});
  win.pbjs.que.forEach((f) => f());
  await r;
  const config = win.pbjs.calls.find((c) => c[0] === 'setConfig')[1];
  return { ids: config.userSync.userIds?.map((u) => u.name), cookies: written };
}

test('SharedID and ID5: configured with personalised consent, outside GDPR and with no CMP', async () => {
  for (const decision of [{ gdpr: true, mode: 'personalized' }, { gdpr: false, mode: 'personalized' }, null]) {
    const { ids, cookies } = await configureIds(decision);
    assert.deepEqual(ids, ['sharedId', 'id5Id'], JSON.stringify(decision));
    assert.deepEqual(cookies, []);
  }
});

test('SharedID and ID5: nothing is configured without personalised consent', async () => {
  for (const decision of [{ gdpr: true, mode: 'npa' }, { gdpr: true, mode: 'limited' }, { gdpr: null, mode: 'personalized' }]) {
    assert.equal((await configureIds(decision)).ids, undefined, JSON.stringify(decision));
  }
});

test('SharedID and ID5: without personalised consent the values kept from before are removed', async () => {
  const s = storageWith({ ...Object.fromEntries(ID5_KEYS.map((k) => [k, 'x'])), other: 'keep' });
  const { cookies } = await configureIds({ gdpr: true, mode: 'npa' }, { storage: s });
  assert.deepEqual([...s.data.keys()], ['other']);
  for (const name of ['_sharedid', '_sharedid_last', '_sharedid_cst']) {
    for (const domain of ['', '; domain=news.example.com', '; domain=example.com']) {
      assert.ok(cookies.includes(`${name}=; max-age=0; path=/${domain}`), `${name}${domain}`);
    }
  }
});

test('SharedID and ID5: only what the page config lists is removed, and blocked storage does not fail', async () => {
  const s = storageWith({ id5id: 'x' });
  await configureIds({ gdpr: true, mode: 'npa' }, { userIds: [{ name: 'sharedid', params: {} }], storage: s });
  assert.equal(s.getItem('id5id'), 'x');
  const id5Only = await configureIds({ gdpr: true, mode: 'npa' }, { userIds: [USER_IDS[1]], storage: s });
  assert.deepEqual(id5Only.cookies, []);
  const blocked = { getItem() { throw new Error('blocked'); }, setItem() { throw new Error('blocked'); }, removeItem() { throw new Error('blocked'); } };
  assert.equal((await configureIds({ gdpr: true, mode: 'npa' }, { storage: blocked })).ids, undefined);
});
