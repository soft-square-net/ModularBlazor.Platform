import { test } from 'node:test';
import assert from 'node:assert/strict';
import { createAdsRuntime } from './runtime.js';
import { ADS_CSS } from './styles.js';
import { fakeDoc, fakeWin, slotElement, jsonResponse, flush, FakeIntersectionObserver, FakeNode } from './fake-dom.js';

let gptCounter = 0;
const HOUSE = { url: '/_ads/house', eventsUrl: '/_ads/house-events' };
const SLOTS = [
  { id: 'top', type: 'top-banner', adUnit: '/1/top', sizes: [{ minWidth: 0, sizes: [[320, 50]] }, { minWidth: 768, sizes: [[728, 90]] }], reserve: { mobile: 50, desktop: 90 } },
  { id: 'in-1', type: 'in-article', adUnit: '/1/in', sizes: [{ minWidth: 0, sizes: [[300, 250]] }] },
  { id: 'anchor', type: 'mobile-anchor', adUnit: '/1/anchor', closable: true, sizes: [{ minWidth: 0, sizes: [[320, 50]] }] },
];
const config = (extra = {}) => ({ enabled: true, gpt: { networkCode: '1' }, targeting: { section: 'sports', lang: 'ar', post: 'p1' }, slots: SLOTS, house: HOUSE, ...extra });
const image = (extra = {}) => ({ id: 7, kind: 'image', width: 300, height: 250, alt: 'Shoes', sponsor: 'Acme', image: '/_ads/media/7', click: 'https://acme.example/shoes', ...extra });
const native = (extra = {}) => ({ id: 8, kind: 'native', width: 300, height: 100, alt: '', title: 'A new season', sponsor: 'Acme', image: '/_ads/media/8', click: 'https://acme.example/s', ...extra });
const reply = (slots) => () => jsonResponse({ slots });

/** A runtime on a fake page. `lang` goes on the document. */
function page({ cfg = config(), fetchHandler, lang = 'en', ...winOptions } = {}) {
  const env = fakeWin({ fetchHandler, ...winOptions });
  const doc = fakeDoc({ lang });
  FakeIntersectionObserver.instances.length = 0;
  const runtime = createAdsRuntime({ win: env.win, doc, config: cfg, gptUrl: `https://gpt.test/${++gptCounter}.js`, houseTimeout: 400 });
  runtime.configure(cfg);
  const gptScripts = () => doc.head.children.filter((c) => c.tagName === 'SCRIPT');
  const events = [];
  const watch = (el) => ['rendered', 'empty', 'closed', 'requested'].forEach((n) => el.addEventListener(`ad:${n}`, (e) => events.push([n, e.detail])));
  return { ...env, doc, runtime, gptScripts, events, watch };
}
const loadImage = (el) => el.find('img')[0].dispatchEvent(new Event('load'));

test('without a house block nothing changes: the slot goes to GPT and no call is made', async () => {
  const p = page({ cfg: config({ house: undefined }) });
  const el = slotElement(p.doc, 'in-1');
  p.runtime.attach(el);
  await flush();
  assert.equal(p.fetches.length, 0);
  assert.equal(p.gptScripts().length, 1);
  assert.equal(el.dataset.state, 'loading');
});

