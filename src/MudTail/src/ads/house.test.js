import { test } from 'node:test';
import assert from 'node:assert/strict';
import { parseAdsConfig, parseHouse } from './core/config.js';
import { safeImage, safeClick, parseHouseReply, peekAuction, createHouseClient, createHouseEvents, mountHouse, watchShown, HOUSE_TIMEOUT_MS } from './house.js';
import { fakeDoc, fakeWin, jsonResponse, flush, FakeIntersectionObserver } from './fake-dom.js';

const HOUSE = { url: '/_ads/house', eventsUrl: '/_ads/house-events' };
const slot = (id, type = 'in-article', sizes = [{ minWidth: 0, sizes: [[300, 250]] }]) => ({ id, type, adUnit: `/1/${id}`, sizes });
const cfgOf = (extra = {}) => ({ house: HOUSE, targeting: { section: ['sports'], lang: ['ar'], post: ['p1'] }, cmp: null, ...extra });
const image = { id: 7, kind: 'image', width: 300, height: 250, alt: 'Shoes', sponsor: 'Acme', image: '/_ads/media/7', click: 'https://acme.example/shoes' };

// ---- config -------------------------------------------------------------------------------------------------

test('config: no house block means the feature is off and nothing else changes', () => {
  const { config, errors } = parseAdsConfig({ enabled: true, slots: [{ ...slot('a'), adUnit: '/1/a' }] });
  assert.equal(config.house, null);
  assert.deepEqual(errors, []);
});

test('config: a valid house block is kept as { url, eventsUrl }; other fields are dropped', () => {
  const { config, errors } = parseAdsConfig({ enabled: true, slots: [slot('a')], house: { ...HOUSE, extra: 1 } });
  assert.deepEqual(config.house, HOUSE);
  assert.deepEqual(errors, []);
  assert.deepEqual(parseHouse({ url: 'https://ads.example/h', eventsUrl: 'https://ads.example/e' }), { url: 'https://ads.example/h', eventsUrl: 'https://ads.example/e' });
});

test('config: an invalid house block turns house ads off with a note, and never throws', () => {
  for (const bad of [
    {}, [], 'x', 5, { url: '/h' }, { eventsUrl: '/e' }, { url: '/h', eventsUrl: 5 },
    { url: '//evil.example/h', eventsUrl: '/e' }, { url: 'http://insecure.example/h', eventsUrl: '/e' },
    { url: 'javascript:alert(1)', eventsUrl: '/e' }, { url: '/h', eventsUrl: 'data:text/plain,x' }, { url: '/\\evil', eventsUrl: '/e' },
  ]) {
    const errors = [];
    assert.equal(parseHouse(bad, errors), null, JSON.stringify(bad));
    assert.equal(errors.length, 1);
  }
  const { config, errors } = parseAdsConfig({ enabled: true, slots: [slot('a')], house: { url: '/h' } });
  assert.equal(config.house, null);
  assert.equal(config.enabled, true);
  assert.ok(errors.some((e) => e.startsWith('house:')));
});

// ---- URL rules ----------------------------------------------------------------------------------------------

test('pictures: only a /path on the site or an https address', () => {
  assert.equal(safeImage('/_ads/media/7'), '/_ads/media/7');
  assert.equal(safeImage('https://cdn.example/a.png'), 'https://cdn.example/a.png');
  for (const bad of ['http://cdn.example/a.png', '//cdn.example/a.png', '/\\cdn.example', 'javascript:alert(1)', 'data:image/png;base64,AA', 'blob:x', 'a.png', '', null, 5, 'https://', '/a b', '/a\nb', `/${'a'.repeat(3000)}`]) {
    assert.equal(safeImage(bad), null, String(bad));
  }
});

test('links: https only', () => {
  assert.equal(safeClick('https://acme.example/x?y=1'), 'https://acme.example/x?y=1');
  for (const bad of ['http://acme.example', '/relative', '//acme.example', 'javascript:alert(1)', 'data:text/html,x', 'https://', 'https:// x', null, undefined, 3]) {
    assert.equal(safeClick(bad), null, String(bad));
  }
});

