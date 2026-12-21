// G3d: the runtime wires the refresh controller: when it starts, what a refresh does (new auction without the house
// bidder, targeting cleared first, then gpt refresh), and what never refreshes.
import { test } from 'node:test';
import assert from 'node:assert/strict';
import { createAdsRuntime } from './runtime.js';
import { HOUSE_BIDS_GLOBAL } from './prebid/house/houseBid.js';
import { fakeDoc, fakeWin, slotElement, jsonResponse, flush, FakeIntersectionObserver } from './fake-dom.js';

let counter = 0;
const SLOT = { id: 'top', type: 'top-banner', adUnit: '/1/top', sizes: [{ minWidth: 0, sizes: [[728, 90]] }] };
const PB = { enabled: true, bidders: [{ code: 'b', mode: 'browser', params: { 'top-banner': { x: 1 } } }], failsafeMs: 1500 };
const HOUSE = { url: '/_ads/house', eventsUrl: '/_ads/house-events' };
const REFRESH = { seconds: 30, max: 2 };
const RSLOT = { ...SLOT, refresh: true };
const creative = { id: 7, kind: 'image', width: 728, height: 90, alt: 'S', sponsor: 'Acme', image: '/m/7', click: 'https://a.example/' };

async function page({ refresh = REFRESH, prebid = PB, slot = RSLOT, reply = null, house = null, tcf } = {}) {
  FakeIntersectionObserver.instances.length = 0;
  const env = fakeWin({ width: 1200, tcf, fetchHandler: (url) => (url === HOUSE.url ? jsonResponse({ slots: reply ?? {} }) : jsonResponse({})) });
  const doc = fakeDoc();
  doc.querySelector = (sel) => (sel.includes('gpt.js') || sel.includes('prebid-') ? {} : null);
  let clock = 0;
  const now = () => clock;
  const advance = async (ms) => { clock += ms; env.tick(ms); await flush(6); };
  const log = [];
  const handlers = {};
  const tkeys = new Set(['hb_pb', 'hb_bidder', 'section']);
  const pubads = { enableLazyLoad() {}, setTargeting() {}, collapseEmptyDivs() {}, setPrivacySettings() {}, addEventListener: (n, fn) => { handlers[n] = fn; }, refresh: (s) => log.push('refresh') };
  const gslot = { defineSizeMapping() {}, setTargeting() {}, addService() {}, getSlotElementId: () => gslot.id, getTargetingKeys: () => [...tkeys], clearTargeting: (k) => { tkeys.delete(k); log.push(`clear:${k}`); } };
  env.win.googletag = { cmd: { push: (fn) => fn() }, pubads: () => pubads, enableServices() {}, setConfig() {}, defineSlot: (u, s, id) => { gslot.id = id; return gslot; }, sizeMapping: () => ({ addSize() { return this; }, build: () => [] }), display() {}, destroySlots() {} };
  env.win.document = null;
  const pbjs = { que: { push: (fn) => fn() }, units: [], handlers: {}, setConfig() {}, setTargetingForGPTAsync: () => { tkeys.add('hb_pb'); tkeys.add('hb_bidder'); log.push('targeting'); }, onEvent() {}, requestBids: ({ adUnits, bidsBackHandler }) => { pbjs.units.push(adUnits[0]); pbjs.registered = JSON.parse(JSON.stringify(env.win[HOUSE_BIDS_GLOBAL] ?? {})); bidsBackHandler(); } };
  env.win.pbjs = pbjs;
  env.win.requestIdleCallback = (fn) => fn();
  const cfg = { enabled: true, gpt: { networkCode: '1', lazy: { fetchMarginPercent: 200 } }, targeting: {}, slots: [slot], ...(house ? { house } : {}), ...(prebid ? { prebid } : {}), ...(refresh ? { refresh } : {}) };
  const runtime = createAdsRuntime({ win: env.win, doc, config: cfg, gptUrl: '/gpt.js', prebidUrl: `/prebid-${++counter}.js`, now });
  runtime.configure(cfg);
  const el = slotElement(doc, slot.id);
  const events = [];
  el.addEventListener('ad:refresh', (e) => events.push(e.detail.count));
  const handle = runtime.attach(el);
  await flush(12);
  const p = { env, doc, runtime, el, handle, pbjs, log, handlers, tkeys, advance, events, gslot, io: () => FakeIntersectionObserver.instances };
  p.nearViewport = async () => { FakeIntersectionObserver.instances[0].fire(1); await flush(8); };
  p.render = async (empty = false) => { handlers.slotRenderEnded({ slot: gslot, isEmpty: empty, size: [728, 90] }); await flush(4); };
  p.viewable = async () => { handlers.impressionViewable({ slot: gslot }); await flush(2); };
  p.inView = async (ratio = 1) => { FakeIntersectionObserver.instances.at(-1).fire(ratio); await flush(2); };
  return p;
}