test('a sponsor image fills the slot with no GPT, keeps label, room and states, and raises ad:rendered with house', async () => {
  const p = page({ fetchHandler: reply({ 'in-1': { outcome: 'sponsor', creative: image() } }) });
  const el = slotElement(p.doc, 'in-1');
  p.watch(el);
  p.runtime.attach(el);
  assert.equal(el.dataset.state, 'loading');
  assert.equal(el.dataset.adLabel, 'Advertisement');
  assert.equal(el.styleProps.get('--mud-ad-reserve'), '250px');
  await flush();
  assert.equal(p.gptScripts().length, 0, 'no GPT');
  assert.equal(p.win.googletag, undefined, 'GPT was not even set up');
  assert.equal(el.dataset.state, 'loading', 'rendered only when the picture is there');
  const a = el.find('a')[0];
  assert.equal(a.getAttribute('rel'), 'sponsored noopener');
  assert.equal(a.getAttribute('target'), '_blank');
  loadImage(el);
  await flush();
  assert.equal(el.dataset.state, 'rendered');
  assert.deepEqual(p.events.map(([n]) => n), ['rendered']);
  assert.deepEqual(p.events[0][1], { id: 'in-1', type: 'in-article', adUnit: '/1/in', size: [300, 250], creativeId: 7, house: true, outcome: 'sponsor' });
  assert.equal(p.runtime.slots()[0].state, 'rendered');
});

test('a house native card is drawn with title, picture and the sponsor name', async () => {
  const p = page({ fetchHandler: reply({ 'in-1': { outcome: 'house', creative: native() } }) });
  const el = slotElement(p.doc, 'in-1');
  p.runtime.attach(el);
  await flush();
  const card = el.find('a')[0];
  assert.equal(card.className, 'mud-ad__house mud-ad__house--native');
  assert.equal(card.find('strong')[0].textContent, 'A new season');
  assert.equal(card.find('span').find((s) => s.className === 'mud-ad__sponsor').textContent, 'Sponsored by Acme');
  assert.equal(card.find('img')[0].getAttribute('src'), '/_ads/media/8');
  assert.equal(p.gptScripts().length, 0);
});

test('titles and sponsor names with markup stay text', async () => {
  const evil = '<img src=x onerror=alert(1)>';
  const p = page({ fetchHandler: reply({ 'in-1': { outcome: 'house', creative: native({ title: evil, sponsor: evil, image: null }) } }) });
  const el = slotElement(p.doc, 'in-1');
  p.runtime.attach(el);
  await flush();
  assert.equal(el.find('strong')[0].textContent, evil);
  assert.equal(el.find('img').length, 0);
  assert.equal(el.dataset.state, 'rendered', 'a card with no picture is ready at once');
});

test('a bid outcome carries on as today: GPT loads, nothing is drawn', async () => {
  const p = page({ fetchHandler: reply({ 'in-1': { outcome: 'bid' } }) });
  const el = slotElement(p.doc, 'in-1');
  p.runtime.attach(el);
  await flush();
  assert.equal(p.gptScripts().length, 1);
  assert.equal(el.children.length, 0);
  assert.equal(el.dataset.state, 'loading');
});

test('a slow house call (400 ms), a 5xx and a broken reply all fall back to GPT', async () => {
  const slow = page(); // fetch hangs
  const el = slotElement(slow.doc, 'in-1');
  slow.runtime.attach(el);
  await flush();
  assert.equal(slow.gptScripts().length, 0, 'still waiting for the house answer');
  slow.tick(400);
  await flush();
  assert.equal(slow.gptScripts().length, 1);

  for (const handler of [() => jsonResponse({}, { ok: false, status: 502 }), () => jsonResponse('nonsense'), () => { throw new Error('offline'); }]) {
    const p = page({ fetchHandler: handler });
    const e = slotElement(p.doc, 'in-1');
    p.runtime.attach(e);
    await flush();
    assert.equal(p.gptScripts().length, 1);
    assert.equal(e.children.length, 0);
  }
});

test('an unsafe picture address means bid: the slot goes to GPT and no <img> is made', async () => {
  const p = page({ fetchHandler: reply({ 'in-1': { outcome: 'sponsor', creative: image({ image: 'http://cdn.example/a.png' }) } }) });
  const el = slotElement(p.doc, 'in-1');
  p.runtime.attach(el);
  await flush();
  assert.equal(p.gptScripts().length, 1);
  assert.equal(el.find('img').length, 0);
});