// ---- reply ----------------------------------------------------------------------------------------------------

test('reply: sponsor and house slots with usable creatives are kept, everything else is left to GPT', () => {
  const map = parseHouseReply({
    slots: {
      a: { outcome: 'sponsor', creative: image },
      b: { outcome: 'house', creative: { id: 8, kind: 'native', title: 'Hello', image: '/_ads/media/8', sponsor: 'Acme', click: 'https://acme.example' } },
      c: { outcome: 'bid' },
      d: { outcome: 'bid', creative: image },
      e: { outcome: 'surprise', creative: image },
      f: { outcome: 'house' },
      g: { outcome: 'house', creative: { ...image, image: 'http://x/y.png' } },
      h: { outcome: 'house', creative: { ...image, kind: 'video' } },
      i: { outcome: 'house', creative: { ...image, id: '7' } },
      j: { outcome: 'house', creative: { id: 9, kind: 'native', title: '  ' } },
      k: 'sponsor',
    },
  });
  assert.deepEqual([...map.keys()], ['a', 'b']);
  assert.equal(map.get('a').outcome, 'sponsor');
  assert.equal(map.get('b').creative.title, 'Hello');
  assert.equal(map.get('a').creative.click, 'https://acme.example/shoes');
  for (const junk of [null, undefined, 5, 'x', [], {}, { slots: [] }, { slots: 5 }]) assert.equal(parseHouseReply(junk).size, 0);
});

test('reply: an unsafe click address drops the link, not the ad; long texts are capped', () => {
  const map = parseHouseReply({ slots: { a: { outcome: 'house', creative: { ...image, click: 'http://x.example', alt: 'x'.repeat(1000) } } } });
  assert.equal(map.get('a').creative.click, null);
  assert.equal(map.get('a').creative.alt.length, 300);
});

// ---- consent peek ---------------------------------------------------------------------------------------------

const tcData = (extra = {}) => ({ eventStatus: 'tcloaded', gdprApplies: true, purpose: { consents: { 1: true, 2: true, 3: true, 4: true, 7: true, 9: true, 10: true } }, vendor: { consents: { 755: true } }, ...extra });
const sync = (data, success = true) => (cmd, version, cb) => { if (cmd === 'getTCData') cb(data, success); };

test('auction flag: no CMP on the page and none configured is the same answer the GPT path gets (allowed)', () => {
  assert.equal(peekAuction({}, { cmp: null }), true);
});

test('auction flag: a CMP the config names that is not there yet is "not known", so false (never waits)', () => {
  assert.equal(peekAuction({}, { cmp: { kind: 'google' } }), false);
});

test('auction flag: a CMP that answers at once with a final decision decides; anything else is false', () => {
  assert.equal(peekAuction({ __tcfapi: sync(tcData()) }, {}), true);
  assert.equal(peekAuction({ __tcfapi: sync(tcData({ purpose: { consents: {} }, vendor: { consents: {} } })) }, {}), false, 'limited ads: no auction');
  assert.equal(peekAuction({ __tcfapi: sync(tcData({ eventStatus: 'cmpuishown' })) }, {}), false, 'the dialog is still open');
  assert.equal(peekAuction({ __tcfapi: sync(null, false) }, {}), false);
  assert.equal(peekAuction({ __tcfapi: () => {} }, {}), false, 'a CMP that has not answered yet');
  assert.equal(peekAuction({ __tcfapi: () => { throw new Error('x'); } }, {}), false);
  assert.equal(peekAuction({ __tcfapi: sync(tcData({ gdprApplies: false, eventStatus: 'tcloaded' })) }, {}), true);
});

// ---- client: batching and timeout ---------------------------------------------------------------------------------

const answer = (slots) => jsonResponse({ slots });