/** The first ad is shown, viewable and in view. */
async function shown(p) { await p.nearViewport(); await p.render(); await p.inView(); await p.viewable(); p.log.length = 0; }

test('a bid slot refreshes after the waiting time: targeting cleared, new auction without the house bidder, then gpt refresh, ad:refresh', async () => {
  const p = await page();
  await shown(p);
  await p.advance(29999);
  assert.equal(p.pbjs.units.length, 1);
  await p.advance(1);
  assert.equal(p.pbjs.units.length, 2, 'a new auction');
  assert.deepEqual(p.pbjs.units[1].bids.map((b) => b.bidder), ['b']);
  assert.equal(p.pbjs.registered[p.el.id], undefined, 'no house bid handed over');
  assert.deepEqual(p.log.filter((l) => l.startsWith('clear')).sort(), ['clear:hb_bidder', 'clear:hb_pb'], 'only the last round\'s hb_* keys');
  assert.ok(p.tkeys.has('section'));
  assert.ok(p.log.indexOf('clear:hb_pb') < p.log.indexOf('refresh'));
  assert.deepEqual(p.events, [1]);
});

test('stops at max: two refreshes, no third', async () => {
  const p = await page();
  await shown(p);
  for (let i = 0; i < 4; i++) { await p.advance(30000); await p.render(); await p.viewable(); }
  assert.equal(p.pbjs.units.length, 3);
  assert.deepEqual(p.events, [1, 2]);
});

test('no refresh block: nothing starts (no observer beyond the lazy one, no timers)', async () => {
  const p = await page({ refresh: null });
  await shown(p);
  assert.equal(p.io().length, 1);
  await p.advance(600000);
  assert.equal(p.pbjs.units.length, 1);
  assert.deepEqual(p.events, []);
});

test('a slot the server did not mark refresh: true never refreshes', async () => {
  const p = await page({ slot: SLOT });
  await shown(p);
  await p.advance(600000);
  assert.equal(p.pbjs.units.length, 1);
});

test('an empty first ad never refreshes', async () => {
  const p = await page();
  await p.nearViewport(); await p.render(true); await p.inView(); await p.viewable();
  await p.advance(600000);
  assert.equal(p.pbjs.units.length, 1);
});

test('a sponsor slot (house path) never refreshes and nothing observes it', async () => {
  const p = await page({ house: HOUSE, reply: { top: { outcome: 'sponsor', creative } } });
  await p.advance(600000);
  assert.equal(p.pbjs.units.length, 0);
  assert.deepEqual(p.events, []);
});

test('an ad that was not viewable never refreshes', async () => {
  const p = await page();
  await p.nearViewport(); await p.render(); await p.inView();
  await p.advance(600000);
  assert.equal(p.pbjs.units.length, 1);
});

test('scrolled out of view pauses the wait; coming back resumes it', async () => {
  const p = await page();
  await shown(p);
  await p.advance(20000);
  await p.inView(0.2);
  await p.advance(600000);
  assert.equal(p.pbjs.units.length, 1);
  await p.inView(0.6);
  await p.advance(9999);
  assert.equal(p.pbjs.units.length, 1);
  await p.advance(1);
  assert.equal(p.pbjs.units.length, 2);
});

test('consent that no longer allows an auction stops it for good', async () => {
  let granted = true;
  const tcf = (cmd, v, cb) => cb({ gdprApplies: true, eventStatus: 'tcloaded', listenerId: 1, purpose: { consents: granted ? { 1: true, 2: true, 3: true, 4: true, 7: true, 9: true, 10: true } : {} }, vendor: { consents: { 755: true } } }, true);
  const p = await page({ tcf });
  if (p.pbjs.units.length === 0) await p.nearViewport(); else p.io()[0].fire(1);
  await p.render(); await p.inView(); await p.viewable();
  assert.equal(p.pbjs.units.length, 1);
  granted = false;
  await p.advance(30000);
  await flush(6);
  assert.equal(p.pbjs.units.length, 1, 'no new auction');
  assert.deepEqual(p.events, []);
});

test('plain GPT page (no Prebid): refreshes with gpt.refresh only, under the same rules', async () => {
  const p = await page({ prebid: null });
  await p.render(); await p.inView(); await p.viewable();
  p.log.length = 0;
  await p.advance(30000);
  assert.deepEqual(p.log, ['refresh']);
  assert.deepEqual(p.events, [1]);
});

test('dispose clears the timer and the observers', async () => {
  const p = await page();
  await shown(p);
  p.handle.dispose();
  await p.advance(600000);
  assert.equal(p.pbjs.units.length, 1);
  assert.ok(p.io().every((o) => o.disconnected));
  assert.equal(p.env.pendingTimers(), 0);
});