test('an http click address gives an ad without a link', async () => {
  const p = page({ fetchHandler: reply({ 'in-1': { outcome: 'sponsor', creative: image({ click: 'http://acme.example' }) } }) });
  const el = slotElement(p.doc, 'in-1');
  p.runtime.attach(el);
  await flush();
  assert.equal(el.find('a').length, 0);
  assert.equal(el.find('img').length, 1);
});

test('house slots never wait for consent: a CMP that never answers does not hold them, and the call says auction false', async () => {
  const p = page({ cfg: config({ cmp: { kind: 'google' } }), tcf: () => {}, fetchHandler: reply({ 'in-1': { outcome: 'sponsor', creative: image() } }) });
  const el = slotElement(p.doc, 'in-1');
  p.runtime.attach(el);
  await flush();
  loadImage(el);
  await flush();
  assert.equal(el.dataset.state, 'rendered');
  assert.equal(p.fetches[0].body.auction, false);
  assert.equal(p.gptScripts().length, 0);
});

test('slots attaching in the same tick share one house call; a slot after it asks for itself', async () => {
  const p = page({ fetchHandler: reply({ top: { outcome: 'sponsor', creative: image({ id: 1 }) }, 'in-1': { outcome: 'bid' } }) });
  const a = slotElement(p.doc, 'top');
  const b = slotElement(p.doc, 'in-1');
  p.runtime.attach(a);
  p.runtime.attach(b);
  await flush();
  assert.equal(p.fetches.length, 1);
  assert.deepEqual(p.fetches[0].body.slots.map((s) => s.code), ['top', 'in-1']);
  assert.equal(p.fetches[0].body.device, 'desktop');
  assert.equal(a.find('img').length, 1);
  assert.equal(p.gptScripts().length, 1, 'the bid slot went to GPT');
  const late = slotElement(p.doc, 'in-1');
  p.runtime.attach(late);
  await flush();
  assert.equal(p.fetches.length, 2);
  assert.deepEqual(p.fetches[1].body.slots.map((s) => s.code), ['in-1']);
});

test('a broken endpoint costs one wait per page view, not one per slot', async () => {
  const p = page({ fetchHandler: () => jsonResponse({}, { ok: false, status: 500 }) });
  p.runtime.attach(slotElement(p.doc, 'top'));
  await flush();
  p.runtime.attach(slotElement(p.doc, 'in-1'));
  await flush();
  assert.equal(p.fetches.length, 1);
  assert.equal(p.gptScripts().length, 1);
});

// ---- counting -----------------------------------------------------------------------------------------------------

const counted = async (p) => Promise.all(p.beacons.map(async (b) => JSON.parse(await b.blob.text()).events[0]));

test('shown: once per slot per page view, only when at least half is in view, not before the picture is there', async () => {
  const p = page({ fetchHandler: reply({ 'in-1': { outcome: 'sponsor', creative: image() } }) });
  const el = slotElement(p.doc, 'in-1');
  p.runtime.attach(el);
  await flush();
  assert.equal(FakeIntersectionObserver.instances.length, 0, 'not watching before the picture has loaded');
  loadImage(el);
  await flush();
  const io = FakeIntersectionObserver.instances[0];
  io.fire(0.3);
  assert.equal(p.beacons.length, 0);
  io.fire(0.6);
  assert.deepEqual(await counted(p), [{ type: 'shown', creative: 7, slot: 'in-1' }]);
  io.fire(1);
  assert.equal(p.beacons.length, 1);
  assert.equal(io.disconnected, true);
});

test('shown: the same slot attaching again in the same page view is not counted twice; a new config is a new page view', async () => {
  const p = page({ fetchHandler: reply({ 'in-1': { outcome: 'sponsor', creative: image() } }) });
  const run = async () => {
    const el = slotElement(p.doc, 'in-1');
    const handle = p.runtime.attach(el);
    await flush();
    loadImage(el);
    await flush();
    FakeIntersectionObserver.instances.at(-1).fire(1);
    return handle;
  };
  (await run()).dispose();
  (await run()).dispose();
  assert.equal(p.beacons.length, 1);
  p.runtime.configure(config());
  await run();
  assert.equal(p.beacons.length, 2);
  assert.equal(p.fetches.length, 3, 'batch, the slot again in the same view (its own call), then the new page view batches again');
});