test('client: slots that attach in the same tick share one call, with the contract body; a later slot calls for itself', async () => {
  const { win, fetches } = fakeWin({ fetchHandler: () => answer({ a: { outcome: 'house', creative: image } }) });
  const client = createHouseClient({ win });
  const cfg = cfgOf();
  const results = Promise.all([client.request(cfg, slot('a'), { lang: 'ar' }), client.request(cfg, slot('b', 'top-banner', [{ minWidth: 0, sizes: [[320, 50]] }, { minWidth: 768, sizes: [[728, 90], [970, 90], [970, 250]] }]), { lang: 'ar' })]);
  assert.equal(fetches.length, 0, 'nothing is sent before the tick ends');
  const [a, b] = await results;
  assert.equal(fetches.length, 1);
  assert.equal(fetches[0].url, '/_ads/house');
  assert.equal(fetches[0].init.method, 'POST');
  assert.equal(fetches[0].init.credentials, 'omit');
  assert.deepEqual(fetches[0].body, {
    section: 'sports', lang: 'ar', post: 'p1', auction: true, device: 'desktop',
    slots: [{ code: 'a', type: 'in-article', width: 300, height: 250 }, { code: 'b', type: 'top-banner', width: 970, height: 250 }],
  });
  assert.equal(a.outcome, 'house');
  assert.equal(b, null, 'a slot missing from the reply carries on through GPT');

  await client.request(cfg, slot('c'), {});
  assert.equal(fetches.length, 2, 'after the batch every slot has its own call');
  assert.deepEqual(fetches[1].body.slots, [{ code: 'c', type: 'in-article', width: 300, height: 250 }]);
});

test('client: the body has no viewer data, omits unknown fields, and says mobile on a phone', async () => {
  const { win, fetches } = fakeWin({ width: 390, fetchHandler: () => answer({}) });
  const client = createHouseClient({ win });
  await client.request({ house: HOUSE, targeting: {} }, slot('a', 'in-article', [{ minWidth: 0, sizes: ['fluid'] }]), {});
  assert.deepEqual(fetches[0].body, { auction: true, device: 'mobile', slots: [{ code: 'a', type: 'in-article' }] });
  assert.deepEqual(Object.keys(fetches[0].init).sort(), ['body', 'cache', 'credentials', 'headers', 'keepalive', 'method', 'signal']);
});

test('client: lang falls back to the element language when the config has none', async () => {
  const { win, fetches } = fakeWin({ fetchHandler: () => answer({}) });
  await createHouseClient({ win }).request({ house: HOUSE, targeting: {} }, slot('a'), { lang: 'ar-EG' });
  assert.equal(fetches[0].body.lang, 'ar-EG');
});

test('client: at most 20 slots go in one call', async () => {
  const { win, fetches } = fakeWin({ fetchHandler: () => answer({}) });
  const client = createHouseClient({ win });
  await Promise.all(Array.from({ length: 25 }, (_, i) => client.request(cfgOf(), slot(`s${i}`), {})));
  assert.deepEqual(fetches.map((f) => f.body.slots.length), [20, 5]);
});

test('client: the timeout is 400 ms, the call is aborted and the slot gets null', async () => {
  assert.equal(HOUSE_TIMEOUT_MS, 400);
  const env = fakeWin(); // fetch hangs
  const client = createHouseClient({ win: env.win });
  let result = 'pending';
  client.request(cfgOf(), slot('a'), {}).then((r) => { result = r; });
  await flush();
  env.tick(399);
  await flush();
  assert.equal(result, 'pending');
  env.tick(1);
  await flush();
  assert.equal(result, null);
  assert.equal(env.fetches[0].init.signal.aborted, true);
  assert.equal(env.pendingTimers(), 0);
});

test('client: after a failed call the page view skips the call for later slots; reset() tries again', async () => {
  let mode = 'fail';
  const env = fakeWin({ fetchHandler: () => (mode === 'fail' ? jsonResponse({}, { ok: false, status: 503 }) : answer({ b: { outcome: 'house', creative: image } })) });
  const client = createHouseClient({ win: env.win });
  assert.equal(await client.request(cfgOf(), slot('a'), {}), null);
  assert.equal(await client.request(cfgOf(), slot('b'), {}), null);
  assert.equal(env.fetches.length, 1, 'the second slot did not wait for a broken endpoint again');
  mode = 'ok';
  client.reset();
  assert.equal((await client.request(cfgOf(), slot('b'), {})).outcome, 'house');
  assert.equal(env.fetches.length, 2);
});

