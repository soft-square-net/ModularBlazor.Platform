import { test } from 'node:test';
import assert from 'node:assert/strict';
import { parseCreative, parseHouseBid, buildHouseAd, buildHouseBid, buildHouseBids, escapeHtml, hostOf, readHouseBid, safeImage, safeClick, HOUSE_BIDS_GLOBAL, HOUSE_TTL } from './houseBid.js';
import { parseHouseBids } from '../../house.js';

const image = (extra = {}) => ({ id: 7, kind: 'image', width: 300, height: 250, alt: 'Shoes', sponsor: 'Acme', image: '/_ads/media/7', click: 'https://acme.example/shoes', ...extra });
const native = (extra = {}) => ({ id: 8, kind: 'native', width: 300, height: 100, alt: '', title: 'A new season', sponsor: 'Acme', image: 'https://cdn.acme.example/8.png', click: 'https://acme.example/s', ...extra });
const bid = (creative = image(), extra = {}) => ({ cpm: 2.5, currency: 'USD', creative, ...extra });

test('parseHouseBid: a price above zero in USD and a creative with a size; everything else is null', () => {
  assert.equal(parseHouseBid(bid()).cpm, 2.5);
  assert.equal(parseHouseBid(bid(image(), { cpm: 0 })), null);
  assert.equal(parseHouseBid(bid(image(), { cpm: -1 })), null);
  assert.equal(parseHouseBid(bid(image(), { cpm: '2' })), null);
  assert.equal(parseHouseBid(bid(image(), { cpm: Infinity })), null);
  assert.equal(parseHouseBid(bid(image(), { cpm: 1e6 })), null);
  assert.equal(parseHouseBid(bid(image(), { currency: 'EUR' })), null);
  assert.equal(parseHouseBid(bid(image({ width: null }))), null);
  assert.equal(parseHouseBid(bid(image({ image: 'http://x.example/a.png' }))), null);
  assert.equal(parseHouseBid(null), null);
  assert.equal(parseHouseBid([]), null);
});

test('parseHouseBids reads the bid of `bid` slots only (sponsor and house slots are not bids)', () => {
  const map = parseHouseBids({ slots: {
    a: { outcome: 'bid', bid: bid() },
    b: { outcome: 'bid' },
    c: { outcome: 'house', creative: image(), bid: bid() },
    d: { outcome: 'bid', bid: bid(image(), { cpm: 0 }) },
  } });
  assert.deepEqual([...map.keys()], ['a']);
  assert.equal(map.get('a').creative.id, 7);
});

test('addresses: pictures are / paths or https, clicks are https only', () => {
  assert.equal(safeImage('/a.png'), '/a.png');
  assert.equal(safeImage('//evil.example/a.png'), null);
  assert.equal(safeImage('/\\evil.example'), null);
  assert.equal(safeImage('javascript:alert(1)'), null);
  assert.equal(safeImage('data:image/png;base64,AAAA'), null);
  assert.equal(safeImage('http://x.example/a.png'), null);
  assert.equal(safeClick('https://x.example/'), 'https://x.example/');
  assert.equal(safeClick('http://x.example/'), null);
  assert.equal(safeClick('javascript:alert(1)'), null);
  assert.equal(safeClick('/relative'), null);
  assert.equal(hostOf('https://Acme.Example:8443/x?y'), 'acme.example');
  assert.equal(hostOf('http://acme.example'), null);
});

test('buildHouseAd (image): a fixed card, link with rel sponsored noopener in a new tab, no script', () => {
  const ad = buildHouseAd(parseCreative(image()));
  assert.match(ad, /<a href="https:\/\/acme\.example\/shoes" target="_blank" rel="sponsored noopener"/);
  assert.match(ad, /<img src="\/_ads\/media\/7" alt="Shoes" width="300" height="250"/);
  assert.doesNotMatch(ad, /<script|onerror|onload|javascript:/i);
});

test('buildHouseAd escapes every value: title, alt, sponsor, label, and attributes cannot be broken out of', () => {
  const evil = '"><script>alert(1)</script><img src=x onerror=alert(2)>\'`';
  const ad = buildHouseAd(parseCreative(native({ title: evil, alt: evil, sponsor: evil })), { label: evil });
  assert.doesNotMatch(ad, /<script/i);
  assert.equal((ad.match(/<img /g) ?? []).length, 1, 'only our own picture');
  assert.match(ad, /&lt;script&gt;/);
  assert.equal(escapeHtml('<a href="x">&\'</a>'), '&lt;a href=&quot;x&quot;&gt;&amp;&#39;&lt;/a&gt;');
});

test('buildHouseAd (native) draws the same card with the title and the sponsor line; text is only text', () => {
  const ad = buildHouseAd(parseCreative(native()), { label: 'برعاية' });
  assert.match(ad, /<strong[^>]*>A new season<\/strong>/);
  assert.match(ad, /برعاية Acme/);
  assert.match(ad, /<img src="https:\/\/cdn\.acme\.example\/8\.png"/);
});

test('buildHouseAd: no click address means no link (a div), a bad picture means no ad', () => {
  const ad = buildHouseAd(parseCreative(image({ click: 'http://acme.example' })));
  assert.doesNotMatch(ad, /<a /);
  assert.match(ad, /<img /);
  assert.equal(buildHouseAd(parseCreative(image({ image: 'javascript:alert(1)' }))), '');
  assert.equal(buildHouseAd(null), '');
  assert.equal(buildHouseAd(parseCreative(image({ width: null }))), '');
});

test('buildHouseBid: the Prebid bid fields', () => {
  const b = buildHouseBid({ bidId: 'r1', adUnitCode: 'u', house: { ...parseHouseBid(bid()), label: 'Sponsored by' } });
  assert.equal(b.requestId, 'r1');
  assert.equal(b.cpm, 2.5);
  assert.equal(b.currency, 'USD');
  assert.equal(b.width, 300);
  assert.equal(b.height, 250);
  assert.equal(b.creativeId, '7');
  assert.equal(b.netRevenue, true);
  assert.equal(b.ttl, HOUSE_TTL);
  assert.equal(b.ttl, 300);
  assert.equal(b.mediaType, 'banner');
  assert.deepEqual(b.meta.advertiserDomains, ['acme.example']);
  assert.match(b.ad, /^<div/);
});

test('buildHouseBids skips what cannot be drawn or priced', () => {
  const good = { bidId: 'a', house: parseHouseBid(bid()) };
  const bad = { bidId: 'b', house: { cpm: 0, currency: 'USD', creative: parseCreative(image()) } };
  const none = { bidId: 'c', house: null };
  assert.deepEqual(buildHouseBids([good, bad, none]).map((b) => b.requestId), ['a']);
  assert.deepEqual(buildHouseBids(undefined), []);
});

test('readHouseBid reads the page hand-over and re-checks it', () => {
  const win = { [HOUSE_BIDS_GLOBAL]: { u1: { ...bid(), label: 'x' }, u2: { cpm: 5, currency: 'USD', creative: { ...image(), image: 'javascript:1' } } } };
  assert.equal(readHouseBid(win, 'u1').cpm, 2.5);
  assert.equal(readHouseBid(win, 'u1').label, 'x');
  assert.equal(readHouseBid(win, 'u2'), null);
  assert.equal(readHouseBid(win, 'missing'), null);
  assert.equal(readHouseBid({}, 'u1'), null);
});