test('shown: without IntersectionObserver it is counted when the ad renders', async () => {
  const p = page({ intersection: false, fetchHandler: reply({ 'in-1': { outcome: 'sponsor', creative: image() } }) });
  const el = slotElement(p.doc, 'in-1');
  p.runtime.attach(el);
  await flush();
  assert.equal(p.beacons.length, 0);
  loadImage(el);
  await flush();
  assert.deepEqual(await counted(p), [{ type: 'shown', creative: 7, slot: 'in-1' }]);
});

test('click: every click on the link is counted, and the beacon carries nothing that identifies the viewer', async () => {
  const p = page({ fetchHandler: reply({ 'in-1': { outcome: 'sponsor', creative: image() } }) });
  const el = slotElement(p.doc, 'in-1');
  p.runtime.attach(el);
  await flush();
  loadImage(el);
  await flush();
  const a = el.find('a')[0];
  a.dispatchEvent(new Event('click'));
  a.dispatchEvent(new Event('click'));
  assert.deepEqual(await counted(p), [{ type: 'click', creative: 7, slot: 'in-1' }, { type: 'click', creative: 7, slot: 'in-1' }]);
  for (const b of p.beacons) {
    assert.equal(b.url, '/_ads/house-events');
    assert.deepEqual(Object.keys(JSON.parse(await b.blob.text())), ['events']);
  }
});

test('a failed picture collapses the slot like an empty ad and counts nothing', async () => {
  const p = page({ fetchHandler: reply({ 'in-1': { outcome: 'sponsor', creative: image() } }) });
  const el = slotElement(p.doc, 'in-1');
  p.watch(el);
  p.runtime.attach(el);
  await flush();
  el.find('img')[0].dispatchEvent(new Event('error'));
  assert.equal(el.dataset.state, 'failed');
  assert.deepEqual(p.events.map(([n, d]) => [n, d.reason]), [['empty', 'unavailable']]);
  assert.equal(el.children.length, 0);
  assert.equal(p.beacons.length, 0);
  assert.equal(FakeIntersectionObserver.instances.length, 0);
});

// ---- anchor, dispose, RTL ------------------------------------------------------------------------------------------

test('a closable mobile anchor gets its close button after a house ad renders, and closing removes the ad', async () => {
  const p = page({ width: 390, fetchHandler: reply({ anchor: { outcome: 'sponsor', creative: image({ width: 320, height: 50 }) } }) });
  const el = slotElement(p.doc, 'anchor');
  p.watch(el);
  p.runtime.attach(el);
  await flush();
  assert.equal(p.fetches[0].body.device, 'mobile');
  assert.equal(p.fetches[0].body.slots[0].type, 'mobile-anchor');
  loadImage(el);
  await flush();
  assert.equal(el.dataset.state, 'rendered');
  const close = el.find('button')[0];
  assert.equal(close.getAttribute('aria-label'), 'Close ad');
  close.dispatchEvent(new Event('click'));
  assert.equal(el.dataset.state, 'closed');
  assert.equal(el.find('a').length, 0);
  assert.equal(p.events.at(-1)[0], 'closed');
});

test('an anchor on a wide screen stays off and makes no house call', async () => {
  const p = page({ fetchHandler: reply({}) });
  const el = slotElement(p.doc, 'anchor');
  p.runtime.attach(el);
  await flush();
  assert.equal(el.dataset.state, 'off');
  assert.equal(p.fetches.length, 0);
});