test('client: non-2xx, bad JSON, a rejected fetch and a missing fetch all give null', async () => {
  const cases = [
    () => jsonResponse({ slots: {} }, { ok: false, status: 500 }),
    () => ({ ok: true, json: async () => { throw new SyntaxError('bad'); } }),
    () => { throw new Error('offline'); },
  ];
  for (const handler of cases) {
    const env = fakeWin({ fetchHandler: handler });
    assert.equal(await createHouseClient({ win: env.win }).request(cfgOf(), slot('a'), {}), null);
  }
  const env = fakeWin();
  env.win.fetch = undefined;
  assert.equal(await createHouseClient({ win: env.win }).request(cfgOf(), slot('a'), {}), null);
});

test('client: no house block means no call at all', async () => {
  const env = fakeWin({ fetchHandler: () => answer({}) });
  assert.equal(await createHouseClient({ win: env.win }).request({ house: null }, slot('a'), {}), null);
  assert.equal(env.fetches.length, 0);
});

test('client: a reply that arrives after the timeout is ignored', async () => {
  let release;
  const env = fakeWin({ fetchHandler: () => new Promise((r) => { release = () => r(answer({ a: { outcome: 'house', creative: image } })); }) });
  const client = createHouseClient({ win: env.win });
  const p = client.request(cfgOf(), slot('a'), {});
  await flush();
  env.tick(400);
  assert.equal(await p, null);
  release();
  await flush();
});

// ---- events ---------------------------------------------------------------------------------------------------

test('events: sendBeacon with { events: [{ type, creative, slot }] } and nothing else', async () => {
  const env = fakeWin();
  createHouseEvents({ win: env.win }).send(cfgOf(), 'shown', 7, 'top');
  assert.equal(env.beacons.length, 1);
  assert.equal(env.beacons[0].url, '/_ads/house-events');
  assert.deepEqual(JSON.parse(await env.beacons[0].blob.text()), { events: [{ type: 'shown', creative: 7, slot: 'top' }] });
  assert.equal(env.beacons[0].blob.type, 'application/json');
});

test('events: with no beacon, or a refused one, fetch with keepalive and no cookies', () => {
  for (const beacon of [false, 'refuse']) {
    const env = fakeWin({ beacon, fetchHandler: () => jsonResponse({}) });
    createHouseEvents({ win: env.win }).send(cfgOf(), 'click', 7, 'top');
    assert.equal(env.fetches.length, 1);
    assert.equal(env.fetches[0].url, '/_ads/house-events');
    assert.equal(env.fetches[0].init.keepalive, true);
    assert.equal(env.fetches[0].init.credentials, 'omit');
    assert.deepEqual(env.fetches[0].body, { events: [{ type: 'click', creative: 7, slot: 'top' }] });
  }
});

test('events: a failing transport never throws', () => {
  const env = fakeWin({ beacon: false, fetchHandler: () => { throw new Error('x'); } });
  assert.doesNotThrow(() => createHouseEvents({ win: env.win }).send(cfgOf(), 'click', 1, 'a'));
  assert.doesNotThrow(() => createHouseEvents({ win: env.win }).send({ house: null }, 'click', 1, 'a'));
});

// ---- drawing --------------------------------------------------------------------------------------------------