test('dispose removes the ad, the observer, every listener and the attributes it set', async () => {
  const p = page({ fetchHandler: reply({ 'in-1': { outcome: 'sponsor', creative: image() } }) });
  const el = slotElement(p.doc, 'in-1');
  const handle = p.runtime.attach(el);
  await flush();
  loadImage(el);
  await flush();
  const io = FakeIntersectionObserver.instances[0];
  const link = el.find('a')[0];
  handle.dispose();
  assert.equal(io.disconnected, true);
  assert.equal(el.children.length, 0);
  assert.equal(link.totalListeners(), 0);
  assert.equal(el.id, '');
  assert.equal(el.classes.size, 0);
  assert.equal(el.styleProps.size, 0);
  assert.deepEqual(el.dataset, { adId: 'in-1' });
  assert.equal(p.runtime.slots().length, 0);
  io.fire(1);
  link.dispatchEvent(new Event('click'));
  assert.equal(p.beacons.length, 0, 'a disposed slot counts nothing');
  handle.dispose(); // twice is fine
});

test('dispose before the house answer draws nothing and does not start GPT', async () => {
  const p = page({ fetchHandler: reply({ 'in-1': { outcome: 'sponsor', creative: image() } }) });
  const el = slotElement(p.doc, 'in-1');
  const handle = p.runtime.attach(el);
  handle.dispose();
  await flush();
  assert.equal(el.children.length, 0);
  assert.equal(p.gptScripts().length, 0);
  assert.equal(p.beacons.length, 0);
});

test('dispose before the picture loads leaves no listener on it and no shown count', async () => {
  const p = page({ fetchHandler: reply({ 'in-1': { outcome: 'sponsor', creative: image() } }) });
  const el = slotElement(p.doc, 'in-1');
  const handle = p.runtime.attach(el);
  await flush();
  const img = el.find('img')[0];
  handle.dispose();
  assert.equal(img.totalListeners(), 0);
  img.dispatchEvent(new Event('load'));
  await flush();
  assert.equal(FakeIntersectionObserver.instances.length, 0);
  assert.equal(el.dataset.state, undefined);
});

test('Arabic page: the label is «إعلان», the sponsor line says «برعاية», and the card uses logical (mirroring) CSS only', async () => {
  const p = page({ lang: 'ar', fetchHandler: reply({ 'in-1': { outcome: 'house', creative: native({ title: 'موسم جديد', sponsor: 'أكمي' }) } }) });
  const wrap = slotElement(p.doc, 'x'); // a wrapper carrying lang="ar" and dir="rtl"
  wrap.setAttribute('lang', 'ar');
  wrap.setAttribute('dir', 'rtl');
  const el = new FakeNode('div', p.doc);
  el.dataset.adId = 'in-1';
  wrap.appendChild(el);
  p.runtime.attach(el);
  await flush();
  assert.equal(el.dataset.adLabel, 'إعلان');
  assert.equal(p.fetches[0].body.lang, 'ar');
  assert.equal(el.find('span').find((s) => s.className === 'mud-ad__sponsor').textContent, 'برعاية أكمي');
  const house = ADS_CSS.slice(ADS_CSS.indexOf('.mud-ad__house {'), ADS_CSS.indexOf('/* The room in the first paint'));
  assert.ok(house.length > 200);
  assert.doesNotMatch(house, /(^|[\s;{-])(left|right|margin-left|margin-right|padding-left|padding-right)\s*:/m);
  assert.doesNotMatch(house, /text-align:\s*(left|right)/);
  assert.match(house, /text-align: start/);
  assert.match(house, /margin-inline: auto/);
});

test('the house styles use the existing --mud-ad-* tokens and system colours, no fixed colours', () => {
  const house = ADS_CSS.slice(ADS_CSS.indexOf('.mud-ad__house {'), ADS_CSS.indexOf('/* The room in the first paint'));
  assert.doesNotMatch(house, /#[0-9a-fA-F]{3,8}\b|rgb\(|hsl\(/);
  assert.match(house, /var\(--mud-ad-label-color, GrayText\)/);
});