test('mount: an image ad is a link with sponsored/noopener, a new tab, and the picture with alt and size', () => {
  const doc = fakeDoc();
  const el = doc.createElement('div');
  const calls = [];
  const m = mountHouse(doc, el, parseHouseReply({ slots: { a: { outcome: 'house', creative: image } } }).get('a').creative, { onReady: () => calls.push('ready'), onClick: () => calls.push('click') });
  const a = el.children[0];
  assert.equal(a.tagName, 'A');
  assert.equal(a.getAttribute('href'), 'https://acme.example/shoes');
  assert.equal(a.getAttribute('rel'), 'sponsored noopener');
  assert.equal(a.getAttribute('target'), '_blank');
  const img = a.children[0];
  assert.equal(img.getAttribute('src'), '/_ads/media/7');
  assert.equal(img.getAttribute('alt'), 'Shoes');
  assert.equal(img.getAttribute('width'), '300');
  assert.equal(img.getAttribute('height'), '250');
  assert.equal(img.style.maxBlockSize, '250px'); // a picture of another size never grows the slot
  assert.equal(img.getAttribute('referrerpolicy'), 'no-referrer');
  assert.deepEqual(calls, []);
  img.dispatchEvent(new Event('load'));
  a.dispatchEvent(new Event('click'));
  a.dispatchEvent(new Event('click'));
  assert.deepEqual(calls, ['ready', 'click', 'click']);
  m.dispose();
  assert.equal(el.children.length, 0);
  assert.equal(a.totalListeners(), 0);
});

test('mount: text is set as text, never parsed as HTML; a native card with no picture is ready at once', () => {
  const doc = fakeDoc();
  const el = doc.createElement('div');
  const evil = '<img src=x onerror=alert(1)><script>boom()</script>';
  let ready = 0;
  mountHouse(doc, el, { id: 1, kind: 'native', title: evil, sponsor: evil, image: null, click: 'https://a.example', alt: '', width: null, height: null }, { sponsoredLabel: 'Sponsored by', onReady: () => ready++ });
  assert.equal(ready, 1);
  assert.equal(doc.createdTags.filter((t) => t === 'img' || t === 'script').length, 0, 'no element is ever created from the text');
  const card = el.children[0];
  assert.equal(card.find('strong')[0].textContent, evil);
  assert.equal(card.find('span').find((s) => s.className === 'mud-ad__sponsor').textContent, `Sponsored by ${evil}`);
  assert.equal(card.attrs.get('aria-label'), evil);
});

test('mount: without a safe click address the ad is drawn without a link; an unsafe picture is never set', () => {
  const doc = fakeDoc();
  const el = doc.createElement('div');
  mountHouse(doc, el, { id: 1, kind: 'image', title: '', sponsor: '', image: 'http://x/y.png', click: 'javascript:alert(1)', alt: 'a', width: 1, height: 1 }, {});
  assert.equal(el.children[0].tagName, 'DIV');
  assert.equal(el.children[0].attrs.has('href'), false);
  assert.equal(el.find('img').length, 0);
});

test('mount: a picture that cannot load reports failure; the middle button counts as a click', () => {
  const doc = fakeDoc();
  const el = doc.createElement('div');
  const calls = [];
  mountHouse(doc, el, parseHouseReply({ slots: { a: { outcome: 'house', creative: image } } }).get('a').creative, { onFail: () => calls.push('fail'), onClick: () => calls.push('click') });
  const a = el.children[0];
  a.children[0].dispatchEvent(new Event('error'));
  const aux = new Event('auxclick'); aux.button = 1;
  a.dispatchEvent(aux);
  const right = new Event('auxclick'); right.button = 2;
  a.dispatchEvent(right);
  assert.deepEqual(calls, ['fail', 'click']);
});

// ---- shown ----------------------------------------------------------------------------------------------------

test('shown: fires once, only when at least half is in view; stop disconnects', () => {
  FakeIntersectionObserver.instances.length = 0;
  const { win } = fakeWin();
  let n = 0;
  const stop = watchShown(win, {}, () => n++);
  const io = FakeIntersectionObserver.instances[0];
  assert.deepEqual(io.options, { threshold: [0.5] });
  io.fire(0);
  io.fire(0.49);
  assert.equal(n, 0);
  io.fire(0.5);
  assert.equal(n, 1);
  assert.equal(io.disconnected, true);
  stop();
});

test('shown: without IntersectionObserver it counts at once', () => {
  const { win } = fakeWin({ intersection: false });
  let n = 0;
  watchShown(win, {}, () => n++);
  assert.equal(n, 1);
});
